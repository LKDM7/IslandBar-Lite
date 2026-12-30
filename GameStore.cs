using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace IslandBar;

// Aucun chemin ni URL fournis par les catalogues. Les contenus autonomes ont leur propre dépôt local.
internal sealed record GameOffer(string Id, int Version, string Name, string NameEn, string Summary,
    string SummaryEn, int Bytes, string Sha256, string CoverSha256 = null)
{
    internal string Title => Strings.T(Name, NameEn);
    internal string Description => Strings.T(Summary, SummaryEn);
    internal string FileName => $"games/{Id}-{Version}.json";
    internal string CoverName => $"covers/{Id}-{Version}.png";
}

internal sealed record GameCatalog(int Format, GameOffer[] Games);
internal sealed record InstalledGame(GameOffer Offer, byte[] Content);

internal sealed class GameStore(string directory, Func<string, CancellationToken, Task<byte[]>> fetch, bool independent=false)
{
    const int Limit = 128 * 1024;
    internal const string Catalog = "catalog.json";
    internal static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Trial.Profile, "LiteGames");

    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12 };
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("https://raw.githubusercontent.com/LKDM7/IslandBar-Games/main/"),
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = Limit
    };

    internal static GameStore Default() => new(Folder, Download);
    internal static GameStore Arcade() => new(Path.Combine(Path.GetDirectoryName(Folder),"Arcade"),
        (file,token)=>Download("packs/"+file,token),true);

    static async Task<byte[]> Download(string file, CancellationToken token)
    {
        if (Trial.Test) throw new InvalidOperationException("Use an isolated game catalog in tests.");
        return await Client.GetByteArrayAsync(file, token).ConfigureAwait(false);
    }

    static async Task<byte[]> Read(string path, int max, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
        if (stream.Length is 0 || stream.Length > max) throw new InvalidDataException();
        var data = new byte[stream.Length];
        await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
        return data;
    }

    internal static bool ValidId(string id) => id is { Length: >= 2 and <= 36 }
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
        && char.IsAsciiLetterLower(id[0]);

    internal static bool Label(string value, int limit) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= limit && !value.Any(char.IsControl);

    static bool ValidHash(string hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);

    static void Check(GameOffer game)
    {
        if (game == null || !ValidId(game.Id) || game.Version is < 1 or > 999999
            || !Label(game.Name, 32) || !Label(game.NameEn, 32)
            || !Label(game.Summary, 95) || !Label(game.SummaryEn, 95)
            || game.Bytes is < 1 or > Limit || !ValidHash(game.Sha256)
            || game.CoverSha256 != null && !ValidHash(game.CoverSha256))
            throw new InvalidDataException();
    }

    internal static GameOffer[] ParseCatalog(byte[] bytes)
    {
        if (bytes == null || bytes.Length > Limit) throw new InvalidDataException();
        var catalog = JsonSerializer.Deserialize<GameCatalog>(bytes, Options);
        if (catalog is not { Format: 1, Games.Length: <= 48 }) throw new InvalidDataException();
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (var item in catalog.Games)
        {
            Check(item);
            if (!ids.Add(item.Id)) throw new InvalidDataException();
        }
        return catalog.Games;
    }

    internal static GamePack Decode(GameOffer game, byte[] bytes, bool independent=false)
    {
        Check(game);
        if (bytes == null || bytes.Length != game.Bytes ||
            !Convert.ToHexString(SHA256.HashData(bytes)).Equals(game.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var pack = JsonSerializer.Deserialize<GamePack>(bytes, Options);
        if (pack == null || pack.Id != game.Id || pack.Version != game.Version) throw new InvalidDataException();
        if (independent)
        {
            if (pack.Format!=3 || string.IsNullOrWhiteSpace(pack.Html) || pack.Html.Length>96000 ||
                pack.Html.Contains('\0') || pack.Options!=null || pack.Rule!=null) throw new InvalidDataException();
        }
        else pack.Validate();
        return pack;
    }

    string GamePath(string id) => ValidId(id) ? Path.Combine(directory, $"game-{id}.json") : throw new InvalidDataException();

    async Task Save(string path, byte[] bytes, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }

    internal async Task<GameOffer[]> Offers(bool refresh, CancellationToken token)
    {
        var path = Path.Combine(directory, Catalog);
        if (!refresh && !File.Exists(path)) return [];
        var bytes = refresh ? await fetch(Catalog, token).ConfigureAwait(false)
            : await Read(path, Limit, token).ConfigureAwait(false);
        var games = ParseCatalog(bytes);
        if (refresh) await Save(path, bytes, token).ConfigureAwait(false);
        return games;
    }

    static bool ValidCover(GameOffer offer, byte[] bytes) =>
        bytes is { Length: >= 33 and <= Limit } &&
        bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
        bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) &&
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) == 320 &&
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) == 320 &&
        Convert.ToHexString(SHA256.HashData(bytes)).Equals(offer.CoverSha256, StringComparison.OrdinalIgnoreCase);

    internal async Task<byte[]> Cover(GameOffer offer, CancellationToken token)
    {
        Check(offer);
        // Les anciens jeux restent jouables même s’ils ont été installés avant les vignettes.
        if (offer.CoverSha256 == null) return null;
        var path = Path.Combine(directory, $"cover-{offer.Id}.png");
        if (File.Exists(path))
        {
            try
            {
                var cached = await Read(path, Limit, token).ConfigureAwait(false);
                if (ValidCover(offer, cached)) return cached;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        var image = await fetch(offer.CoverName, token).ConfigureAwait(false);
        if (!ValidCover(offer, image)) throw new InvalidDataException();
        await Save(path, image, token).ConfigureAwait(false);
        return image;
    }

    internal async Task<GamePack> Install(GameOffer offer, CancellationToken token)
    {
        Check(offer);
        var data = await fetch(offer.FileName, token).ConfigureAwait(false);
        var pack = Decode(offer, data, independent);
        await Save(GamePath(offer.Id), JsonSerializer.SerializeToUtf8Bytes(new InstalledGame(offer, data), Options), token).ConfigureAwait(false);
        return pack;
    }

    internal IEnumerable<string> LocalIds()
    {
        if (!Directory.Exists(directory)) yield break;
        foreach (var file in Directory.EnumerateFiles(directory, "game-*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length > 5 && ValidId(name[5..])) yield return name[5..];
        }
    }

    internal async Task<(GameOffer Offer, GamePack Pack)> Open(string id, CancellationToken token)
    {
        var data = await Read(GamePath(id), 2 * Limit, token).ConfigureAwait(false);
        var item = JsonSerializer.Deserialize<InstalledGame>(data, Options);
        if (item?.Offer?.Id != id) throw new InvalidDataException();
        return (item.Offer, Decode(item.Offer, item.Content, independent));
    }

    internal void Remove(string id) => File.Delete(GamePath(id));
}
