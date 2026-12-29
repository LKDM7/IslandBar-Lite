using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace IslandBar;

// Steam écrit les changements d'état dans content_log, et les compteurs d'octets
// dans le manifeste du jeu. Un manifeste seul peut rester incomplet pendant des mois.
internal sealed class SteamDownloads
{
    internal record Transfer(uint Id, string Name, bool Installing, long Done, long Total, double Rate)
    {
        public double? Progress => Total > 0 ? Math.Clamp(100d * Done / Total, 0, 99.99) : null;
        public double? Remaining => !Installing && Rate > 0 && Total > Done ? (Total - Done) / Rate : null;
    }
    internal record Sample(Transfer Active, List<string> Finished);
    static readonly Regex Event = new(@"^\[(?<date>[\d :\-]{19})\] (?:AppID (?<id>\d+) (?<event>.*)|Current download rate: (?<mbps>[\d.]+) Mbps)$");
    static readonly Regex Pair = new("""^\s*"([^"]+)"\s+"([^"]*)"\s*$""", RegexOptions.Multiline);
    static readonly Regex Initial = new(@"^update started : download (\d+)/(\d+).*stage (\d+)/(\d+)");
    long offset;
    DateTime creation, session;
    uint current;
    bool installing;
    long initialDone, initialSize, stageDone, stageSize;
    long lastBytes, lastTick;
    double rate, reportedRate;
    DateTime rateAt;
    string name;
    readonly SteamChunks chunks = new();

