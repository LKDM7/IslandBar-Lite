using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualBasic.FileIO;

namespace IslandBar;

// Les captures de l'onglet Étagère : les dernières que Windows enregistre (Win + Maj + S, Impr. écran). Un clic ouvre la capture.
public partial class MainWindow
{
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out string path);

    static readonly Guid ScreenshotsFolder = new("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
    const int MaxShots = 30, ThumbWidth = 244; // 244 : le double de la vignette, nette sans garder la capture entière

    public sealed record Shot(string Path, string Name, ImageSource Thumb) : SelectableFile(Path)
    {
        public string Hint => $"{Name}\n{Strings.SelectShotsHint}";
    }

    readonly Dictionary<string, (DateTime Written, ImageSource Thumb)> thumbs = []; // vignettes déjà décodées, voir LoadShots
    FileSystemWatcher shotWatcher; // gardé : un observateur ramassé par le GC s'arrêterait
    List<string> pendingClear;
    bool clearingShots;
    long clearAsked; // premier clic sur « Tout supprimer » : le second, dans les 4 s, confirme

    static readonly TimeSpan ClearConfirm = TimeSpan.FromSeconds(4);
    // Le dossier que Windows remplit, même déplacé (OneDrive, autre disque) ; Images\Screenshots s'il n'existe pas encore.
    static readonly string TestShots = Trial.Test ? Path.Combine(AppContext.BaseDirectory, "test-shots", Guid.NewGuid().ToString("N")) : null;
    static string ShotFolder() => Trial.Test ? TestShots
        : SHGetKnownFolderPath(ScreenshotsFolder, 0, 0, out var path) == 0 ? path
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    static bool IsShot(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";

    // Les plus récentes d'abord. Dossier absent ou illisible : aucune.
    internal static List<FileInfo> RecentShots(string folder, int count)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => IsShot(f.Name))
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(count).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    int shotVersion;
    async void RefreshShots()
    {
        if (shuttingDown || !expanded || !ShelfTab.IsVisible || !settings.LiteShelf) return;
        var version = ++shotVersion;
        CancelShotClear();
        if (shotWatcher == null) WatchShots(); // dossier absent au lancement, ou observateur tombé avec son disque
        try
        {
            var folder = ShotFolder();
            var shots = await Task.Run(() => LoadShots(folder));
            if (version != shotVersion || shuttingDown || !Enabled(nameof(ShelfTab))) return;
            ShotFolderButton.Visibility = VisibleIf(Directory.Exists(folder));
            ShotList.ItemsSource = shots;
            canRecycleShots = shots.Count > 0 && shots.All(s => HasLocalBin(s.Path));
            shotSelection.IntersectWith(shots.Select(s => s.Path));
            if (!shots.Any(s => s.Path == shotAnchor)) shotAnchor = null;
            ShowShotSelection(selectingShots && shots.Count > 0);
            NoShotText.Visibility = shots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShotClearButton.Visibility = shots.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (!expanded || page != ShelfTab) return;
            UpdateLayout(); // comme ShowTab : Apply mesure le panneau, qui prend la hauteur de la grille
            Apply();
        }
        catch (Exception ex) { Log(ex); }
    }

    // Hors du fil de l'interface : décoder une capture de 2560 px prend des dizaines de ms. Une vignette est gardée tant
    // que son fichier ne change pas ; celles des captures sorties de la liste sont oubliées.
    List<Shot> LoadShots(string folder)
    {
        lock (thumbs)
        {
            var files = RecentShots(folder, MaxShots);
            var shots = files.Select(f => new Shot(f.FullName, f.Name,
                thumbs.TryGetValue(f.FullName, out var known) && known.Thumb != null && known.Written == f.LastWriteTimeUtc ? known.Thumb : Thumbnail(f.FullName))).ToList();
            thumbs.Clear();
            foreach (var (shot, file) in shots.Zip(files)) thumbs[shot.Path] = (file.LastWriteTimeUtc, shot.Thumb);
            return shots;
        }
    }

    // null pour une capture effacée entre-temps ou encore en cours d'écriture : la case reste vide.
    static System.Windows.Media.Imaging.BitmapImage Thumbnail(string path, int width = ThumbWidth)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Decode(file, width);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
            or ArgumentException or ExternalException) { return null; } // PNG à moitié écrit
    }

    readonly HashSet<string> shotSelection = new(StringComparer.OrdinalIgnoreCase);
    string shotAnchor;
    bool selectingShots, canRecycleShots;

    Shot[] VisibleShots() => ShotList.Items.Cast<Shot>().ToArray();

    void ShowShotSelection(bool active)
    {
        if (!active)
        {
            shotSelection.Clear();
            shotAnchor = null;
        }
        selectingShots = active;
        ShotList.Tag = active;
        foreach (Shot shot in ShotList.Items) shot.Select(shotSelection.Contains(shot.Path));
        ShotTitle.Text = active ? $"{Strings.CaptureTitle} ({shotSelection.Count})" : Strings.CaptureTitle;
        if (pendingClear != null) CancelShotClear();
        else UpdateShotActions();
    }

    void ClearShotSelection()
    {
        if (selectingShots) ShowShotSelection(false);
        else CancelShotClear();
    }

    void UpdateShotActions()
    {
        bool confirm = pendingClear != null;
        ShotTitle.Visibility = VisibleIf(!confirm);
        if (ShotList.Items.Count > 0) ShotFolderButton.Visibility = VisibleIf(!confirm);
        ShotSelectButton.Visibility = VisibleIf(ShotList.Items.Count > 0);
        ShotSelectButton.Content = confirm || selectingShots ? Strings.T("Annuler", "Cancel") : Strings.SelectShots;
        ShotSelectButton.ToolTip = confirm ? Strings.T("Annuler la suppression (Échap)", "Cancel deletion (Esc)")
            : selectingShots ? Strings.T("Quitter la sélection (Échap)", "Exit selection (Esc)") : Strings.SelectShotsHint;
        ShotAllButton.Visibility = VisibleIf(selectingShots && !confirm);
        ShotClearButton.IsEnabled = !clearingShots && canRecycleShots && (!selectingShots || shotSelection.Count > 0);
        string hint = confirm ? Strings.ConfirmDeleteShots(pendingClear.Count)
            : selectingShots ? Strings.T("Supprimer la sélection", "Delete selection") : Strings.DeleteAllShots;
        ShotClearButton.ToolTip = hint;
        System.Windows.Automation.AutomationProperties.SetName(ShotClearButton, hint);
    }

    void ToggleShotSelection(object sender, RoutedEventArgs e)
    {
        if (pendingClear != null) CancelShotClear();
        else ShowShotSelection(!selectingShots);
    }

    void SelectAllShots(object sender, RoutedEventArgs e)
    {
        var shots = VisibleShots();
        if (shots.Length == 0) return;
        shotSelection.UnionWith(shots.Select(s => s.Path));
        shotAnchor = shots[0].Path;
        ShowShotSelection(true);
    }

    bool HandleShotKey(Key key, ModifierKeys modifiers)
    {
        if (key == Key.Escape && (selectingShots || pendingClear != null))
        {
            if (pendingClear != null) CancelShotClear();
            else ClearShotSelection();
            return true;
        }
        if (key != Key.A || modifiers != ModifierKeys.Control || ShotList.Items.Count == 0) return false;
        SelectAllShots(null, null);
        return true;
    }

    void PickShot(Shot shot, ModifierKeys keys)
    {
        if (clearingShots) return;
        if (selectingShots && !keys.HasFlag(ModifierKeys.Shift)) keys |= ModifierKeys.Control;
        if (PickFile(VisibleShots(), shot.Path, keys, shotSelection, ref shotAnchor))
        {
            ShowShotSelection(true);
            return;
        }
        Launch(new ProcessStartInfo(shot.Path) { UseShellExecute = true });
    }

    // À la corbeille, pas effacée pour de bon : la croix est à un clic de la vignette, une erreur doit se rattraper.
    // Le partage réseau ou un disque amovible peuvent ignorer la demande de mise à la corbeille.
    void ShotRemove(object sender, RoutedEventArgs e)
    {
        if (clearingShots || selectingShots) return;
        CancelShotClear();
        var path = ((Shot)((FrameworkElement)sender).DataContext).Path;
        if (!HasLocalBin(path)) { MessageBox.Show(this,Strings.T("Suppression indisponible sur ce disque.","Deletion unavailable on this drive."),"IslandBar"); return; }
        if (Recycle(path) is { } problem) Log(problem);
        RefreshShots();
    }

    // L'erreur est rendue, pas journalisée ici : ShotClear appelle hors du fil de l'interface.
    static bool HasLocalBin(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Fixed; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }

    static Exception Recycle(string path)
    {
        if (!HasLocalBin(path)) return new IOException("No local recycle bin");
        try
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException) { return ex; } // déjà effacée, ou ouverte ailleurs
    }

    // Les captures affichées, pas le dossier entier : on n'efface que ce qu'on voit. Trente fichiers d'un clic, c'est trop
    // facile à faire par erreur : le premier clic pose la question sur le bouton, le second, dans les 4 s, confirme.
    void CancelShotClear()
    {
        if (pendingClear == null) return;
        pendingClear = null;
        ShotClearButton.Content = Strings.DeleteAllShots;
        UpdateShotActions();
    }

    async void ShotClear(object sender, RoutedEventArgs e)
    {
        if (clearingShots || !expanded || !ShelfTab.IsVisible || !Enabled(nameof(ShelfTab))) return;
        var paths = VisibleShots().Where(s => !selectingShots || s.Selected).Select(s => s.Path).ToList();
        if (paths.Count == 0) return;
        if (pendingClear == null || Environment.TickCount64 - clearAsked >= ClearConfirm.TotalMilliseconds || !pendingClear.SequenceEqual(paths))
        {
            pendingClear = paths;
            clearAsked = Environment.TickCount64;
            ShotClearButton.Content = Strings.ConfirmDeleteShots(paths.Count);
            UpdateShotActions();
            await Task.Delay(ClearConfirm);
            if (pendingClear == paths) CancelShotClear();
            return;
        }
        CancelShotClear();
        clearingShots = true;
        ShotClearButton.IsEnabled = false;
        try
        {
            foreach (var problem in await Task.Run(() => paths.Select(Recycle).Where(p => p != null).ToList())) Log(problem);
        }
        finally
        {
            clearingShots = false;
            RefreshShots();
        }
    }

    void ShotFolderClick(object sender, RoutedEventArgs e) => Launch(new ProcessStartInfo(ShotFolder()) { UseShellExecute = true });
}
