using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

public partial class MainWindow
{
    // Deux quadrilatères forment le triangle, puis se séparent pour former les barres de pause.
    static readonly Point[] playPoints = [new(1,0), new(8,4.2), new(8,14.8), new(1,19),
                                          new(8,4.2), new(17,9.5), new(17,9.5), new(8,14.8)];
    static readonly Point[] pausePoints = [new(1,0), new(6.5,0), new(6.5,19), new(1,19),
                                           new(10.5,0), new(16,0), new(16,19), new(10.5,19)];
    bool? pauseShown;
    void ShowPlayIcon(bool pause)
    {
        if (pauseShown == pause) return;
        MiniPlay.ToolTip = pause ? "Pause" : Strings.ResumeMusic;
        var points = pause ? pausePoints : playPoints;
        var animate = pauseShown.HasValue && Pace > 0 && expanded && PlayIcon.IsVisible;
        pauseShown = pause;
        if (PlayIcon.Data is not PathGeometry shape)
        {
            shape = new PathGeometry { FillRule = FillRule.Nonzero };
            for (int i = 0; i < 2; i++)
                shape.Figures.Add(new PathFigure(default, [new LineSegment(), new LineSegment(), new LineSegment()], true));
            PlayIcon.Data = shape;
        }
        for (int i = 0; i < points.Length; i++)
        {
            var figure = shape.Figures[i / 4];
            Animatable part = i % 4 == 0 ? figure : figure.Segments[i % 4 - 1];
            var property = i % 4 == 0 ? PathFigure.StartPointProperty : LineSegment.PointProperty;
            var from = (Point)part.GetValue(property);
            part.SetValue(property, points[i]);
            part.BeginAnimation(property, animate ? new PointAnimation(from, points[i], Motion(170))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            } : null);
        }
        SizeCover();
    }

    void CoverHover(object sender, MouseEventArgs e) => SizeCover();

    void SizeCover()
    {
        var zoom = BigArt.IsMouseOver && HasPlayer ? 1.055 : HasPlayer && !playing ? .93 : 1;
        if (BigArt.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
            BigArt.RenderTransform = scale = new ScaleTransform();
        Tween(scale, ScaleTransform.ScaleXProperty, zoom, 190);
        Tween(scale, ScaleTransform.ScaleYProperty, zoom, 190);
    }

    // Une seule pochette reste visible pendant le passage entre les deux formats.
    bool flying;
    double coverMix, coverSpeed, compactHeight;
    void BeginCoverFlight(FrameworkElement next)
    {
        var opening = next == Expanded && shown == Compact;
        if (!(opening || shown == Expanded && next == Compact) || !playing || BigArt.Fill == NoArt ||
            !MiniCover.IsVisible || !BigArt.IsVisible || Pace == 0 || hidden || !IsLoaded)
        {
            EndCoverFlight();
            return;
        }
        if (!flying) (coverMix, coverSpeed) = (opening ? 0 : 1, 0);
        flying = true;
        if (opening) compactHeight = goal[1];
        MiniCover.Opacity = BigArt.Opacity = 0;
        ClearOldArt();
        FlyingArt.Fill = BigArt.Fill;
        FlyingArt.Visibility = Visibility.Visible;
        PositionCover(0);
    }

    void PositionCover(double dt)
    {
        if (!flying) return;
        if (!playing || !BigArt.IsVisible || !MiniCover.IsVisible || BigArt.Fill == NoArt)
        {
            EndCoverFlight();
            return;
        }
        (coverMix, coverSpeed) = Spring(coverMix, coverSpeed, expanded ? 1 : 0, dt, !expanded);
        double Mix(double a, double b) => a + (b - a) * Math.Clamp(coverMix, 0, 1);
        var small = MiniArt.TranslatePoint(new Point(), Compact);
        var large = BigArt.TranslatePoint(new Point(), Expanded);
        var side = Mix(22, 70);
        var x = Mix(small.X + Compact.Margin.Left - Compact.DesiredSize.Width / 2, large.X - Expanded.Width / 2);
        var y = Mix(small.Y + Compact.Margin.Top + (compactHeight - Compact.DesiredSize.Height) / 2, large.Y);
        FlyingArt.Width = FlyingArt.Height = side;
        FlyingArt.RadiusX = FlyingArt.RadiusY = Mix(6,16);
        Canvas.SetLeft(FlyingArt, Math.Clamp(size[0] / 2 + x, 0, Math.Max(0, size[0] - side - 1)));
        Canvas.SetTop(FlyingArt, Math.Clamp(y, 0, Math.Max(0, size[1] - side - 1)));
    }

    void ClearOldArt()
    {
        if (OldMiniArt.Fill == null && OldBigArt.Fill == null) return;
        OldMiniArt.BeginAnimation(OpacityProperty, null);
        OldBigArt.BeginAnimation(OpacityProperty, null);
        OldMiniArt.OpacityMask = OldBigArt.OpacityMask = null;
        MiniGlint.Fill = BigGlint.Fill = null;
        OldMiniArt.Fill = OldBigArt.Fill = null;
    }

    void EndCoverFlight()
    {
        if (!flying) return;
        flying = false;
        FlyingArt.Visibility = Visibility.Collapsed;
        FlyingArt.Fill = null;
        MiniCover.Opacity = BigArt.Opacity = 1;
    }

    // L'échantillonnage audio garde sa cadence. Le rendu interpole les niveaux entre deux relevés.
    void EqualizerBar(int i, double value)
    {
        var bar = barScales[i];
        var before = bar.ScaleY;
        if (Math.Abs(value - before) < .002) return;
        bar.ScaleY = value;
        bar.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(before, value,
            TimeSpan.FromMilliseconds(value > before ? 65 : 125)) { FillBehavior = FillBehavior.Stop });
    }
}
