using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace IslandBar;

public partial class MainWindow
{
    // Une surface indépendante, découpée aux dimensions exactes de l'île. La fenêtre WPF
    // transparente couvre une zone bien plus grande, qui doit rester nette et cliquable.
    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct CompositionData { public int Attribute; public nint Data; public int Size; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowExW(uint ex, string type, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint instance, nint arg);
    [DllImport("user32")] static extern bool SetWindowCompositionAttribute(nint hwnd, ref CompositionData data);
    [DllImport("user32")] static extern bool SetWindowPos(nint hwnd, nint behind, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32")] static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32")] static extern nint CreateRoundRectRgn(int x, int y, int right, int bottom, int rx, int ry);
    [DllImport("gdi32")] static extern bool DeleteObject(nint handle);
    nint glass;
    bool noBlur, shuttingDown;

    void RemoveGlass()
    {
        if (glass != 0) DestroyWindow(glass);
        glass = 0;
    }

    void Glass()
    {
        if (shuttingDown || !settings.Frost || hidden || springing || !IsLoaded || noBlur || !IsVisible || Pill.ActualWidth < 1)
        { RemoveGlass(); return; }
        if (glass == 0)
        {
            glass = CreateWindowExW(0x080000A8, "STATIC", "", 0x88000000, 0, 0, 1, 1, 0, 0, 0, 0);
            if (glass == 0) { noBlur = true; return; }
            var p = new AccentPolicy { State = 3 };
            var data = new CompositionData { Attribute = 19, Size = Marshal.SizeOf<AccentPolicy>() };
            data.Data = Marshal.AllocHGlobal(data.Size);
            try
            {
                Marshal.StructureToPtr(p, data.Data, false);
                noBlur = !SetWindowCompositionAttribute(glass, ref data);
            }
            catch (EntryPointNotFoundException) { noBlur = true; }
            finally { Marshal.FreeHGlobal(data.Data); }
            if (noBlur) { RemoveGlass(); return; }
        }
        var where = Pill.PointToScreen(new Point());
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Round(Pill.Width * scale.DpiScaleX), h = (int)Math.Round(Pill.Height * scale.DpiScaleY);
        int r = (int)Math.Round(size[2] * 2 * scale.DpiScaleX);
        var region = CreateRoundRectRgn(0, 0, w + 1, h + 1, r, r);
        if (region == 0 || SetWindowRgn(glass, region, true) == 0)
        { if (region != 0) DeleteObject(region); RemoveGlass(); return; }
        SetWindowPos(glass, new WindowInteropHelper(this).Handle, (int)where.X, (int)where.Y, w, h, 0x0050);
    }
}
