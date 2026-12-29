using System.IO;

namespace IslandBar;

// Notes rapides de l'onglet Notes, en texte brut à côté des réglages.
static class Memo
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Trial.Profile, "notes.txt");

    // Fichier absent : aucune note. Une autre erreur remonte : repartir de zéro effacerait les vraies notes à la première frappe.
    public static string Load(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return ""; }
    }

    // En deux temps, comme les réglages : une coupure pendant l'écriture ne doit pas effacer les notes.
    public static void Save(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var file = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(System.Text.Encoding.UTF8.GetBytes(text)); // UTF-8 sans BOM, comme WriteAllText
            file.Flush(flushToDisk: true); // sur le disque avant le remplacement : sinon une coupure peut laisser un fichier vide
        }
        File.Move(path + ".tmp", path, overwrite: true);
    }

    // --- Liste à cocher : une ligne qui commence par ☐ ou ☑ est une case. Du texte simple, copié tel quel ---

    const string Box = "☐ ", Ticked = "☑ ";


    internal static int LineStart(string text, int at) => at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;

    static bool IsItem(string text, int start) => text.AsSpan(start).StartsWith(Box) || text.AsSpan(start).StartsWith(Ticked);

    // Le bouton : une case au début de la ligne du curseur, ou plus de case si elle en a une.
    public static (int At, int Remove, string Insert) ListToggle(string text, int caret)
    {
        var start = LineStart(text, caret);
        return IsItem(text, start) ? (start, Box.Length, "") : (start, 0, Box);
    }

    // Entrée sur une case : la ligne suivante en a une aussi ; sur une case vide, la liste s'arrête. null : Entrée normale.
    public static (int At, int Remove, string Insert)? ListEnter(string text, int caret)
    {
        var start = LineStart(text, caret);
        if (!IsItem(text, start) || caret < start + Box.Length) return null; // curseur avant la case : on pousse la ligne, comme d'habitude
        var end = text.IndexOfAny(['\r', '\n'], start) is var found and >= 0 ? found : text.Length;
        return end == start + Box.Length ? (start, Box.Length, "") : (caret, 0, "\r\n" + Box);
    }

    // Clic sur une case en début de ligne : cochée ou vide. null : clic ailleurs.
    public static (int At, int Remove, string Insert)? Tick(string text, int at) =>
        at < 0 || at >= text.Length || LineStart(text, at) != at || !IsItem(text, at) ? null
        : (at, 1, text[at] == Box[0] ? Ticked[..1] : Box[..1]);
}
