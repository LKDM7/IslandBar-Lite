using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

public partial class MainWindow
{
    // Repartir de la valeur affichée, même si le geste précédent n'est pas terminé.
    void Tween(DependencyObject target, DependencyProperty property, double to, double ms)
    {
        var from = (double)target.GetValue(property);
        target.SetValue(property, to);
        ((IAnimatable)target).BeginAnimation(property,
            Pace == 0 || ms == 0 || from == to || !double.IsFinite(from) ? null :
            new DoubleAnimation(from, to, Motion(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }

    // Seul le contenu se contracte. La zone cliquable reste immobile sous la souris.
    void ButtonFeedback(object sender, MouseEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (button.Template?.FindName("Feedback", button) is not Border light) return;
        var down = e.RoutedEvent == PreviewMouseLeftButtonDownEvent ||
                   e.RoutedEvent == MouseEnterEvent && button.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed;
        Tween(light, OpacityProperty, down ? .2 : button.IsMouseOver ? .105 : 0, down ? 55 : 105);
        if (button.Template.FindName("Face", button) is not FrameworkElement face) return;
        if (face.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            if (!down) return;
            face.RenderTransformOrigin = new Point(.5, .5);
            face.RenderTransform = scale = new ScaleTransform();
        }
        var factor = down ? 1 - Math.Min(.05, 2 / Math.Max(1, face.ActualWidth)) : 1;
        Tween(scale, ScaleTransform.ScaleXProperty, factor, down ? 65 : 135);
        Tween(scale, ScaleTransform.ScaleYProperty, factor, down ? 65 : 135);
    }

    void MixerHover(object sender, MouseEventArgs e)
    {
        var track = (Grid)sender;
        // La jauge de niveau et celle du son restent superposées.
        foreach (ProgressBar bar in track.Children)
        {
            if (bar.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
            {
                bar.RenderTransformOrigin = new Point(.5, .5);
                bar.RenderTransform = scale = new ScaleTransform();
            }
            Tween(scale, ScaleTransform.ScaleYProperty, track.IsMouseOver ? 1.33 : 1, 120);
        }
    }

    void TrackHover(object sender, MouseEventArgs e)
    {
        var track = (Grid)sender;
        var rail = (Grid)track.Children[0];
        var preview = (Canvas)track.Children[1];
        var over = track.IsMouseOver;
        if (over)
        {
            var fraction = Fraction(e, track);
            Preview(preview, fraction, track == ProgressTrack ? Clock(duration * fraction) : Strings.Percent(fraction * 100));
        }
        Tween(rail.RenderTransform, ScaleTransform.ScaleYProperty, over ? (rail.Height + 2) / rail.Height : 1, 120);
        Tween(preview, OpacityProperty, over ? 1 : 0, 100);
    }


    // La couche sortante ignore la souris : dès le clic, la nouvelle pochette répond.
    void ChangeArt(Brush art, bool newTrack)
    {
        var old = BigArt.Fill;
        MiniArt.Fill = BigArt.Fill = art;
        if (flying) FlyingArt.Fill = art;
        if (!flying && Pace > 0 && old != art && (newTrack || old == NoArt))
        {
            var overlay = expanded ? OldBigArt : OldMiniArt;
            if (overlay.IsVisible)
            {
                overlay.Fill = old;
                var fade = new DoubleAnimation(1, 0, Motion(220)) { FillBehavior = FillBehavior.Stop };
                fade.Completed += (_, _) => overlay.Fill = null;
                overlay.BeginAnimation(OpacityProperty, fade);
            }
        }
        SetAccent(art);
    }
}
