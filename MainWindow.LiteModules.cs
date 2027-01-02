using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    FrameworkElement page;
    bool memoLoaded, shelfLoaded;

    bool Enabled(string name) => name switch
    {
        nameof(ShelfTab) => settings.LiteShelf,
        nameof(MemoTab) => settings.LiteMemo,
        nameof(LiteGamesTab) => settings.LiteGames,
        _ => true
    };

    void UpdateModules()
    {
        ShelfButton.Visibility = VisibleIf(settings.LiteShelf);
        MemoButton.Visibility = VisibleIf(settings.LiteMemo);
        GamesButton.Visibility = VisibleIf(settings.LiteGames);
        PlaceLiteHeader(SettingsMenu.IsVisible);
        HomeButton.IsChecked = page == LiteMusic && !SettingsMenu.IsVisible;
        Choice[] choices =
        [
            new(Strings.ShelfTab, settings.LiteShelf, () => ToggleModule(ShelfTab),
                T("Fichiers, dossiers et captures d’écran Windows", "Files, folders and Windows screenshots")),
            new(Strings.MemoTab, settings.LiteMemo, () => ToggleModule(MemoTab),
                T("Notes et listes enregistrées sur ce PC", "Notes and checklists saved on this PC")),
            new("Steam", settings.LiteSteam, ToggleSteam,
                T("Suivre les téléchargements et les installations", "Track downloads and installations")),
            new(GameTabName, settings.LiteGames, () => ToggleModule(LiteGamesTab),
                T("Choisir et installer des mini-jeux", "Choose and install mini-games"))
        ];
        ModuleChoices.ItemsSource = choices;
        ModulesHeader.Tag = $"{choices.Count(c => c.On)} / {choices.Length}";
    }

    void ToggleModule(FrameworkElement tab)
    {
        if (tab == ShelfTab)
        {
            settings.LiteShelf = !settings.LiteShelf;
            if (settings.LiteShelf && !shelfLoaded) LoadShelf();
            if (!settings.LiteShelf) StopShelf();
        }
        else if (tab == LiteGamesTab)
        {
            settings.LiteGames = !settings.LiteGames;
            if (!settings.LiteGames) LeaveGameLibrary();
        }
        else
        {
            settings.LiteMemo = !settings.LiteMemo;
            if (settings.LiteMemo && !memoLoaded) LoadMemo();
            if (!settings.LiteMemo && memoSave.IsEnabled) SaveMemo();
        }
        if (page == tab && !Enabled(tab.Name)) page = LiteMusic;
        UpdateModules();
        SaveSettings();
        UpdateLayout();
        Apply();
    }

    void LiteTabClick(object sender, RoutedEventArgs e) =>
        ShowTab(sender == GamesButton ? LiteGamesTab : sender == MemoButton ? MemoTab : sender == ShelfButton ? ShelfTab : LiteMusic);

    void NextLiteTab()
    {
        FrameworkElement[] order = [LiteMusic, ShelfTab, MemoTab, LiteGamesTab];
        var tabs = order.Where(t => Enabled(t.Name)).ToArray();
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
        if (tabs.Length > 1) ShowTab(tabs[(Array.IndexOf(tabs, page) + tabs.Length + step) % tabs.Length]);
    }

    void ShowTab(FrameworkElement next)
    {
        if (!Enabled(next.Name)) return;
        var changed = page != next || SettingsMenu.IsVisible;
        page = next;
        Unfold(null);
        if (changed) OpenFrom(page, page == LiteGamesTab ? GamesButton : page == MemoTab ? MemoButton : page == ShelfTab ? ShelfButton : HomeButton);
    }

    // Sans modules, l’engrenage reprend sa place sur la ligne des notifications.
    void PlaceLiteHeader(bool settingsOpen)
    {
        var tabs = settings.LiteShelf || settings.LiteMemo || settings.LiteGames;
        LiteTabs.Visibility = VisibleIf(tabs);
        LiteHeader.Visibility = VisibleIf(tabs || settingsOpen);
        LiteSettingsTitle.Visibility = VisibleIf(!tabs && settingsOpen);
        var row = tabs || settingsOpen ? LiteHeader : LiteNotesHeader;
        if (GearButton.Parent == row) return;
        ((DockPanel)GearButton.Parent).Children.Remove(GearButton);
        row.Children.Insert(0, GearButton);
    }

    void ShowLitePage(bool settingsOpen)
    {
        PlaceLiteHeader(settingsOpen);
        var visible = settingsOpen ? null : page;
        if (!expanded || visible != LiteGamesTab) { ClosePacks(); PauseArcade(); }
        if (visible != MemoTab && memoSave.IsEnabled) SaveMemo();
        if (Keyboard.FocusedElement == MemoBox && visible != MemoTab) Keyboard.ClearFocus();
        LiteMusic.Visibility = NotesSection.Visibility = VisibleIf(visible == LiteMusic);
        ShelfTab.Visibility = VisibleIf(visible == ShelfTab);
        MemoTab.Visibility = VisibleIf(visible == MemoTab);
        HomeButton.IsChecked = visible == LiteMusic;
        ShelfButton.IsChecked = visible == ShelfTab;
        MemoButton.IsChecked = visible == MemoTab;
        GamesButton.IsChecked = visible == LiteGamesTab;
        LiteGamesTab.Visibility = VisibleIf(visible == LiteGamesTab);
        if (expanded && visible == LiteGamesTab) ShowGameLibrary();
        else pendingRemoval = null;
        if (expanded && visible == ShelfTab) ShowShelf();
        else StopShotWatch();
        if (expanded && visible == MemoTab) MemoBox.Focus();
    }

    void ShowShelf()
    {
        NoShelfText.Text = T($"Glisse tes fichiers ou dossiers ici. Si la barre est masquée, ouvre-la avec {ShortcutName()} pendant le glisser.",
            $"Drop files or folders here. If the bar is hidden, press {ShortcutName()} while dragging.");
        RefreshShelf();
        RefreshShots();
    }

    // Surveiller le dossier uniquement pendant la consultation de l'étagère.
    // Les événements d'une même écriture sont regroupés avant le décodage.
    readonly DispatcherTimer shotDelay = new() { Interval = TimeSpan.FromMilliseconds(400) };

    void WatchShots()
    {
        if (!expanded || !ShelfTab.IsVisible || shuttingDown || !settings.LiteShelf) return;
        var folder = ShotFolder();
        if (!Directory.Exists(folder))
        {
            // Le dossier peut être créé par la première capture, après l’ouverture du panneau.
            shotDelay.Interval = TimeSpan.FromSeconds(2);
            shotDelay.Start();
            return;
        }
        try
        {
            shotWatcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            shotWatcher.Created += ShotChanged;
            shotWatcher.Changed += ShotChanged;
            shotWatcher.Deleted += ShotChanged;
            shotWatcher.Renamed += ShotChanged;
            shotWatcher.Error += WatchFailed;
            shotDelay.Interval = TimeSpan.FromMilliseconds(400);
            shotWatcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            StopShotWatch();
            Log(ex);
        }
    }

    void WatchFailed(object sender, ErrorEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (sender != shotWatcher) return;
        StopShotWatch();
        RefreshShots();
    });

    void ShotChanged(object sender, FileSystemEventArgs e)
    {
        if (!IsShot(e.FullPath) && !(e is RenamedEventArgs rename && IsShot(rename.OldFullPath))) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (sender != shotWatcher) return;
            shotDelay.Stop();
            shotDelay.Start();
        });
    }

    void ReloadShots(object sender, EventArgs e)
    {
        shotDelay.Stop();
        if (shuttingDown || !settings.LiteShelf || !expanded || !ShelfTab.IsVisible) return;
        if (shotWatcher == null && !Directory.Exists(ShotFolder())) { shotDelay.Start(); return; }
        RefreshShots();
    }

    void StopShotWatch()
    {
        ClearShotSelection();
        ++shotVersion;
        shotDelay.Stop();
        shotWatcher?.Dispose();
        shotWatcher = null;
    }

    void StopShelf()
    {
        StopShotWatch();
        ++shelfVersion;
        shelfDrag = null;
        ShelfList.ItemsSource = ShotList.ItemsSource = null;
        if (shuttingDown) return;
        _ = Task.Run(() =>
        {
            lock (shelfIcons) shelfIcons.Clear();
            lock (thumbs) thumbs.Clear();
        });
    }
}
