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
            async Task Snapshot(string name)
            {
                UpdateLayout(); Apply();
                await Task.Delay(750);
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
