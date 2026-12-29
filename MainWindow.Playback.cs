using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace IslandBar;

public partial class MainWindow
{
    static bool IsPlaying(Session s) => s.GetPlaybackInfo()?.PlaybackStatus == PlaybackStatus.Playing;

    public static string Clock(TimeSpan t) => $"{(long)t.TotalMinutes}:{t.Seconds:00}";

    // Windows prévient quand un lecteur change de morceau, d'état ou de position : la musique n'est relue qu'à ce moment-là,
    // pas chaque seconde. Ces appels arrivent sur les fils de Windows : ils ne font que lever un drapeau.
    const int MusicCheckEvery = 5; // relevé de secours, en secondes : un événement perdu ne fige pas la barre plus longtemps
    const int ArtTries = 10; // pochette publiée après le titre : redemandée chaque seconde, mais pas sans fin à un lecteur qui n'en a pas
    List<Session> followed = []; // gardés : sans référence, le ramasse-miettes couperait les abonnements
    int musicMoved = 1, playersMoved = 1, titleMoved, timeMoved, pollQueued, musicAge, artTries;
    GlobalSystemMediaTransportControlsSessionTimelineProperties time; // position lue en dernier, voir ShowProgress
    bool HasPlayer => session != null;
    bool seekable;
    double playbackRate = 1, runningRate;

