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
    // La jauge Steam et ses voisins changent de place sans saut à l’arrivée ou au départ du jeu.
    readonly Dictionary<FrameworkElement, double> compactSlots = [];
    int compactMask;
    bool lastUpright;

    bool ArrangeActivities(FrameworkElement next)
    {
        if (next != Compact || hidden || Pace == 0 || flying)
        {
            compactSlots.Clear();
            return false;
        }
        int mask = 0;
        for (int i = 0; i < Compact.Children.Count; i++)
            if (Compact.Children[i].Visibility == Visibility.Visible) mask |= 1 << i;
        var shift = shown == Compact && compactSlots.Count > 0 && lastUpright == upright && compactMask != mask;
        compactMask = mask;
        lastUpright = upright;
        double Length(FrameworkElement item) => upright ? item.DesiredSize.Height : item.DesiredSize.Width;
        var start = -Length(Compact) / 2;
        foreach (FrameworkElement item in Compact.Children)
        {
            if (item.Visibility != Visibility.Visible)
            {
                compactSlots.Remove(item);
                continue;
            }
            if (shift)
            {
                var known = compactSlots.TryGetValue(item, out var before);
                if (item.RenderTransform is not TranslateTransform move || move.IsFrozen)
                    item.RenderTransform = move = new TranslateTransform();
                var axis = upright ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                var delta = known ? before - start + (double)move.GetValue(axis) : 0;
                move.BeginAnimation(axis, null);
                move.SetValue(axis, delta);
                Tween(move, axis, 0, 205);
                if (!known && item != MiniCover)
                {
                    // Laisser les voisins s'écarter avant de révéler le texte.
                    var wait = Math.Clamp(Length(item) * .85, 45, 136);
                    Reveal(item, 0, wait, wait + 100);
                }
            }
            compactSlots[item] = start;
            start += Length(item);
        }
        return shift;
    }

    void Apply() => LayoutPill(Pill.IsMouseOver);

    void LayoutPill(bool hover)
    {
        if (shuttingDown) return;
        if (titleResize) MiniTitle.Width = double.NaN; // mesurer le prochain titre à sa largeur naturelle
        ClearButton.Visibility = VisibleIf(notes.Count > 0);
        NoAlerts.Visibility = VisibleIf(notes.Count == 0 && string.IsNullOrEmpty(Empty.Text));
        var quiet = Quiet;
        var badge = notes.Count > 0 && !quiet;
        Badge.Visibility = badge ? Visibility.Visible : Visibility.Collapsed;
        Roll(BadgeText, notes.Sum(n => n.Count).ToString(System.Globalization.CultureInfo.CurrentCulture), !expanded && badge);
        Empty.Visibility = Empty.Text != "" ? Visibility.Visible : Visibility.Collapsed; // texte seulement si l'accès est refusé
        NotesHeader.Text = quiet ? Strings.NotificationsQuiet : Strings.Notifications;
        NotesHeader.Foreground = (Brush)FindResource(quiet ? "QuietBlue" : "Dim");
        var showTrack = playing || settings.MediaOnHover && compactPaused;
        var showControls = settings.MediaOnHover && showTrack && hover && !expanded && toast == null;
        MiniControls.Visibility = VisibleIf(showControls);
        MiniCover.Visibility = VisibleIf(showTrack);
        Bars.Visibility = VisibleIf(playing && !showControls);
        MiniTitle.Visibility = VisibleIf(showTrack && !upright);

        var sensing = microphoneApps.Count + cameraApps.Count > 0;
        MicDot.Visibility = microphoneApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CameraDot.Visibility = cameraApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SensorText.Visibility = sensing && Pill.IsMouseOver && !upright ? Visibility.Visible : Visibility.Collapsed;
        Pill.ToolTip = upright && sensing && !expanded && toast == null ? SensorText.Text : null; // debout : la légende en infobulle

        // Rien à montrer : l'île disparaît, et un pixel à alpha 0 laisse passer les clics vers la fenêtre dessous.
        var hide = !expanded && toast == null && !showTrack && !badge && !sensing && steamTransfer == null;
        ArtPlaceholder.Visibility = VisibleIf(BigArt.Fill == NoArt);
        var small = settings.Tiny && !hover;
        SteamChip.Visibility = VisibleIf(steamTransfer != null);
        SteamTitleClip.Visibility = VisibleIf(!small && !upright);
        RefreshSteamVisuals();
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
            NoteScroll.MaxHeight = steamTransfer == null ? 184 : 130;
            if (MixTab.Visibility == Visibility.Visible)
            {
                // Dans la Lite, conserver la place des notifications même pendant la création d'un profil.
                ProfilePanel.Measure(new Size(384,double.PositiveInfinity));
                MixScroll.MaxHeight = Math.Clamp(218 - ProfilePanel.DesiredSize.Height, 90, 216);
            }
            Expanded.Measure(infinite);
            if (NotesSection.Visibility == Visibility.Visible)
            {
                // Quand une longue liste est ouverte, les notifications défilent dans la place restante.
                var fixedHeight = Expanded.DesiredSize.Height - NoteScroll.DesiredSize.Height;
                var roomForNotes = Math.Clamp(Math.Floor(panelHeight - fixedHeight), 46, 184);
                if (NoteScroll.MaxHeight != roomForNotes)
                {
                    NoteScroll.MaxHeight = roomForNotes;
                    NotesSection.InvalidateMeasure();
                    Expanded.InvalidateMeasure();
                    Expanded.Measure(infinite);
                }
            }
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
            var thick = showTrack ? 34 : 28; // la pochette demande un peu plus d'épaisseur
            (next, width, height) = upright
                ? (Compact, Math.Max(thick, Compact.DesiredSize.Width), Math.Max(96, Compact.DesiredSize.Height))
                : (Compact, Math.Max(96, Compact.DesiredSize.Width), thick);
        }
        if (next == Compact)
        {
            if (small && !upright) width = Math.Max(34, Compact.DesiredSize.Width + 3);
            if (showControls && !upright && width > Width - 10 && SensorText.Visibility == Visibility.Visible)
            {
                // Garder le titre si la seule légende du micro ou de la caméra prend trop de place.
                SensorText.Visibility = Visibility.Collapsed;
                Compact.Measure(infinite);
                width = Compact.DesiredSize.Width;
            }
            if (!upright && width > Width - 10)
            {
                SensorText.Visibility = MiniTitle.Visibility = Visibility.Collapsed;
                Compact.Measure(infinite);
                if (Compact.DesiredSize.Width > Width - 10)
                {
                    SteamTitleClip.Visibility = Visibility.Collapsed;
                    SteamTitleClip.SetMotion(0);
                }
                Compact.Measure(infinite);
                // Si la barre rétrécit sous le pointeur, les boutons clignotent entre entrée et sortie.
                width = showControls ? Width - 10 : Math.Min(Width - 10, Math.Max(48, Compact.DesiredSize.Width + 2));
            }
        }
        if (next == Compact) compactHeight = height;
        var radius = expanded ? settings.Radius : Math.Min(width, height) / 2;

        if (ArrangeActivities(next)) titleResize = false;
        else if (goal[0] != width || next != shown || !MiniTitle.IsVisible)
        {
            titleResize = next == Compact && shown == Compact && MiniTitle.IsVisible && !docked &&
                          goal[1] == height && goal[0] > 96 && width > 96 && Pace > 0;
            if (titleResize) titleWidth = MiniTitle.DesiredSize.Width - MiniTitle.Margin.Left - MiniTitle.Margin.Right;
        }
        if (next != shown)
        {
            ClearTransitions();
            BeginCoverFlight(next);
            shown = next;
            Tween(Depth, OpacityProperty, expanded ? 1 : 0, expanded ? 210 : 90);
            foreach (var layer in new FrameworkElement[] { Compact, ToastView, Expanded })
            {
                layer.IsHitTestVisible = layer == next;
                if (layer == next && Pace > 0 && (expanded || flying))
                    Reveal(layer, layer.Opacity, expanded ? 45 : 30, expanded ? 185 : 145);
                else Tween(layer, OpacityProperty, layer == next ? 1 : 0, layer == next ? 135 : 75);
            }
        }
        wave.IsEnabled = Pace > 0 && playing && !showControls && !small && next == Compact && !Fullscreen;

        if (titleResize) MiniTitle.Width = Math.Max(0, titleWidth + size[0] - width);
        if (goal[0] == width && goal[1] == height && goal[2] == radius)
        {
            if (!springing) EndCoverFlight();
            return;
        }
        (goal[0], goal[1], goal[2]) = (width, height, radius);
        if (springing) return;
        springing = true;
        lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += Step;
    }

    // Un seul ressort anime largeur, hauteur et rayon ; il ne tourne que pendant une transition.
    // Solution exacte du ressort à amortissement critique. Même trajectoire à 60 et 144 Hz.
    internal static (double Position, double Speed) Spring(double x, double v, double target, double dt, bool closing = false)
    {
        var rate = closing ? 39 : 30;
        double distance = x - target, slope = v + rate * distance, decay = Math.Exp(-rate * dt);
        return (target + (distance + slope * dt) * decay, (v - rate * slope * dt) * decay);
    }

    bool titleResize;
    double titleWidth;
    void Step(object sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var dt = lastFrame == TimeSpan.Zero ? 1.0 / 120 : Math.Max(0, (now - lastFrame).TotalSeconds);
        lastFrame = now;
        var pace = Pace;
        if (pace == 0) { Array.Copy(goal, size, 3); Array.Clear(velocity); }
        else dt /= pace;
        var settled = true;
        for (var i = 0; i < 3; i++)
        {
            (size[i], velocity[i]) = Spring(size[i], velocity[i], goal[i], titleResize && i == 0 ? dt * .72 : dt, shown == Compact);
            settled &= Math.Abs(goal[i] - size[i]) < .2 && Math.Abs(velocity[i]) < 6;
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
        if (titleResize)
        {
            MiniTitle.Width = settled ? double.NaN : Math.Max(0, titleWidth + size[0] - goal[0]);
            if (settled) titleResize = false;
        }
        Pill.CornerRadius = new CornerRadius(size[2]);
        if (Pill.Clip is not RectangleGeometry clip || clip.IsFrozen) Pill.Clip = clip = new RectangleGeometry();
        clip.Rect = new Rect(0, 0, size[0], size[1]);
        clip.RadiusX = clip.RadiusY = size[2];
        if (settled) EndCoverFlight();
        else PositionCover(dt);
        PlacePill();
        if (settled)
        {
            Dispatcher.BeginInvoke(Glass, DispatcherPriority.Loaded);
            if (pointerOnOpen != null) Dispatcher.BeginInvoke(MovePointerToPanel, DispatcherPriority.Loaded);
        }
    }

    // Une seule horloge pour les quatre barres : elles changent ensemble, donc un seul dessin par tick.
    void Wave()
    {
        EqualizerBars(Environment.TickCount64, 1);
    }

    // level 0 : barres à plat, dans les silences ; level 1 : toute la hauteur, chaque barre à son rythme.
    public static double BarScale(double seconds, int bar, double level = 1)
    {
        var phase = (1 - Math.Cos(Math.PI * seconds / (.3 + .09 * bar))) / 2;
        return .35 + .65 * level * phase;
    }

}
