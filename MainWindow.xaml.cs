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
    public string AppInitial => StringInfo.GetNextTextElement(AppName ?? "").ToUpperInvariant();
    public ImageSource Avatar { get; init; }
    public string Tag { get; init; } // étiquette Windows : Discord retrouve sa notification avec, voir ToastClick
    public string AppId { get; init; } = ""; // vide : message de l'île elle-même
    public string AppName { get; init; } = "IslandBar Lite";
    public int Count { get; init; } = 1; // messages regroupés sur cette ligne
    public Action Open { get; init; } // action associée à une bulle locale
    public uint[] Ids { get; init; } = []; // notifications Windows regroupées sur cette ligne, voir Dismiss
    public Release Update { get; init; }
    public bool External => AppId != "" || Private;
    public bool Private { get; init; }
    public string Stamp => $"{AppName} · {When:HH:mm}";
    public string Label => Count > 1 ? $"{Title} ({Count})" : Title;

    // Même appli et même titre : même personne, au même endroit. Les messages de l'île restent séparés.
    public bool SameChat(Note other) => AppId != "" && AppId == other.AppId && Title == other.Title;

    public static Note From(IReadOnlyList<string> texts, DateTime when, string app = "Discord") =>
        new(texts.Count == 0 ? app : texts[0] ?? app, string.Join(" ", texts.Skip(1)).ReplaceLineEndings(" "), when) { AppName = app };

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

