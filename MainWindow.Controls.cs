using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace IslandBar;

public partial class MainWindow
{
    // --- Actions ---

    async void Control(Func<Session, Windows.Foundation.IAsyncOperation<bool>> action)
    {
        var target = session;
        if (target == null) return;
        await Safe(async () => await action(target));
        await Task.Delay(200); // laisse le lecteur publier son nouvel état
        MusicMoved(now: false);
        Poll();
    }

    void PlayPause(object sender, RoutedEventArgs e) => Control(s => s.TryTogglePlayPauseAsync());
    void Prev(object sender, RoutedEventArgs e) => Control(s => s.TrySkipPreviousAsync());
    void Next(object sender, RoutedEventArgs e) => Control(s => s.TrySkipNextAsync());

    static double Fraction(MouseEventArgs e, FrameworkElement track) =>
        track.ActualWidth > 0 ? Math.Clamp(e.GetPosition(track).X / track.ActualWidth, 0, 1) : 0;

    // Au survol, un repère et une bulle montrent où mènerait le clic.
    Canvas lastPreview;
    long previewTime;
    double previewX;

    void Preview(Canvas overlay, double fraction, string text)
    {
        var (knob, bubble) = ((FrameworkElement)overlay.Children[0], (Border)overlay.Children[1]);
        var x = fraction * ((FrameworkElement)overlay.Parent).ActualWidth;
        var label = (TextBlock)bubble.Child;
        if (label.Text != text)
        {
            label.Text = text;
            // Mesurer le nouveau libellé dès ce mouvement, avant la prochaine passe de mise en page.
            bubble.InvalidateMeasure();
            bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        Canvas.SetLeft(bubble, x - bubble.DesiredSize.Width / 2);
        Canvas.SetLeft(knob, x - knob.Width / 2);
        var now = Environment.TickCount64;
        var dt = now - previewTime;
        if (lastPreview == overlay && dt < 12 && Pace > 0) return;
        var tilt = lastPreview == overlay && dt is >= 12 and < 120 && Pace > 0
            ? Math.Clamp((x - previewX) / dt * 5, -8, 8) : 0;
        (lastPreview, previewX, previewTime) = (overlay, x, now);
        if (bubble.RenderTransform is not RotateTransform rotation || rotation.IsFrozen)
        {
            bubble.RenderTransformOrigin = new Point(.5, 1);
            bubble.RenderTransform = rotation = new RotateTransform();
        }
        if (tilt == 0) { rotation.BeginAnimation(RotateTransform.AngleProperty, null); return; }
        var swing = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        swing.KeyFrames.Add(new LinearDoubleKeyFrame(rotation.Angle, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        swing.KeyFrames.Add(new EasingDoubleKeyFrame(tilt, KeyTime.FromTimeSpan(Motion(60)), new QuadraticEase()));
        swing.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(Motion(240)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        rotation.BeginAnimation(RotateTransform.AngleProperty, swing);
    }

    void SeekFromMouse(MouseEventArgs e)
    {
        var fraction = Fraction(e, ProgressTrack);
        ProgressScale.ScaleX = fraction;
        TimeNow.Text = Clock(duration * fraction);
    }

    void SeekDown(object sender, MouseButtonEventArgs e)
    {
        if (!seekable || session == null || !ProgressTrack.CaptureMouse()) return;
        StopProgress();
        SeekFromMouse(e);
    }

    void CancelSeek()
    {
        if (ProgressTrack.IsMouseCaptured) ProgressTrack.ReleaseMouseCapture();
    }

    void SeekDrag(object sender, MouseEventArgs e)
    {
        if (ProgressTrack.IsMouseCaptured) SeekFromMouse(e);
        var fraction = Fraction(e, ProgressTrack);
        Preview(ProgressPreview, fraction, Clock(duration * fraction));
    }

    // On ne saute qu'au relâchement : un lecteur n'aime pas recevoir une position à chaque pixel.
    void SeekUp(object sender, MouseButtonEventArgs e)
    {
        if (!ProgressTrack.IsMouseCaptured) return;
        CancelSeek();
        if (!expanded || !seekable || !ProgressTrack.IsVisible || duration != time?.EndTime) return;
        var target = duration * ProgressScale.ScaleX;
        Control(s => s.TryChangePlaybackPositionAsync(target.Ticks));
    }

    // Sans session audio reconnue pour cette app, la ligne reste cachée : rien d'autre n'est jamais réglé à sa place.
    // Les flux du lecteur sont cherchés une fois (ouverture du panneau, autre morceau, lecture ou pause) puis gardés :
    // parcourir les sessions audio à chaque seconde, ou à chaque pixel du curseur, coûte de la mémoire à Windows.
    List<AppVolume.ISimpleAudioVolume> volumes;
    int volumeMisses; // recherches vides d'affilée, voir Volumes

    // Une recherche sans résultat n'est pas gardée : le flux s'ouvre parfois un instant après le début de la lecture.
    // Trois au plus jusqu'au prochain changement : un lecteur dont le nom d'appli n'est pas un processus (Lecteur multimédia)
    // ferait sinon parcourir toutes les sessions audio à chaque seconde.
    List<AppVolume.ISimpleAudioVolume> Volumes()
    {
        if (volumes != null || session == null || volumeMisses >= 3) return volumes ?? [];
        var found = AppVolume.Volumes(session.SourceAppUserModelId);
        if (found.Count > 0) (volumes, volumeMisses) = (found, 0);
        else volumeMisses++;
        return found;
    }

    // Lecture, morceau ou sortie qui change, flux fermé : les flux du lecteur sont à rechercher.
    void ForgetVolumes() => (volumes, volumeMisses) = (null, 0);

    // L'appli ouvre son flux sur la nouvelle sortie un instant après le changement : le volume (et l'égaliseur) le recherchent alors.
    async void OutputMoved()
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        ForgetVolumes();
    }

    void RefreshVolume()
    {
        float? level = null;
        try
        {
            if (Volumes().Count > 0)
            {
                Volumes()[0].GetMasterVolume(out var read); // une appli garde le même niveau sur tous ses flux : SetVolume les règle ensemble
                level = read;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            ForgetVolumes(); // flux fermé : recherché au passage suivant
            Log(ex);
        }
        VolumeRow.Visibility = level == null ? Visibility.Collapsed : Visibility.Visible;
        if (level != null) ShowVolume(level.Value);
    }

    void ShowVolume(double level)
    {
        VolumeLevel.Pour(level, expanded && PointerMotion ? Pace : 0, VolumeTrack.IsMouseCaptured);
        VolumeText.Text = Strings.Percent(level * 100);
    }

    void SetVolume(double level)
    {
        if (session == null || VolumeRow.Visibility != Visibility.Visible) return;
        level = Math.Clamp(level, 0, 1);
        ShowVolume(level);
        try { AppVolume.Write(Volumes(), (float)level, muted: false); } // comme le mixeur : bouger le curseur remet le son
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            ForgetVolumes();
            Log(ex);
        }
    }

    void VolumeFromMouse(MouseEventArgs e) => SetVolume(Fraction(e, VolumeTrack));

    void VolumeDown(object sender, MouseButtonEventArgs e)
    {
        VolumeTrack.CaptureMouse();
        VolumeFromMouse(e);
    }

    void VolumeDrag(object sender, MouseEventArgs e)
    {
        if (VolumeTrack.IsMouseCaptured) VolumeFromMouse(e);
        var fraction = Fraction(e, VolumeTrack);
        Preview(VolumePreview, fraction, Strings.Percent(fraction * 100));
    }

    void VolumeUp(object sender, MouseButtonEventArgs e) => VolumeTrack.ReleaseMouseCapture();

    // shortcut: lu à l'ouverture du panneau seulement ; une sortie branchée panneau ouvert attend l'ouverture suivante
    void RefreshOutput()
    {
        try
        {
            outputs = AppVolume.Outputs();
            var current = AppVolume.DefaultOutput();
            OutputText.Text = outputs.Find(o => o.Id == current)?.Name;
            OutputRow.Visibility = outputs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log(ex);
            OutputRow.Visibility = Visibility.Collapsed;
        }
    }

    void ChooseOutput(AudioOutput output)
    {
        try
        {
            AppVolume.SetDefaultOutput(output.Id);
            OutputMoved();
            OutputText.Text = output.Name;
            Unfold(OutputMenu);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { Log(ex); }
    }
}