    public Sample Poll()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        try
        {
            if (Registry.GetValue(key + @"\ActiveProcess", "pid", null) is int pid && pid > 0 &&
                Registry.GetValue(key, "SteamPath", null) is string root)
            {
                using var process = Process.GetProcessById(pid);
                if (process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))
                    return Read(root, process.StartTime, Environment.TickCount64);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException) { }
        session = default;
        Reset();
        return new(null, []);
    }

    static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    internal Sample Read(string root, DateTime started, long now)
    {
        var path = Path.Combine(root, "logs", "content_log.txt");
        using var log = Open(path);
        var created = File.GetCreationTimeUtc(path);
        var first = session != started || creation != created || log.Length < offset;
        if (first)
        {
            session = started;
            creation = created;
            offset = 0;
            Reset();
        }
        List<string> finished = [];
        var limit = log.Length;
        if (limit > offset)
        {
            // Le premier relevé reconstruit uniquement l'activité en cours. Ne rejouer aucune notification.
            var length = (int)Math.Min(limit - offset, 512 * 1024);
            log.Position = limit - length;
            var bytes = new byte[length];
            log.ReadExactly(bytes);
            var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            offset = log.Position - length + end; // reprendre la ligne incomplète au prochain passage
            foreach (var line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n'))
            {
                var match = Event.Match(line.TrimEnd('\r', ' '));
                if (!match.Success ||
                    !DateTime.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) || at < session.AddSeconds(-1)) continue;
                if (match.Groups["mbps"].Success)
                {
                    if (current != 0 && double.TryParse(match.Groups["mbps"].Value, CultureInfo.InvariantCulture, out var mbps))
                    {
                        rateAt = at;
                        reportedRate = mbps * 125000;
                        if (mbps == 0) rate = 0;
                    }
                    continue;
                }
                if (!uint.TryParse(match.Groups["id"].Value, out var id) || id == 228980) continue;
                var action = match.Groups["event"].Value;
                var initial = Initial.Match(action);
                if (initial.Success)
                {
                    Reset();
                    if (!long.TryParse(initial.Groups[1].Value, out initialDone) ||
                        !long.TryParse(initial.Groups[2].Value, out initialSize) ||
                        !long.TryParse(initial.Groups[3].Value, out stageDone) ||
                        !long.TryParse(initial.Groups[4].Value, out stageSize)) continue;
                    current = id;
                    installing = initialDone >= initialSize;
                }
                else if (action.StartsWith("App update changed : Running Update,", StringComparison.Ordinal) &&
                         !action.Contains("Stopping") && (action.Contains("Downloading") || action.Contains("Staging")))
                {
                    if (current != id) Reset();
                    current = id;
                    installing = !action.Contains("Downloading");
                }
                else if (id == current)
                {
                    if (action.Contains("Committing")) installing = true;
                    if (action.StartsWith("finished update", StringComparison.Ordinal))
                    {
                        if (!first && at > DateTime.Now.AddMinutes(-2))
                            finished.Add(name ?? Manifest(root, id, out _)?.GetValueOrDefault("name") ?? $"Steam #{id}");
                        Reset();
                    }
                    else if (action.StartsWith("update canceled", StringComparison.Ordinal) || action.StartsWith("scheduler finished", StringComparison.Ordinal) ||
                             action == "App update changed : None") Reset();
                }
            }
        }
        if (current == 0) return new(null, finished);
        var values = Manifest(root, current, out var library);
        name = values?.GetValueOrDefault("name") ?? name;
        long Counter(string field, long fallback) =>
            long.TryParse(values?.GetValueOrDefault(field), out var n) && n >= 0 ? n : fallback;
        var downloaded = Counter("BytesDownloaded", initialDone);
        var size = Counter("BytesToDownload", initialSize);
        if (!installing && downloaded < size)
            downloaded = Math.Max(downloaded, chunks.Downloaded(root, library, current, size));
        if (lastTick == 0 || downloaded < lastBytes || now - lastTick > 90000)
            (lastBytes, lastTick, rate) = (downloaded, now, 0);
        else if (downloaded > lastBytes && now > lastTick)
        {
            var instant = 1000d * (downloaded - lastBytes) / (now - lastTick);
            rate = rate == 0 ? instant : .6 * rate + .4 * instant;
            (lastBytes, lastTick) = (downloaded, now);
        }
        else if (now - lastTick > 30000) rate = 0;
        // Les manifestes peuvent rester inchangés entre deux relevés de débit de Steam.
        var speed = rate > 0 ? rate : (DateTime.Now - rateAt).TotalSeconds is >= 0 and < 75 ? reportedRate : 0;
        var disk = installing || size > 0 && downloaded >= size;
        return new(new(current, name ?? $"Steam #{current}", disk,
            disk ? Counter("BytesStaged", stageDone) : downloaded,
            disk ? Counter("BytesToStage", stageSize) : size, disk ? 0 : speed), finished);
    }

    void Reset()
    {
        chunks.Clear();
        current = 0;
        installing = false;
        initialDone = initialSize = stageDone = stageSize = lastBytes = lastTick = 0;
        rate = 0;
        reportedRate = 0;
        rateAt = default;
        name = null;
    }

    static IEnumerable<(string Key, string Value)> Fields(string path)
    {
        if (!File.Exists(path)) yield break;
        using var stream = Open(path);
        if (stream.Length > 2 * 1024 * 1024) yield break;
        using var reader = new StreamReader(stream);
        foreach (Match m in Pair.Matches(reader.ReadToEnd()))
            yield return (m.Groups[1].Value, m.Groups[2].Value.Replace(@"\\", @"\"));
    }

    static Dictionary<string, string> Manifest(string root, uint id, out string location)
    {
        location = null;
        try
        {
            var paths = new List<string> { root };
            string preferred = null;
            foreach (var (key, value) in Fields(Path.Combine(root, "steamapps", "libraryfolders.vdf")))
            {
                if (key == "path" && Path.IsPathFullyQualified(value) && !value.StartsWith(@"\\", StringComparison.Ordinal))
                    paths.Add(value);
                if (key == id.ToString(CultureInfo.InvariantCulture)) preferred = paths[^1];
            }
            // Un jeu déplacé peut laisser un ancien manifeste sur un autre disque.
            if (preferred != null) paths.Insert(0, preferred);
            foreach (var library in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in Fields(Path.Combine(library, "steamapps", $"appmanifest_{id}.acf")))
                    data.TryAdd(key, value);
                if (data.ContainsKey("name"))
                {
                    location = library;
                    return data;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }
}
