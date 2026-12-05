using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Control;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace IslandBar;

public record Note(string Title, string Body, DateTime When)
{
    public string Initial => StringInfo.GetNextTextElement(Title).ToUpperInvariant();
    public ImageSource Avatar { get; init; }
    public string Tag { get; init; } // étiquette Windows : Discord retrouve sa notification avec, voir ToastClick
    public string AppId { get; init; } = ""; // vide : message de l'île elle-même
    public string AppName { get; init; } = "IslandBar Lite";
    public int Count { get; init; } = 1; // messages regroupés sur cette ligne
    public uint[] Ids { get; init; } = []; // notifications Windows regroupées sur cette ligne, voir Dismiss
    public Release Update { get; init; }
    public string Stamp => $"{AppName} · {When:HH:mm}";
    public string Label => Count > 1 ? $"{Title} ({Count})" : Title;

    // Même appli et même titre : même personne, au même endroit. Les messages de l'île restent séparés.
    public bool SameChat(Note other) => AppId != "" && AppId == other.AppId && Title == other.Title;

    public static Note From(IReadOnlyList<string> texts, DateTime when, string app = "Discord") =>
        new(texts.FirstOrDefault() ?? app, string.Join(" ", texts.Skip(1)).ReplaceLineEndings(" "), when) { AppName = app };

    // "com.squirrel.Discord.Discord" ou "5319275A.WhatsAppDesktop_xxx!App" : le processus est un morceau de l'identifiant,
    // ou le début d'un morceau jusqu'à une majuscule (WhatsApp|Desktop). Pas plus large : « Code » n'est pas « Codex ».
    public bool FromProcess(string process) =>
        AppId != "" && process != "" && AppId.Split('!')[0].Split('.', '_').Any(part =>
            part.StartsWith(process, StringComparison.OrdinalIgnoreCase) && (part.Length == process.Length || !char.IsLower(part[process.Length])));
}

// Hint : précision en gris sous le nom, sur les lignes à interrupteur. State : lu par le lecteur d'écran.
public record Choice(string Name, bool On, Action Pick, string Hint = null)
{
    public string State => On ? Strings.On : Strings.Off;
}

