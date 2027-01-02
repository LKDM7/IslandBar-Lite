using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IslandBar;

public partial class MainWindow
{
    // Mesure locale hors écran sans lecture de messages, de comptes ou de documents.
    async Task Bench()
    {
        var path = Path.Combine(AppContext.BaseDirectory, Environment.GetCommandLineArgs().Contains("--screens") ? "ui.log" : "bench.log");
        File.WriteAllText(path, "IslandBar\n");
        try
        {
            Left = Top = -18000;
            firstNotificationPoll = false;
            void Write(string line) => File.AppendAllText(path, line + "\n");
            async Task Snapshot(string name, int delay = 750, bool? hover = null)
            {
                UpdateLayout();
                LayoutPill(hover ?? Pill.IsMouseOver);
                await Task.Delay(delay);
                UpdateLayout();
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(Pill.Width * 1.5), (int)Math.Ceiling(Pill.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
                var visual = new DrawingVisual();
                using (var d = visual.RenderOpen()) d.DrawRectangle(new VisualBrush(Pill), null, new Rect(0, 0, Pill.Width, Pill.Height));
                bmp.Render(visual);
                using var output = File.Create(Path.Combine(AppContext.BaseDirectory, name + ".png"));
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                encoder.Save(output);
            }
            async Task Measure(string label, int seconds)
            {
                await Task.Delay(1500);
                using var proc = Process.GetCurrentProcess();
                var initial = proc.TotalProcessorTime;
                long bytes = GC.GetTotalAllocatedBytes();
                var watch = Stopwatch.StartNew();
                await Task.Delay(seconds * 1000);
                proc.Refresh();
                var cpu = 100 * (proc.TotalProcessorTime - initial).TotalSeconds / watch.Elapsed.TotalSeconds;
                Write($"{label} {watch.Elapsed.TotalSeconds:F1}s / cpu {cpu / Environment.ProcessorCount:F3}% ({cpu:F2}% core) / ws {proc.WorkingSet64 / 1048576:F1} MiB / private {proc.PrivateMemorySize64 / 1048576:F1} MiB / alloc {(GC.GetTotalAllocatedBytes() - bytes) / 1024.0 / watch.Elapsed.TotalSeconds:F0} KiB/s / handles {proc.HandleCount}");
            }
            Apply();
            var timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Poll(), Dispatcher);
            timer.Start();
            Sensors.Watch((m, c) => Dispatcher.BeginInvoke(() => ShowSensors(m, c)), ex => Dispatcher.BeginInvoke(() => Log(ex)));
            if (!Environment.GetCommandLineArgs().Contains("--screens"))
            {
                await Task.Delay(5000);
                await Measure("cold", 12);
            }
            timer.Stop();
            playing = false;
            ShowPlayIcon(false);
            TrackTitle.Text = Strings.NothingPlaying;
            TrackArtist.Text = "";
            MiniArt.Fill = BigArt.Fill = NoArt;
            SetAccent(NoArt);
            TimeRow.Visibility = Visibility.Collapsed;
            expanded = true;
            if (Environment.GetCommandLineArgs().Contains("--shot-selection-test"))
            {
                if (!Trial.Test) throw new InvalidOperationException();
                var folder = ShotFolder();
                Directory.CreateDirectory(folder);
                var demos = Directory.GetFiles(Path.Combine(Environment.CurrentDirectory, "assets", "demo"), "*.png").Order().Take(6).ToArray();
                foreach (var demo in demos) File.Copy(demo, Path.Combine(folder, Path.GetFileName(demo)));
                ShowTab(ShelfTab);
                RefreshShots();
                for (int i = 0; i < 80 && ShotList.Items.Count != 6; i++) await Task.Delay(60);
                var shots = VisibleShots();
                if (shots.Length != 6 || !ShotSelectButton.IsVisible) throw new Exception("Missing screenshots");
                await Snapshot("shot-start", 400);
                ToggleShotSelection(null, null);
                if (ShotClearButton.IsEnabled) throw new Exception("Empty selection");
                PickShot(shots[0], ModifierKeys.None);
                PickShot(shots[2], ModifierKeys.None);
                var tile = new Grid { DataContext = shots[2] };
                string[] paths = [shots[0].Path, shots[2].Path];
                if (!ShelfPayload(tile, ModifierKeys.None).SequenceEqual(paths) ||
                    !ShelfPayload(tile, ModifierKeys.Shift).SequenceEqual(shots.Select(s => s.Path)) ||
                    !ShelfPayload(new Grid { DataContext = shots[1] }, ModifierKeys.None).SequenceEqual([shots[1].Path]))
                    throw new Exception("Screenshot drag");
                await Snapshot("shot-selected", 220);
                var first = (ContentPresenter)ShotList.ItemContainerGenerator.ContainerFromIndex(0);
                var firstTile = (Grid)VisualTreeHelper.GetChild(first, 0);
                if (firstTile.PredictFocus(FocusNavigationDirection.Right) is not Grid { DataContext: Shot right } ||
                    right != shots[1] || firstTile.PredictFocus(FocusNavigationDirection.Down) is not Grid { DataContext: Shot below } ||
                    below != shots[3]) throw new Exception("Screenshot keyboard navigation");
                ShotClear(null, null);
                if (pendingClear == null || !pendingClear.SequenceEqual(paths)) throw new Exception("Wrong deletion list");
                await Snapshot("shot-confirm", 220);
                if (ShotFolderButton.IsVisible || !HandleShotKey(Key.Escape, ModifierKeys.None) ||
                    pendingClear != null || !shotSelection.SetEquals(paths)) throw new Exception("Cancel deletion");
                ShotClear(null, null);
                PickShot(shots[4], ModifierKeys.Shift);
                if (pendingClear != null || !shotSelection.SetEquals(shots.Skip(2).Take(3).Select(s => s.Path)))
                    throw new Exception("Range or stale confirmation");
                RefreshShots();
                for (int i = 0; i < 80 && ReferenceEquals(shots[0], ShotList.Items[0]); i++) await Task.Delay(60);
                if (ReferenceEquals(shots[0], ShotList.Items[0]) || VisibleShots().Count(s => s.Selected) != 3 ||
                    !HandleShotKey(Key.A, ModifierKeys.Control) || shotSelection.Count != 6 ||
                    !HandleShotKey(Key.Escape, ModifierKeys.None) || selectingShots || shotSelection.Count > 0)
                    throw new Exception("Refresh or shortcuts");
                PickShot(VisibleShots()[2], ModifierKeys.Control);
                ShotClear(null, null);
                Unfold(SettingsMenu);
                if (pendingClear != null || selectingShots || !shots.All(s => File.Exists(s.Path)))
                    throw new Exception("Selection left open");
                Write("Screenshot selection OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--patch-test"))
            {
                settings.Quiet = settings.QuietFullscreen = false;
                settings.Motion = 0;
                Unfold(null);
                notes.Clear();
                var fake = new Note("Secret title", "Secret body", DateTime.Now) { AppId = "audit.fake", AppName = "Audit" };
                settings.LiteHideAlerts = true;
                FillSettings();
                Show(fake);
                Apply();
                await Snapshot("patch-mask", 350);
                IEnumerable<string> VisibleText(DependencyObject root)
                {
                    if (root is TextBlock { IsVisible: true } block) yield return block.Text;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                        foreach (var t in VisibleText(VisualTreeHelper.GetChild(root, i))) yield return t;
                }
                var text = VisibleText(NoteList).ToArray();
                if (!text.Contains(Strings.HiddenPreview) || text.Any(t => t.Contains("Secret")))
                    throw new Exception("Preview visible or absent");
                ClearNotes(null, null);
                if (notes.Count != 1) throw new Exception("First press");
                Show(new Note("IslandBar", "Test", DateTime.Now));
                Apply();
                ClearNotes(null, null);
                if (notes.Count != 2) throw new Exception("List changed");
                await Snapshot("patch-confirm", 350);
                ClearNotes(null, null);
                if (notes.Count != 0 || ClearButton.Visibility != Visibility.Collapsed) throw new Exception("Clear");
                Unfold(SettingsMenu);
                await Snapshot("patch-settings", 350);
                Write("Patch OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--equalizer-test"))
            {
                settings.Motion = 1;
                settings.Tiny = false;
                expanded = false;
                playing = true;
                MiniTitle.Text = "Audit";
                LayoutPill(false);
                await Task.Delay(500);
                if (!wave.IsEnabled && Fullscreen && Bars.IsVisible && Pace > 0)
                {
                    Write("Fullscreen detected, forcing the timer for this benchmark");
                    wave.Start();
                }
                await Task.Delay(500);
                if (!wave.IsEnabled || lastBarTick == 0) throw new Exception("Equalizer inactive");
                await Measure("equalizer", 8);
                wave.Stop();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--packs-test"))
            {
                string source=Path.Combine(Environment.GetEnvironmentVariable("ISLANDBAR_GAMES_DIR")??"test-games","packs");
                var tmp=Directory.CreateTempSubdirectory("IslandBar-packs-");
                bool offline=false;
                packStore=new GameStore(tmp.FullName,(path,token)=>offline ? throw new IOException("offline") :
                    File.ReadAllBytesAsync(Path.Combine(source,path),token),true);
                gameStore=new GameStore(tmp.FullName,(_,_)=>throw new IOException("offline"));
                ShowTab(LiteGamesTab);
                ShowPacks(GamesPanel);
                async Task WaitPacks()
                {
                    for(int i=0;i<100 && packRequest!=null;i++) await Task.Delay(50);
                    if (packRequest!=null) throw new TimeoutException("Packs");
                }
                await WaitPacks();
                if (packOffers.Length<2) throw new InvalidOperationException("No catalog");
                await Snapshot("packs-open",320);
                foreach(var offer in packOffers) await RefreshPacks(offer);
                offline=true;
                await RefreshPacks();
                if (installedPacks.Count!=packOffers.Length) throw new InvalidOperationException("Offline packs");
                await Snapshot("packs-installed",320);
                var savedOffers = packOffers;
                packOffers = packOffers.Select(o => o with { Version = o.Version + 1 }).ToArray();
                ListPacks();
                await Snapshot("packs-update", 320);
                var rows = (StackPanel)PackPanel.Children.OfType<ScrollViewer>().Single().Content;
                if (rows.Children.OfType<DockPanel>().Any(row => row.Children.OfType<Button>().Count() != 3))
                    throw new Exception("Update, remove and play");
                packOffers = savedOffers;
                ListPacks();
                foreach (var (offer,pack) in installedPacks.Values)
                {
                    // En test seulement, le document simule les commandes dans son propre cadre.
                    var test=pack.Html;
                    if (offer.Id is "plinko" or "slots")
                        test+="""
                            <script>
                            (async()=>{
                              const initial=document.querySelector('#balance').textContent;
                              window.reduceMotion=true;
                              document.querySelector('#launch').click();
                              if (typeof balls!=='undefined') {
                                window.dispatchEvent(new KeyboardEvent('keydown',{code:'Space',repeat:true}));
                                if (balls.length!==2) throw Error('Repeat');
                              }
                              await new Promise(resolve=>setTimeout(resolve,300));
                              if (!document.querySelector('#result').textContent || document.querySelector('#launch').disabled ||
                                  !initial) throw Error('Controls');
                              parent.postMessage('verified','*');
                            })();
                            </script>
                            """;
                    await LaunchPack(offer,pack with { Html=test });
                    if (packView==null) throw new InvalidOperationException("WebView2");
                    await Task.Delay(1200);
                    await using var png=File.Create(Path.Combine(AppContext.BaseDirectory,"pack-"+offer.Id+".png"));
                    await packView.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,png);
                    Write($"Pack {offer.Id} {png.Length}");
                    if (png.Length<3000) throw new InvalidOperationException("Blank game");
                    if (offer.Id is "slots" or "plinko" && packView.CoreWebView2.DocumentTitle!="verified")
                        throw new InvalidOperationException("Pack controls "+offer.Id);
                    ReturnFromPack();
                }
                ClosePacks();
                if (packRequest!=null || packView!=null) throw new InvalidOperationException("Pack cleanup");
                tmp.Delete(true);
                Write("Packs OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--media-hover-test"))
            {
                settings.Tiny = false;
                settings.MediaOnHover = true;
                Studio();
                Unfold(SettingsMenu);
                StudioHeader.IsChecked = true;
                await Snapshot("hover-setting", 500);
                var option = StudioPanel.Children.OfType<System.Windows.Controls.ContentControl>()
                    .Single(c => c.Content is Choice choice && choice.Name == Strings.MediaOnHover);
                ((Choice)option.Content).Pick();
                if (settings.MediaOnHover) throw new InvalidOperationException("Disable hover");
                ((Choice)option.Content).Pick();
                Unfold(null);
                expanded = false;
                MiniTitle.Text = "Nightfall";
                SetPlayState(true, false, true);
                await Snapshot("hover-idle", 520, false);
                if (MiniControls.IsVisible || !Bars.IsVisible) throw new InvalidOperationException("Idle");
                await Snapshot("hover-playing", 520, true);
                if (!MiniControls.IsVisible || Bars.IsVisible || MiniPlayIcon.Data == null ||
                    !Equals(MiniPlay.ToolTip, "Pause")) throw new InvalidOperationException("Hover");
                void CheckMediaButtons()
                {
                    double last = -1;
                    foreach (var button in new[] { MiniPrev, MiniPlay, MiniNext })
                    {
                        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), Pill);
                        var hit = Pill.InputHitTest(center) as DependencyObject;
                        var position = upright ? center.Y : center.X;
                        if (!button.IsHitTestVisible || position <= last || hit == null || hit != button && !button.IsAncestorOf(hit))
                            throw new InvalidOperationException("Hit test " + button.Name);
                        last = position;
                    }
                }
                CheckMediaButtons();
                SetPlayState(false, true, false);
                await Snapshot("hover-resume", 400, true);
                CheckMediaButtons();
                if (hidden || !MiniControls.IsVisible || !Equals(MiniPlay.ToolTip, Strings.ResumeMusic))
                    throw new InvalidOperationException("Resume");
                await Snapshot("hover-paused", 360, false);
                if (hidden || MiniControls.IsVisible || !MiniCover.IsVisible || Bars.IsVisible)
                    throw new InvalidOperationException("Paused, mouse outside");
                SetPlayState(true, false, false);
                settings.Tiny = true;
                await Snapshot("hover-tiny", 450, true);
                CheckMediaButtons();
                settings.Motion = 0;
                Orient(true);
                await Snapshot("hover-side", 350, true);
                CheckMediaButtons();
                if (MiniControls.ActualHeight < 84 || MiniControls.ActualWidth > 30 || Pill.Height < 112)
                    throw new InvalidOperationException("Side controls");
                Orient(false);
                settings.MediaOnHover = false;
                LayoutPill(true);
                if (MiniControls.IsVisible || !Bars.IsVisible) throw new InvalidOperationException("Disabled");
                settings.MediaOnHover = true;
                toast = new Note("IslandBar", "Test", DateTime.Now);
                LayoutPill(true);
                if (MiniControls.IsVisible) throw new InvalidOperationException("Notification");
                toast = null;
                expanded = true;
                LayoutPill(true);
                if (MiniControls.IsVisible) throw new InvalidOperationException("Expanded");
                expanded = false;
                SetPlayState(false, true, true);
                LayoutPill(true);
                if (MiniControls.IsVisible || MiniCover.IsVisible) throw new InvalidOperationException("Different player");
                Write("Media hover OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--update-test"))
            {
                expanded = false;
                firstNotificationPoll = true;
                settings.Quiet = settings.QuietFullscreen = false;
                var simulated = new Release("v2.0.0", "https://example.invalid/", "");
                Offer(simulated);
                Offer(simulated);
                if (toast?.Update != simulated || notes.Count(n => n.Update == simulated) != 1)
                    throw new InvalidOperationException("Alerte au lancement");
                await Snapshot("lite-update");
                Offer(null);
                if (found != null || notes.Count != 0 || toast?.Update != null) throw new Exception("Withdrawn release");
                notes.Clear();
                ReportUpdate("v999.0.0");
                if (notes.Count != 1 || !notes[0].Title.Contains("v999.0.0")) throw new Exception("Retry");
                ReportUpdate("v1.0.0");
                if (notes.Count != 2 || !notes[0].Title.Contains(AppVersion)) throw new Exception("Success");
                Write("Update OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--steam-motion-test"))
            {
                settings.Tiny = settings.Quiet = settings.QuietFullscreen = false;
                settings.Motion = 1;
                expanded = false;
                var game = new SteamDownloads.Transfer(42, "Nightfall · Beyond the Northern Frontier", false, 3750000000, 10000000000, 11500000);
                PresentSteam(new(game, []));
                await Snapshot("steam-start", 380);
                if (SteamHover.IsVisible || SteamTitleClip.ActualWidth > 130) throw new InvalidOperationException("Initial layout");
                steamHovered = true;
                await Snapshot("steam-over", 420);
                if (!SteamHover.IsVisible || !SteamHover.Text.Contains('≈') || Pill.Width > Width - 10)
                    throw new InvalidOperationException("Steam hover");
                PresentSteam(new(game with { Done = 4100000000 }, []));
                await Snapshot("steam-scroll", 1150);
                if (Pace > 0 && SteamTitle.RenderTransform is not TranslateTransform { X: < -1 })
                    throw new InvalidOperationException("Steam title did not scroll");
                playing = true;
                MiniTitle.Text = "Music with a particularly long track name";
                await Snapshot("steam-busy", 400);
                if (!SteamHover.IsVisible || Pill.Width > Width - 10) throw new InvalidOperationException("Steam and music");
                playing = false;
                expanded = true;
                await Snapshot("steam-long-row", 500);
                if (SteamHover.IsVisible || !SteamRow.IsVisible) throw new InvalidOperationException("Open panel");
                expanded = false;
                steamHovered = false;
                PresentSteam(new(game with { Installing = true, Done = 96, Total = 100, Rate = 0 }, []));
                await Snapshot("steam-installing", 450);
                if (SteamHover.Text.Length != 0) throw new InvalidOperationException("Stale download speed");
                var completing = AcceptSteam(new(null, [game.Name]), steamReader);
                await Snapshot("steam-fold", 215);
                await Snapshot("steam-done", 300);
                if (SteamCheck.Visibility != Visibility.Visible || SteamTrack.IsVisible || SteamPercent.Text != Strings.Percent(100))
                    throw new InvalidOperationException("Steam check");
                await completing;
                await Snapshot("steam-notice", 400);
                if (SteamCheck.IsVisible || toast?.Title != game.Name || notes.Count != 1)
                    throw new InvalidOperationException("Steam completion");
                toast = null;
                notes.Clear();
                settings.Motion = 0;
                PresentSteam(new(game, []));
                await Snapshot("steam-still", 150);
                if (SteamTitle.RenderTransform is TranslateTransform { HasAnimatedProperties: true })
                    throw new InvalidOperationException("Reduced motion");
                await AcceptSteam(new(null, []), steamReader);
                if (steamFinishing || SteamCheck.IsVisible || notes.Count != 0) throw new InvalidOperationException("Paused");
                PresentSteam(new(game with { Name = "Nightfall" }, []));
                var still = AcceptSteam(new(null, ["Nightfall"]), steamReader);
                await Snapshot("steam-still-check", 210);
                if (!SteamCheck.IsVisible || SteamCheck.Data.HasAnimatedProperties) throw new InvalidOperationException("Static check");
                await still;
                Write("Steam motion OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--swipe-test"))
            {
                settings.Quiet = settings.QuietFullscreen = false;
                settings.Motion = 1;
                var opened = 0;
                var first = new Note("Lina", "On se retrouve à 18 h ?", DateTime.Now) { Open = () => opened++ };
                var second = new Note("Jules", "Je viens de déposer les fichiers.", DateTime.Now.AddMinutes(-2));
                var third = new Note("Camille", "Rendez-vous confirmé", DateTime.Now.AddMinutes(-4));
                notes.Clear();
                notes.Add(first); notes.Add(second); notes.Add(third);
                await Snapshot("swipe-before", 400);

                System.Windows.Controls.Grid Row(DependencyObject parent)
                {
                    if (parent is System.Windows.Controls.Grid { Name: "Row" } grid) return grid;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
                        if (Row(VisualTreeHelper.GetChild(parent, i)) is { } child) return child;
                    return null;
                }
                NoteSlide Press(Note note, bool bubble = false)
                {
                    var root = bubble ? ToastView : NoteList.ItemContainerGenerator.ContainerFromItem(note);
                    var row = Row(root) ?? throw new InvalidOperationException("Note template");
                    row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                        0, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonDownEvent });
                    if (noteSlide?.Row != row || !row.IsMouseCaptured) throw new InvalidOperationException("Note press");
                    return noteSlide;
                }
                var slide = Press(first);
                FinishNoteSlide(slide, new Vector(29, 1));
                await Task.Delay(260);
                if (notes.Count != 3 || opened != 0 || slide.Move.X != 0 || slide.Row.Opacity != 1)
                    throw new InvalidOperationException("Short swipe");
                slide = Press(first);
                FinishNoteSlide(slide, new Vector(130, 180));
                if (notes.Count != 3 || opened != 0) throw new InvalidOperationException("Vertical drag");
                slide = Press(first);
                MoveNoteSlide(slide, new Vector(-125, 3));
                slide.Row.ReleaseMouseCapture();
                if (noteSlide != null || notes.Count != 3) throw new InvalidOperationException("Capture lost");
                await Task.Delay(260);

                slide = Press(second);
                MoveNoteSlide(slide, new Vector(-114, 0));
                await Snapshot("swipe-left", 0);
                if (slide.Row.Tag is not System.Windows.Controls.TextBlock { IsVisible: true, HorizontalAlignment: HorizontalAlignment.Right })
                    throw new InvalidOperationException("Swipe hint");
                FinishNoteSlide(slide, new Vector(-114, 0));
                await Snapshot("swipe-after", 350);
                if (!notes.SequenceEqual(new[] { first, third }) || opened != 0 || !expanded)
                    throw new InvalidOperationException("Left swipe");
                slide = Press(first);
                MoveNoteSlide(slide, new Vector(105, 2));
                await Snapshot("swipe-right", 0);
                FinishNoteSlide(slide, new Vector(105, 2));
                await Task.Delay(350);
                if (notes.Count != 1 || notes[0] != third || opened != 0) throw new InvalidOperationException("Right swipe");
                settings.Motion = 0;
                expanded = false;
                toast = third;
                await Snapshot("swipe-toast", 350);
                slide = Press(third, true);
                MoveNoteSlide(slide, new Vector(-110, 0));
                toast = first;
                notes.Insert(0, first);
                Apply();
                UpdateLayout();
                if (noteSlide != null || notes.Count != 2 || opened != 0) throw new InvalidOperationException("Replacement");
                slide = Press(first, true);
                FinishNoteSlide(slide, new Vector(100, 0));
                if (toast != null || notes.Count != 1 || opened != 0) throw new InvalidOperationException("Toast dismissal");
                expanded = true;
                notes.Insert(0, first);
                Apply();
                UpdateLayout();
                slide = Press(first);
                slide.Row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                    0, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
                if (opened != 1 || noteSlide != null) throw new InvalidOperationException("Click");
                Write("Swipe OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--windowed-test"))
            {
                expanded = false;
                playing = true;
                MiniTitle.Text = "Musique";
                settings.Tiny = false;
                settings.Frost = false;
                Apply();
                await Task.Delay(650);
                var bar = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hidden || WindowOver(Pill) != bar) throw new InvalidOperationException("Barre initiale");
                var other = new Window
                {
                    ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                    WindowStyle = WindowStyle.None, Left = Left - 80, Top = Top - 80, Width = Width + 160, Height = Height + 160
                };
                try
                {
                    other.Show();
                    await Task.Delay(150);
                    var handle = new System.Windows.Interop.WindowInteropHelper(other).Handle;
                    var focus = GetForegroundWindow();
                    if (hidden || WindowOver(Pill) != handle) throw new InvalidOperationException("Recouvrement non reproduit");
                    Write("Musique active, barre recouverte");
                    if (RestoreMusicLayer(handle, QUNS_RUNNING_D3D_FULL_SCREEN) || RestoreMusicLayer(handle, QUNS_PRESENTATION_MODE))
                        throw new InvalidOperationException("Plein écran exclusif ou présentation");
                    if (!RestoreMusicLayer(handle, QUNS_BUSY) || WindowOver(Pill) != bar ||
                        GetForegroundWindow() != focus || RestoreMusicLayer(handle, QUNS_BUSY))
                        throw new InvalidOperationException("Retour de la barre sans activation");
                    if (other.Left != Left - 80 || other.Top != Top - 80) throw new InvalidOperationException("Déplacement");
                    Write("Fenêtré sans bordures OK");
                    other.Hide();
                    other.WindowStyle = WindowStyle.SingleBorderWindow;
                    other.Show();
                    await Task.Delay(150);
                    if (WindowOver(Pill) != handle || !RestoreMusicLayer(handle, 5) || WindowOver(Pill) != bar)
                        throw new InvalidOperationException("Fenêtre avec bordures");
                    Write("Fenêtré avec bordures OK");
                    playing = false;
                    Apply();
                    if (RestoreMusicLayer(handle, 5)) throw new InvalidOperationException("Musique arrêtée");
                    Write("Windowed OK");
                }
                finally { other.Close(); }
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--steam-test"))
            {
                settings.Tiny = settings.Quiet = settings.QuietFullscreen = false;
                settings.LiteSteam = true;
                settings.Motion = 1;
                UpdateModules();
                expanded = false;
                var game = new SteamDownloads.Transfer(42, "Nightfall", false, 3750000000, 10000000000, 11500000);
                PresentSteam(new(game, []));
                await Snapshot("steam-compact", 420);
                if (hidden || SteamTitle.Text != game.Name || !SteamChip.IsVisible ||
                    Math.Abs(SteamFill.Width - 12.75) > .01 || SteamPercent.Text != Strings.Percent(37))
                    throw new InvalidOperationException("Steam compact");
                playing = true;
                MiniTitle.Text = "Night Drive";
                await Snapshot("steam-music", 400);
                playing = false;
                expanded = true;
                await Snapshot("steam-home", 420);
                if (!SteamRow.IsVisible || !SteamDetail.Text.Contains('≈')) throw new InvalidOperationException("Steam row");
                Unfold(SettingsMenu);
                ModulesHeader.IsChecked = true;
                await Snapshot("steam-modules", 400);
                if (SteamRow.IsVisible) throw new InvalidOperationException("Steam in settings");
                ((Choice)ModuleChoices.Items[2]).Pick();
                if (settings.LiteSteam || steamTransfer != null || SteamChip.IsVisible) throw new InvalidOperationException("Steam off");
                ((Choice)ModuleChoices.Items[2]).Pick();
                Unfold(null);
                expanded = false;
                settings.Motion = 0;
                PresentSteam(new(game with { Installing = true, Done = 12, Total = 15, Rate = 0 }, []));
                await Snapshot("steam-install", 150);
                if (Math.Abs(SteamFill.Width - 27.2) > .01 || SteamDetail.Text.Contains('≈') ||
                    SteamGlyph.Data != InstallIcon) throw new InvalidOperationException("Steam install");
                settings.Tiny = true;
                await Snapshot("steam-tiny", 150);
                if (SteamTitle.IsVisible || !SteamPercent.IsVisible) throw new InvalidOperationException("Steam tiny");
                settings.Tiny = false;
                PresentSteam(new(null, [game.Name]));
                await Snapshot("steam-finished", 250);
                if (SteamChip.IsVisible || toast?.Title != game.Name || toast.Open == null || notes.Count != 1)
                    throw new InvalidOperationException("Steam finished");
                Write("Steam OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--games-test"))
            {
                await TestGames(Snapshot);
                Write("Games OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--lite-modules-test"))
            {
                if (!Trial.Test) throw new InvalidOperationException("Profil de test requis");
                var folder = ShotFolder();
                var file = Path.Combine(folder, "Accueil.png");
                var docs = Path.Combine(folder, "Documents");
                await Snapshot("lite-home");
                if (ModuleChoices.Items.Count != 4 || !GamesButton.IsVisible || !HomeButton.IsChecked.Value) throw new InvalidOperationException("Accueil");
                var extra = Path.Combine(folder, "Bloc-notes.png");
                ShowTab(ShelfTab);
                await Snapshot("lite-no-folder", 450);
                if (shotWatcher != null || !shotDelay.IsEnabled || ShotFolderButton.IsVisible) throw new InvalidOperationException("Attente du dossier");
                Directory.CreateDirectory(docs);
                File.Copy(Path.Combine(AppContext.BaseDirectory, "lite-home.png"), file, true);
                for (int i = 0; i < 80 && ShotList.Items.Count != 1; i++) await Task.Delay(60);
                if (shotWatcher == null || ShotList.Items.Count != 1 || !ShotFolderButton.IsVisible) throw new InvalidOperationException("Première capture");
                void Choose(int row) => ((Choice)ModuleChoices.Items[row]).Pick();
                ShowTab(MemoTab);
                MemoBox.Clear();
                await Snapshot("lite-memo-empty", 450);
                MemoBox.Text = "Préparer la présentation";
                MemoBox.CaretIndex = MemoBox.Text.Length;
                ListClick(null, null);
                await Snapshot("lite-memo");
                if (!MemoTab.IsVisible || LiteMusic.IsVisible || NotesSection.IsVisible || !MemoBox.Text.StartsWith("☐ ", StringComparison.Ordinal))
                    throw new InvalidOperationException("Bloc-notes");
                Directory.CreateDirectory(Path.GetDirectoryName(Memo.FilePath));
                using (File.Open(Memo.FilePath + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    SaveMemo();
                    if (!memoSave.IsEnabled || !MemoWarning.IsVisible) throw new InvalidOperationException("Échec non signalé");
                    await Snapshot("lite-locked", 450);
                }
                for (var i = 0; i < 110 && memoSave.IsEnabled; i++) await Task.Delay(60);
                if (memoSave.IsEnabled || MemoWarning.IsVisible || Memo.Load(Memo.FilePath) != MemoBox.Text)
                    throw new InvalidOperationException("Nouvelle tentative d’écriture");
                Shelve([file, docs, file]);
                await Snapshot("lite-shelf", 950);
                if (Memo.Load(Memo.FilePath) != MemoBox.Text || memoSave.IsEnabled || !ShelfTab.IsVisible ||
                    ShelfList.Items.Count != 2 || ShotList.Items.Count != 1 || ((Shot)ShotList.Items[0]).Thumb == null ||
                    Pill.Height > Height) throw new InvalidOperationException("Étagère");
                File.Copy(Path.Combine(AppContext.BaseDirectory, "lite-memo.png"), extra);
                for (var i = 0; i < 50 && ShotList.Items.Count != 2; i++) await Task.Delay(60);
                if (shotWatcher == null || ShotList.Items.Count != 2) throw new InvalidOperationException("Nouvelle capture");
                ShotClear(null, null);
                if (pendingClear == null) throw new InvalidOperationException("Confirmation absente");
                Unfold(SettingsMenu);
                if (pendingClear != null || !File.Exists(extra) || shotDelay.IsEnabled) throw new InvalidOperationException("Confirmation non annulée");
                ModulesHeader.IsChecked = true;
                await Snapshot("lite-modules");
                Choose(0);
                await Snapshot("lite-one");
                if (ShelfButton.IsVisible || !MemoButton.IsVisible || page != LiteMusic || shotWatcher != null || !ModuleChoices.IsVisible)
                    throw new InvalidOperationException("Désactivation de l’étagère");
                Choose(1);
                if (!GamesButton.IsVisible) throw new InvalidOperationException("Jeux masqués");
                Choose(3);
                Unfold(null);
                ShowTab(LiteGamesTab);
                ShowTab(ShelfTab);
                ShowTab(MemoTab);
                Shelve([docs]);
                await Snapshot("lite-disabled");
                if (!LiteMusic.IsVisible || !NotesSection.IsVisible || shelf.First() != file || ShelfButton.IsVisible || MemoButton.IsVisible ||
                    !GearButton.IsVisible || GamesButton.IsVisible || LiteHeader.IsVisible)
                    throw new InvalidOperationException("Modules masqués");
                GearClick(null, null);
                if (!SettingsMenu.IsVisible || !GearButton.IsVisible) throw new InvalidOperationException("Retour aux réglages");
                Choose(1);
                Choose(0);
                Choose(3);
                ShowTab(MemoTab);
                if (!MemoTab.IsVisible || MemoBox.Text != Memo.Load(Memo.FilePath)) throw new InvalidOperationException("Notes perdues");
                ShowTab(ShelfTab);
                await Task.Delay(350);
                if (!ShelfTab.IsVisible || ShelfList.Items.Count != 2 || !File.Exists(file) || !Directory.Exists(docs))
                    throw new InvalidOperationException("Fichiers manquants");
                ShelfClear(null, null);
                if (shelf.Count != 2) throw new InvalidOperationException("Confirmation étagère");
                ShelfClear(null, null);
                await Snapshot("lite-empty");
                if (!File.Exists(file) || !Directory.Exists(docs) || ShelfList.Items.Count != 0)
                    throw new InvalidOperationException("Retrait de l’étagère");
                Write("Lite modules OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--player-test"))
            {
                Unfold(PlayerDrawer);
                await Snapshot("players-empty", 450);
                if (!PlayerDrawer.IsVisible || !EmptyPlayers.IsVisible || PlayerList.Items.Count != 1 ||
                    !((Choice)PlayerList.Items[0]).On || PlayerName.Text != Strings.AutoPlayer)
                    throw new InvalidOperationException("Empty player list");
                EmptyPlayers.Visibility = Visibility.Collapsed;
                PlayerName.Text = "Spotify";
                PlayerList.ItemsSource = new Choice[] {
                    new(Strings.Automatic, false, () => { }),
                    new("Spotify  ·  Musique", true, () => { }),
                    new("Lecteur multimédia  ·  Une vidéo avec un titre très long qui ne doit pas élargir le menu", false, () => { })
                };
                await Snapshot("players", 450);
                var button = PlayerPick;
                var face = (FrameworkElement)button.Template.FindName("Face", button);
                MoveMagnet(button, new Point(2, 2));
                ButtonFeedback(button, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = PreviewMouseLeftButtonDownEvent });
                await Snapshot("players-pressed", 85);
                if (!face.RenderTransform.Value.IsIdentity || !PlayerDrawer.RenderTransform.Value.IsIdentity ||
                    PlayerList.ActualWidth > Expanded.ActualWidth || Pill.Height > Height ||
                    ((Border)button.Template.FindName("Feedback", button)).Opacity < .1)
                    throw new InvalidOperationException("Player button feedback or layout");
                ButtonFeedback(button, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = PreviewMouseLeftButtonUpEvent });
                TimeRow.Visibility = VolumeRow.Visibility = OutputRow.Visibility = Visibility.Visible;
                for (int i = 0; i < 6; i++) notes.Add(new Note("IslandBar", "Test", DateTime.Now));
                var many = Enumerable.Range(1, 15).Select(n => new Choice($"Test {n}", false, () => { })).ToList();
                PlayerList.ItemsSource = many;
                await Snapshot("players-full", 600);
                Write($"Players height {Pill.Height:F0}");
                if (Pill.Height > Height - 12) throw new InvalidOperationException("Player list too tall");
                Unfold(OutputMenu);
                OutputList.ItemsSource = many;
                await Snapshot("players-outputs", 600);
                Write($"Outputs height {Pill.Height:F0}");
                if (Pill.Height > Height - 12) throw new InvalidOperationException("Output list too tall");
                Unfold(SettingsMenu);
                if (PlayerDrawer.IsVisible || PlayerList.ItemsSource != null)
                    throw new InvalidOperationException("Player list left open");
                Write("Players OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--quiet-test"))
            {
                settings.Quiet = false;
                settings.QuietFullscreen = true;
                Unfold(SettingsMenu);
                QuietHeader.IsChecked = true;
                async Task PickMode(int row, bool always, bool fullscreen, string label, string snapshot)
                {
                    UpdateLayout();
                    var item = (ContentPresenter)QuietList.ItemContainerGenerator.ContainerFromIndex(row);
                    var button = (Button)VisualTreeHelper.GetChild(item, 0);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Snapshot(snapshot, 450);
                    if (!QuietList.IsVisible || QuietList.Items.Count != 3 ||
                        QuietList.Items.Cast<Choice>().Single(c => c.On).Name != label || !Equals(QuietHeader.Tag, label) ||
                        settings.Quiet != always || settings.QuietFullscreen != fullscreen)
                        throw new InvalidOperationException(snapshot);
                }
                await PickMode(2, true, false, Strings.Always, "quiet-always");
                await PickMode(0, false, false, Strings.Off, "quiet-off");
                await PickMode(1, false, true, Strings.InFullScreen, "quiet-fullscreen");
                await PickMode(0, false, false, Strings.Off, "quiet-off-again");
                await PickMode(0, false, false, Strings.Off, "quiet-still-off");
                Write("Quiet OK");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--viseur-test"))
            {
                // Utiliser le vrai handle sans activer Viseur ni toucher à la demande en préparation.
                nint popup = 0;
                foreach (var proc in Process.GetProcessesByName("Viseur"))
                    using (proc) if (proc.MainWindowHandle != 0) popup = proc.MainWindowHandle;
                if (popup == 0) throw new InvalidOperationException("Ouvrir la fenêtre rapide Viseur pour ce test");
                Unfold(SettingsMenu);
                StudioHeader.IsChecked = true;
                await Snapshot("viseur-open", 450);
                var other = new Window();
                var handle = new System.Windows.Interop.WindowInteropHelper(other).EnsureHandle();
                try
                {
                    CheckCaptureFocus(0, 1000);
                    CheckCaptureFocus(popup, 1090);
                    if (!expanded || !captureFocus.IsEnabled || viseurWindow != popup)
                        throw new InvalidOperationException("Focus Viseur");
                    // Simuler le masquage de la fenêtre rapide avec un handle invisible.
                    viseurWindow = handle;
                    CheckCaptureFocus(handle, 1270);
                    CheckCaptureFocus(0, 1450);
                    CheckCaptureFocus(popup, 1540);
                    CheckCaptureFocus(popup, 8500);
                    if (!expanded || !SettingsMenu.IsVisible || StudioHeader.IsChecked != true || shown != Expanded)
                        throw new InvalidOperationException("Panneau refermé pendant la sélection");
                    CheckCaptureFocus(handle, 8600);
                    if (expanded || captureFocus.IsEnabled || viseurPid != 0)
                        throw new InvalidOperationException("Fermeture sur une autre application");
                    expanded = true;
                    CheckCaptureFocus(popup, 9000);
                    viseurWindow = handle;
                    CheckCaptureFocus(handle, 10400);
                    if (expanded || captureFocus.IsEnabled) throw new InvalidOperationException("Fin du délai de capture");
                    expanded = true;
                    CheckCaptureFocus(0, 11000);
                    CheckCaptureFocus(0, 11300);
                    if (expanded || captureFocus.IsEnabled) throw new InvalidOperationException("Focus inconnu");
                    expanded = true;
                    CheckCaptureFocus(popup, 12000);
                    Collapse(false);
                    if (expanded || captureFocus.IsEnabled) throw new InvalidOperationException("Fermeture manuelle");
                    Write("Viseur OK");
                }
                finally { other.Close(); }
                return;
            }
            await Snapshot("home");
            if (Environment.GetCommandLineArgs().Contains("--screens"))
            {
                settings.Frost=true;
                Paint();
                Write($"blur {glass!=0}");
                settings.Frost=false;
                Paint();
                settings.Mirrors=true;
                RefreshMirrors();
                Write($"mirrors {mirrors.Count}");
                settings.Mirrors=false;
                RefreshMirrors();
                settings.Tiny=true;
                Apply();
                settings.Tiny=false;
            }
            if (Environment.GetCommandLineArgs().Contains("--motion-demo"))
            {
                settings.Motion = 1;
                VolumeRow.Visibility = Visibility.Visible;
                TrackTitle.Text = "Nouvelle piste";
                TrackArtist.Text = "IslandBar";
                ShowVolume(.22);
                await Snapshot("motion-start");
                VolumeLevel.Pour(.78, Pace, dragging: true);
                ShowVolume(.78);
                if (VolumeLevel.Front != .78) throw new InvalidOperationException("Volume drag");
                MoveMagnet(GearButton, new Point(23, 18));
                ChangeArt(new LinearGradientBrush(Colors.Coral, Colors.Indigo, 45), true);
                Preview(VolumePreview, .52, "52 %");
                previewTime = Environment.TickCount64 - 28;
                Preview(VolumePreview, .78, "78 %");
                VolumePreview.Opacity = 1;
                await Snapshot("motion-player", 78);
                VolumePreview.Opacity = 0;
                MoveMagnet(GearButton, null);
                await Task.Delay(340);
                var bubble = (FrameworkElement)VolumePreview.Children[1];
                if (Math.Abs(System.Windows.Controls.Canvas.GetLeft(bubble) + bubble.ActualWidth / 2 - VolumeTrack.ActualWidth * .78) > 1)
                    throw new InvalidOperationException("Preview position");
                if (bubble.RenderTransform is not RotateTransform { Angle: 0 })
                    throw new InvalidOperationException("Preview tilt");
                if (Math.Abs(VolumeLevel.Front - .78) > .001 || OldBigArt.Fill != null || BigGlint.Fill != null)
                    throw new InvalidOperationException("Volume or cover transition");
                Unfold(SettingsMenu);
                StudioHeader.IsChecked = true;
                await Snapshot("motion-settings");
                var toggle = StudioPanel.Children.OfType<System.Windows.Controls.ContentControl>().First(c => c.Content is Choice);
                ((Choice)toggle.Content).Pick();
                await Snapshot("motion-switch", 85);
                ((Choice)toggle.Content).Pick();
                await Task.Delay(320);
                if (!SettingsScroll.RenderTransform.Value.IsIdentity)
                    throw new InvalidOperationException("Settings text transform");
                Unfold(null);
                settings.Motion = 0;
                ShowVolume(.4);
                Unfold(SettingsMenu);
                if (VolumeLevel.Front != .4 || SettingsScroll.RenderTransform != Transform.Identity)
                    throw new InvalidOperationException("Reduced motion");
                Write("motion done");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--modules-demo"))
            {
                expanded = false;
                playing = true;
                MiniTitle.Text = "Premier morceau";
                Apply();
                UpdateLayout();
                toast = new Note("Message", "Test", DateTime.Now);
                Apply();
                UpdateLayout();
                Roll(MiniTitle, "Deuxième morceau", true, title: true);
                if (shown != ToastView || MotionLayer.Children.Count != 1 || MiniTitle.Text != "Deuxième morceau")
                    throw new InvalidOperationException("Title over notification");
                toast = null;
                playing = false;
                MiniTitle.Text = "";
                expanded = true;
                Apply();
                settings.AudioProfiles["Jeu"] = new() { ["Example"] = new(.25f,false) };
                settings.AudioProfiles["Travail"] = new() { ["Example"] = new(.5f,true) };
                ListProfiles();
                Unfold(MixTab);
                profileEditor.Visibility = Visibility.Visible;
                await Snapshot("profiles");
                if (!ProfilePanel.IsVisible || Pill.Height > Height) throw new InvalidOperationException("Profiles");
                Write("modules done");
                return;
            }
            Unfold(SettingsMenu);
            StudioHeader.IsChecked = true;
            await Snapshot("studio");
            if (StudioPanel.ActualHeight <= 0 || !SettingsScroll.IsVisible || Pill.Height > Height)
                throw new InvalidOperationException("Studio");
            SettingsScroll.ScrollToEnd();
            await Snapshot("settings");
            if (Environment.GetCommandLineArgs().Contains("--screens")) { Write("screens done"); return; }
            Unfold(null);
            expanded = false;
            Apply();
            timer.Start();
            await Task.Delay(6500);
            await Measure("idle", 15);
            expanded = true;
            Unfold(MixTab);
            await Measure("mixer", 9);
            Unfold(null);
            expanded = false;
            Apply();
            await Measure("return", 14);
            timer.Stop();
            Write("done");
        }
        catch (Exception ex)
        {
            File.AppendAllText(path, ex.ToString());
            Application.Current.Shutdown(1);
        }
        finally { Close(); }
    }
}
