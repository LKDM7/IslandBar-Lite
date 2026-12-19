using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

public partial class MainWindow
{
    // Éléments sortants : la valeur et les actions accessibles sont déjà celles du nouvel écran.
    void ClearTransitions()
    {
        while (MotionLayer.Children.Count > 1) MotionLayer.Children.RemoveAt(1);
    }

    // Laisser à l'élément sortant le temps de libérer la place avant de révéler le suivant.
    void Reveal(UIElement element, double from, double wait, double end)
    {
        element.Opacity = 1;
        var frames = new DoubleAnimationUsingKeyFrames { Duration = Motion(end), FillBehavior = FillBehavior.Stop };
        frames.KeyFrames.Add(new LinearDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        frames.KeyFrames.Add(new LinearDoubleKeyFrame(from, KeyTime.FromTimeSpan(Motion(wait))));
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(Motion(end)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        element.BeginAnimation(OpacityProperty, frames);
    }

    void Leave(FrameworkElement copy, Point point, Vector direction, double ms)
    {
        Canvas.SetLeft(copy, point.X);
        Canvas.SetTop(copy, point.Y);
        MotionLayer.Children.Add(copy);
        var move = new TranslateTransform();
        copy.RenderTransform = move;
        if (direction.X != 0) Tween(move, TranslateTransform.XProperty, direction.X, ms);
        if (direction.Y != 0) Tween(move, TranslateTransform.YProperty, direction.Y, ms);
        var fade = new DoubleAnimation(1, 0, Motion(ms));
        fade.Completed += (_, _) => MotionLayer.Children.Remove(copy);
        copy.BeginAnimation(OpacityProperty, fade);
    }

    void Roll(FrameworkElement field, string text, bool visible, bool title = false)
    {
        var label = field as TextBlock;
        var input = field as TextBox;
        var old = label?.Text ?? input.Text;
        if (old == text) return;
        // Les autres vues restent dans l'arbre WPF à opacité nulle. Ne pas recopier leur texte au premier plan.
        if (visible && Pace > 0 && field.IsVisible && shown?.IsAncestorOf(field) == true &&
            field.ActualWidth > 0 && old.Length > 0 &&
            !string.IsNullOrEmpty(text) && !field.IsKeyboardFocusWithin && !hidden)
        {
            var copy = new TextBlock
            {
                Text = old, Width = field.ActualWidth, TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = label?.FontSize ?? input.FontSize, FontWeight = label?.FontWeight ?? input.FontWeight,
                Foreground = label?.Foreground ?? input.Foreground, TextAlignment = label?.TextAlignment ?? input.TextAlignment
            };
            var distance = Math.Min(title ? 9 : 15, field.ActualHeight * .45);
            var ms = title ? 190 : 130;
            Leave(copy, field.TranslatePoint(new Point(), MotionLayer), new Vector(0, -distance), ms * .46);
            var slide = new TranslateTransform(0, distance);
            field.RenderTransform = slide;
            Tween(slide, TranslateTransform.YProperty, 0, ms);
            Reveal(field, 0, ms * .37, ms);
        }
        if (label != null) label.Text = text;
        else input.Text = text;
    }

    // L'élément disparaît immédiatement des données et de Windows. Seule sa représentation finit de glisser.
    void RemoveVisibleNote(Note note, bool all = false)
    {
        if (expanded && Pace > 0 && NoteList.IsVisible && notes.Contains(note) &&
            NoteList.ItemContainerGenerator.ContainerFromItem(note) is FrameworkElement row && row.ActualHeight > 0)
        {
            var where = row.TranslatePoint(new Point(), NoteScroll);
            if (where.Y < NoteScroll.ActualHeight && where.Y + row.ActualHeight > 0)
            {
                var copy = new ContentPresenter
                {
                    Content = note, ContentTemplate = NoteList.ItemTemplate, Width = row.ActualWidth,
                    Clip = new RectangleGeometry(new Rect(0, Math.Max(0, -where.Y), row.ActualWidth,
                        Math.Min(row.ActualHeight, NoteScroll.ActualHeight - where.Y) - Math.Max(0, -where.Y)))
                };
                Leave(copy, row.TranslatePoint(new Point(), MotionLayer), new Vector(48, 0), 110);
                if (!all)
                {
                    for (int i = notes.IndexOf(note) + 1; i < notes.Count; i++)
                    {
                        if (NoteList.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement below) break;
                        if (below.TranslatePoint(new Point(), NoteScroll).Y > NoteScroll.ActualHeight + row.ActualHeight) break;
                        var move = new TranslateTransform(0, row.ActualHeight);
                        below.RenderTransform = move;
                        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Motion(155))
                        {
                            BeginTime = Motion(65), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        });
                    }
                }
            }
        }
        notes.Remove(note);
        if (notes.Count == 0 && expanded && Pace > 0 && NoteList.IsVisible) Reveal(NoAlerts, 0, 90, 195);
    }