    // now : le relevé part tout de suite, sans attendre le prochain passage.
    void MusicMoved(bool now = true)
    {
        Volatile.Write(ref musicMoved, 1);
        if (!now || Interlocked.Exchange(ref pollQueued, 1) == 1) return; // un changement de morceau lève plusieurs événements : un seul relevé
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(200); // laisse le lecteur publier la suite (pochette, position), comme après un clic, voir Control
            Volatile.Write(ref pollQueued, 0);
            Poll();
        }, DispatcherPriority.Background);
    }

    void PlayerMoved(Session player, object e) => MusicMoved();
    // Certains lecteurs publient leur position chaque seconde : elle ne se voit que panneau ouvert, voir PollMusic.
    void TimeMoved(Session player, object e) => Volatile.Write(ref timeMoved, 1);
    void TitleMoved(Session player, object e)
    {
        Volatile.Write(ref titleMoved, 1);
        MusicMoved();
    }

    void FollowPlayers(IReadOnlyList<Session> players)
    {
        foreach (var old in followed)
        {
            try
            {
                old.PlaybackInfoChanged -= PlayerMoved;
                old.MediaPropertiesChanged -= TitleMoved;
                old.TimelinePropertiesChanged -= TimeMoved;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ObjectDisposedException) { } // lecteur fermé : plus rien à détacher
        }
        followed = [.. players];
        foreach (var player in followed)
        {
            player.PlaybackInfoChanged += PlayerMoved;
            player.MediaPropertiesChanged += TitleMoved;
            player.TimelinePropertiesChanged += TimeMoved;
        }
    }

    void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        Volatile.Write(ref playersMoved, 1);
        MusicMoved();
    }

    void CurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => MusicMoved();

    async Task PollMusic()
    {
        if (media == null)
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            media = manager;
            media.SessionsChanged += SessionsChanged;
            media.CurrentSessionChanged += CurrentChanged;
        }
        var moved = Interlocked.Exchange(ref musicMoved, 0) == 1 || expanded && Interlocked.Exchange(ref timeMoved, 0) == 1;
        var artMissing = session != null && BigArt.Fill == NoArt && artTries < ArtTries;
        if (moved || artMissing || ++musicAge >= MusicCheckEvery)
        {
            musicAge = 0;
            try { await ReadMusic(); }
            catch
            {
                Volatile.Write(ref musicMoved, 1); // lecteur figé ou fermé en pleine lecture : à relire au passage suivant
                Volatile.Write(ref titleMoved, 1); // son signal a peut-être été pris juste avant l'échec
                throw;
            }
        }
        ShowProgress();
    }

    // Deux sessions Windows peuvent porter le même identifiant d'application.
    // Garder le choix en mémoire uniquement tant que le lecteur est disponible.
    internal readonly record struct PlayerId(string Source, int Index);
    PlayerId? preferredPlayer;

    internal static T SelectPlayer<T>(IReadOnlyList<T> players, ref PlayerId? preferred,
        Func<T, string> source, Func<T, bool> isPlaying, Func<T> current, T pinned = null) where T : class
    {
        if (players.Count == 0)
        {
            preferred = null;
            return null;
        }
        if (preferred is { } id)
        {
            // Windows peut réordonner les sessions d'une même appli. Une fois la sélection
            // effectuée, suivre la session elle-même, pas la position d'une autre lecture.
            var index = 0;
            foreach (var player in players)
            {
                if (source(player) != id.Source) continue;
                if (pinned != null ? ReferenceEquals(player, pinned) : index == id.Index)
                {
                    preferred = id with { Index = index };
                    return player;
                }
                index++;
            }
            preferred = null;
        }
        return players.FirstOrDefault(isPlaying) ?? current() ?? players[0];
    }

    // Garder le lecteur en pause accessible au survol, sans afficher toutes les sessions
    // inactives que Windows fournit au démarrage.
    bool compactPaused;
    void SetPlayState(bool active, bool paused, bool switched)
    {
        compactPaused = paused && (preferredPlayer != null || !switched && (playing || compactPaused));
        playing = active;
        ShowPlayIcon(playing);
    }

    void ClearTrack()
    {
        compactPaused = false;
        CancelSeek();
        trackKey = null;
        track = null;
        TrackTitle.Text = Strings.NothingPlaying;
        TrackArtist.Text = MiniTitle.Text = "";
        ClearOldArt();
        MiniArt.Fill = BigArt.Fill = NoArt;
        SetAccent(NoArt);
    }

    async Task ReadMusic()
    {
        var players = media.GetSessions();
        var changed = Interlocked.Exchange(ref playersMoved, 0) == 1 || !players.SequenceEqual(followed);
        if (changed) FollowPlayers(players);
        var wasPlaying = playing;
        var previous = session;
        session = SelectPlayer(players, ref preferredPlayer, p => p.SourceAppUserModelId, IsPlaying, media.GetCurrentSession, previous);
        ShowPlayerName();
        var retitled = Interlocked.Exchange(ref titleMoved, 0) == 1;
        if (PlayerDrawer.IsVisible && (changed || retitled)) ListPlayers();
        var switched = session != previous;
        if (switched)
        {
            ForgetVolumes();
            CancelSeek();
            StopProgress();
            TimeRow.Visibility = Visibility.Collapsed;
        }
        var playback = session?.GetPlaybackInfo();
        SetPlayState(playback?.PlaybackStatus == PlaybackStatus.Playing, playback?.PlaybackStatus == PlaybackStatus.Paused, switched);
        if (playing != wasPlaying) ForgetVolumes(); // un flux de son s'ouvre ou se ferme avec la lecture, voir RefreshVolume
        BigArt.Cursor = session != null ? Cursors.Hand : null;
        if (switched) SizeCover();

        if (playback == null)
        {
            ClearTrack();
            TimeRow.Visibility = Visibility.Collapsed;
            (time, volumes) = (null, null);
            return;
        }

        // Relire le titre coûte 0,4 ms : seulement s'il a pu changer. Le lecteur l'a signalé, c'est un autre lecteur, une
        // autre durée (le morceau suivant), la pochette manque encore, ou en secours tous les TrackCheckEvery relevés.
        time = session.GetTimelineProperties();
        seekable = playback.Controls.IsPlaybackPositionEnabled;
        playbackRate = playback.PlaybackRate is double rate and > 0 and <= 16 ? rate : 1;
        var shape = (session.SourceAppUserModelId, time.StartTime, time.EndTime);
        if (!seekable || duration != time.EndTime) CancelSeek();
        if (switched || track == null || retitled || shape != trackShape || BigArt.Fill == NoArt || ++trackAge >= TrackCheckEvery)
        {
            var source = session;
            var properties = await source.TryGetMediaPropertiesAsync().AsTask().WaitAsync(PlayerTimeout);
            if (session != source) return;
            if (properties == null)
            {
                ClearTrack();
                return;
            }
            track = properties;
            (trackShape, trackAge) = (shape, 0);
        }
        var key = $"{session.SourceAppUserModelId}|{track.Title}|{track.Artist}";
        // Certains lecteurs publient la pochette après le titre : on la redemande tant qu'elle manque.
        // Signalé sans que le titre change : c'est souvent la pochette, publiée un instant après lui.
        if (switched || key != trackKey || BigArt.Fill == NoArt || retitled)
        {
            var next = switched || key != trackKey;
            if (next) // autre morceau, peut-être un autre onglet : autre flux de son
            {
                CancelSeek();
                StopProgress();
                artTries = 0;
                ForgetVolumes();
            }
            trackKey = key;
            Roll(TrackTitle, track.Title, expanded, title: true);
            Roll(TrackArtist, track.Artist, expanded, title: true);
            Roll(MiniTitle, track.Title, !expanded, title: true);
            if (next && !expanded && playing) Apply(); // ne pas attendre le chargement de la pochette
            var art = await LoadArt(track);
            if (session == null) return;
            if (next || art != NoArt) ChangeArt(art, next);
            if (BigArt.Fill == NoArt) artTries++;
        }
    }

    // Chaque seconde, panneau ouvert seulement : la position avance d'après la dernière lue, sans rien redemander au lecteur.
    void ShowProgress()
    {
        if (!expanded || !HasPlayer || time == null) return;
        if (duration != time.EndTime) StopProgress();
        duration = time.EndTime;
        var finite = duration > TimeSpan.Zero && duration < TimeSpan.MaxValue;
        TimeRow.Visibility = VisibleIf(finite);
        if (!finite) return;
        ProgressTrack.IsHitTestVisible = seekable;
        ProgressTrack.Cursor = seekable ? Cursors.Hand : null;
        if (ProgressTrack.IsMouseCaptured) return; // le curseur tenu à la souris ne doit pas revenir en arrière
        var rate = playing ? playbackRate : 0;
        var position = PlaybackPosition(time.Position, DateTimeOffset.Now - time.LastUpdatedTime, duration, rate);
        RunProgress(position, rate);
        Roll(TimeNow, Clock(position), expanded && playing);
        TimeEnd.Text = Clock(time.EndTime);
    }

    internal static TimeSpan PlaybackPosition(TimeSpan position, TimeSpan elapsed, TimeSpan end, double rate)
    {
        if (end <= TimeSpan.Zero) return TimeSpan.Zero;
        if (!double.IsFinite(rate) || rate < 0) rate = 0;
        var seconds = position.TotalSeconds + Math.Max(0, elapsed.TotalSeconds) * rate;
        return seconds >= end.TotalSeconds ? end : TimeSpan.FromSeconds(Math.Max(0, seconds));
    }

    // WPF anime la jauge entre les relevés. La vitesse d'animation du Studio ne change jamais celle du morceau.
    void RunProgress(TimeSpan position, double rate)
    {
        var fraction = position / duration;
        if (rate <= 0 || Pace == 0 || !expanded || !ProgressTrack.IsVisible || position >= duration ||
            (duration - position).TotalSeconds / rate >= TimeSpan.MaxValue.TotalSeconds)
        {
            StopProgress();
            ProgressScale.ScaleX = fraction;
            return;
        }
        if (runningRate == rate && Math.Abs(ProgressScale.ScaleX - fraction) * duration.TotalSeconds < .12) return;
        runningRate = rate;
        ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(fraction, 1, (duration - position) / rate));
    }

    void StopProgress()
    {
        if (runningRate == 0) return;
        runningRate = 0;
        var position = ProgressScale.ScaleX;
        ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ProgressScale.ScaleX = position;
    }

    void SetAccent(Brush art)
    {
        var color = art is ImageBrush { ImageSource: BitmapSource image } ? Accent(Pixels(image)) : Colors.White;
        Color? next = art == NoArt ? null : color;
        if (artwork == next) return;
        artwork = next;
        Paint(transition: true);
    }

    static byte[] Pixels(BitmapSource image)
    {
        const double Side = 24; // assez pour la couleur dominante, sans parcourir une pochette entière
        var small = new TransformedBitmap(image, new ScaleTransform(Side / image.PixelWidth, Side / image.PixelHeight));
        var converted = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        return pixels;
    }

    // La teinte vive la plus présente, sans moyenne qui virerait au gris, éclaircie pour rester lisible sur le noir.
    public static Color Accent(byte[] bgra)
    {
        const double Gray = 24, White = .25;
        var bins = new Dictionary<int, (double Weight, double R, double G, double B)>();
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            var weight = (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) * bgra[i + 3] / 255.0;
            if (weight < Gray) continue;
            var bin = r >> 5 << 6 | g >> 5 << 3 | b >> 5;
            bins.TryGetValue(bin, out var sum);
            bins[bin] = (sum.Weight + weight, sum.R + r * weight, sum.G + g * weight, sum.B + b * weight);
        }
        if (bins.Count == 0) return Colors.White;
        var best = bins.Values.MaxBy(s => s.Weight);
        var peak = Math.Max(best.R, Math.Max(best.G, best.B));
        byte Light(double channel) => (byte)Math.Round(255 * (channel / peak * (1 - White) + White));
        return Color.FromRgb(Light(best.R), Light(best.G), Light(best.B));
    }

    // En cas d'échec, NoArt plutôt que la pochette du morceau précédent : elle sera redemandée au passage suivant.
    async Task<Brush> LoadArt(GlobalSystemMediaTransportControlsSessionMediaProperties track)
    {
        if (track.Thumbnail == null) return NoArt;
        try
        {
            using var timeout = new CancellationTokenSource(PlayerTimeout);
            using var thumbnail = await track.Thumbnail.OpenReadAsync().AsTask(timeout.Token).WaitAsync(timeout.Token);
            var length = thumbnail.Size;
            if (length is 0 or > 8 * 1024 * 1024) return NoArt;
            using var source = thumbnail.AsStreamForRead();
            var bytes = new byte[(int)length];
            await source.ReadExactlyAsync(bytes, timeout.Token).AsTask().WaitAsync(timeout.Token);
            using var copy = new MemoryStream(bytes, writable: false);
            return new ImageBrush(Decode(copy)) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex)
        {
            Log(ex);
            return NoArt;
        }
    }

    // 128 par défaut : le double de la plus grande pochette affichée ; une image 720p prendrait 3,7 Mo.
    static BitmapImage Decode(Stream stream, int width = 128)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

}
