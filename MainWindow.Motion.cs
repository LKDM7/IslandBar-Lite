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

    bool PointerMotion => Pace > 0 && InputManager.Current.MostRecentInputDevice is not KeyboardDevice;

    // À mi-course, le bord avant est en avance et le bord arrière en retard.
    // Les deux restent entre leurs points de départ et d'arrivée, même en cas d'inversion.
    internal static (double Left, double Width) StretchAtHalf(double left, double width, double x, double target, double limit)
    {
        var right = left + width;
        var advance = Math.Min(limit, .55 * Math.Min(Math.Abs(x - left), Math.Abs(x + target - right)));
        return ((left + x - advance) / 2, (width + target) / 2 + advance);
    }

    void SlidePill(FrameworkElement pill, TranslateTransform move, double x, double width, double ms, double limit)
    {
        var left = move.X;
        var start = pill.Width;
        var mid = StretchAtHalf(left, start, x, width, limit);
        DoubleAnimationUsingKeyFrames Slide(double from, double through, double to)
        {
            if (ms == 0 || Pace == 0 || !double.IsFinite(start) || (from == to && through == to)) return null;
            var frames = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            frames.KeyFrames.Add(new LinearDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(through, KeyTime.FromTimeSpan(Motion(ms * .42)),
                new KeySpline(.32, 0, .56, .65)));
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(Motion(ms)),
                new KeySpline(.24, .65, .35, 1)));
            return frames;
        }
        move.X = x;
        pill.Width = width;
        move.BeginAnimation(TranslateTransform.XProperty, Slide(left, mid.Left, x));
        pill.BeginAnimation(WidthProperty, Slide(start, mid.Width, width));
    }

    // L'icône et son halo suivent la souris à l'intérieur d'une zone de clic fixe.
    void MagnetMove(object sender, MouseEventArgs e)
    {
        if (sender is not Button button || button.ActualWidth is < 24 or > 160 || !expanded ||
            e.StylusDevice != null || !button.IsMouseOver || Pace == 0) return;
        MoveMagnet(button, e.GetPosition(button));
    }

    void MoveMagnet(Button button, Point? pointer)
    {
        if (button.Template?.FindName("Feedback", button) is not Border light ||
            button.Template.FindName("Face", button) is not FrameworkElement face) return;
        if (light.RenderTransform is not TranslateTransform haloMove || haloMove.IsFrozen ||
            face.RenderTransform is not TransformGroup { Children: [ScaleTransform, TranslateTransform offset] })
        {
            if (pointer == null) return;
            light.RenderTransform = haloMove = new TranslateTransform();
            offset = new TranslateTransform();
            face.RenderTransform = new TransformGroup { Children = { PressScale(face), offset } };
        }
        var delta = pointer is Point pt ? pt - new Point(button.ActualWidth / 2, button.ActualHeight / 2) : default;
        var x = Math.Clamp(delta.X * .16, -3.2, 3.2);
        var y = Math.Clamp(delta.Y * .16, -2.4, 2.4);
        var ms = pointer == null ? 160 : 90;
        void Follow(DependencyProperty property, double value)
        {
            if (pointer != null && Math.Abs((double)offset.GetAnimationBaseValue(property) - value) < .24) return;
            Tween(offset, property, value, ms);
            Tween(haloMove, property, value * .6, ms);
        }
        Follow(TranslateTransform.XProperty, x);
        Follow(TranslateTransform.YProperty, y);
    }

    static ScaleTransform PressScale(FrameworkElement face)
    {
        if (face.RenderTransform is TransformGroup { Children: [ScaleTransform first, ..] }) return first;
        if (face.RenderTransform is ScaleTransform scale && !scale.IsFrozen) return scale;
        face.RenderTransformOrigin = new Point(.5, .5);
        face.RenderTransform = scale = new ScaleTransform();
        return scale;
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
        if (button is Button regular && !button.IsMouseOver && light.RenderTransform is TranslateTransform)
            MoveMagnet(regular, null);
        if (!down && face.RenderTransform == Transform.Identity) return;
        var scale = PressScale(face);
        var factor = down ? 1 - Math.Min(.05, 2 / Math.Max(1, face.ActualWidth)) : 1;
        Tween(scale, ScaleTransform.ScaleXProperty, factor, down ? 65 : 135);
        Tween(scale, ScaleTransform.ScaleYProperty, factor, down ? 65 : 135);
    }

    // La première image du menu est ancrée au bouton qui vient de l'ouvrir.
    void OpenFrom(FrameworkElement menu, FrameworkElement button)
    {
        menu.BeginAnimation(OpacityProperty, null);
        menu.RenderTransform = Transform.Identity;
        if (!expanded || !PointerMotion || !button.IsVisible) return;
        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), Expanded);
        var x = Math.Clamp(center.X / Expanded.Width, 0, 1);
        menu.RenderTransformOrigin = new Point(x, 0);
        var grow = new ScaleTransform(.92, .95);
        var offset = new TranslateTransform(0, -6);
        menu.RenderTransform = new TransformGroup { Children = { grow, offset } };
        Tween(grow, ScaleTransform.ScaleXProperty, 1, 200);
        Tween(grow, ScaleTransform.ScaleYProperty, 1, 200);
        Tween(offset, TranslateTransform.YProperty, 0, 185);
        Reveal(menu, .18, 0, 145);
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
        lastPreview = null;
        if (over)
        {
            var fraction = Fraction(e, track);
            Preview(preview, fraction, track == ProgressTrack ? Clock(duration * fraction) : Strings.Percent(fraction * 100));
        }
        Tween(rail.RenderTransform, ScaleTransform.ScaleYProperty, over ? (rail.Height + 2) / rail.Height : 1, 120);
        Tween(preview, OpacityProperty, over ? 1 : 0, 100);
    }


    // Le bord adouci du masque découvre l'image au passage du reflet.
    void Sweep(UIElement layer, System.Windows.Shapes.Rectangle glint, bool incoming, double ms)
    {
        var mask = new LinearGradientBrush(incoming ? Colors.White : Colors.Transparent,
            incoming ? Colors.Transparent : Colors.White, new Point(.33, .45), new Point(.67, .55));
        var slide = new TranslateTransform();
        mask.RelativeTransform = slide;
        layer.OpacityMask = mask;
        var light = new LinearGradientBrush
        {
            StartPoint = mask.StartPoint, EndPoint = mask.EndPoint, RelativeTransform = slide,
            GradientStops = { new(Colors.Transparent, 0), new(Color.FromArgb(68, 255, 255, 255), .5), new(Colors.Transparent, 1) }
        };
        if (glint != null) glint.Fill = light;
        var pass = new DoubleAnimation(-.85, .85, Motion(ms))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        pass.Completed += (_, _) =>
        {
            if (layer.OpacityMask == mask) layer.OpacityMask = null;
            if (glint?.Fill == light) glint.Fill = null;
        };
        slide.BeginAnimation(TranslateTransform.XProperty, pass);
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
                Sweep(overlay, expanded ? BigGlint : MiniGlint, false, 245);
                var fade = new DoubleAnimation(1, 0, Motion(245))
                {
                    FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                fade.Completed += (_, _) => overlay.Fill = null;
                overlay.BeginAnimation(OpacityProperty, fade);
            }
        }
        SetAccent(art);
    }
}
