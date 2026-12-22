using System.Diagnostics;
using System.IO;
using System.Windows;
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
            async Task Snapshot(string name, int delay = 750)
            {
                UpdateLayout(); Apply();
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
            if (Environment.GetCommandLineArgs().Contains("--lite-modules-test"))
            {
                if (!Trial.Test) throw new InvalidOperationException("Profil de test requis");
                var folder = ShotFolder();
                var file = Path.Combine(folder, "Accueil.png");
                var docs = Path.Combine(folder, "Documents");
                await Snapshot("lite-home");
                if (ModuleChoices.Items.Count != 2 || !HomeButton.IsChecked.Value) throw new InvalidOperationException("Accueil");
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
                Unfold(null);
                ShowTab(ShelfTab);
                ShowTab(MemoTab);
                Shelve([docs]);
                await Snapshot("lite-disabled");
                if (!LiteMusic.IsVisible || !NotesSection.IsVisible || shelf.First() != file || ShelfButton.IsVisible || MemoButton.IsVisible ||
                    !GearButton.IsVisible || LiteHeader.IsVisible)
                    throw new InvalidOperationException("Modules masqués");
                GearClick(null, null);
                if (!SettingsMenu.IsVisible || !GearButton.IsVisible) throw new InvalidOperationException("Retour aux réglages");
                Choose(1);
                Choose(0);
                ShowTab(MemoTab);
                if (!MemoTab.IsVisible || MemoBox.Text != Memo.Load(Memo.FilePath)) throw new InvalidOperationException("Notes perdues");
                ShowTab(ShelfTab);
                await Task.Delay(350);
                if (!ShelfTab.IsVisible || ShelfList.Items.Count != 2 || !File.Exists(file) || !Directory.Exists(docs))
                    throw new InvalidOperationException("Fichiers manquants");
                ShelfClear(null, null);
                await Snapshot("lite-empty");
                if (!File.Exists(file) || !Directory.Exists(docs) || ShelfList.Items.Count != 0)
                    throw new InvalidOperationException("Retrait de l’étagère");
                Write("Lite modules OK");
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
                    ((Choice)QuietList.Items[row]).Pick();
                    await Snapshot(snapshot, 450);
                    if (!QuietList.IsVisible || ((Choice)QuietList.Items[0]).On != always ||
                        ((Choice)QuietList.Items[1]).On != fullscreen || !Equals(QuietHeader.Tag, label) ||
                        settings.Quiet != always || settings.QuietFullscreen != fullscreen)
                        throw new InvalidOperationException(snapshot);
                }
                await PickMode(0, true, false, Strings.Always, "quiet-always");
                await PickMode(1, false, true, Strings.InFullScreen, "quiet-fullscreen");
                await PickMode(1, false, false, Strings.Off, "quiet-off");
                await PickMode(0, true, false, Strings.Always, "quiet-on");
                await PickMode(0, false, false, Strings.Off, "quiet-off-again");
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
                if (PointerMotion && SettingsScroll.RenderTransformOrigin.X < .8)
                    throw new InvalidOperationException("Settings origin");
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
        catch (Exception ex) { File.AppendAllText(path, ex.ToString()); }
        finally { Close(); }
    }
}
