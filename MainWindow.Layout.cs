using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace IslandBar;

public partial class MainWindow
{
    // --- Rendu ---

    void Apply()
    {
        if (shuttingDown) return;
        NoAlerts.Visibility = VisibleIf(notes.Count == 0 && string.IsNullOrEmpty(Empty.Text));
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
        ArtPlaceholder.Visibility = VisibleIf(BigArt.Fill == NoArt);
        var small = settings.Tiny && !Pill.IsMouseOver;
        if (small) MiniTitle.Visibility = Bars.Visibility = Visibility.Collapsed;
        if (hide != hidden)
        {
            hidden = hide;
            Pill.IsHitTestVisible = !hide;
            Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, Motion(180)));
            Glass();
        }

        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        FrameworkElement next;
        double width, height;
        if (expanded)
        {
            if (MixTab.Visibility == Visibility.Visible)
            {
                // Dans la Lite, conserver la place des notifications même pendant la création d'un profil.
                ProfilePanel.Measure(new Size(384,double.PositiveInfinity));
                MixScroll.MaxHeight = Math.Clamp(256 - ProfilePanel.DesiredSize.Height, 90, 216);
            }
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
        if (next == Compact)
        {
            if (small && !upright) width = Math.Max(34, Compact.DesiredSize.Width + 3);
            if (!upright && width > Width - 10)
            {
                SensorText.Visibility = MiniTitle.Visibility = Visibility.Collapsed;
                Compact.Measure(infinite);
                width = Math.Min(Width - 10, Math.Max(48, Compact.DesiredSize.Width + 2));
            }
        }
        var radius = expanded ? settings.Radius : Math.Min(width, height) / 2;

        if (next != shown)
        {
            shown = next;
            foreach (var layer in new FrameworkElement[] { Compact, ToastView, Expanded })
            {
                layer.IsHitTestVisible = layer == next;
                layer.BeginAnimation(OpacityProperty, new DoubleAnimation(layer == next ? 1 : 0, Motion(layer == next ? 165 : 75)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
        }
        wave.IsEnabled = Pace > 0 && playing && !small && next == Compact && !Fullscreen;

        if (goal[0] == width && goal[1] == height && goal[2] == radius) return;
        (goal[0], goal[1], goal[2]) = (width, height, radius);
        if (springing) return;
        springing = true;
        lastFrame = TimeSpan.Zero;
        RemoveGlass();
        CompositionTarget.Rendering += Step;
    }

    // Un seul ressort anime largeur, hauteur et rayon ; il ne tourne que pendant une transition.
    // Solution exacte du ressort à amortissement critique. Même trajectoire à 60 et 144 Hz.
    internal static (double Position, double Speed) Spring(double x, double v, double target, double dt)
    {
        const double rate = 29;
        double distance = x - target, slope = v + rate * distance, decay = Math.Exp(-rate * dt);
        return (target + (distance + slope * dt) * decay, (v - rate * slope * dt) * decay);
    }

    void Step(object sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var dt = lastFrame == TimeSpan.Zero ? 1.0 / 120 : Math.Max(0, (now - lastFrame).TotalSeconds);
        lastFrame = now;
        if (Pace == 0) { Array.Copy(goal, size, 3); Array.Clear(velocity); }
        else dt /= Pace;
        var settled = true;
        for (var i = 0; i < 3; i++)
        {
            (size[i], velocity[i]) = Spring(size[i], velocity[i], goal[i], dt);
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
        if (settled) Dispatcher.BeginInvoke(Glass, DispatcherPriority.Loaded);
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
}
