using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace IslandBar;

// Barre posée contre un côté de l'écran : elle se met debout (ou reste couchée, voir Settings.FlatOnSide), et la bulle
// comme le panneau s'ouvrent vers l'intérieur, à la hauteur où on l'a lâchée.
public partial class MainWindow
{
    const double SideSnap = 60; // un bout de la barre lâché à moins de 60 px d'un côté : elle s'y colle, voir Monitors.SideOf
    bool docked; // collée à un côté, voir Center
    bool upright; // barre debout, voir Orient
    double anchor; // milieu de la barre debout, en hauteur dans la fenêtre, voir Monitors.Docked
    double room = double.PositiveInfinity; // hauteur d'écran utile sous le haut de la fenêtre, barre debout
    List<Monitor> dragScreens;

    internal static double Attraction(double distance)
    {
        var amount = Math.Clamp(1 - Math.Abs(distance) / SideSnap, 0, 1);
        return distance * amount * amount;
    }

    double MagneticPull(Vector offset)
    {
        if (dragScreens == null || Pace == 0) return 0;
        var scale = Scale(dragScreens);
        var (from, to) = BarSpan();
        from += offset.X;
        to += offset.X;
        var screen = Monitors.Nearest(dragScreens, (from + to) / 2 * scale, (Top + grip.Y + offset.Y) * scale);
        return Attraction(screen.Left / scale + 6 - from) + Attraction((screen.Left + screen.Width) / scale - 6 - to);
    }

    void FinishSnap()
    {
        BeginAnimation(LeftProperty, null);
        BeginAnimation(TopProperty, null);
    }

    // L'ancre finale est déjà enregistrée. Seule la fin du trajet est amortie au lâcher.
    void SnapToEdge(Point before)
    {
        UpdateLayout();
        if (expanded) PositionDepth();
        if (Pace == 0) return;
        var center = new Point(Pill.ActualWidth / 2, Pill.ActualHeight / 2);
        var delta = Pill.PointFromScreen(before) - center;
        if (delta.Length < 1) return;
        if (delta.Length > 90) delta *= 90 / delta.Length;
        void Settle(DependencyProperty property, double value, double distance)
        {
            if (Math.Abs(distance) < 1) return;
            BeginAnimation(property, new DoubleAnimation(value + distance, value, Motion(190))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
        }
        Settle(LeftProperty, Left, delta.X);
        Settle(TopProperty, Top, delta.Y);
    }

    // Les éléments de la barre minimale s'empilent de haut en bas ; leurs écarts passent de la largeur à la hauteur.
    void Orient(bool stand)
    {
        if (stand == upright) return;
        upright = stand;
        Transpose(Compact);
        Compact.Orientation = stand ? Orientation.Vertical : Orientation.Horizontal;
        foreach (FrameworkElement child in Compact.Children)
        {
            Transpose(child);
            child.HorizontalAlignment = HorizontalAlignment.Center; // sans effet couchée ; debout, le badge s'étirerait
        }
    }

    static void Transpose(FrameworkElement element)
    {
        var margin = element.Margin;
        element.Margin = new Thickness(margin.Top, margin.Left, margin.Bottom, margin.Right);
    }

    // Collée à un côté, la barre grandit autour de son milieu sans sortir de l'écran, à 6 px du côté comme elle l'est du haut.
    void PlacePill()
    {
        if (!docked) return;
        var top = Monitors.PillTop(anchor, size[1], room, Height);
        Pill.Margin = settings.Side == Side.Left ? new Thickness(6, top, 0, 0) : new Thickness(0, top, 6, 0);
    }

    // Où se trouve la barre fermée, en largeur, quelle que soit sa forme du moment : panneau ouvert ou bulle, on la
    // déplace aussi, mais c'est la barre fermée qu'on colle ou décolle d'un côté.
    (double From, double To) BarSpan()
    {
        var width = Math.Max(upright ? 28 : 96, Compact.DesiredSize.Width); // debout : son épaisseur ; couchée : sa longueur
        if (!docked) return (Left + Width / 2 - width / 2, Left + Width / 2 + width / 2);
        return settings.Side == Side.Left ? (Left + 6, Left + 6 + width) : (Left + Width - 6 - width, Left + Width - 6);
    }
}
