using System.Globalization;

namespace IslandBar;

// Français si Windows est en français, anglais sinon. Deux langues seulement : pas besoin de fichiers de ressources.
public static class Strings
{
    static bool French => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";

    internal static string T(string french, string english) => French ? french : english;

    public static string Studio => T("Apparence et raccourcis", "Appearance and shortcuts");
    public static string Previous => T("Précédent", "Previous");
    public static string PlayPause => T("Lecture / pause", "Play / pause");
    public static string MediaOnHover => T("Commandes musicales au survol", "Music controls on hover");
    public static string MediaOnHoverHint => T("Titre précédent, lecture, pause et titre suivant.", "Previous track, play, pause and next track.");
    public static string ResumeMusic => T("Reprendre la lecture", "Resume playback");
    public static string Next => T("Suivant", "Next");
    public static string Settings => T("Réglages", "Settings");
    public static string HiddenPreview => T("Nouvelle notification", "New notification");
    public static string ClearHint => T("Effacer aussi du centre de notifications Windows", "Also clear from Windows Notification Center");
    public static string Clear => T("Effacer", "Clear");
    public static string Notifications => "Notifications";
    public static string NothingPlaying => T("Rien en lecture", "Nothing playing");
    public static string AutoPlayer => T("Lecteur automatique", "Automatic player");
    public static string Automatic => T("Automatique", "Automatic");
    public static string NoPlayers => T("Lance une lecture pour voir le lecteur ici.", "Start playback to see the player here.");
    public static string Quit => T("Quitter IslandBar Lite", "Quit IslandBar Lite");
    public static string AccessDenied => T("Accès refusé : Paramètres Windows › Confidentialité › Notifications", "Access denied: Windows Settings › Privacy › Notifications");
    public static string DoNotDisturb => T("Ne pas déranger", "Do not disturb");
    public static string NotificationsQuiet => $"{Notifications} · {DoNotDisturb}";
    public static string Always => T("Toujours", "Always");
    public static string InFullScreen => T("En plein écran", "In full screen");
    public static string Off => T("Désactivé", "Off");
    public static string On => T("Activé", "On");
    public static string HideTaskbar => T("Masquer automatiquement la barre des tâches", "Automatically hide the taskbar");
    public static string TaskbarHint => T("Windows garde ce choix après la fermeture de Lite", "Windows keeps this setting after you quit Lite");
    public static string TaskbarUnavailable => T("Explorateur indisponible. Rouvre les réglages.", "Explorer unavailable. Reopen settings.");
    public static string TaskbarFailed => T("Modification refusée. Vérifie les réglages Windows.", "Change failed. Check Windows settings.");
    public static string FlatOnSide => T("Barre horizontale sur les côtés", "Horizontal bar on the sides");
    public static string FlatOnSideHint => T("Posée contre un côté, elle ne se met plus debout", "Against a side of the screen, it no longer stands up");
    public static string ShowFrom => T("Applications", "Apps");
    public static string OutOf(int part, int total) => T($"{part} sur {total}", $"{part} of {total}");
    public static string NoApps => T("Aucune application pour l'instant", "No apps yet");
    public static string ScreenLabel => T("Écran", "Screen");
    public static string Home => T("Accueil", "Home");
    public static string MemoTab => T("Bloc-notes", "Notepad");
    public static string EmptyMemo => T("Écris une note…", "Write a note…");
    public static string ShelfTab => T("Étagère", "Shelf");
    public static string MixTab => T("Mixeur", "Mixer");
    public static string NoMix => T("Aucune appli n'a de son ouvert pour l'instant.", "No app has sound open right now.");
    public static string SystemSounds => T("Sons système", "System sounds");
    public static string MuteApp => T("Couper ou remettre le son", "Mute or unmute");
    public static string ShelfGroup => T("FICHIERS", "FILES");
    public static string Shelved(int count) => count > 1 ? T($"{count} fichiers sur l'étagère", $"{count} files on the shelf") : T("Sur l'étagère", "On the shelf");
    public static string ShelfItemHint => T("Clic : ouvrir · clic droit : afficher dans le dossier · glisser : déposer ailleurs", "Click: open · right-click: show in folder · drag: drop elsewhere");
    public static string DragAll => T("⠿ Tout glisser", "⠿ Drag all");
    public static string DragAllHint => T("Glisse ce bouton pour déposer tous les fichiers d'un coup", "Drag this button to drop every file at once");
    public static string RemoveAll => T("Tout retirer", "Remove all");
    public static string Remove => T("Retirer de l'étagère (le fichier reste où il est)", "Remove from the shelf (the file stays where it is)");
    public static string NoShots => T("Utilise Win + Maj + S pour faire une capture.", "Press Win + Shift + S to take a screenshot.");
    public static string CaptureTitle => T("Captures", "Screenshots");
    public static string SelectShots => T("Sélectionner", "Select");
    public static string SelectAllShots => T("Tout sélectionner", "Select all");
    public static string SelectShotsHint => T(
        "Ctrl + clic pour sélectionner · Maj + clic pour étendre\nCtrl + A pour tout sélectionner · Maj + glisser pour tout emporter",
        "Ctrl + click to select · Shift + click for a range\nCtrl + A to select all · Shift + drag for all");
    public static string ShotFolder => T("Dossier", "Folder");
    public static string DeleteShot => T("Mettre à la corbeille", "Move to the Recycle Bin");
    public static string DeleteAllShots => T("Tout supprimer", "Delete all");
    public static string ConfirmDeleteShots(int count) => T(
        $"Mettre {count} capture{(count > 1 ? "s" : "")} à la corbeille ?", $"Move {count} screenshot{(count == 1 ? "" : "s")} to the Recycle Bin?");
    public static string Checklist => T("☐ Case", "☐ Checkbox");
    public static string ChecklistHint => T("Ajoute ou retire une case sur la ligne. Clic sur une case : cochée. Entrée : case suivante.", "Adds or removes a box on the line. Click a box to tick it. Enter: next box.");
    public static string CopyAll => T("Tout copier", "Copy all");
    public static string Copied => T("Copié", "Copied");
    public static string MemoNotSaved => T("Note non enregistrée. Nouvelle tentative dans 5 s. Copie ton texte avant de quitter.", "Note not saved. Retrying in 5 seconds. Copy your text before quitting.");
    public static string MemoUnreadable => T("Impossible de lire notes.txt. Vérifie l’accès au fichier et relance IslandBar.", "Can't read notes.txt: nothing is changed until the island restarts.");
    public static string GroupNotifications => T("NOTIFICATIONS", "NOTIFICATIONS");
    public static string GroupSystem => T("SYSTÈME", "SYSTEM");
    public static string ClickToInstall => T("Clique pour l'installer", "Click to install");
    public static string Downloading => T("Téléchargement en cours…", "Downloading…");
    public static string UpdateFailed => T("Mise à jour impossible", "Update failed");
    public static string HotkeyTaken => T("Raccourci indisponible. IslandBar Lite est peut-être déjà ouverte.", "Shortcut unavailable. IslandBar Lite may already be running.");

    public static string VersionAvailable(string version) => T($"Version {version} disponible", $"Version {version} available");
    public static string CheckUpdates => T("Rechercher une mise à jour", "Check for updates");
    public static string Checking => T("Recherche…", "Checking…");
    public static string UpToDate(string version) => T($"{version} · à jour", $"{version} · up to date");
    public static string CheckFailed => T("Impossible de vérifier", "Couldn't check");
    public static string InstallVersion(string version) => T($"Installer la version {version}", $"Install version {version}");
    public static string Percent(double value) => French ? $"{value:0} %" : $"{value:0}%";
    public static string Microphone(string apps) => T($"Micro : {apps}", $"Microphone: {apps}");
    public static string Camera(string apps) => T($"Caméra : {apps}", $"Camera: {apps}");
    public static string Screen(int number, bool primary) => T($"Écran {number}", $"Screen {number}") + (primary ? T(" (principal)", " (main)") : "");
}