public partial class MainWindow : Window
{
    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint vk);
    [DllImport("kernel32")] static extern bool SetProcessWorkingSetSize(nint process, nint min, nint max);
    [DllImport("user32")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("shell32")] static extern int SHQueryUserNotificationState(out int state);

    const int WM_HOTKEY = 0x312, GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000, MAPVK_VSC_TO_VK = 1;
    const uint ScanCodeSquare = 0x29; // la touche à gauche de "1" : ² en AZERTY, quelle que soit la disposition
    const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

    const double ToastSeconds = 5, MaxNotes = 30, VolumeStep = .05, BarFps = 15;
    const double Stiffness = 230, Damping = 23; // amortissement < 1 : le léger rebond façon iOS
    const double HoldMs = 250, BarEdge = 20, HomeSnap = 60; // BarEdge : du bord de la fenêtre au milieu de la barre

    static readonly Geometry PlayGeometry = Geometry.Parse("M7 4.5v15l12.5-7.5z");
    static readonly Geometry PauseGeometry = Geometry.Parse("M6 4.5h4.5v15H6zM13.5 4.5H18v15h-4.5z");
    static readonly Brush NoArt = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E));
    static readonly Brush GearOpen = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)); // engrenage des réglages ouverts, comme un onglet choisi
    static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "IslandBar.log");
    static readonly string OldLog = Path.ChangeExtension(LogPath, ".old.log");
    const long MaxLog = 1 << 20;
    static readonly string NotificationWal = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db-wal");
    const int FullCheckEvery = 60; // relevé de secours, voir NotificationsMoved
    const int TrackCheckEvery = 5; // relecture de secours du titre, voir ReadMusic
    static readonly TimeSpan PlayerTimeout = TimeSpan.FromSeconds(3); // un lecteur figé ne doit pas bloquer les notifications
    static readonly TimeSpan RereadFor = TimeSpan.FromMinutes(2); // voir PollNotifications
    static string AppVersion => typeof(MainWindow).Assembly.GetName().Version.ToString(3); // « 1.6.0 », en bas des réglages

    readonly ObservableCollection<Note> notes = [];
    readonly HashSet<uint> seen = [];
    readonly Dictionary<string, string> channelLinks = []; // titre de notification -> lien vers son salon
    readonly double[] size = [96, 28, 14], velocity = new double[3], goal = [96, 28, 14]; // largeur, hauteur, rayon
    readonly Settings settings = Settings.Load();
    readonly SolidColorBrush accent = new(Colors.White);
    readonly ScaleTransform[] barScales;
    readonly DispatcherTimer wave, hold;

    GlobalSystemMediaTransportControlsSessionManager media;
    Session session;
    UserNotificationListener listener;
    FrameworkElement shown;
    Note toast;
    DateTime toastUntil;
    string trackKey, lastError;
    GlobalSystemMediaTransportControlsSessionMediaProperties track; // titre lu en dernier, voir PollMusic
    (string, TimeSpan, TimeSpan) trackShape;
    int trackAge;
    bool expanded, playing, polling, springing, hidden = true, firstNotificationPoll = true;
    List<AudioOutput> outputs = [];
    TimeSpan duration;
    nint previousWindow;
    Point grip;
    object grabbed;
    bool dragged;
    TimeSpan lastFrame;
    (long, DateTime) notificationStamp;
    List<string> microphoneApps = [], cameraApps = [];
    int followUps, idlePolls = FullCheckEvery; // le premier passage lit toujours les notifications

    public MainWindow()
    {
        Dispatcher.UnhandledException += (_, e) =>
        {
            Log(e.Exception);
            e.Handled = true; // fermée, l'île laisserait les bannières coupées et les notifications invisibles
        };
        InitializeComponent();
        // Posé à la main : un pinceau placé dans les ressources est gelé par WPF, et celui-ci s'anime.
        ProgressFill.Fill = accent;
        foreach (System.Windows.Shapes.Shape bar in Bars.Children) bar.Fill = accent;
        barScales = Bars.Children.Cast<UIElement>().Select(bar => (ScaleTransform)(bar.RenderTransform = new ScaleTransform(1, .35))).ToArray();
        wave = new DispatcherTimer(TimeSpan.FromSeconds(1.0 / BarFps), DispatcherPriority.Render, (_, _) => Wave(), Dispatcher) { IsEnabled = false };
        hold = new DispatcherTimer(TimeSpan.FromMilliseconds(HoldMs), DispatcherPriority.Input, (_, _) => Lift(), Dispatcher) { IsEnabled = false };
        shown = Compact;
        NoteList.ItemsSource = notes;
        MiniArt.Fill = BigArt.Fill = NoArt;
        Center();
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Center); // cet événement arrive sur un autre fil
        Loaded += OnLoaded;
    }

    Monitor Chosen(List<Monitor> monitors) => monitors.Find(m => m.Device == settings.Screen) ?? monitors.Find(m => m.Primary);

    static double Scale(List<Monitor> monitors) => monitors.Find(m => m.Primary).Width / SystemParameters.PrimaryScreenWidth;

    void Center()
    {
        var monitors = Monitors.All();
        var scale = Scale(monitors);
        var screen = Chosen(monitors);
        var up = false;
        docked = settings.Side != Side.None && settings.Bar != null;
        if (docked) (Left, Top, anchor, room) = Monitors.Docked(screen, settings.Bar.Value.Y, new(Width, Height), settings.Side == Side.Right, scale);
        else
        {
            (Left, Top) = Monitors.Place(screen, Width, scale);
            if (settings.Bar is { } bar) (Left, Top, up) = Monitors.Moved(screen, bar, new(Width, Height), BarEdge, scale);
        }
        Orient(docked && !settings.FlatOnSide);
        Pill.HorizontalAlignment = !docked ? HorizontalAlignment.Center : settings.Side == Side.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Pill.VerticalAlignment = up ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        if (docked) PlacePill();
        else Pill.Margin = new Thickness(0, up ? 0 : 6, 0, up ? 6 : 0);
        if (IsLoaded) Apply(); // couchée ou debout : la barre minimale change de forme
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, GetWindowLongPtrW(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        HwndSource.FromHwnd(hwnd).AddHook(WndProc);
        if (RegisterHotKey(hwnd, 1, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, MapVirtualKeyW(ScanCodeSquare, MAPVK_VSC_TO_VK))) return;
        MessageBox.Show(Strings.HotkeyTaken, "IslandBar Lite");
        Environment.Exit(1); // pas de fermeture normale : l'île déjà lancée garde les bannières coupées, voir OnClosed
    }

    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        VersionText.Text = AppVersion;
        try
        {
            // Réglages illisibles : couper sans pouvoir l'enregistrer, c'est perdre ces bannières après un arrêt brutal.
            if (!settings.Unreadable) settings.SetBanners(show: false); // l'île prend le relais tant qu'elle tourne, voir Quit
        }
        catch (Exception ex) { Log(ex); } // registre ou réglages inaccessibles : Windows garde ses bannières, l'île écoute quand même
        await Safe(async () =>
        {
            var windows = UserNotificationListener.Current;
            if (await windows.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed) listener = windows;
        });
        if (listener == null) // accès refusé, ou Windows en erreur : l'île ne montrerait rien à la place des bannières
        {
            Empty.Text = Strings.AccessDenied;
            try { settings.SetBanners(show: true); }
            catch (Exception ex) { Log(ex); }
        }
        _ = new DiscordRpc((title, link) => channelLinks[title] = link, Log).Run();
        Poll();
        // shortcut: polling 1 s au lieu des events, une seule boucle pour tout ; passer aux events si l'app est packagée MSIX
        new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Poll(), Dispatcher).Start();
        new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => FreeMemory(), Dispatcher).Start();
        _ = Safe(CheckUpdates);
        _ = ScriptNotes.Listen((text, icon) =>
        {
            Show(new Note("IslandBar Lite", text, DateTime.Now) { Avatar = LoadImage(Avatars.Local(icon)) ?? Logo });
            Apply();
        }, Log);
        Sensors.Watch(
            (microphone, camera) => Dispatcher.BeginInvoke(() => ShowSensors(microphone, camera)),
            ex => Dispatcher.BeginInvoke(() => Log(ex)));
    }

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WM_HOTKEY) return 0;
        if (expanded) Collapse(restoreFocus: true); else Expand();
        handled = true;
        return 0;
    }

    // --- Ouverture / fermeture ---

    void Expand()
    {
        previousWindow = GetForegroundWindow();
        expanded = true;
        toast = null;
        SetNoActivate(false);
        Activate();
        ForgetVolumes(); // un flux a pu s'ouvrir ou se fermer depuis la dernière fois
        RefreshVolume();
        RefreshOutput();
        Apply();
        MusicMoved(now: false);
        Poll(); // le temps du morceau n'est pas tenu à jour panneau fermé, voir ShowProgress
    }

    void Collapse(bool restoreFocus)
    {
        if (!expanded) return;
        expanded = false;
        SetNoActivate(true);
        if (restoreFocus) Player.Front(previousWindow);
        Unfold(null);
    }

    // La barre ne doit jamais voler le focus, sauf quand on l'ouvre pour la piloter au clavier.
    void SetNoActivate(bool on)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE);
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, on ? style | WS_EX_NOACTIVATE : style & ~(nint)WS_EX_NOACTIVATE);
    }

    void OnDeactivated(object sender, EventArgs e) => Collapse(restoreFocus: false);

    void PillHover(object sender, MouseEventArgs e) => Apply(); // le nom de l'appli qui écoute s'affiche au survol

    void PillRightClick(object sender, MouseButtonEventArgs e)
    {
        if (!expanded) Expand();
        if (!SettingsMenu.IsVisible) Unfold(SettingsMenu);
    }

    void PillClick(object sender, MouseButtonEventArgs e)
    {
        hold.Stop();
        if (Pill.IsMouseCaptured)
        {
            var moved = dragged;
            Pill.ReleaseMouseCapture();
            if (moved) return;
            if (grabbed == MiniArt) // clic un peu long, resté sur place : c'est un clic normal
            {
                ArtClick(sender, e);
                return;
            }
        }
        if (expanded) return;
        if (toast == null)
        {
            Expand();
            return;
        }
        OpenNote(toast);
        toast = null;
        Apply();
    }

    // --- Déplacement : clic maintenu sur la barre, ou sur le fond du panneau ---

    void PillPress(object sender, MouseButtonEventArgs e)
    {
        if (expanded && e.OriginalSource != Pill) return; // les boutons et les curseurs gardent leur clic
        grip = e.GetPosition(this);
        grabbed = e.OriginalSource;
        hold.Start();
    }

    // La souris n'est prise qu'ici : un clic bref doit encore atteindre la pochette.
    void Lift()
    {
        hold.Stop();
        if (Mouse.LeftButton != MouseButtonState.Pressed || !Pill.CaptureMouse()) return;
        dragged = false;
        Pill.Cursor = Cursors.SizeAll;
    }

    void PillDrag(object sender, MouseEventArgs e)
    {
        if (!Pill.IsMouseCaptured) return;
        var offset = e.GetPosition(this) - grip;
        if (!dragged && offset.Length < SystemParameters.MinimumHorizontalDragDistance) return; // la main qui tremble ne déplace rien
        dragged = true;
        Left += offset.X;
        Top += offset.Y;
    }

    void PillDropped(object sender, MouseEventArgs e)
    {
        if (e.OriginalSource != Pill) return; // un curseur ou un bouton qui rend la souris remonte aussi jusqu'ici
        Pill.Cursor = null;
        if (!dragged) return;
        var monitors = Monitors.All();
        var scale = Scale(monitors);
        // Le milieu de la barre fermée là où on la lâche : collée à un côté, son ancre a suivi la fenêtre ; libre, le repère
        // habituel à BarEdge du bord de la fenêtre.
        var (from, to) = BarSpan();
        var bar = new Point((from + to) / 2, docked ? Top + anchor
            : Pill.VerticalAlignment == VerticalAlignment.Bottom ? Top + Height - BarEdge : Top + BarEdge);
        var screen = Monitors.Nearest(monitors, bar.X * scale, bar.Y * scale);
        var home = Monitors.Place(screen, Width, scale);
        settings.Screen = screen.Device;
        settings.Side = Monitors.SideOf(screen, from, to, SideSnap, scale);
        settings.Bar = settings.Side == Side.None && (bar - new Point(home.Left + Width / 2, home.Top + BarEdge)).Length < HomeSnap ? null : bar;
        SaveSettings();
        Center();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (!expanded) return;
        switch (e.Key)
        {
            case Key.Escape: Collapse(restoreFocus: true); break;
            case Key.Space: PlayPause(null, null); break;
            case Key.Left: Prev(null, null); break;
            case Key.Right: Next(null, null); break;
            case Key.Up: SetVolume(VolumeScale.ScaleX + VolumeStep); break;
            case Key.Down: SetVolume(VolumeScale.ScaleX - VolumeStep); break;
            case Key.S: OutputClick(null, null); break;
            case Key.Enter when !SettingsMenu.IsVisible: OpenNote(notes.FirstOrDefault()); break; // réglages ouverts : la liste est cachée
            case Key.Delete when !SettingsMenu.IsVisible: ClearNotes(null, null); break;
            default: return;
        }
        e.Handled = true;
    }

    // L'île dort presque tout le temps : 150 Mo de mémoire vive tombent à 25 Mo si elle les rend à Windows, sans CPU en plus.
    void FreeMemory()
    {
        if (expanded || springing) return; // pas pendant que l'utilisateur regarde une animation
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var process = Process.GetCurrentProcess();
        SetProcessWorkingSetSize(process.Handle, -1, -1);
    }

    void ShowSensors(List<string> microphone, List<string> camera)
    {
        (microphoneApps, cameraApps) = (microphone, camera);
        var used = new List<string>();
        if (microphone.Count > 0) used.Add(Strings.Microphone(string.Join(", ", microphone)));
        if (camera.Count > 0) used.Add(Strings.Camera(string.Join(", ", camera)));
        SensorText.Text = string.Join(" · ", used);
        Apply();
    }

    // Sans île, Windows doit pouvoir afficher lui-même les notifications, sinon une alerte passerait inaperçue.
    // Ici plutôt que sur Quitter : Alt + F4 et la fermeture de session passent aussi par là.
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        try { settings.SetBanners(show: true); }
        catch (Exception ex) { Log(ex); }
    }

    void Quit(object sender, RoutedEventArgs e) => Close();

    // Les menus se déroulent dans l'île, qui s'agrandit avec eux ; un seul à la fois.
    void Unfold(FrameworkElement menu)
    {
        var open = menu?.Visibility == Visibility.Visible ? null : menu;
        var settingsOpen = open == SettingsMenu;
        OutputMenu.Visibility = open == OutputMenu ? Visibility.Visible : Visibility.Collapsed;
        SettingsMenu.Visibility = settingsOpen ? Visibility.Visible : Visibility.Collapsed;
        if (!settingsOpen) QuietHeader.IsChecked = ScreenHeader.IsChecked = AppsHeader.IsChecked = false;
        // Les réglages prennent la place des notifications ; l'en-tête devient « Réglages », voir Apply.
        NotesSection.Visibility = ClearButton.Visibility = settingsOpen ? Visibility.Collapsed : Visibility.Visible;
        MixTab.Visibility = open == MixTab ? Visibility.Visible : Visibility.Collapsed;
        GearButton.Background = settingsOpen ? GearOpen : Brushes.Transparent;
        OutputChevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open == OutputMenu ? 180 : 0, TimeSpan.FromMilliseconds(180)));
        if (open == OutputMenu) FillOutputs();
        if (open == SettingsMenu) FillSettings();
        MixChevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open == MixTab ? 180 : 0, TimeSpan.FromMilliseconds(180)));
        if (open == MixTab) RefreshMixer();
        Apply();
    }

    // Un seul sous-menu ouvert à la fois : le panneau ne doit pas dépasser de la fenêtre.
    void SectionClick(object sender, RoutedEventArgs e)
    {
        foreach (var section in new[] { QuietHeader, ScreenHeader, AppsHeader })
            if (section != sender) section.IsChecked = false;
        UpdateLayout(); // Apply mesure le panneau, et ces lignes sont trop profondes pour l'invalider seules
        Apply();
    }

    async void ArtClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // sinon le même clic ouvrirait aussi le panneau
        if (session == null) return;
        var (app, title) = (session.SourceAppUserModelId, TrackTitle.Text);
        Collapse(restoreFocus: false);
        try
        {
            // Hors du fil de l'interface : parcourir les onglets d'un navigateur prend plusieurs centaines de ms.
            if (await Task.Run(() => Player.Show(app, title))) return;
            ToastClick.AllowSetForegroundWindow(ToastClick.ASFW_ANY); // sinon l'appli s'ouvre derrière les autres fenêtres
            Process.Start(new ProcessStartInfo($@"shell:AppsFolder\{app}") { UseShellExecute = true });
        }
        catch (Exception ex) { Log(ex); } // fenêtre fermée entre-temps, ou lecteur introuvable
    }

    void ChoiceClick(object sender, RoutedEventArgs e) => ((Choice)((FrameworkElement)sender).DataContext).Pick();

    void GearClick(object sender, RoutedEventArgs e) => Unfold(SettingsMenu);

    void OutputClick(object sender, RoutedEventArgs e)
    {
        if (OutputRow.IsVisible) Unfold(OutputMenu);
    }

    void FillOutputs() =>
        OutputList.ItemsSource = outputs.Select(o => new Choice(o.Name, o.Name == OutputText.Text, () => ChooseOutput(o))).ToList();

    void FillSettings()
    {
        QuietHeader.Tag = settings.Quiet ? Strings.Always : settings.QuietFullscreen ? Strings.InFullScreen : Strings.Off;
        QuietList.ItemsSource = new[]
        {
            new Choice(Strings.Always, settings.Quiet, ToggleQuiet),
            new Choice(Strings.InFullScreen, settings.QuietFullscreen, ToggleQuietFullscreen),
        };
        SideRow.Content = new Choice(Strings.FlatOnSide, settings.FlatOnSide, () =>
        {
            settings.FlatOnSide = !settings.FlatOnSide;
            SaveSettings();
            Center(); // déjà collée à un côté : elle change de forme tout de suite
        }, Strings.FlatOnSideHint);
        var monitors = Monitors.All();
        ScreenChoice.Visibility = monitors.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        var chosen = Chosen(monitors);
        ScreenHeader.Tag = Strings.Screen(chosen.Number, chosen.Primary);
        ScreenList.ItemsSource = monitors.Select(m => new Choice(Strings.Screen(m.Number, m.Primary), m == chosen, () => ChooseScreen(m))).ToList();
        // Sans nom : appli ajoutée par la version complète, qui partage ce fichier, avant sa première notification.
        var named = settings.Apps.Where(a => a.Value.Name != null).ToList();
        AppsHeader.IsEnabled = named.Count > 0;
        AppsHeader.Content = named.Count > 0 ? Strings.ShowFrom : Strings.NoApps;
        AppsHeader.Tag = named.Count > 0 ? Strings.OutOf(named.Count(a => a.Value.Show), named.Count) : "";
        AppList.ItemsSource = named.OrderBy(a => a.Value.Name)
            .Select(a => new Choice(a.Value.Name, a.Value.Show, () => ChooseApp(a.Key, !a.Value.Show))).ToList();
    }

    void ChooseApp(string id, bool show)
    {
        settings.Apps[id] = settings.Apps[id] with { Show = show };
        try
        {
            if (!settings.Apps[id].OffInWindows) Settings.SetBanner(id, !show);
            settings.Save();
        }
        catch (Exception ex) { Log(ex); }
        FillSettings();
    }

    void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception ex) { Log(ex); }
        FillSettings();
    }

    void ToggleQuiet()
    {
        settings.Quiet = !settings.Quiet;
        SaveSettings();
        Apply();
    }

    void ToggleQuietFullscreen()
    {
        settings.QuietFullscreen = !settings.QuietFullscreen;
        SaveSettings();
        Apply();
    }

    void ChooseScreen(Monitor monitor)
    {
        settings.Screen = monitor.Device;
        settings.Bar = null;
        settings.Side = Side.None;
        SaveSettings();
        Center();
    }

    // --- Rendu ---

    void Apply()
    {
        var quiet = Quiet;
        var badge = notes.Count > 0 && !quiet;
        Badge.Visibility = badge ? Visibility.Visible : Visibility.Collapsed;
        BadgeText.Text = notes.Sum(n => n.Count).ToString();
        Empty.Visibility = Empty.Text != "" ? Visibility.Visible : Visibility.Collapsed; // texte seulement si l'accès est refusé
        var settingsOpen = SettingsMenu.Visibility == Visibility.Visible;
        NotesHeader.Text = settingsOpen ? Strings.Settings : quiet ? Strings.NotificationsQuiet : Strings.Notifications;
        NotesHeader.Foreground = (Brush)FindResource(quiet && !settingsOpen ? "QuietBlue" : "Dim");
        MiniArt.Visibility = Bars.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        MiniTitle.Visibility = playing && !upright ? Visibility.Visible : Visibility.Collapsed; // debout, le titre ne tient pas

        var sensing = microphoneApps.Count + cameraApps.Count > 0;
        MicDot.Visibility = microphoneApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CameraDot.Visibility = cameraApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SensorText.Visibility = sensing && Pill.IsMouseOver && !upright ? Visibility.Visible : Visibility.Collapsed;
        Pill.ToolTip = upright && sensing && !expanded && toast == null ? SensorText.Text : null; // debout : la légende en infobulle

        // Rien à montrer : l'île disparaît, et un pixel à alpha 0 laisse passer les clics vers la fenêtre dessous.
        var hide = !expanded && toast == null && !playing && !badge && !sensing;
        if (hide != hidden)
        {
            hidden = hide;
            Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, TimeSpan.FromMilliseconds(180)));
        }

        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        FrameworkElement next;
        double width, height;
        if (expanded)
        {
            Expanded.Measure(infinite);
            (next, width, height) = (Expanded, Expanded.DesiredSize.Width, Expanded.DesiredSize.Height);
        }
        else if (toast != null)
        {
            ToastView.Content = toast;
            (next, width, height) = (ToastView, 390, 62);
        }
        else
        {
            Compact.Measure(infinite);
            var thick = playing ? 34 : 28; // la pochette demande un peu plus d'épaisseur
            (next, width, height) = upright
                ? (Compact, Math.Max(thick, Compact.DesiredSize.Width), Math.Max(96, Compact.DesiredSize.Height))
                : (Compact, Math.Max(96, Compact.DesiredSize.Width), thick);
        }
        var radius = expanded ? 34 : Math.Min(width, height) / 2;

        if (next != shown)
        {
            shown = next;
            foreach (var layer in new FrameworkElement[] { Compact, ToastView, Expanded })
            {
                layer.IsHitTestVisible = layer == next;
                layer.BeginAnimation(OpacityProperty, new DoubleAnimation(layer == next ? 1 : 0, TimeSpan.FromMilliseconds(layer == next ? 240 : 90)));
            }
        }
        wave.IsEnabled = playing && next == Compact && !Fullscreen; // l'égaliseur est le plus gros poste : à l'arrêt dès qu'il est invisible

        if (goal[0] == width && goal[1] == height && goal[2] == radius) return;
        (goal[0], goal[1], goal[2]) = (width, height, radius);
        if (springing) return;
        springing = true;
        CompositionTarget.Rendering += Step;
    }

    // Un seul ressort anime largeur, hauteur et rayon ; il ne tourne que pendant une transition.
    void Step(object sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var dt = Math.Min((now - lastFrame).TotalSeconds, 1 / 30.0);
        lastFrame = now;
        var settled = true;
        for (var i = 0; i < 3; i++)
        {
            velocity[i] += (Stiffness * (goal[i] - size[i]) - Damping * velocity[i]) * dt;
            size[i] += velocity[i] * dt;
            settled &= Math.Abs(goal[i] - size[i]) < .2 && Math.Abs(velocity[i]) < 2;
        }
        if (settled)
        {
            Array.Copy(goal, size, 3);
            Array.Clear(velocity);
            springing = false;
            CompositionTarget.Rendering -= Step;
        }
        Pill.Width = size[0];
        Pill.Height = size[1];
        Pill.CornerRadius = new CornerRadius(size[2]);
        Pill.Clip = new RectangleGeometry(new Rect(0, 0, size[0], size[1]), size[2], size[2]);
        PlacePill();
    }

    // Une seule horloge pour les quatre barres : elles changent ensemble, donc un seul dessin par tick.
    void Wave()
    {
        var seconds = Environment.TickCount64 / 1000.0;
        for (var i = 0; i < barScales.Length; i++) barScales[i].ScaleY = BarScale(seconds, i);
    }

    public static double BarScale(double seconds, int bar)
    {
        var phase = seconds / (.3 + .09 * bar) % 2; // chaque barre a sa période
        return .35 + .65 * (phase < 1 ? phase : 2 - phase);
    }

    // --- Boucle de mise à jour ---

    async void Poll()
    {
        if (polling) return;
        polling = true;
        try
        {
            await Safe(PollMusic);
            await Safe(PollNotifications);
            if (expanded && !VolumeTrack.IsMouseCaptured) RefreshVolume();
            if (toast != null && DateTime.Now > toastUntil) toast = null;
            Apply();
        }
        finally { polling = false; } // sinon une erreur arrêterait la boucle pour de bon
    }

    async Task Safe(Func<Task> work)
    {
        try { await work(); }
        catch (Exception ex) { Log(ex); }
    }

    // Une erreur peut se répéter à chaque seconde : on ne l'écrit qu'une fois.
    void Log(Exception ex)
    {
        if (ex.Message == lastError) return;
        lastError = ex.Message;
        try
        {
            // Plein, le journal passe en .old.log : jamais plus de 2 Mo en tout, même si deux erreurs alternent sans fin.
            if (new FileInfo(LogPath) is { Exists: true, Length: > MaxLog }) File.Move(LogPath, OldLog, overwrite: true);
            File.AppendAllText(LogPath, $"{DateTime.Now:s} {ex}\n");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { } // un journal bloqué ne doit pas fermer l'île
    }

    static bool IsPlaying(Session s) => s.GetPlaybackInfo().PlaybackStatus == PlaybackStatus.Playing;

    public static string Clock(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    // Windows prévient quand un lecteur change de morceau, d'état ou de position : la musique n'est relue qu'à ce moment-là,
    // pas chaque seconde. Ces appels arrivent sur les fils de Windows : ils ne font que lever un drapeau.
    const int MusicCheckEvery = 5; // relevé de secours, en secondes : un événement perdu ne fige pas la barre plus longtemps
    const int ArtTries = 10; // pochette publiée après le titre : redemandée chaque seconde, mais pas sans fin à un lecteur qui n'en a pas
    List<Session> followed = []; // gardés : sans référence, le ramasse-miettes couperait les abonnements
    int musicMoved = 1, playersMoved = 1, titleMoved, timeMoved, pollQueued, musicAge, artTries;
    GlobalSystemMediaTransportControlsSessionTimelineProperties time; // position lue en dernier, voir ShowProgress
    bool seekable;

    // now : le relevé part tout de suite, sans attendre le prochain passage.
    void MusicMoved(bool now = true)
    {
        Volatile.Write(ref musicMoved, 1);
        if (!now || Interlocked.Exchange(ref pollQueued, 1) == 1) return; // un changement de morceau lève plusieurs événements : un seul relevé
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(200); // laisse le lecteur publier la suite (pochette, position), comme après un clic, voir Control
            Volatile.Write(ref pollQueued, 0);
            Poll();
        }, DispatcherPriority.Background);
    }

    void PlayerMoved(Session player, object e) => MusicMoved();
    // Certains lecteurs publient leur position chaque seconde : elle ne se voit que panneau ouvert, voir PollMusic.
    void TimeMoved(Session player, object e) => Volatile.Write(ref timeMoved, 1);
    void TitleMoved(Session player, object e)
    {
        Volatile.Write(ref titleMoved, 1);
        MusicMoved();
    }

    void FollowPlayers(IReadOnlyList<Session> players)
    {
        foreach (var old in followed)
        {
            try
            {
                old.PlaybackInfoChanged -= PlayerMoved;
                old.MediaPropertiesChanged -= TitleMoved;
                old.TimelinePropertiesChanged -= TimeMoved;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ObjectDisposedException) { } // lecteur fermé : plus rien à détacher
        }
        followed = [.. players];
        foreach (var player in followed)
        {
            player.PlaybackInfoChanged += PlayerMoved;
            player.MediaPropertiesChanged += TitleMoved;
            player.TimelinePropertiesChanged += TimeMoved;
        }
    }

    async Task PollMusic()
    {
        if (media == null)
        {
            media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            media.SessionsChanged += (_, _) =>
            {
                Volatile.Write(ref playersMoved, 1);
                MusicMoved();
            };
            media.CurrentSessionChanged += (_, _) => MusicMoved();
        }
        var moved = Interlocked.Exchange(ref musicMoved, 0) == 1 || expanded && Interlocked.Exchange(ref timeMoved, 0) == 1;
        var artMissing = session != null && BigArt.Fill == NoArt && artTries < ArtTries;
        if (moved || artMissing || ++musicAge >= MusicCheckEvery)
        {
            musicAge = 0;
            try { await ReadMusic(); }
            catch
            {
                Volatile.Write(ref musicMoved, 1); // lecteur figé ou fermé en pleine lecture : à relire au passage suivant
                Volatile.Write(ref titleMoved, 1); // son signal a peut-être été pris juste avant l'échec
                throw;
            }
        }
        ShowProgress();
    }

    async Task ReadMusic()
    {
        var players = media.GetSessions();
        if (Interlocked.Exchange(ref playersMoved, 0) == 1 || players.Count != followed.Count) FollowPlayers(players);
        var wasPlaying = playing;
        session = players.FirstOrDefault(IsPlaying) ?? media.GetCurrentSession();
        playing = session != null && IsPlaying(session);
        if (playing != wasPlaying) ForgetVolumes(); // un flux de son s'ouvre ou se ferme avec la lecture, voir RefreshVolume
        BigArt.Cursor = session != null ? Cursors.Hand : null;
        PlayIcon.Data = playing ? PauseGeometry : PlayGeometry;

        if (session == null)
        {
            (trackKey, track) = (null, null);
            TrackTitle.Text = Strings.NothingPlaying;
            TrackArtist.Text = MiniTitle.Text = "";
            MiniArt.Fill = BigArt.Fill = NoArt;
            SetAccent(NoArt);
            TimeRow.Visibility = Visibility.Collapsed;
            (time, volumes) = (null, null);
            return;
        }

        // Relire le titre coûte 0,4 ms : seulement s'il a pu changer. Le lecteur l'a signalé, c'est un autre lecteur, une
        // autre durée (le morceau suivant), la pochette manque encore, ou en secours tous les TrackCheckEvery relevés.
        time = session.GetTimelineProperties();
        seekable = session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled;
        var retitled = Interlocked.Exchange(ref titleMoved, 0) == 1;
        var shape = (session.SourceAppUserModelId, time.StartTime, time.EndTime);
        if (track == null || retitled || shape != trackShape || BigArt.Fill == NoArt || ++trackAge >= TrackCheckEvery)
        {
            track = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(PlayerTimeout);
            (trackShape, trackAge) = (shape, 0);
        }
        var key = $"{session.SourceAppUserModelId}|{track.Title}|{track.Artist}";
        // Certains lecteurs publient la pochette après le titre : on la redemande tant qu'elle manque.
        // Signalé sans que le titre change : c'est souvent la pochette, publiée un instant après lui.
        if (key != trackKey || BigArt.Fill == NoArt || retitled)
        {
            var next = key != trackKey;
            if (next) // autre morceau, peut-être un autre onglet : autre flux de son
            {
                artTries = 0;
                ForgetVolumes();
            }
            trackKey = key;
            TrackTitle.Text = MiniTitle.Text = track.Title;
            TrackArtist.Text = track.Artist;
            var art = await LoadArt(track);
            if (next || art != NoArt) MiniArt.Fill = BigArt.Fill = art; // même morceau : une pochette illisible ne chasse pas celle affichée
            if (BigArt.Fill == NoArt) artTries++;
            SetAccent(BigArt.Fill);
        }
    }

    // Chaque seconde, panneau ouvert seulement : la position avance d'après la dernière lue, sans rien redemander au lecteur.
    void ShowProgress()
    {
        if (!expanded || session == null || time == null) return;
        duration = time.EndTime;
        TimeRow.Visibility = time.EndTime > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        if (time.EndTime <= TimeSpan.Zero) return;
        ProgressTrack.IsHitTestVisible = seekable;
        ProgressTrack.Cursor = seekable ? Cursors.Hand : null;
        if (ProgressTrack.IsMouseCaptured) return; // le curseur tenu à la souris ne doit pas revenir en arrière
        var position = time.Position + (playing ? DateTimeOffset.Now - time.LastUpdatedTime : TimeSpan.Zero);
        if (position > time.EndTime) position = time.EndTime;
        ProgressScale.ScaleX = position / time.EndTime;
        TimeNow.Text = Clock(position);
        TimeEnd.Text = Clock(time.EndTime);
    }

    void SetAccent(Brush art)
    {
        var color = art is ImageBrush { ImageSource: BitmapSource image } ? Accent(Pixels(image)) : Colors.White;
        if (color == accent.Color) return; // sans lecture, cet appel revient à chaque seconde : pas d'animation inutile
        accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(500)));
    }

    static byte[] Pixels(BitmapSource image)
    {
        const double Side = 24; // assez pour la couleur dominante, sans parcourir une pochette entière
        var small = new TransformedBitmap(image, new ScaleTransform(Side / image.PixelWidth, Side / image.PixelHeight));
        var converted = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        return pixels;
    }

    // La teinte vive la plus présente, sans moyenne qui virerait au gris, éclaircie pour rester lisible sur le noir.
    public static Color Accent(byte[] bgra)
    {
        const double Gray = 24, White = .25;
        var bins = new Dictionary<int, (double Weight, double R, double G, double B)>();
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            var weight = (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) * bgra[i + 3] / 255.0;
            if (weight < Gray) continue;
            var bin = r >> 5 << 6 | g >> 5 << 3 | b >> 5;
            bins.TryGetValue(bin, out var sum);
            bins[bin] = (sum.Weight + weight, sum.R + r * weight, sum.G + g * weight, sum.B + b * weight);
        }
        if (bins.Count == 0) return Colors.White;
        var best = bins.Values.MaxBy(s => s.Weight);
        var peak = Math.Max(best.R, Math.Max(best.G, best.B));
        byte Light(double channel) => (byte)Math.Round(255 * (channel / peak * (1 - White) + White));
        return Color.FromRgb(Light(best.R), Light(best.G), Light(best.B));
    }

    // En cas d'échec, NoArt plutôt que la pochette du morceau précédent : elle sera redemandée au passage suivant.
    async Task<Brush> LoadArt(GlobalSystemMediaTransportControlsSessionMediaProperties track)
    {
        if (track.Thumbnail == null) return NoArt;
        try
        {
            using var thumbnail = await track.Thumbnail.OpenReadAsync().AsTask().WaitAsync(PlayerTimeout);
            using var source = thumbnail.AsStreamForRead();
            using var copy = new MemoryStream();
            await source.CopyToAsync(copy).WaitAsync(PlayerTimeout); // un lecteur figé ne doit pas bloquer Poll
            copy.Position = 0;
            return new ImageBrush(Decode(copy)) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex)
        {
            Log(ex);
            return NoArt;
        }
    }

    static BitmapImage Decode(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 128; // le double de la plus grande pochette affichée : une image 720p prendrait 3,7 Mo
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    // Sans avatar, la notification reste affichée avec son initiale.
    string LoadTag(uint notificationId)
    {
        try { return Avatars.TagFor(notificationId); }
        catch (Exception ex) { Log(ex); return null; }
    }

    ImageSource LoadAvatar(uint notificationId)
    {
        try { return LoadImage(Avatars.PathFor(notificationId)); }
        catch (Exception ex)
        {
            Log(ex); // base de notifications illisible
            return null;
        }
    }

    // Image absente ou abîmée : la pastille garde l'initiale, et l'écoute des scripts continue.
    ImageSource LoadImage(string path)
    {
        if (path == null) return null;
        try
        {
            using var file = File.OpenRead(path);
            return Decode(file);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; } // Chrome efface ses images de notification : rien d'anormal
        catch (Exception ex)
        {
            Log(ex);
            return null;
        }
    }

    async Task PollNotifications()
    {
        // Sans accès aux notifications de Windows, rien à rattraper : les messages des scripts s'affichent tout de suite.
        if (listener == null) firstNotificationPoll = false;
        else if (NotificationsMoved())
        {
            // Avec un délai : un service de notifications figé ne doit pas arrêter toute la boucle (musique, minuteur, quotas).
            var current = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask().WaitAsync(PlayerTimeout);
            foreach (var n in current.OrderBy(n => n.CreationTime))
            {
                if (!seen.Add(n.Id)) continue;
                // Discord retire parfois ses toasts lui-même : on garde notre copie jusqu'à ce qu'ils soient lus.
                try
                {
                    var id = n.AppInfo?.AppUserModelId;
                    if (id == null) continue;
                    var name = AppName(n);
                    if (!Wanted(id, name)) continue;
                    var texts = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric).GetTextElements().Select(t => t.Text).ToList();
                    Show(Note.From(texts, n.CreationTime.LocalDateTime, name) with { AppId = id, Ids = [n.Id], Avatar = LoadAvatar(n.Id), Tag = IsDiscord(id) ? LoadTag(n.Id) : null });
                }
                catch (Exception ex)
                {
                    Log(ex);
                    // Lue trop tôt, Windows l'écrivait encore : elle sera relue aux prochains relevés. Tant qu'elle est
                    // récente seulement, sinon une notification vraiment illisible serait relue et journalisée sans fin.
                    if (DateTimeOffset.Now - n.CreationTime < RereadFor) seen.Remove(n.Id);
                }
            }
            seen.IntersectWith(current.Select(n => n.Id)); // sortie du centre de notifications, une notification n'y revient jamais
            firstNotificationPoll = false;
        }
        // Suivi à chaque relevé, même liste vide ou en ne pas déranger : sinon une appli devant depuis une heure passerait
        // pour ouverte à l'instant, et la notification qu'elle vient d'envoyer pour déjà lue.
        var process = ForegroundProcess();
        if (notes.Count == 0 || Quiet) return; // ne pas déranger : les notifications sont gardées pour après, pas lues
        // Ouvrir l'appli vaut lecture, pour ce qui est arrivé avant : une notification reçue pendant qu'on y est déjà
        // (un mail Chrome pendant une vidéo) n'a pas été vue, elle reste.
        foreach (var read in notes.Where(n => n.FromProcess(process) && n.When < foregroundSince).ToList()) Dismiss(read);
    }

    // Effacée ou lue dans l'île : elle quitte aussi le centre de notifications, sinon le prochain lancement la relit et la remet.
    void Dismiss(Note note)
    {
        notes.Remove(note);
        if (listener == null) return;
        foreach (var id in note.Ids)
        {
            try { listener.RemoveNotification(id); }
            catch (Exception ex) { Log(ex); }
        }
    }

    // GetNotificationsAsync est l'appel le plus cher de l'île (23 ms de processeur avec un centre bien rempli) : on attend
    // que la base de Windows bouge. Son journal change 30 à 50 ms après une notif et reste immobile sinon (vérifié sur 90 s) ;
    // le relevé de secours, toutes les minutes, couvre un Windows qui ferait autrement.
    bool NotificationsMoved()
    {
        var wal = new FileInfo(NotificationWal);
        var stamp = wal.Exists ? (wal.Length, wal.LastWriteTimeUtc) : default;
        if (stamp != notificationStamp) (notificationStamp, followUps) = (stamp, 2); // deux lectures : Windows peut écrire avant de publier
        if (followUps == 0 && ++idlePolls < FullCheckEvery) return false;
        if (followUps > 0) followUps--;
        idlePolls = 0;
        return true;
    }

    // Toute appli s'affiche d'office : le menu sert à retirer celles qu'on ne veut pas voir.
    bool Wanted(string id, string name)
    {
        if (settings.Apps.TryGetValue(id, out var app))
        {
            if (app.Name != null) return app.Show;
            // Prise sans nom (au démarrage, ou par l'autre version) : le menu peut maintenant la montrer.
            settings.Apps[id] = app with { Name = name };
            SaveSettings(); // pas Save : une erreur d'écriture ferait perdre cette notification
            return app.Show;
        }
        settings.Apps[id] = new(name, true, Settings.BannerOff(id));
        // Enregistrée avant de couper sa bannière : après un arrêt brutal, --restore-banners doit la connaître. Réglages
        // illisibles ou écriture ratée : Windows garde sa bannière, et la notification s'affiche quand même dans l'île.
        try
        {
            settings.Save();
            if (!settings.Unreadable) Settings.SetBanner(id, show: false);
        }
        catch (Exception ex) { Log(ex); }
        FillSettings();
        return true;
    }

    void Show(Note note)
    {
        var same = notes.FirstOrDefault(note.SameChat);
        if (same != null)
        {
            notes.Remove(same);
            // Seuls les Id encore dans le centre de notifications : une longue conversation n'en accumule pas des centaines.
            note = note with { Count = same.Count + 1, Avatar = note.Avatar ?? same.Avatar, Ids = [.. same.Ids.Where(seen.Contains), .. note.Ids] };
        }
        notes.Insert(0, note);
        while (notes.Count > MaxNotes) notes.RemoveAt(notes.Count - 1);
        if (firstNotificationPoll || expanded || Quiet) return;
        toast = note;
        toastUntil = DateTime.Now.AddSeconds(ToastSeconds);
    }

    // Windows lève une erreur pour certaines applis sans nom déclaré : la notification reste utile avec son identifiant.
    static string AppName(UserNotification n)
    {
        try { return n.AppInfo.DisplayInfo.DisplayName; }
        catch (Exception) { return n.AppInfo.AppUserModelId; }
    }

    static bool IsDiscord(string appId) => appId.Contains("discord", StringComparison.OrdinalIgnoreCase);

    // Jeu ou vidéo en plein écran, présentation, ou choix manuel : les notifications attendent dans le badge.
    static bool Fullscreen => SHQueryUserNotificationState(out var state) == 0
        && state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;

    // Certains jeux, applis et overlays font croire à Windows qu'ils sont en plein écran : le réglage permet de l'ignorer.
    bool Quiet => settings.Quiet || settings.QuietFullscreen && Fullscreen;

    // Le nom ne change qu'avec la fenêtre : le relire chaque seconde coûtait un relevé de tous les processus (0,4 ms).
    static nint foregroundWindow;
    static string foregroundName = "";
    static DateTime foregroundSince = DateTime.MinValue; // passage de la fenêtre au premier plan, vu au relevé suivant
    static bool foregroundKnown; // la fenêtre trouvée au lancement n'a pas été « ouverte » : rien n'est lu avant un changement

    static string ForegroundProcess()
    {
        var window = GetForegroundWindow();
        if (window == foregroundWindow) return foregroundName;
        GetWindowThreadProcessId(window, out var pid);
        // L'île elle-même (panneau ouvert, éditeur de capture) : revenir ensuite à l'appli n'est pas l'ouvrir, ses notifications restent.
        if (pid == Environment.ProcessId) return foregroundName;
        foregroundSince = foregroundKnown ? DateTime.Now : DateTime.MinValue;
        foregroundKnown = true;
        (foregroundWindow, foregroundName) = (window, AppVolume.ProcessName(pid));
        return foregroundName;
    }

    Release found; // version plus récente déjà trouvée : le bouton des réglages l'installe, voir UpdateClick

    async Task CheckUpdates()
    {
        while (true)
        {
            await Safe(async () =>
            {
                try { Offer(await Updater.Check()); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { } // hors ligne : au relevé suivant
            });
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    // Effacée ou poussée hors de la liste par d'autres notifications, la proposition revient au relevé suivant.
    void Offer(Release release)
    {
        if (release == null) return;
        found = release;
        UpdateLabel.Text = Strings.InstallVersion(release.Tag.TrimStart('v'));
        VersionText.Text = AppVersion;
        if (notes.Any(n => n.Update == release)) return;
        Show(UpdateNote(release));
        Apply();
    }

    Note UpdateNote(Release release) =>
        new(Strings.VersionAvailable(release.Tag.TrimStart('v')), Strings.ClickToInstall, DateTime.Now) { Update = release, Avatar = Logo };

    // Bouton des réglages : cherche tout de suite, sans attendre le relevé des 6 heures. Une version trouvée s'installe
    // au clic suivant, comme depuis sa notification.
    async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (found != null)
        {
            Collapse(restoreFocus: false); // la bulle « Téléchargement en cours » doit se voir
            InstallUpdate(notes.FirstOrDefault(n => n.Update == found) ?? UpdateNote(found));
            return;
        }
        var button = (Button)sender;
        button.IsEnabled = false; // un seul relevé à la fois
        VersionText.Text = Strings.Checking;
        try
        {
            var release = await Updater.Check();
            VersionText.Text = Strings.UpToDate(AppVersion);
            Offer(release);
        }
        catch (Exception ex) // hors ligne compris : rien n'a pu être vérifié. async void : une erreur ici fermerait l'île
        {
            Log(ex);
            VersionText.Text = Strings.CheckFailed;
        }
        button.IsEnabled = true;
    }

    async void InstallUpdate(Note note)
    {
        notes.Remove(note); // un second clic relancerait le téléchargement
        Flash(Strings.Downloading, 120);
        try
        {
            await Updater.Install(note.Update);
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or Win32Exception or UnauthorizedAccessException)
        {
            Log(ex);
            notes.Insert(0, note);
            Flash(Strings.UpdateFailed, ToastSeconds);
        }
    }

    void Flash(string text, double seconds)
    {
        toast = new Note("IslandBar Lite", text, DateTime.Now) { Avatar = Logo };
        toastUntil = DateTime.Now.AddSeconds(seconds);
        Apply();
    }

    // Le logo de l'appli, pour ses propres messages (mise à jour, téléchargement, script sans --icon). Il est carré et la pastille ronde :
    // réduit à 78 % sur un disque de sa couleur de fond, il tient en entier, « Lite » compris. 144 px restent nets à 36.
    ImageSource logo;
    ImageSource Logo => logo ??= RoundLogo();

    static ImageSource RoundLogo()
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var draw = visual.RenderOpen())
        {
            draw.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xA5, 0xC8, 0xFF)), null, new Point(72, 72), 72, 72);
            draw.DrawImage(new BitmapImage(new Uri("pack://application:,,,/assets/logo/logo-256.png")), new Rect(16, 16, 112, 112));
        }
        var bitmap = new RenderTargetBitmap(144, 144, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    // --- Actions ---

    async void Control(Func<Session, Windows.Foundation.IAsyncOperation<bool>> action)
    {
        var target = session;
        if (target == null) return;
        await Safe(async () => await action(target));
        await Task.Delay(200); // laisse le lecteur publier son nouvel état
        MusicMoved(now: false);
        Poll();
    }

    void PlayPause(object sender, RoutedEventArgs e) => Control(s => s.TryTogglePlayPauseAsync());
    void Prev(object sender, RoutedEventArgs e) => Control(s => s.TrySkipPreviousAsync());
    void Next(object sender, RoutedEventArgs e) => Control(s => s.TrySkipNextAsync());

    static double Fraction(MouseEventArgs e, FrameworkElement track) =>
        Math.Clamp(e.GetPosition(track).X / track.ActualWidth, 0, 1);

    // Au survol, un repère et une bulle montrent où mènerait le clic.
    static void Preview(Canvas overlay, double fraction, string text)
    {
        var (tick, bubble) = ((FrameworkElement)overlay.Children[0], (Border)overlay.Children[1]);
        var x = fraction * ((FrameworkElement)overlay.Parent).ActualWidth;
        ((TextBlock)bubble.Child).Text = text;
        bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(bubble, x - bubble.DesiredSize.Width / 2);
        Canvas.SetLeft(tick, x - tick.Width / 2);
    }

    void SeekFromMouse(MouseEventArgs e)
    {
        var fraction = Fraction(e, ProgressTrack);
        ProgressScale.ScaleX = fraction;
        TimeNow.Text = Clock(duration * fraction);
    }

    void SeekDown(object sender, MouseButtonEventArgs e)
    {
        ProgressTrack.CaptureMouse();
        SeekFromMouse(e);
    }

    void SeekDrag(object sender, MouseEventArgs e)
    {
        if (ProgressTrack.IsMouseCaptured) SeekFromMouse(e);
        var fraction = Fraction(e, ProgressTrack);
        Preview(ProgressPreview, fraction, Clock(duration * fraction));
    }

    // On ne saute qu'au relâchement : un lecteur n'aime pas recevoir une position à chaque pixel.
    void SeekUp(object sender, MouseButtonEventArgs e)
    {
        if (!ProgressTrack.IsMouseCaptured) return;
        ProgressTrack.ReleaseMouseCapture();
        var fraction = ProgressScale.ScaleX;
        Control(s => s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().EndTime * fraction).Ticks));
    }

    // Sans session audio reconnue pour cette app, la ligne reste cachée : rien d'autre n'est jamais réglé à sa place.
    // Les flux du lecteur sont cherchés une fois (ouverture du panneau, autre morceau, lecture ou pause) puis gardés :
    // parcourir les sessions audio à chaque seconde, ou à chaque pixel du curseur, coûte de la mémoire à Windows.
    List<AppVolume.ISimpleAudioVolume> volumes;
    int volumeMisses; // recherches vides d'affilée, voir Volumes

    // Une recherche sans résultat n'est pas gardée : le flux s'ouvre parfois un instant après le début de la lecture.
    // Trois au plus jusqu'au prochain changement : un lecteur dont le nom d'appli n'est pas un processus (Lecteur multimédia)
    // ferait sinon parcourir toutes les sessions audio à chaque seconde.
    List<AppVolume.ISimpleAudioVolume> Volumes()
    {
        if (volumes != null || session == null || volumeMisses >= 3) return volumes ?? [];
        var found = AppVolume.Volumes(session.SourceAppUserModelId);
        if (found.Count > 0) (volumes, volumeMisses) = (found, 0);
        else volumeMisses++;
        return found;
    }

    // Lecture, morceau ou sortie qui change, flux fermé : les flux du lecteur sont à rechercher.
    void ForgetVolumes() => (volumes, volumeMisses) = (null, 0);

    // L'appli ouvre son flux sur la nouvelle sortie un instant après le changement : le volume (et l'égaliseur) le recherchent alors.
    async void OutputMoved()
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        ForgetVolumes();
    }

    void RefreshVolume()
    {
        float? level = null;
        try
        {
            if (Volumes().Count > 0)
            {
                Volumes()[0].GetMasterVolume(out var read); // une appli garde le même niveau sur tous ses flux : SetVolume les règle ensemble
                level = read;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            ForgetVolumes(); // flux fermé : recherché au passage suivant
            Log(ex);
        }
        VolumeRow.Visibility = level == null ? Visibility.Collapsed : Visibility.Visible;
        if (level != null) ShowVolume(level.Value);
    }

    void ShowVolume(double level)
    {
        VolumeScale.ScaleX = level;
        VolumeText.Text = Strings.Percent(level * 100);
    }

    void SetVolume(double level)
    {
        if (session == null || VolumeRow.Visibility != Visibility.Visible) return;
        level = Math.Clamp(level, 0, 1);
        ShowVolume(level);
        try { AppVolume.Write(Volumes(), (float)level, muted: false); } // comme le mixeur : bouger le curseur remet le son
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            ForgetVolumes();
            Log(ex);
        }
    }

    void VolumeFromMouse(MouseEventArgs e) => SetVolume(Fraction(e, VolumeTrack));

    void VolumeDown(object sender, MouseButtonEventArgs e)
    {
        VolumeTrack.CaptureMouse();
        VolumeFromMouse(e);
    }

    void VolumeDrag(object sender, MouseEventArgs e)
    {
        if (VolumeTrack.IsMouseCaptured) VolumeFromMouse(e);
        var fraction = Fraction(e, VolumeTrack);
        Preview(VolumePreview, fraction, Strings.Percent(fraction * 100));
    }

    void VolumeUp(object sender, MouseButtonEventArgs e) => VolumeTrack.ReleaseMouseCapture();

    // shortcut: lu à l'ouverture du panneau seulement ; une sortie branchée panneau ouvert attend l'ouverture suivante
    void RefreshOutput()
    {
        try
        {
            outputs = AppVolume.Outputs();
            var current = AppVolume.DefaultOutput();
            OutputText.Text = outputs.Find(o => o.Id == current)?.Name;
            OutputRow.Visibility = outputs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log(ex);
            OutputRow.Visibility = Visibility.Collapsed;
        }
    }

    void ChooseOutput(AudioOutput output)
    {
        try
        {
            AppVolume.SetDefaultOutput(output.Id);
            OutputMoved();
            OutputText.Text = output.Name;
            Unfold(OutputMenu);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { Log(ex); }
    }

    void ClearNotes(object sender, RoutedEventArgs e)
    {
        foreach (var note in notes.ToList()) Dismiss(note);
        Apply();
    }

    void NoteClick(object sender, MouseButtonEventArgs e) =>
        OpenNote((e.OriginalSource as FrameworkElement)?.DataContext as Note);

    async void OpenNote(Note note)
    {
        if (note == null) return; // liste vide, ou clic entre deux lignes
        Collapse(restoreFocus: false);
        if (note.Update != null)
        {
            InstallUpdate(note);
            return;
        }
        if (note.AppId == "") return; // message de l'île : il n'y a rien à ouvrir
        notes.Remove(note); // certaines applis du Store ne sont pas reconnues au premier plan
        if (await Replay(note) || Open(LinkFor(note))) Dismiss(note);
        // Une appli système ou une icône de la zone de notification n'a pas d'appli à ouvrir : la vraie notification,
        // avec ses boutons (redémarrer, analyser...), attend alors dans le centre de notifications de Windows.
        else Open("ms-actioncenter:");
    }

    bool Open(string link)
    {
        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Win32Exception ex) { Log(ex); return false; }
    }

    // Le clic Windows rejoué marche pour tout le monde, sans RPC ni testeurs : Discord ouvre lui-même le salon.
    // Une notification déjà fermée par Discord (11 s encore bon, 20 s trop tard) est ignorée sans erreur, d'où le contrôle du premier plan.
    async Task<bool> Replay(Note note)
    {
        if (!IsDiscord(note.AppId)) return false;
        try
        {
            // Hors du fil de l'interface : si Discord est fermé, Windows le relance et l'appel peut durer.
            if (!await Task.Run(() => ToastClick.Send(note.AppId, note.Tag))) return false;
            await Task.Delay(1000);
            return note.FromProcess(ForegroundProcess());
        }
        catch (Exception ex) { Log(ex); return false; } // activateur absent : le lien ouvre au moins Discord
    }

    // Sans salon connu (Discord non autorisé, ou connexion locale tombée), on ouvre simplement Discord.
    string LinkFor(Note note)
    {
        if (!IsDiscord(note.AppId)) return $@"shell:AppsFolder\{note.AppId}";
        return channelLinks.TryGetValue(note.Title, out var known) ? known : "discord://-/";
    }
}