    // Les lignes sont recréées quand les réglages sont relus. Conserver la dernière position par libellé.
    readonly Dictionary<string, bool> switchStates = new();
    void SwitchChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not Border { DataContext: Choice choice, Child: FrameworkElement knob } track) return;
        var on = choice.On;
        if (track.Tag is not bool state || state != on) return;
        if (knob.RenderTransform is TranslateTransform old && (double)old.GetAnimationBaseValue(TranslateTransform.XProperty) == (on ? 12 : 0)) return;
        var was = switchStates.GetValueOrDefault(choice.Name, on);
        switchStates[choice.Name] = on;
        var animate = was != on && expanded && track.IsVisible && PointerMotion;
        var move = knob.RenderTransform as TranslateTransform;
        if (move == null || move.IsFrozen)
            knob.RenderTransform = move = new TranslateTransform(was ? 12 : 0, 0);
        SlidePill(knob, move, on ? 12 : 0, 14, animate ? 210 : 0, 6);
        var green = ((SolidColorBrush)FindResource("SwitchOn")).Color;
        var gray = Color.FromArgb(64, 255, 255, 255);
        var brush = new SolidColorBrush(on ? green : gray);
        track.Background = brush;
        if (animate) brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(was ? green : gray, brush.Color, Motion(155)) { FillBehavior = FillBehavior.Stop });
    }

    void SectionChanged(object sender, RoutedEventArgs e)
    {
        var header = (ToggleButton)sender;
        if (header.Parent is not StackPanel parent) return;
        var body = (FrameworkElement)parent.Children[parent.Children.IndexOf(header) + 1];
        var open = header.IsChecked == true;
        var animate = expanded && header.IsVisible && Pace > 0 && parent.ActualWidth > 0 &&
                      InputManager.Current.MostRecentInputDevice is not KeyboardDevice;
        if (header.Template?.FindName("Chevron", header) is FrameworkElement chevron)
        {
            if (chevron.RenderTransform is not RotateTransform rotation || rotation.IsFrozen)
                chevron.RenderTransform = rotation = new RotateTransform();
            Tween(rotation, RotateTransform.AngleProperty, open ? 180 : 0, animate ? 165 : 0);
        }
        var from = body.Visibility == Visibility.Collapsed ? 0 :
            double.IsFinite(body.Height) ? body.Height : body.ActualHeight;
        body.BeginAnimation(HeightProperty, null);
        body.Visibility = VisibleIf(open || animate);
        body.IsHitTestVisible = open;
        if (!animate) return;
        body.Measure(new Size(parent.ActualWidth, double.PositiveInfinity));
        var height = Math.Max(0, body.DesiredSize.Height - body.Margin.Top - body.Margin.Bottom);
        var slide = new DoubleAnimation(from, open ? height : 0, Motion(open ? 200 : 145))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        slide.Completed += (_, _) =>
        {
            if (header.IsChecked != true) body.Visibility = Visibility.Collapsed;
        };
        body.BeginAnimation(HeightProperty, slide);
    }
}
