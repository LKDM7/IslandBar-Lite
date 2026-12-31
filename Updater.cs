using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace IslandBar;

public record Release(string Tag, string Url, string Sha256);

// Cherche une version plus récente dans les Releases GitHub. Rien ne s'installe sans un clic sur la notification.
static class Updater
{
    const string Latest = "https://api.github.com/repos/LKDM7/IslandBar-Lite/releases/latest";
    const string Downloads = "https://github.com/LKDM7/IslandBar-Lite/releases/download/";
    const string Setup = "IslandBar-Lite-Setup.exe";

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { MaxResponseContentBufferSize = 1024 * 1024, Timeout = TimeSpan.FromMinutes(10) }; // l'installateur pèse 46 Mo
        client.DefaultRequestHeaders.UserAgent.ParseAdd("IslandBar");
        return client;
    }

    public static Version Current => typeof(Updater).Assembly.GetName().Version;

    // null s'il n'y a rien de plus récent. Hors ligne, GitHub qui refuse ou ne répond pas : HttpRequestException ou
    // TaskCanceledException, pour que le bouton des réglages ne dise pas « à jour » sans avoir pu vérifier.
    public static async Task<Release> Check()
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(15)); // Http attend 10 min, pour l'installateur
        using var response = await Http.GetAsync(Latest, patience.Token);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(patience.Token);
        var release = Parse(json, Current);
        if (release != null) return release;
        using var doc = JsonDocument.Parse(json);
        var tag = Field(doc.RootElement, "tag_name");
        if (!ValidTag(tag, out _) || IsNewer(tag, Current)) throw new InvalidDataException("Publication incomplète");
        return null;
    }

    static string Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static bool ValidTag(string tag, out Version version)
    {
        version = null;
        return tag is { Length: > 1 and < 40 } && tag[0] == 'v' && Version.TryParse(tag[1..], out version)
            && version.Build >= 0 && version.Revision < 0 && tag == $"v{version}";
    }

    public static Release Parse(string json, Version current)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var tag = Field(root, "tag_name");
        if (!IsNewer(tag, current) || !root.TryGetProperty("assets", out var assets)
            || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (Field(asset, "name") != Setup) continue;
            var url = Field(asset, "browser_download_url");
            var digest = Field(asset, "digest");
            if (url == $"{Downloads}{tag}/{Setup}" && digest is { Length: 71 }
                && digest.StartsWith("sha256:", StringComparison.Ordinal) && digest[7..].All(Uri.IsHexDigit))
                return new(tag, url, digest[7..]);
        }
        return null;
    }

    public static bool IsNewer(string tag, Version current) =>
        ValidTag(tag, out var latest) && latest > new Version(current.Major, current.Minor, Math.Max(0, current.Build));

    internal readonly record struct Transfer(long Bytes, long? Total);

    internal static async Task CopyBounded(Stream source, Stream destination, long limit, CancellationToken token,
        long? expected = null, IProgress<Transfer> progress = null)
    {
        token.ThrowIfCancellationRequested();
        if (expected is <= 0 || expected > limit) throw new InvalidDataException("Taille incorrecte");
        long sent = 0, last = 0;
        var buffer = new byte[65536];
        int count;
        while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            sent += count;
            if (sent > (expected ?? limit)) throw new InvalidDataException("Installateur trop volumineux");
            await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            if (sent - last >= 256 * 1024 && sent != expected)
            {
                progress?.Report(new(sent, expected));
                last = sent;
            }
        }
        token.ThrowIfCancellationRequested();
        if (sent == 0 || expected.HasValue && sent != expected) throw new InvalidDataException("Téléchargement incomplet");
        progress?.Report(new(sent, expected));
    }

    internal static async Task<bool> Verified(Stream input, string sha256, CancellationToken token)
    {
        var hash = await SHA256.HashDataAsync(input, token).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    static readonly string Pending = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Trial.Profile, "lite-update.pending");

    // Une seule lecture au redémarrage. Le fichier ne contient que la version attendue.
    internal static string TakePending(string path = null)
    {
        path ??= Pending;
        var info = new FileInfo(path);
        if (!info.Exists) return null;
        var tag = info.Length < 40 ? File.ReadAllText(path) : null;
        File.Delete(path);
        return ValidTag(tag, out _) ? tag : null;
    }

    public static async Task Install(Release release, CancellationToken stop, IProgress<Transfer> progress)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(TimeSpan.FromMinutes(10));
        var token = patience.Token;
        using var response = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        await InstallResponse(response, release, token, progress, Pending, Launch).ConfigureAwait(false);
    }

    static void Launch(string path)
    {
        using var setup = Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART")
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) }) ?? throw new IOException("Démarrage impossible");
    }

    internal static async Task InstallResponse(HttpResponseMessage response, Release release, CancellationToken token,
        IProgress<Transfer> progress, string pending, Action<string> launch)
    {
        const int limit = 128 * 1024 * 1024;
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps || response.Content.Headers.ContentLength > limit)
            throw new InvalidDataException("Téléchargement refusé");
        var folder = Directory.CreateTempSubdirectory("IslandBar-");
        var path = Path.Combine(folder.FullName, Setup);
        try
        {
            using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await CopyBounded(source, file, limit, token, response.Content.Headers.ContentLength, progress).ConfigureAwait(false);
            // Conserver le verrou de lecture entre le contrôle sur disque et le lancement.
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            if (!await Verified(input, release.Sha256, token).ConfigureAwait(false))
                throw new InvalidDataException("Empreinte de l’installateur incorrecte");
            token.ThrowIfCancellationRequested();
            Memo.Save(pending, release.Tag);
            try
            {
                token.ThrowIfCancellationRequested();
                launch(path);
            }
            catch
            {
                File.Delete(pending);
                throw;
            }
        }
        catch
        {
            try { File.Delete(path); folder.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine(ex); }
            throw;
        }
    }
}
