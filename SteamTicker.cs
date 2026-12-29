using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

// Le cadre garde sa place dans la barre. Seul le texte trop long se déplace.
public sealed class SteamTicker : Decorator
{
    readonly TranslateTransform shift = new();
    (string Text, double Overflow, double Speed) running;
    double speed;

    internal void SetMotion(double pace)
    {
        double next = pace == 0 ? 0 : pace < 1 ? 44 : 32;
        if (next == speed) return;
        speed = next;
        Stop();
        InvalidateMeasure();
    }

    void Stop()
    {
        running = default;
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        OpacityMask = null;
        if (Child?.RenderTransform == shift) Child.RenderTransform = Transform.Identity;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (speed == 0 || Child == null) return base.MeasureOverride(constraint);
        Child.Measure(new Size(double.PositiveInfinity, constraint.Height));
        return new Size(Math.Min(constraint.Width, Child.DesiredSize.Width), Child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is not TextBlock text) return base.ArrangeOverride(arrangeSize);
        var overflow = text.DesiredSize.Width - arrangeSize.Width;
        if (speed == 0 || overflow < 1 || arrangeSize.Width < 1)
        {
            if (running != default) Stop();
            return base.ArrangeOverride(arrangeSize);
        }
        // Aux deux extrémités, la première et la dernière lettre restent entièrement lisibles.
        const double edge = 6;
        text.Arrange(new Rect(edge, 0, text.DesiredSize.Width, arrangeSize.Height));
        overflow += 2 * edge;
        var key = (text.Text, overflow, speed);
        if (running == key && text.RenderTransform == shift) return arrangeSize;
        running = key;
        text.RenderTransform = shift;
        var fade = Math.Min(.2, edge / arrangeSize.Width);
        OpacityMask = new LinearGradientBrush(new GradientStopCollection
        {
            new(Colors.Transparent, 0), new(Colors.White, fade),
            new(Colors.White, 1 - fade), new(Colors.Transparent, 1)
        }, 0);
        var end = 1.15 + Math.Max(.55, overflow / speed);
        var slide = new DoubleAnimationUsingKeyFrames
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            Duration = TimeSpan.FromSeconds(end + .65)
        };
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.15))));
        slide.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(end))));
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
        return arrangeSize;
    }
}
