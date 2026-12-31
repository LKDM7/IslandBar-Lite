using System.IO;
using System.Windows.Media.Imaging;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace IslandBar;

public partial class MainWindow
{
    // Sans avatar, la notification reste affichée avec son initiale.
    string LoadTag(uint notificationId)
    {
        try { return Avatars.TagFor(notificationId); }
        catch (Exception ex) { Log(ex); return null; }
    }

    BitmapImage LoadAvatar(uint notificationId)
    {
        try { return LoadImage(Avatars.PathFor(notificationId)); }
        catch (Exception ex)
        {
            Log(ex); // base de notifications illisible
            return null;
        }
    }

    // Image absente ou abîmée : la pastille garde l'initiale, et l'écoute des scripts continue.
    BitmapImage LoadImage(string path)
    {
        if (path == null) return null;
        try
        {
            using var file = File.OpenRead(path);
            return Decode(file);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; } // Chrome efface ses images de notification : rien d'anormal
        catch (Exception ex)
        {
            Log(ex);
            return null;
        }
    }

    void AccessLost()
    {
        listener = null;
        Empty.Text = Strings.AccessDenied;
        try { settings.SetBanners(show: true); }
        catch (Exception ex) { Log(ex); }
    }

    async Task PollNotifications()
    {
        // Sans accès aux notifications de Windows, rien à rattraper : les messages des scripts s'affichent tout de suite.
        if (listener == null) firstNotificationPoll = false;
        else if (firstNotificationPoll || NotificationsMoved())
        {
            // Avec un délai : un service de notifications figé ne doit pas arrêter toute la boucle (musique, minuteur, quotas).
            IReadOnlyList<UserNotification> current;
            try
            {
                if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) { AccessLost(); return; }
                current = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask().WaitAsync(PlayerTimeout);
            }
            catch (UnauthorizedAccessException) { AccessLost(); return; }
            if (shuttingDown || listener == null) return;
            foreach (var n in current.OrderBy(n => n.CreationTime))
            {
                if (!seen.Add(n.Id)) continue;
                // Discord retire parfois ses toasts lui-même : on garde notre copie jusqu'à ce qu'ils soient lus.
                try
                {
                    var id = n.AppInfo?.AppUserModelId;
                    if (id == null) continue;
                    var name = AppName(n);
                    if (!Wanted(id, name)) continue;
                    var texts = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric).GetTextElements().Select(t => t.Text).ToList();
                    Show(Note.From(texts, n.CreationTime.LocalDateTime, name) with { AppId = id, Ids = [n.Id], Avatar = LoadAvatar(n.Id), Tag = IsDiscord(id) ? LoadTag(n.Id) : null });
                }
                catch (Exception ex)
                {
                    Log(ex);
                    // Lue trop tôt, Windows l'écrivait encore : elle sera relue aux prochains relevés. Tant qu'elle est
                    // récente seulement, sinon une notification vraiment illisible serait relue et journalisée sans fin.
                    if (DateTimeOffset.Now - n.CreationTime < RereadFor) seen.Remove(n.Id);
                }
            }
            seen.IntersectWith(current.Select(n => n.Id)); // sortie du centre de notifications, une notification n'y revient jamais
            firstNotificationPoll = false;
        }
        // Suivi à chaque relevé, même liste vide ou en ne pas déranger : sinon une appli devant depuis une heure passerait
        // pour ouverte à l'instant, et la notification qu'elle vient d'envoyer pour déjà lue.
        var process = ForegroundProcess();
        if (notes.Count == 0 || Quiet) return; // ne pas déranger : les notifications sont gardées pour après, pas lues
        // Ouvrir l'appli vaut lecture, pour ce qui est arrivé avant : une notification reçue pendant qu'on y est déjà
        // (un mail Chrome pendant une vidéo) n'a pas été vue, elle reste.
        foreach (var read in notes.Where(n => n.FromProcess(process) && n.When < foregroundSince).ToList()) Dismiss(read);
    }

    // Effacée ou lue dans l'île : elle quitte aussi le centre de notifications, sinon le prochain lancement la relit et la remet.
    void Dismiss(Note note, bool all = false, double offset = 0)
    {
        RemoveVisibleNote(note, all, offset);
        if (listener == null || Trial.Isolated) return;
        foreach (var id in note.Ids)
        {
            try { listener.RemoveNotification(id); }
            catch (Exception ex) { Log(ex); }
        }
    }

    // GetNotificationsAsync est l'appel le plus cher de l'île (23 ms de processeur avec un centre bien rempli) : on attend
    // que la base de Windows bouge. Son journal change 30 à 50 ms après une notif et reste immobile sinon (vérifié sur 90 s) ;
    // le relevé de secours, toutes les minutes, couvre un Windows qui ferait autrement.
    bool NotificationsMoved()
    {
        var wal = new FileInfo(NotificationWal);
        var stamp = wal.Exists ? (wal.Length, wal.LastWriteTimeUtc) : default;
        if (stamp != notificationStamp) (notificationStamp, followUps) = (stamp, 2); // deux lectures : Windows peut écrire avant de publier
        if (followUps == 0 && ++idlePolls < FullCheckEvery) return false;
        if (followUps > 0) followUps--;
        idlePolls = 0;
        return true;
    }

    // Toute appli s'affiche d'office : le menu sert à retirer celles qu'on ne veut pas voir.
    bool Wanted(string id, string name)
    {
        if (settings.Apps.TryGetValue(id, out var app))
        {
            if (app.Name != null) return app.Show;
            // Prise sans nom (au démarrage, ou par l'autre version) : le menu peut maintenant la montrer.
            settings.Apps[id] = app with { Name = name };
            SaveSettings(); // pas Save : une erreur d'écriture ferait perdre cette notification
            return app.Show;
        }
        settings.Apps[id] = new(name, true, Settings.BannerOff(id));
        // Enregistrée avant de couper sa bannière : après un arrêt brutal, --restore-banners doit la connaître. Réglages
        // illisibles ou écriture ratée : Windows garde sa bannière, et la notification s'affiche quand même dans l'île.
        try
        {
            settings.Save();
            if (!settings.Unreadable) Settings.SetBanner(id, show: false);
        }
        catch (Exception ex) { Log(ex); }
        FillSettings();
        return true;
    }

    void Show(Note note, bool localUpdate = false, bool silent = false)
    {
        var same = notes.FirstOrDefault(note.SameChat);
        if (same != null)
        {
            notes.Remove(same);
            // Seuls les Id encore dans le centre de notifications : une longue conversation n'en accumule pas des centaines.
            note = note with { Count = same.Count + 1, Avatar = note.Avatar ?? same.Avatar, Ids = [.. same.Ids.Where(seen.Contains), .. note.Ids] };
        }
        notes.Insert(0, note);
        while (notes.Count > MaxNotes) notes.RemoveAt(notes.Count - 1);
        // La première lecture ignore les anciennes alertes Windows, pas une nouvelle version.
        if (silent || (firstNotificationPoll && !localUpdate) || expanded || Quiet) return;
        toast = note;
        toastUntil = DateTime.Now.AddSeconds(ToastSeconds);
    }

    // Windows lève une erreur pour certaines applis sans nom déclaré : la notification reste utile avec son identifiant.
    static string AppName(UserNotification n)
    {
        try { return n.AppInfo.DisplayInfo.DisplayName; }
        catch (Exception) { return n.AppInfo.AppUserModelId; }
    }

    static bool IsDiscord(string appId) => appId.Contains("discord", StringComparison.OrdinalIgnoreCase);

    // Jeu ou vidéo en plein écran, présentation, ou choix manuel : les notifications attendent dans le badge.
    static bool Fullscreen => SHQueryUserNotificationState(out var state) == 0
        && state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;

    // Certains jeux, applis et overlays font croire à Windows qu'ils sont en plein écran : le réglage permet de l'ignorer.
    bool Quiet => settings.Quiet || settings.QuietFullscreen && Fullscreen;

    // Le nom ne change qu'avec la fenêtre : le relire chaque seconde coûtait un relevé de tous les processus (0,4 ms).
    static nint foregroundWindow;
    static string foregroundName = "";
    static DateTime foregroundSince = DateTime.MinValue; // passage de la fenêtre au premier plan, vu au relevé suivant
    static bool foregroundKnown; // la fenêtre trouvée au lancement n'a pas été « ouverte » : rien n'est lu avant un changement

    static string ForegroundProcess()
    {
        var window = GetForegroundWindow();
        if (window == foregroundWindow) return foregroundName;
        if (GetWindowThreadProcessId(window, out var pid) == 0) return "";
        // L'île elle-même (panneau ouvert, éditeur de capture) : revenir ensuite à l'appli n'est pas l'ouvrir, ses notifications restent.
        if (pid == Environment.ProcessId) return foregroundName;
        foregroundSince = foregroundKnown ? DateTime.Now : DateTime.MinValue;
        foregroundKnown = true;
        (foregroundWindow, foregroundName) = (window, AppVolume.ProcessName(pid));
        return foregroundName;
    }
}
