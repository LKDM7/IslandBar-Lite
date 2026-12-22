using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

// Le volume et le temps restant gardent leur valeur exacte. Seule la surface de la jauge ondule.
public sealed class LiquidBar : FrameworkElement
{
    static readonly DependencyProperty FrontProperty = DependencyProperty.Register(
        "Front", typeof(double), typeof(LiquidBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty WaveProperty = DependencyProperty.Register(
        "Wave", typeof(double), typeof(LiquidBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(LiquidBar), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double Level { get; private set; }
    internal double Front => (double)GetValue(FrontProperty);
    long lastWave;

    internal void Pour(double value, double pace, bool dragging = false, bool pulse = false)
    {
        value = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        var delta = value - Level;
        Level = value;
        if (pace <= 0 || !IsVisible || ActualWidth == 0)
        {
            BeginAnimation(FrontProperty, null);
            BeginAnimation(WaveProperty, null);
            SetValue(FrontProperty, value);
            return;
        }
        if (delta == 0 && !pulse) return;
        var from = Front;
        SetValue(FrontProperty, value);
        var distance = (value - from) * ActualWidth;
        // Pendant un glisser, le bord reste sous la souris. Aucun retard sur la valeur envoyée au lecteur.
        BeginAnimation(FrontProperty, dragging || Math.Abs(distance) < .5 ? null :
            new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(165 * pace))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
            });
        var now = Environment.TickCount64;
        if (!pulse && (Math.Abs(distance) < .45 || dragging && now - lastWave < 85)) return;
        lastWave = now;
        var strength = pulse ? .68 : Math.CopySign(Math.Min(1, .52 + Math.Abs(distance) / 18), distance);
        var wave = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        void At(double amplitude, double ms) => wave.KeyFrames.Add(new EasingDoubleKeyFrame(amplitude,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * pace)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        At((double)GetValue(WaveProperty), 0);
        At(strength, 72);
        At(-.46 * strength, 170);
        At(0, 285);
        BeginAnimation(WaveProperty, wave);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var width = ActualWidth * Front;
        var h = ActualHeight;
        if (width <= 0 || h <= 0) return;
        var r = h / 2;
        var wave = (double)GetValue(WaveProperty) * r;
        if (Math.Abs(wave) < .01 || width < 4 * h)
        {
            drawingContext.DrawRoundedRectangle(Fill, null, new Rect(0, 0, width, h), r, r);
            return;
        }
        var end = width - r;
        var span = Math.Min(44, end - r);
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(new Point(r, 0), true, true);
            c.LineTo(new Point(end - span, 0), true, false);
            c.BezierTo(new Point(end - .78 * span, 0), new Point(end - .72 * span, wave),
                new Point(end - .56 * span, .5 * wave), true, false);
            c.BezierTo(new Point(end - .32 * span, -.25 * wave), new Point(end - .28 * span, -2.35 * wave),
                new Point(end, 0), true, false);
            c.ArcTo(new Point(end, h), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            c.BezierTo(new Point(end - .28 * span, h - 1.45 * wave), new Point(end - .65 * span, h + wave),
                new Point(end - span, h), true, false);
            c.LineTo(new Point(r, h), true, false);
            c.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
        }
        path.Freeze();
        drawingContext.DrawGeometry(Fill, null, path);
    }
}
