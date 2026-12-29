using System.Runtime.InteropServices;

namespace IslandBar;

// Le masquage automatique est un réglage d’Explorer commun à tous les écrans.
// On relit Windows à l’ouverture des réglages, sans recopier la préférence dans le profil.
internal static class Taskbar
{
    const uint ABM_GETSTATE = 4;
    const uint ABM_SETSTATE = 10;
    const nint ABS_AUTOHIDE = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct AppBarData
    {
        public uint Size;
        public nint Window;
        public uint Callback, Edge;
        public int Left, Top, Right, Bottom;
        public nint Param;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint FindWindowW(string className, string title);

    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern nint SHAppBarMessage(uint message, ref AppBarData data);

    internal static nint WithAutoHide(nint flags, bool hide) =>
        hide ? flags | ABS_AUTOHIDE : flags & ~ABS_AUTOHIDE;

    // null si Explorer est indisponible. ABM_SETSTATE renvoie toujours TRUE,
    // même en cas de refus. Seule la relecture permet de confirmer le changement.
    public static bool? AutoHide(bool? requested = null)
    {
        var window = FindWindowW("Shell_TrayWnd", null);
        if (window == 0) return null;
        var data = new AppBarData { Size = (uint)Marshal.SizeOf<AppBarData>(), Window = window };
        var flags = SHAppBarMessage(ABM_GETSTATE, ref data);
        if (requested is bool hide && !Trial.Isolated)
        {
            data.Param = WithAutoHide(flags, hide);
            if (data.Param != flags)
            {
                SHAppBarMessage(ABM_SETSTATE, ref data);
                flags = SHAppBarMessage(ABM_GETSTATE, ref data);
            }
        }
        if (FindWindowW("Shell_TrayWnd", null) != window) return null;
        return (flags & ABS_AUTOHIDE) != 0;
    }
}
