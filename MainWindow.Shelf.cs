using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IslandBar;

// Onglet Étagère : des fichiers glissés sur l'île, gardés sous la main pour les glisser ailleurs (Discord, un mail, un dossier).
// Les captures d'écran s'affichent dessous, dans le même onglet : voir MainWindow.Shots.
// L'étagère ne garde que leurs chemins : un fichier n'est jamais copié, déplacé ni effacé par l'île.
public partial class MainWindow
{
    const int MaxShelf = 48, ShelfThumb = 128;

    static readonly string ShelfFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Trial.Profile, "shelf.txt");

    public abstract record SelectableFile(string Path) : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        public bool Selected { get; private set; }
        public void Select(bool value)
        {
            if (Selected == value) return;
            Selected = value;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
        }
    }

    internal static bool PickFile(SelectableFile[] items, string path, ModifierKeys keys, HashSet<string> selection, ref string anchor)
    {
        int index = Array.FindIndex(items, i => i.Path == path);
        if (index < 0) return true;
        bool ctrl = keys.HasFlag(ModifierKeys.Control);
        if (keys.HasFlag(ModifierKeys.Shift))
        {
            string origin = anchor;
            int start = Array.FindIndex(items, i => i.Path == origin);
            if (start < 0) { start = 0; anchor = items[0].Path; }
            if (!ctrl) selection.Clear();
            for (int i = Math.Min(start, index); i <= Math.Max(start, index); i++) selection.Add(items[i].Path);
        }
        else if (ctrl)
        {
            if (!selection.Add(path)) selection.Remove(path);
            anchor = path;
        }
        else return false;
        return true;
    }

    public sealed record Shelved(string Path, string Name, ImageSource Icon)
    {
        public string Hint => $"{Path}\n{Strings.ShelfItemHint}";
    }

    List<string> shelf = []; // chemins, le dernier posé d'abord
    bool shelfUnreadable; // fichier présent mais illisible : on ne l'écrase pas, voir LoadShelf
    readonly Dictionary<string, ImageSource> shelfIcons = []; // icônes et vignettes déjà faites, voir RefreshShelf
    FrameworkElement shelfSource;
    ModifierKeys shelfModifiers;
    string[] shelfDrag; // ce que le clic maintenu emportera : un fichier, ou tous
    Point shelfGrip;
    bool shelfDragging; // pendant qu'on glisse depuis l'étagère : l'île ne doit pas se reprendre ses propres fichiers

    void LoadShelf()
    {
        shelfLoaded = true;
        try { shelf = Stack([], File.ReadAllLines(ShelfFile)); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shelfUnreadable = true;
            Log(ex);
        }
    }

    void SaveShelf()
    {
        if (shelfUnreadable) return;
        try { Memo.Save(ShelfFile, string.Join("\n", shelf)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex); }
    }

    // FileIcon : dans MainWindow.Mixer, qui sert aussi à la Lite.
    static bool IsPicture(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp";

    // Une image montre son contenu, le reste son icône.
    static ImageSource ShelfIcon(string path) => (IsPicture(path) ? Thumbnail(path, ShelfThumb) : null) ?? FileIcon(path);

    // « D:\ » n'a pas de nom de fichier : on garde le chemin.
    internal static string ShelfName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    // Hors du fil de l'interface : décoder une grande image prend des dizaines de ms. Un fichier effacé ou déplacé depuis
    // quitte l'étagère, comme un disque débranché.
    int shelfVersion;
    async void RefreshShelf()
    {
        try
        {
            var version=++shelfVersion;
            var paths = shelf.ToList();
            var items = await Task.Run(() =>
            {
                lock (shelfIcons)
                {
                    var kept = paths.Where(p => File.Exists(p) || Directory.Exists(p))
                        .Select(p => new Shelved(p, ShelfName(p), shelfIcons.TryGetValue(p, out var known) ? known : ShelfIcon(p))).ToList();
                    shelfIcons.Clear();
                    foreach (var item in kept) shelfIcons[item.Path] = item.Icon;
                    return kept;
                }
            });
            // Disparu pour de bon seulement si son disque répond : un NAS pas encore remonté au réveil du PC, ou une clé USB
            // débranchée, ne vident pas l'étagère. Hors du fil de l'interface : un partage réseau éteint met des secondes à le dire.
            var missing = paths.Except(items.Select(i => i.Path)).ToList();
            var gone = await Task.Run(() => missing.Where(p => Directory.Exists(Path.GetPathRoot(p))).ToList());
            if (version!=shelfVersion || !paths.SequenceEqual(shelf)) return;
            if (gone.Count > 0)
            {
                shelf.RemoveAll(gone.Contains);
                SaveShelf();
            }
            ShelfList.ItemsSource = items;
            NoShelfText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShelfActions.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (!expanded || page != ShelfTab) return;
            UpdateLayout(); // comme RefreshShots : Apply mesure le panneau
            Apply();
        }
        catch (Exception ex) { Log(ex); }
    }

    // Les fichiers posés passent devant, dans leur ordre ; un fichier déjà là remonte au lieu d'être en double ; 48 au plus.
    internal static List<string> Stack(List<string> shelf, string[] paths) =>
        paths.Concat(shelf).Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p) &&
            p.IndexOfAny(['\r', '\n', '\0', '"']) < 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxShelf).ToList();

    async void Shelve(string[] paths)
    {
        if (!Enabled(nameof(ShelfTab))) return;
        paths = Stack([], paths).ToArray();
        if (paths.Length == 0) return;
        shelf = Stack(shelf, paths);
        SaveShelf();
        if (expanded)
        {
            ShowTab(ShelfTab);
            return;
        }
        // Barre fermée : une bulle confirme, sans son ni place dans les notifications ; un clic dessus ouvre l'étagère.
        ImageSource icon = null;
        try { icon = await Task.Run(() => ShelfIcon(paths[0])); }
        catch (Exception ex) { Log(ex); }
        if (shuttingDown || !Enabled(nameof(ShelfTab)) || expanded || !shelf.Contains(paths[0])) return;
        toast = new Note(Strings.Shelved(Math.Min(paths.Length, MaxShelf)), ShelfName(paths[0]), DateTime.Now) { Private = true, Avatar = icon, Open = OpenShelf };
        toastUntil = DateTime.Now.AddSeconds(ToastSeconds);
        Apply();
    }

    void OpenShelf()
    {
        if (!Enabled(nameof(ShelfTab))) return;
        Expand();
        ShowTab(ShelfTab);
    }

    // Copier ou lier, jamais déplacer : sinon l'Explorateur, qui propose de déplacer, effacerait le fichier d'origine.
    static DragDropEffects Accepted(DragEventArgs e) =>
        e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : e.AllowedEffects & DragDropEffects.Link;

    // Seuls les fichiers sont pris ; un texte glissé continue vers les notes.
    void ShelfDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = shelfDragging || !Enabled(nameof(ShelfTab)) ? DragDropEffects.None : Accepted(e);
        e.Handled = true;
    }

    void ShelfDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Handled = true;
        e.Effects = shelfDragging || !Enabled(nameof(ShelfTab)) ? DragDropEffects.None : Accepted(e);
        if (e.Effects == DragDropEffects.None || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
        Shelve(paths);
    }

    static bool InsideShelfButton(DependencyObject current, FrameworkElement tile)
    {
        while (current is Visual && current != tile)
        {
            if (current is ButtonBase) return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    string[] ShelfPayload(FrameworkElement source, ModifierKeys keys)
    {
        bool all = keys.HasFlag(ModifierKeys.Shift);
        if (source.DataContext is Shot shot)
        {
            var shots = VisibleShots();
            if (clearingShots || !shots.Contains(shot)) return [];
            if (!all && !shot.Selected) return [shot.Path];
            return shots.Where(s => all || s.Selected).Select(s => s.Path).ToArray();
        }
        return source.DataContext is Shelved item ? [item.Path] : ShelfList.Items.Cast<Shelved>().Select(i => i.Path).ToArray();
    }

    void ShelfPress(object sender, MouseButtonEventArgs e)
    {
        shelfSource = null;
        shelfDrag = null;
        if (sender is not FrameworkElement source || InsideShelfButton(e.OriginalSource as DependencyObject, source)) return;
        shelfGrip = e.GetPosition(this);
        if (source.DataContext is Shot) source.Focus();
        if (ArmShelfDrag(source, Keyboard.Modifiers, source.CaptureMouse)) e.Handled = true;
    }

    bool ArmShelfDrag(FrameworkElement source, ModifierKeys modifiers, Func<bool> capture)
    {
        // WPF peut émettre MouseMove pendant CaptureMouse. Armer seulement après le retour de la capture.
        shelfDrag = null;
        shelfSource = null;
        var paths = ShelfPayload(source, modifiers);
        if (paths.Length == 0 || !capture()) return false;
        shelfSource = source;
        shelfModifiers = modifiers;
        shelfDrag = paths;
        return true;
    }

    void ShelfDrag(object sender, MouseEventArgs e)
    {
        if (shelfDrag is not { Length: > 0 } paths || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = e.GetPosition(this) - shelfGrip;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        shelfDrag = null; // plus de clic au lâcher : c'était un glisser
        var source = shelfSource;
        shelfSource = null;
        if (source != null)
        {
            if (source != sender || !source.IsMouseCaptured) return;
            source.ReleaseMouseCapture();
        }
        if (Trial.Test) return; // événement synthétique : ne jamais démarrer une opération OLE sur le bureau
        hold.Stop(); // depuis la bulle : la barre ne doit pas se mettre à suivre la souris en plein glisser
        shelfDragging = true;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy | DragDropEffects.Link);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { Log(ex); }
        finally { shelfDragging = false; }
    }

    void ShelfClick(object sender, MouseButtonEventArgs e)
    {
        if (sender != shelfSource || shelfDrag == null || !shelfSource.IsMouseCaptured) return;
        var source = shelfSource;
        shelfSource = null;
        shelfDrag = null;
        source.ReleaseMouseCapture();
        e.Handled = true;
        if (source.DataContext is Shot shot)
        {
            if (new Rect(source.RenderSize).Contains(e.GetPosition(source))) PickShot(shot, shelfModifiers);
            return;
        }
        if (source.DataContext is not Shelved item) return;
        Launch(new ProcessStartInfo(item.Path) { UseShellExecute = true });
    }

    void ShelfReveal(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // sinon le clic droit ouvrirait aussi les réglages, voir PillRightClick
        var item = (Shelved)((FrameworkElement)sender).DataContext;
        Launch(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\""));
    }

    void ShelfRemove(object sender, RoutedEventArgs e)
    {
        var item = (Shelved)((FrameworkElement)sender).DataContext;
        shelf.Remove(item.Path);
        SaveShelf();
        RefreshShelf();
    }

    void ShelfClear(object sender, RoutedEventArgs e)
    {
        if (!ConfirmBulkClear(ClearShelfButton, shelf.ToArray())) return;
        shelf.Clear();
        SaveShelf();
        RefreshShelf();
    }
}
