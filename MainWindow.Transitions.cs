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

    void Leave(FrameworkElement copy, Point point, Vector direction, double ms, double opacity = 1)
    {
        Canvas.SetLeft(copy, point.X);
        Canvas.SetTop(copy, point.Y);
        MotionLayer.Children.Add(copy);
        var move = new TranslateTransform();
        copy.RenderTransform = move;
        if (direction.X != 0) Tween(move, TranslateTransform.XProperty, direction.X, ms);
        if (direction.Y != 0) Tween(move, TranslateTransform.YProperty, direction.Y, ms);
        var fade = new DoubleAnimation(opacity, 0, Motion(ms));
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

    // La ligne capture la souris : le relâchement peut avoir lieu hors de la barre.
    sealed class NoteSlide(Grid row, Note note, Point start, bool bubble)
    {
        public readonly Grid Row = row;
        public readonly Note Note = note;
        public readonly Point Start = start;
        public readonly bool Bubble = bubble;
        public readonly TranslateTransform Move = new();
        public bool Moved, Vertical;
        public double Threshold => Math.Clamp(Row.ActualWidth * .22, 48, 88);
        public bool Ready(Vector delta) => Math.Abs(Move.X) >= Threshold && Math.Abs(delta.X) >= Math.Abs(delta.Y);
        public void Hint(bool ready)
        {
            if (Row.Tag is not TextBlock hint) return;
            hint.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            if (ready) hint.HorizontalAlignment = Move.X > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }
    }

    NoteSlide noteSlide;
    bool notePressed;

    void NotePress(object sender, MouseButtonEventArgs e)
    {
        var row = (Grid)sender;
        if (row.DataContext is not Note note || e.Handled) return;
        hold.Stop();
        notePressed = true;
        e.Handled = true;
        if (!row.CaptureMouse()) return;
        var slide = noteSlide = new NoteSlide(row, note, e.GetPosition(this), !expanded);
        row.RenderTransform = slide.Move;
        row.BeginAnimation(OpacityProperty, null);
        row.Opacity = 1;
    }

    void NoteDrag(object sender, MouseEventArgs e)
    {
        if (noteSlide is not { } slide || sender != slide.Row) return;
        e.Handled = true;
        if (e.LeftButton != MouseButtonState.Pressed) { CancelNoteSlide(slide); return; }
        var delta = e.GetPosition(this) - slide.Start;
        MoveNoteSlide(slide, delta);
    }

    static void MoveNoteSlide(NoteSlide slide, Vector delta)
    {
        if (!slide.Moved)
        {
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            slide.Moved = true;
            slide.Vertical = Math.Abs(delta.Y) > Math.Abs(delta.X);
        }
        if (slide.Vertical) return;
        slide.Move.X = Math.Clamp(delta.X, -slide.Row.ActualWidth, slide.Row.ActualWidth);
        var ready = slide.Ready(delta);
        slide.Hint(ready);
        slide.Row.Opacity = ready ? .55 : 1 - .2 * Math.Min(1, Math.Abs(slide.Move.X) / slide.Threshold);
    }

    void NoteRelease(object sender, MouseButtonEventArgs e)
    {
        if (noteSlide is not { } slide || sender != slide.Row) return;
        e.Handled = true;
        FinishNoteSlide(slide, e.GetPosition(this) - slide.Start);
    }

    void FinishNoteSlide(NoteSlide slide, Vector delta)
    {
        MoveNoteSlide(slide, delta);
        var note = slide.Note;
        var current = ReferenceEquals(slide.Row.DataContext, note) && slide.Row.IsVisible &&
            (slide.Bubble ? !expanded && ReferenceEquals(toast, note)
                          : expanded && NoteList.IsVisible && notes.Any(n => ReferenceEquals(n, note)));
        var dx = slide.Move.X;
        if (!current || slide.Moved && !slide.Ready(delta))
        {
            CancelNoteSlide(slide);
            return;
        }

        noteSlide = null;
        slide.Hint(false);
        slide.Row.ReleaseMouseCapture();
        if (slide.Bubble) toast = null;
        if (!slide.Moved) OpenNote(note);
        else
        {
            if (slide.Bubble)
                Tween(slide.Move, TranslateTransform.XProperty, Math.Sign(dx) * slide.Row.ActualWidth, 140);
            Dismiss(note, offset: dx);
        }
        Apply();
    }

    void CancelNoteSlide(NoteSlide slide)
    {
        noteSlide = null;
        slide.Hint(false);
        if (slide.Row.IsMouseCaptured) slide.Row.ReleaseMouseCapture();
        Tween(slide.Move, TranslateTransform.XProperty, 0, 155);
        Tween(slide.Row, OpacityProperty, 1, 135);
    }

    void NoteCaptureLost(object sender, MouseEventArgs e)
    {
        if (noteSlide is { } slide && slide.Row == sender && e.OriginalSource == sender)
            CancelNoteSlide(slide);
    }

    void NoteReused(object sender, DependencyPropertyChangedEventArgs e)
    {
        var row = (Grid)sender;
        if (noteSlide is { } slide && slide.Row == row) CancelNoteSlide(slide);
        row.RenderTransform = Transform.Identity;
        row.BeginAnimation(OpacityProperty, null);
        row.Opacity = 1;
    }

    // L'élément disparaît immédiatement des données et de Windows. Seule sa représentation finit de glisser.
    void RemoveVisibleNote(Note note, bool all = false, double offset = 0)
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
                var start = row.TranslatePoint(new Point(offset, 0), MotionLayer);
                var travel = offset == 0 ? 48 : Math.Sign(offset) * row.ActualWidth - offset;
                Leave(copy, start, new Vector(travel, 0), offset == 0 ? 110 : 160, offset == 0 ? 1 : .55);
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
