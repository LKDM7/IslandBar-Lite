using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using System.Windows.Media;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    static readonly Geometry DownloadIcon = Geometry.Parse("M6 1V9 M2 5L6 9 10 5 M1 12H11");
    static readonly Geometry InstallIcon = Geometry.Parse("M1 3L6 1 11 3 11 10 6 12 1 10Z M1 3L6 5 11 3 M6 5V12");
    SteamDownloads steamReader = new();
    SteamDownloads.Transfer steamTransfer;
    long steamNext;
    bool steamBusy;
    bool steamHovered, steamFinishing;

    static string SteamStats(SteamDownloads.Transfer item)
    {
        if (item.Installing || item.Rate <= 0) return "";
        var speed = $"{item.Rate / 1e6:0.0} " + T("Mo/s", "MB/s");
        if (item.Remaining is not (double seconds and > 0) || !double.IsFinite(seconds)) return speed;
        if (seconds >= TimeSpan.MaxValue.TotalSeconds - 1) return speed;
        var time = TimeSpan.FromSeconds(Math.Ceiling(seconds));
        var left = time.TotalDays >= 1 ? $"{time.Days} " + T("j", "d") + $" {time.Hours} h"
            : time.Hours > 0 ? $"{time.Hours} h {time.Minutes:00} min"
            : time.Minutes > 0 ? $"{time.Minutes} min" : $"{time.Seconds} s";
        return $"{speed}  ·  ≈ {left}";
    }

    void RefreshSteamVisuals()
    {
        var active = steamTransfer != null;
        var compact = active && !expanded && toast == null;
        var finished = active && steamFinishing;
        SteamCheck.Visibility = VisibleIf(finished);
        SteamTrack.Visibility = VisibleIf(!finished);
        SteamRowCheck.Visibility = VisibleIf(steamFinishing);
        SteamRowPercent.Visibility = steamFinishing ? Visibility.Hidden : Visibility.Visible;
        if (finished) SteamPercent.Text = Strings.Percent(100);
        var hover = compact && !steamFinishing && steamHovered && !upright && SteamHover.Text.Length > 0;
        if (hover && SteamHover.Visibility != Visibility.Visible && Pace > 0) Reveal(SteamHover, 0, 40, 165);
        SteamHover.Visibility = VisibleIf(hover);
        SteamTitleClip.SetMotion(compact && SteamTitleClip.Visibility == Visibility.Visible ? Pace : 0);
        SteamRowClip.SetMotion(expanded && SteamRow.IsVisible ? Pace : 0);
    }

    // Une annulation ou une pause n'est jamais une fin d'installation.
    async Task AcceptSteam(SteamDownloads.Sample sample, SteamDownloads reader)
    {
        if (shuttingDown || reader != steamReader) return;
        if (steamTransfer is { } previous && sample.Finished.Contains(previous.Name) &&
            (shown == Compact && !hidden && SteamChip.IsVisible || expanded && SteamRow.IsVisible))
        {
            steamFinishing = true;
            try
            {
                DrawSteamCheck();
                Apply();
                await Task.Delay(Pace == 0 ? 720 : 990);
            }
            finally { steamFinishing = false; }
        }
        if (!shuttingDown && reader == steamReader) PresentSteam(sample);
    }

    void DrawSteamCheck()
    {
        // Plier la barre pleine en deux segments, sans changer la largeur réservée à la jauge.
        var corner = new LineSegment(new Point(15, 14), true);
        var tip = new LineSegment(new Point(25, 4), true);
        var figure = new PathFigure(new Point(10, 9), [corner, tip], false);
        SteamCheck.Data = new PathGeometry([figure]);
        if (Pace == 0) return;
        var bend = new CubicEase { EasingMode = EasingMode.EaseInOut };
        PointAnimation Fold(double x) => new()
        {
            From = new Point(x, 9), Duration = Motion(430),
            EasingFunction = bend, FillBehavior = FillBehavior.Stop
        };
        figure.BeginAnimation(PathFigure.StartPointProperty, Fold(1));
        corner.BeginAnimation(LineSegment.PointProperty, Fold(13));
        var reach = new PointAnimationUsingKeyFrames { Duration = Motion(430), FillBehavior = FillBehavior.Stop };
        reach.KeyFrames.Add(new LinearPointKeyFrame(new Point(Math.Max(13, SteamFill.Width), 9), KeyTime.FromTimeSpan(TimeSpan.Zero)));
        reach.KeyFrames.Add(new LinearPointKeyFrame(new Point(33, 9), KeyTime.FromTimeSpan(Motion(120))));
        reach.KeyFrames.Add(new EasingPointKeyFrame(tip.Point, KeyTime.FromTimeSpan(Motion(430)), bend));
        tip.BeginAnimation(LineSegment.PointProperty, reach);
        Reveal(SteamRowCheck, 0, 0, 195);
    }

    void ToggleSteam()
    {
        settings.LiteSteam = !settings.LiteSteam;
        steamReader = new();
        steamNext = 0;
        UpdateModules();
        SaveSettings();
        if (settings.LiteSteam) CheckSteam();
        else PresentSteam(new(null, []));
    }

    void CheckSteam()
    {
        if (Trial.Isolated || steamBusy || !settings.LiteSteam || Environment.TickCount64 < steamNext) return;
        var reader = steamReader;
        steamBusy = true;
        _ = Safe(async () =>
        {
            try
            {
                var sample = await Task.Run(reader.Poll);
                await AcceptSteam(sample, reader);
            }
            finally
            {
                steamBusy = false;
                if (reader == steamReader) steamNext = Environment.TickCount64 + (steamTransfer == null ? 5000 : 2000);
            }
        });
    }

    void OpenSteam() => Launch(new ProcessStartInfo("steam://open/downloads") { UseShellExecute = true });
    void SteamClick(object sender, RoutedEventArgs e) => OpenSteam();

    void PresentSteam(SteamDownloads.Sample sample)
    {
        steamFinishing = false;
        if (sample.Active == steamTransfer && sample.Finished.Count == 0) return;
        foreach (var title in sample.Finished)
            Show(new Note(title, T("Installation terminée sur Steam", "Steam installation complete"), DateTime.Now)
                { AppName = "Steam", Private = true, Avatar = Logo, Open = OpenSteam });

        steamTransfer = sample.Active;
        SteamRow.Visibility = VisibleIf(steamTransfer != null);
        if (steamTransfer is { } item)
        {
            var phase = item.Installing ? T("Installation", "Installing") : T("Téléchargement", "Downloading");
            SteamGlyph.Data = item.Installing ? InstallIcon : DownloadIcon;
            SteamHover.Text = SteamStats(item);
            SteamChip.ToolTip = $"Steam · {item.Name} · {phase}" + (upright && SteamHover.Text.Length > 0 ? "\n" + SteamHover.Text : "");
            Roll(SteamTitle, item.Name, shown == Compact && SteamChip.IsVisible &&
                SteamTitle.ActualWidth <= SteamTitleClip.ActualWidth, title: true);
            SteamPercent.Text = item.Progress is double percent ? Percent(Math.Floor(percent)) : "…";
            Tween(SteamFill, WidthProperty, SteamTrack.Width * (item.Progress ?? 0) / 100, expanded ? 0 : 190);
            SteamName.Text = item.Name;
            SteamName.ToolTip = item.Name;
            var parts = new List<string> { "Steam", phase };
            if (SteamHover.Text.Length > 0) parts.Add(SteamHover.Text);
            SteamDetail.Text = string.Join("  ·  ", parts);
            SteamRow.ToolTip = T("Ouvrir les téléchargements Steam", "Open Steam downloads");
            AutomationProperties.SetName(SteamRow, $"{SteamRow.ToolTip}, {item.Name}, {SteamDetail.Text}, {SteamPercent.Text}");
        }
        else
        {
            Tween(SteamFill, WidthProperty, 0, 0);
            SteamTitle.Text = SteamName.Text = SteamDetail.Text = SteamPercent.Text = "";
            SteamHover.Text = "";
            SteamChip.ToolTip = SteamName.ToolTip = null;
            AutomationProperties.SetName(SteamRow, "");
        }
        Apply();
    }
}
