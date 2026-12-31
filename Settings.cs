using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Win32;

namespace IslandBar;

public record AppChoice(string Name, bool Show, bool OffInWindows = false); // OffInWindows : bannière déjà coupée avant l'île, à ne pas rétablir

// Les applis vues dans les notifications, et celles que l'utilisateur veut dans l'île.
public class Settings
{
    const string Banners = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\";

    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Trial.Profile, "settings.json");

    public Dictionary<string, AppChoice> Apps { get; set; } = [];
    public Dictionary<string, Dictionary<string, MixLevel>> AudioProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Quiet { get; set; } // ne pas déranger, posé à la main
    public bool QuietFullscreen { get; set; } = true; // ne pas déranger quand Windows signale un plein écran ; absent d'un ancien fichier : vrai
    public string Theme { get; set; } = "#83E3C0";
    public bool AlbumTint { get; set; } = true;
    public bool Frost { get; set; }
    public bool Tiny { get; set; }
    public bool MediaOnHover { get; set; } = true;
    public bool Mirrors { get; set; }
    public int Motion { get; set; } = 1;
    public int Opacity { get; set; } = 95;
    public int Radius { get; set; } = 28;
    public Dictionary<string, int> Keys { get; set; } = [];
    public uint Shortcut { get; set; }
    public uint Mods { get; set; } = 3;
    // Les données sont communes aux deux éditions, les choix de modules sont indépendants.
    public bool LiteShelf { get; set; } = true;
    public bool LiteMemo { get; set; } = true;
    public bool LiteSteam { get; set; } = true;
    public bool LiteGames { get; set; } = true;
    public bool LiteHideAlerts { get; set; }
    public Dictionary<string, int> LiteLevels { get; set; } = [];
    public Dictionary<string, string> LiteGrids { get; set; } = [];
    public Dictionary<string, int> LiteScores { get; set; } = [];
    public Dictionary<string, int> LiteRounds { get; set; } = [];
    public string Screen { get; set; } // nom Windows de l'écran choisi ; absent : l'écran principal
    public Point? Bar { get; set; } // milieu de la barre posée à la main ; absent : en haut, au centre de l'écran
    public Side Side { get; set; } // collée contre un côté, à la hauteur de Bar ; None : libre, couchée
    public bool FlatOnSide { get; set; } // collée à un côté, elle reste couchée au lieu de se mettre debout

    [JsonExtensionData] public Dictionary<string, JsonElement> Others { get; set; } // clés d'une autre version d'IslandBar (même fichier) : réécrites telles quelles
    [JsonIgnore] public bool Unreadable { get; private set; } // fichier présent mais illisible pour l'instant, voir Load

    // Fichier absent ou abîmé : on repart des réglages par défaut plutôt que d'empêcher l'île de démarrer.
    // Présent mais bloqué (antivirus, sauvegarde) : les défauts servent pour cette fois, sans jamais écraser le vrai fichier.
    public static Settings Load(string path = null)
    {
        try { return Parse(File.ReadAllText(path ?? FilePath)); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new() { Unreadable = true }; }
    }

    public static Settings Parse(string json)
    {
        try
        {
            var data = JsonSerializer.Deserialize<Settings>(json) ?? new();
            // Les anciens réglages pouvaient cumuler les deux modes. « Toujours » avait priorité.
            if (data.Quiet) data.QuietFullscreen = false;
            data.Apps = data.Apps?.Where(kv => kv.Value != null).ToDictionary() ?? [];
            data.Keys ??= [];
            data.LiteLevels ??= [];
            data.LiteGrids ??= [];
            data.LiteScores ??= [];
            data.LiteRounds ??= [];
            if (data.Bar is Point point && (!double.IsFinite(point.X) || !double.IsFinite(point.Y))) data.Bar = null;
            if (!Enum.IsDefined(data.Side)) data.Side = Side.None;
            var profiles = data.AudioProfiles;
            data.AudioProfiles = new(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, levels) in profiles ?? [])
            {
                if (string.IsNullOrWhiteSpace(name) || name.Length > 24 || levels == null) continue;
                var clean = new Dictionary<string, MixLevel>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in levels)
                    if (key.Length > 0 && value is { Level: >= 0 and <= 1 }) clean[key] = value;
                if (clean.Count > 0) data.AudioProfiles[name] = clean;
            }
            if (data.Shortcut > 254 || (data.Mods&11)==0 || data.Mods>15) (data.Mods,data.Shortcut)=(3,0);
            data.Motion = Math.Clamp(data.Motion, 0, 2);
            data.Opacity = Math.Clamp(data.Opacity, 65, 100);
            data.Radius = Math.Clamp(data.Radius, 12, 36);
            return data;
        }
        catch (JsonException) { return new(); }
    }

    public void Save()
    {
        if (Unreadable) return;
        if (Trial.Test) return;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        var temporary = FilePath + ".tmp";
        // Écrit sur le disque avant de remplacer : après une coupure de courant, un fichier vide ferait croire que les
        // bannières coupées par l'île l'avaient été par l'utilisateur, et elles ne reviendraient plus.
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, this);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, FilePath, overwrite: true); // en deux temps : une coupure ne doit pas effacer les réglages
    }

    public static bool BannerOff(string appId)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Banners + appId);
        return key?.GetValue("ShowBanner") is 0;
    }

    // Une appli affichée dans l'île ne doit pas aussi afficher sa bannière Windows : c'est la double notification.
    // La clé existe dès que l'appli a notifié ; sinon on ne crée rien et Windows garde sa bannière.
    public static void SetBanner(string appId, bool show)
    {
        if (Trial.Isolated) return;
        using var key = Registry.CurrentUser.OpenSubKey(Banners + appId, writable: true);
        if (key == null) return;
        if (show) key.DeleteValue("ShowBanner", throwOnMissingValue: false);
        else key.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
    }

    // Seules les applis cochées passent par l'île : les autres gardent le réglage choisi dans Windows.
    public void SetBanners(bool show)
    {
        Exception problem = null;
        foreach (var (id, app) in Apps)
        {
            if (!app.Show || app.OffInWindows) continue;
            try { SetBanner(id, show); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { problem ??= ex; }
        }
        if (problem!=null) throw problem;
    }
}

public enum Side { None, Left, Right }