public sealed partial class MainWindow : Window, IDisposable
{
    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint vk);
    [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point position);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("shell32")] static extern int SHQueryUserNotificationState(out int state);

    const int WM_HOTKEY = 0x312, GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    const int WM_SETTINGCHANGE = 0x001A, SPI_SETWORKAREA = 0x002F;
    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000, MAPVK_VSC_TO_VK = 1;
    const uint ScanCodeSquare = 0x29; // la touche à gauche de "1" : ² en AZERTY, quelle que soit la disposition
    const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

    const double ToastSeconds = 5, MaxNotes = 30, VolumeStep = .05, BarFps = 15;
    const double HoldMs = 250, BarEdge = 20, HomeSnap = 60; // BarEdge : du bord de la fenêtre au milieu de la barre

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
    readonly DispatcherTimer wave, hold, memoSave;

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
    bool dragged, headerPressed;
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
        // Une ligne du lecteur ou un menu peut finir sa mise en page après la mesure d'Apply.
        Expanded.SizeChanged += (_, e) =>
        {
            if (expanded && e.HeightChanged && Math.Abs(e.NewSize.Height - goal[1]) > .5) Apply();
        };
        // Posé à la main : un pinceau placé dans les ressources est gelé par WPF, et celui-ci s'anime.
        ShowPlayIcon(false);
        InitDepth();
        ProgressFill.Fill = accent;
        ProgressTrack.IsVisibleChanged += (_, _) =>
        {
            if (ProgressTrack.IsVisible) ShowProgress();
            else { CancelSeek(); StopProgress(); }
        };
        captureFocus.Tick += CaptureFocusTick;
        Activated += (_, _) => StopCaptureFocus();
        foreach (System.Windows.Shapes.Shape bar in Bars.Children) bar.Fill = accent;
        barScales = Bars.Children.Cast<UIElement>().Select(bar => (ScaleTransform)(bar.RenderTransform = new ScaleTransform(1, .35))).ToArray();
        wave = new DispatcherTimer(TimeSpan.FromSeconds(1.0 / BarFps), DispatcherPriority.Render, (_, _) => Wave(), Dispatcher) { IsEnabled = false };
        hold = new DispatcherTimer(TimeSpan.FromMilliseconds(HoldMs), DispatcherPriority.Input, (_, _) => Lift(), Dispatcher) { IsEnabled = false };
        memoSave = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => SaveMemo(), Dispatcher) { IsEnabled = false };
        if (Enabled(nameof(MemoTab))) LoadMemo();
        if (Enabled(nameof(ShelfTab))) LoadShelf();
        page = LiteMusic;
        shotDelay.Tick += ReloadShots;
        UpdateModules();
        BuildProfiles();
        Studio();
        Paint();
        NoAlerts.Text=Strings.T("Tout est à jour","You're all caught up");
        LocationChanged+=(_,_)=>Glass();
        shown = Compact;
        NoteList.ItemsSource = notes;
        MiniArt.Fill = BigArt.Fill = NoArt;
        Center();
        if (Trial.Test) Left=Top=-18000;
        Pill.MouseWheel+=(_,e)=>
        {
            if (expanded || toast!=null || !HasPlayer || e.Delta==0) return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                if (e.Delta>0) Next(null,null); else Prev(null,null);
            }
            else { RefreshVolume(); SetVolume(VolumeLevel.Level+Math.Sign(e.Delta)*VolumeStep); }
            e.Handled=true;
        };
        Pill.MouseDown+=(_,e)=>
        {
            if (expanded || toast!=null || e.ChangedButton!=MouseButton.Middle) return;
            PlayPause(null,null); e.Handled=true;
        };
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
        Loaded += OnLoaded;
    }

    void DisplayChanged(object sender, EventArgs e) => Dispatcher.BeginInvoke(WorkAreaChanged);

    Monitor Chosen(List<Monitor> monitors) => monitors.Find(m => m.Device == settings.Screen) ?? monitors.Find(m => m.Primary);

    static double Scale(List<Monitor> monitors) => monitors.Find(m => m.Primary).Width / SystemParameters.PrimaryScreenWidth;

    double panelHeight;

    void Center()
    {
        var monitors = Monitors.All();
        var scale = Scale(monitors);
        var screen = Chosen(monitors);
        panelHeight = Math.Min(Height, (screen.Bottom - screen.Top) / scale) - 16;
        LiteGamesTab.MaxHeight = Math.Clamp(panelHeight - 78, 140, 540);
        SettingsScroll.MaxHeight=Math.Clamp((screen.Bottom-screen.Top)/scale-158,250,Math.Min(650,Height-64));
        FilePanel.MaxHeight = Math.Clamp((screen.Bottom - screen.Top) / scale - 106, 170, 384);
        MemoBox.Height = Math.Clamp(FilePanel.MaxHeight - 60, 110, 280);
        var up = false;
        docked = settings.Side != Side.None && settings.Bar != null;
        if (docked) (Left, Top, anchor, room) = Monitors.Docked(screen, settings.Bar.Value.Y, new(Width, Height), settings.Side == Side.Right, scale);
        else
        {
            (Left, Top) = Monitors.Place(screen, Width, scale);
            if (settings.Bar is { } bar) (Left, Top, up) = Monitors.Moved(screen, bar, new(Width, Height), BarEdge, scale);
            else if (Trial.Preview) Left = Math.Max(screen.Left / scale, (screen.Left + screen.Width) / scale - Width - 12);
        }
        Orient(docked && !settings.FlatOnSide);
        Pill.HorizontalAlignment = !docked ? HorizontalAlignment.Center : settings.Side == Side.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Pill.VerticalAlignment = up ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        if (docked) PlacePill();
        else Pill.Margin = new Thickness(0, up ? 0 : 6, 0, up ? 6 : 0);
        if (expanded) Dispatcher.BeginInvoke(PositionDepth, DispatcherPriority.Loaded);
        RefreshMirrors();
        if (IsLoaded) Apply(); // couchée ou debout : la barre minimale change de forme
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, GetWindowLongPtrW(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        HwndSource.FromHwnd(hwnd).AddHook(WndProc);
        if (Bind(settings.Mods,ActiveKey)) return;
        foreach (uint vk in new uint[]{ defaultKey, 0x49, 0x7A })
        {
            if (!Bind(3,vk)) continue;
            (settings.Mods,settings.Shortcut) = (3,vk);
            Studio();
            MessageBox.Show(Strings.T("Raccourci indisponible. Nouveau raccourci  ","Shortcut unavailable. New shortcut  ")+ShortcutName(),"IslandBar");
            return;
        }
        MessageBox.Show(Strings.HotkeyTaken, "IslandBar");
        Environment.Exit(1); // pas de fermeture normale : l'île déjà lancée garde les bannières coupées, voir OnClosed
    }

    async Task StartNotifications()
    {
        firstNotificationPoll = true;
        Empty.Text = "";
        await Safe(async () =>
        {
            var windows = UserNotificationListener.Current;
            var access = Trial.Preview ? windows.GetAccessStatus() : await windows.RequestAccessAsync();
            if (access == UserNotificationListenerAccessStatus.Allowed) listener = windows;
        });
        if (shuttingDown) return;
        if (listener != null)
        {
            try
            {
                // Réglages illisibles : couper sans pouvoir l'enregistrer, c'est perdre ces bannières après un arrêt brutal.
                if (!settings.Unreadable) settings.SetBanners(show: false); // l'île prend le relais tant qu'elle tourne, voir Quit
            }
            catch (Exception ex) { Log(ex); } // registre ou réglages inaccessibles : Windows garde ses bannières, l'île écoute quand même
        }
        else AccessLost();
    }

    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        VersionText.Text = AppVersion;
        Tag = settings.LiteHideAlerts ? "Masked" : null;
        if (Trial.Test) { await Bench(); return; }
        if (Trial.Preview)
        {
            Title = "IslandBar Lite (Test)";
            UpdateLabel.Text = Strings.T("Version de test locale", "Local test build");
            UpdateButton.IsEnabled = false;
        }
        Trial.Listen(this);
        RefreshMirrors();
        try { Trial.StartGuard(); } catch(Exception ex) { Log(ex); }
        await StartNotifications();
        if (shuttingDown) return;
        if (!Trial.Preview) _ = new DiscordRpc((title, link) => channelLinks[title] = link, Log).Run();
        Poll();
        // shortcut: polling 1 s au lieu des events, une seule boucle pour tout ; passer aux events si l'app est packagée MSIX
        new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Poll(), Dispatcher).Start();

        if (!Trial.Preview)
        {
            try { ReportUpdate(Updater.TakePending()); }
            catch (Exception ex) { Log(ex); }
            _ = Safe(CheckUpdates);
        }
        if (Trial.Preview && !Environment.GetCommandLineArgs().Contains("--background")) OpenPreview();
        _ = Safe(() => ScriptNotes.Listen((text, icon) =>
        {
            Show(new Note("IslandBar Lite", text, DateTime.Now) { Private = true, Avatar = LoadImage(Avatars.Local(icon)) ?? Logo });
            Apply();
        }, Log));
        Sensors.Watch(
            (microphone, camera) => Dispatcher.BeginInvoke(() => ShowSensors(microphone, camera)),
            ex => Dispatcher.BeginInvoke(() => Log(ex)));
    }

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // Explorer peut aussi changer la zone utile depuis les paramètres de Windows.
        // Attendre la fin du message pour ne pas rappeler le shell pendant la modification.
        if (msg == WM_SETTINGCHANGE && wParam == SPI_SETWORKAREA && !Trial.Test)
            Dispatcher.BeginInvoke(WorkAreaChanged);
        if (msg == 0x0084 && OutsidePill(lParam)) // WM_NCHITTEST : l'ombre laisse passer la souris
        {
            handled = true;
            return -1;
        }
        if (msg != WM_HOTKEY) return 0;
        if (expanded) Collapse(restoreFocus: true);
        else
        {
            if (PointerFree() && GetCursorPos(out var start)) pointerOnOpen = start;
            Expand();
            if (!springing) Dispatcher.BeginInvoke(MovePointerToPanel, DispatcherPriority.Loaded);
        }
        handled = true;
        return 0;
    }

    void WorkAreaChanged()
    {
        if (shuttingDown) return;
        if (!Pill.IsMouseCaptured) Center();
        if (SettingsMenu.IsVisible) RefreshTaskbar();
    }

    // --- Ouverture / fermeture ---

    System.Drawing.Point? pointerOnOpen;

    static bool PointerFree() => Mouse.Captured == null && Mouse.LeftButton == MouseButtonState.Released &&
        Mouse.RightButton == MouseButtonState.Released && Mouse.MiddleButton == MouseButtonState.Released;

    void MovePointerToPanel()
    {
        if (springing || pointerOnOpen is not { } start) return;
        pointerOnOpen = null;
        // Ne pas reprendre la souris si l'utilisateur l'a déjà déplacée pendant l'ouverture.
        if (!expanded || !IsVisible || shuttingDown || !PointerFree() ||
            !GetCursorPos(out var current)) return;
        const int tolerance = 5; // Petits mouvements involontaires, en pixels.
        if (Math.Abs(current.X - start.X) > tolerance || Math.Abs(current.Y - start.Y) > tolerance) return;
        var center = Pill.PointToScreen(new Point(Pill.ActualWidth / 2, Pill.ActualHeight / 2));
        SetCursorPos((int)Math.Round(center.X), (int)Math.Round(center.Y));
    }

    internal void OpenPreview()
    {
        if (!Trial.Preview || shuttingDown) return;
        if (!expanded) Expand();
        else Activate();
    }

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
        if (page == LiteGamesTab) ShowGameLibrary();
        if (page == ShelfTab) ShowShelf();
        if (page == MemoTab) MemoBox.Focus();
        Apply();
        MusicMoved(now: false);
        Poll(); // le temps du morceau n'est pas tenu à jour panneau fermé, voir ShowProgress
    }

    void Collapse(bool restoreFocus)
    {
        if (!expanded) return;
        CancelBulkClear();
        ClosePacks();
        expanded = false;
        pointerOnOpen = null;
        CancelSeek();
        StopProgress();
        StopCaptureFocus();
        if (memoSave.IsEnabled) SaveMemo();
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

    void OnDeactivated(object sender, EventArgs e)
    {
        if (CanTrackCaptureFocus()) CheckCaptureFocus(GetForegroundWindow(), Environment.TickCount64);
    }

    void PillHover(object sender, MouseEventArgs e)
    {
        steamHovered = Pill.IsMouseOver;
        Apply();
    }

    void PillRightClick(object sender, MouseButtonEventArgs e)
    {
        if (!expanded) Expand();
        if (!SettingsMenu.IsVisible) Unfold(SettingsMenu);
    }

    void PillClick(object sender, MouseButtonEventArgs e)
    {
        hold.Stop();
        if (notePressed) return; // une capture perdue ne doit pas ouvrir une autre bulle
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
        if (expanded)
        {
            if (headerPressed && OnHeaderBackground(e)) Collapse(restoreFocus: true);
            return;
        }
        if (toast == null)
        {
            Expand();
            return;
        }
        OpenNote(toast);
        toast = null;
        Apply();
    }

    bool OnHeaderBackground(MouseButtonEventArgs e) =>
        e.OriginalSource == Pill && e.GetPosition(LiteHeader.IsVisible ? LiteHeader : BigArt).Y <
            (LiteHeader.IsVisible ? LiteHeader.ActualHeight : BigArt.ActualHeight);

    // --- Déplacement : clic maintenu sur la barre, ou sur le fond du panneau ---

    void PillPress(object sender, MouseButtonEventArgs e)
    {
        notePressed = false;
        headerPressed = expanded && OnHeaderBackground(e);
        if (e.OriginalSource is Visual origin && MiniControls.IsAncestorOf(origin)) return;
        if (!expanded && toast != null && e.OriginalSource is Visual source && ToastView.IsAncestorOf(source)) return;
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
        FinishSnap();
        dragScreens = Monitors.All();
        dragged = false;
        Pill.Cursor = Cursors.SizeAll;
    }

    void PillDrag(object sender, MouseEventArgs e)
    {
        if (!Pill.IsMouseCaptured) return;
        var offset = e.GetPosition(this) - grip;
        if (!dragged && offset.Length < SystemParameters.MinimumHorizontalDragDistance) return; // la main qui tremble ne déplace rien
        dragged = true;
        Left += offset.X + MagneticPull(offset);
        Top += offset.Y;
    }

    void PillDropped(object sender, MouseEventArgs e)
    {
        if (e.OriginalSource != Pill) return; // un curseur ou un bouton qui rend la souris remonte aussi jusqu'ici
        Pill.Cursor = null;
        dragScreens = null;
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
        var before = Pill.PointToScreen(new Point(Pill.ActualWidth / 2, Pill.ActualHeight / 2));
        SaveSettings();
        Center();
        SnapToEdge(before);
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (!expanded) return;
        if (recording) { CaptureKey(e); return; }
        if (Keyboard.FocusedElement is Button focused && e.Key is Key.Enter or Key.Space
            && (focused == ClearButton || focused == ClearShelfButton
                || focused == ShotClearButton || focused == ShotFolderButton || focused == ShotSelectButton || focused == ShotAllButton
            ))
        {
            if (e.IsRepeat) e.Handled = true;
            return;
        }
        if (PackPanel.IsVisible)
        {
            if (e.Key==Key.Escape) { ReturnFromPack(); e.Handled=true; }
            return;
        }
        if (Keyboard.FocusedElement is Grid { DataContext: Shot shot } tile && ShotList.IsKeyboardFocusWithin)
        {
            if (e.Key is Key.Enter or Key.Space)
            {
                if (!e.IsRepeat) PickShot(shot, e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None
                    ? ModifierKeys.Control : Keyboard.Modifiers);
                e.Handled = true;
                return;
            }
            if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                var direction = e.Key switch
                {
                    Key.Left => FocusNavigationDirection.Left, Key.Right => FocusNavigationDirection.Right,
                    Key.Up => FocusNavigationDirection.Up, _ => FocusNavigationDirection.Down
                };
                if (tile.PredictFocus(direction) is UIElement next && ShotList.IsAncestorOf(next)) next.Focus();
                e.Handled = true;
                return;
            }
        }
        if (ShelfTab.IsVisible && !SettingsMenu.IsVisible)
        {
            if (e.Key == Key.Tab && (selectingShots || ShotList.IsKeyboardFocusWithin || ShotHeader.IsKeyboardFocusWithin)) return;
            if (HandleShotKey(e.Key, Keyboard.Modifiers)) { e.Handled = true; return; }
        }
        if (LiteGamesTab.IsVisible)
        {
            if (e.Key is Key.Enter or Key.Space && Keyboard.FocusedElement is Button button && LiteGamesTab.IsAncestorOf(button)) return;
            if (HandleGameKey(e)) { e.Handled = true; return; }
        }
        if (SteamRow.IsKeyboardFocused && e.Key is Key.Enter or Key.Space) return;
        if (Keyboard.FocusedElement is Slider && e.Key is Key.Left or Key.Right or Key.Up or Key.Down) return;
        if (Keyboard.FocusedElement is TextBox && e.Key is not (Key.Escape or Key.Tab)) return;
        if (PlayerDrawer.IsVisible && e.Key == Key.Escape)
        {
            PickPlayer(null, null);
            Focus();
            e.Handled = true;
            return;
        }
        if ((PlayerDrawer.IsKeyboardFocusWithin || QuietList.IsKeyboardFocusWithin) &&
            e.Key is Key.Up or Key.Down && Keyboard.FocusedElement is UIElement row)
        {
            row.MoveFocus(new TraversalRequest(e.Key == Key.Down ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous));
            e.Handled = true;
            return;
        }
        if ((SettingsMenu.IsVisible || PlayerPick.IsKeyboardFocused || PlayerDrawer.IsKeyboardFocusWithin || OutputMenu.IsKeyboardFocusWithin) &&
            Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase &&
            e.Key is Key.Space or Key.Enter) return;
        if (MixTab.IsVisible && e.Key is Key.Enter or Key.Delete) return;
        if (e.Key == Key.Tab && !SettingsMenu.IsVisible && !PlayerDrawer.IsVisible && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            NextLiteTab();
            e.Handled = true;
            return;
        }
        switch (CommandFor(e.Key))
        {
            case Key.Escape: Collapse(restoreFocus: true); break;
            case Key.Space: PlayPause(null, null); break;
            case Key.Left: Prev(null, null); break;
            case Key.Right: Next(null, null); break;
            case Key.Up: SetVolume(VolumeLevel.Level + VolumeStep); break;
            case Key.Down: SetVolume(VolumeLevel.Level - VolumeStep); break;
            case Key.S: OutputClick(null, null); break;
            case Key.P when PlayerPick.IsVisible: PickPlayer(null, null); break;
            case Key.Enter when NotesSection.IsVisible: OpenNote(notes.FirstOrDefault()); break; // réglages ouverts : la liste est cachée
            case Key.Delete when NotesSection.IsVisible: if (!e.IsRepeat) ClearNotes(null, null); break;
            default: return;
        }
        e.Handled = true;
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

    // Si la boucle WPF se termine avant la fermeture, passer quand même par OnClosed
    // pour libérer la surveillance des captures et rendre les notifications à Windows.
    public void Dispose()
    {
        if (!shuttingDown) Close();
    }

    // Sans île, Windows doit pouvoir afficher lui-même les notifications, sinon une alerte passerait inaperçue.
    // Ici plutôt que sur Quitter : Alt + F4 et la fermeture de session passent aussi par là.
    protected override void OnClosed(EventArgs e)
    {
        shuttingDown=true;
        ClosePacks();
        transferStop?.Cancel();
        LeaveGameLibrary();
        SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        wave.Stop();
        hold.Stop();
        CompositionTarget.Rendering -= Step;
        RemoveGlass();
        StopCaptureFocus();
        StopShelf();
        if (memoSave.IsEnabled) SaveMemo();
        base.OnClosed(e);
        if (Trial.Test) return;
        try { settings.SetBanners(show:true); Trial.CleanExit(); }
        catch (Exception ex) { Log(ex); }
    }

    void Quit(object sender, RoutedEventArgs e) => Close();

    // Les menus se déroulent dans l'île, qui s'agrandit avec eux ; un seul à la fois.
    void Unfold(FrameworkElement menu)
    {
        var open = menu?.Visibility == Visibility.Visible ? null : menu;
        var settingsOpen = open == SettingsMenu;
        if (settingsOpen) ClearTransitions();
        OutputMenu.Visibility = open == OutputMenu ? Visibility.Visible : Visibility.Collapsed;
        SettingsMenu.Visibility = settingsOpen ? Visibility.Visible : Visibility.Collapsed;
        recording=false;
        if (settingsOpen) { SettingsScroll.ScrollToTop(); ResetKeyLabels(); }
        ShowLitePage(settingsOpen);
        PlayerDrawer.Visibility = VisibleIf(open == PlayerDrawer);
        PlayerChevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open == PlayerDrawer ? 180 : 0, Motion(180)));
        if (open == PlayerDrawer)
        {
            ListPlayers();
            PlayerScroll.ScrollToTop();
            OpenFrom(PlayerDrawer, PlayerPick);
        }
        else PlayerList.ItemsSource = null;
        if (open == MixTab) OpenFrom(MixTab, MixButton);
        if (!settingsOpen) ModulesHeader.IsChecked = StudioHeader.IsChecked = QuietHeader.IsChecked = ScreenHeader.IsChecked = AppsHeader.IsChecked = false;
        MixTab.Visibility = VisibleIf(open == MixTab);
        GearButton.Background = settingsOpen ? GearOpen : Brushes.Transparent;
        OutputChevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open == OutputMenu ? 180 : 0, Motion(180)));
        if (open == OutputMenu)
        {
            FillOutputs();
            OpenFrom(OutputMenu, OutputRow);
        }
        if (settingsOpen) OpenFrom(SettingsScroll, GearButton);
        if (open == SettingsMenu) FillSettings();
        MixChevron.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open == MixTab ? 180 : 0, Motion(180)));
        if (open == MixTab) RefreshMixer();
        Apply();
    }

    // Un seul sous-menu ouvert à la fois : le panneau ne doit pas dépasser de la fenêtre.
    void SectionClick(object sender, RoutedEventArgs e)
    {
        ResetKeyLabels();
        foreach (var section in new[] { QuietHeader, ScreenHeader, AppsHeader, StudioHeader, ModulesHeader })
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

    // Le premier lancement qui marche ; l'île se ferme pour laisser la place à l'appli.
    bool Launch(params ProcessStartInfo[] tries)
    {
        Collapse(restoreFocus: false);
        ToastClick.AllowSetForegroundWindow(ToastClick.ASFW_ANY); // sinon l'appli s'ouvre derrière les autres fenêtres
        foreach (var start in tries)
        {
            try
            {
                Process.Start(start)?.Dispose();
                return true;
            }
            catch (Win32Exception ex) { Log(ex); }
        }
        return false;
    }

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
            new Choice(Strings.Off, !settings.Quiet && !settings.QuietFullscreen, () => SetQuiet()),
            new Choice(Strings.InFullScreen, settings.QuietFullscreen, () => SetQuiet(fullscreen: true)),
            new Choice(Strings.Always, settings.Quiet, () => SetQuiet(always: true)),
        };
        Tag = settings.LiteHideAlerts ? "Masked" : null;
        HideAlertsRow.Content = new Choice(Strings.T("Masquer les aperçus", "Hide notification previews"), settings.LiteHideAlerts, () =>
        {
            settings.LiteHideAlerts = !settings.LiteHideAlerts;
            ClearTransitions();
            SaveSettings();
            Apply();
        }, Strings.T("Garder le nom de l’application dans les alertes", "Keep the app name in notifications"));
        if (SettingsMenu.IsVisible) RefreshTaskbar();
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

    void RefreshTaskbar(bool? requested = null)
    {
        var autoHide = Taskbar.AutoHide(requested);
        TaskbarRow.IsEnabled = autoHide.HasValue && !Trial.Preview;
        var choice = TaskbarChoice(autoHide, requested, RefreshTaskbar);
        TaskbarRow.Content = Trial.Preview
            ? choice with { Hint = Strings.T("Ce réglage Windows est verrouillé pendant le test.", "This Windows setting is locked during testing.") }
            : choice;
    }

    internal static Choice TaskbarChoice(bool? autoHide, bool? requested, Action<bool?> apply)
    {
        if (!autoHide.HasValue)
            return new(Strings.HideTaskbar, false, () => { }, Strings.TaskbarUnavailable);
        var failed = requested.HasValue && requested != autoHide;
        return new(Strings.HideTaskbar, autoHide.Value, () => apply(!autoHide.Value),
            failed ? Strings.TaskbarFailed : Strings.TaskbarHint);
    }

    void ChooseApp(string id, bool show)
    {
        var old = settings.Apps[id];
        settings.Apps[id] = old with { Show = show };
        try
        {
            settings.Save();
            if (listener != null && !settings.Unreadable && !old.OffInWindows) Settings.SetBanner(id, !show);
        }
        catch (Exception ex)
        {
            settings.Apps[id] = old;
            Log(ex);
            try { settings.Save(); } catch (Exception error) { Log(error); }
        }
        FillSettings();
    }

    void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception ex) { Log(ex); }
        FillSettings();
    }

    void SetQuiet(bool always = false, bool fullscreen = false)
    {
        if (settings.Quiet == always && settings.QuietFullscreen == fullscreen) return;
        settings.Quiet = always;
        settings.QuietFullscreen = fullscreen;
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

    // --- Boucle de mise à jour ---

    async void Poll()
    {
        if (shuttingDown) return;
        if (polling) return;
        polling = true;
        try
        {
            UpdateMixer();
            CheckSteam();
            await Safe(PollMusic);
            if (!Trial.Test) await Safe(PollNotifications);
            if (expanded && !VolumeTrack.IsMouseCaptured) RefreshVolume();
            if (toast != null && DateTime.Now > toastUntil && !ReferenceEquals(noteSlide?.Note, toast)) toast = null;
            Apply();
            CheckMusicLayer();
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


    CancellationTokenSource transferStop;
    bool installing => transferStop != null;

    void ReportUpdate(string tag)
    {
        if (tag == null) return;
        bool missed = Updater.IsNewer(tag, Updater.Current);
        var text = missed ? Strings.T($"{tag} non installée", $"{tag} not installed")
            : Strings.T($"Version {AppVersion} installée", $"Version {AppVersion} installed");
        VersionText.Text = missed ? text : AppVersion;
        Show(new Note(text, missed ? Strings.T("Relance la recherche dans les réglages.", "Check again in settings.")
            : Strings.T("Mise à jour terminée.", "Update complete."), DateTime.Now) { Avatar = Logo }, localUpdate: true);
        Apply();
    }

    Release found; // version plus récente déjà trouvée : le bouton des réglages l'installe, voir UpdateClick

    Task<Release> updateCheck;
    Task<Release> LatestUpdate() => updateCheck is { IsCompleted: false } ? updateCheck : updateCheck = Updater.Check();

    async Task CheckUpdates()
    {
        while (!shuttingDown)
        {
            if (!installing) await Safe(async () =>
            {
                try { Offer(await LatestUpdate()); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or System.Text.Json.JsonException)
                {
                    if (!installing && !shuttingDown && found == null) VersionText.Text = Strings.CheckFailed;
                }
            });
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    // Effacée ou poussée hors de la liste par d'autres notifications, la proposition revient au relevé suivant.
    void Offer(Release release)
    {
        if (installing || shuttingDown) return;
        if (release == null)
        {
            if (found == null) return;
            found = null;
            foreach (var old in notes.Where(n => n.Update != null).ToArray()) notes.Remove(old);
            if (toast?.Update != null) toast = null;
            UpdateLabel.Text = Strings.CheckUpdates;
            VersionText.Text = Strings.UpToDate(AppVersion);
            Apply();
            return;
        }
        foreach (var old in notes.Where(n => n.Update != null && n.Update != release).ToArray()) notes.Remove(old);
        found = release;
        UpdateLabel.Text = Strings.InstallVersion(release.Tag.TrimStart('v'));
        VersionText.Text = AppVersion;
        if (notes.Any(n => n.Update == release)) return;
        Show(UpdateNote(release), localUpdate: true);
        Apply();
    }

    Note UpdateNote(Release release) =>
        new(Strings.VersionAvailable(release.Tag.TrimStart('v')), Strings.ClickToInstall, DateTime.Now) { Update = release, Avatar = Logo };

    // Bouton des réglages : cherche tout de suite, sans attendre le relevé des 6 heures. Une version trouvée s'installe
    // au clic suivant, comme depuis sa notification.
    async void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (installing)
        {
            transferStop.Cancel();
            return;
        }
        if (found != null)
        {
            InstallUpdate(notes.FirstOrDefault(n => n.Update == found) ?? UpdateNote(found));
            return;
        }
        var button = (Button)sender;
        button.IsEnabled = false; // un seul relevé à la fois
        VersionText.Text = Strings.Checking;
        try
        {
            var release = await LatestUpdate();
            if (installing || shuttingDown) return;
            if (release == null)
            {
                UpdateLabel.Text = Strings.CheckUpdates;
                VersionText.Text = Strings.UpToDate(AppVersion);
            }
            Offer(release);
        }
        catch (Exception ex) // hors ligne compris : rien n'a pu être vérifié. async void : une erreur ici fermerait l'île
        {
            Log(ex);
            if (!installing) VersionText.Text = Strings.CheckFailed;
        }
        finally { button.IsEnabled = true; }
    }

    async void InstallUpdate(Note note)
    {
        if (installing || shuttingDown || found == null || note.Update != found) return;
        using var stop = new CancellationTokenSource();
        transferStop = stop;
        notes.Remove(note);
        UpdateButton.IsEnabled = true;
        UpdateLabel.Text = Strings.T("Annuler le téléchargement", "Cancel download");
        VersionText.Text = "…";
        Flash(Strings.Downloading, ToastSeconds);
        var progress = new Progress<Updater.Transfer>(value =>
        {
            if (transferStop != stop || stop.IsCancellationRequested) return;
            VersionText.Text = value.Total is long total
                ? $"{100 * value.Bytes / total} %"
                : $"{value.Bytes / 1048576d:F1} " + Strings.T("Mo", "MB");
        });
        try
        {
            await Updater.Install(note.Update, stop.Token, progress);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            if (shuttingDown) return;
            UpdateLabel.Text = Strings.InstallVersion(found.Tag.TrimStart('v'));
            VersionText.Text = Strings.T("Annulé", "Cancelled");
            Flash(Strings.T("Téléchargement annulé", "Download cancelled"), ToastSeconds);
        }
        catch (Exception ex)
        {
            Log(ex);
            if (shuttingDown) return;
            found = null; // Relire la publication et son empreinte en cas de remplacement du fichier.
            UpdateLabel.Text = Strings.T("Réessayer", "Retry");
            VersionText.Text = Strings.UpdateFailed;
            Flash(Strings.UpdateFailed, ToastSeconds);
        }
        finally { transferStop = null; }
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

    static RenderTargetBitmap RoundLogo()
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

    Button pendingBulkButton;
    object pendingBulkItems;
    object pendingBulkLabel;
    long bulkDeadline;

    void CancelBulkClear()
    {
        if (pendingBulkButton == null) return;
        pendingBulkButton.Content = pendingBulkLabel;
        pendingBulkLabel = null;
        pendingBulkButton.IsVisibleChanged -= BulkVisibilityChanged;
        pendingBulkButton = null;
        pendingBulkItems = null;
    }

    void BulkVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue) CancelBulkClear();
    }

    // Une arrivée ou un regroupement change la liste et invalide le premier appui.
    bool ConfirmBulkClear<T>(Button button, T[] items)
    {
        bool confirmed = pendingBulkButton == button && Environment.TickCount64 < bulkDeadline &&
            pendingBulkItems is T[] previous && previous.SequenceEqual(items);
        CancelBulkClear();
        if (items.Length == 0) return false;
        if (confirmed) return true;
        pendingBulkButton = button;
        pendingBulkLabel = button.Content;
        pendingBulkItems = items;
        bulkDeadline = Environment.TickCount64 + 4000;
        button.Content = Strings.T($"Confirmer ({items.Length})", $"Confirm ({items.Length})");
        button.IsVisibleChanged += BulkVisibilityChanged;
        _ = ExpireBulkClear(items);
        return false;
    }

    async Task ExpireBulkClear(object items)
    {
        await Task.Delay(4000);
        if (ReferenceEquals(pendingBulkItems, items)) CancelBulkClear();
    }

    void ClearNotes(object sender, RoutedEventArgs e)
    {
        var items = notes.ToArray();
        if (!ConfirmBulkClear(ClearButton, items)) return;
        foreach (var note in items) Dismiss(note, all: true);
        Apply();
    }

    async void OpenNote(Note note)
    {
        if (note == null) return; // liste vide, ou clic entre deux lignes
        Collapse(restoreFocus: false);
        if (note.Open != null) { note.Open(); return; }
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
