using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;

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
    (int Width, int Height, int Radius) glassShape;
    bool noBlur, shuttingDown;

    // Des contours de moins en moins opaques, sans flouter le texte et les icônes du panneau.
    void InitDepth()
    {
        foreach (byte alpha in new byte[] { 52, 40, 31, 24, 18, 13, 9, 6, 4, 2 })
            Depth.Children.Add(new Border
            {
                BorderThickness = new Thickness(1.3),
                BorderBrush = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0))
            });
        Pill.SizeChanged += (_, _) =>
        {
            if (expanded || Depth.Opacity > 0) PositionDepth();
            if (settings.Frost) Glass();
        };
    }

    void PositionDepth()
    {
        var at = Pill.TranslatePoint(new Point(), Depth);
        for (int i = 0; i < Depth.Children.Count; i++)
        {
            var ring = (Border)Depth.Children[i];
            var extent = i + 1;
            Canvas.SetLeft(ring, at.X - extent);
            Canvas.SetTop(ring, at.Y - extent * .52);
            ring.Width = Pill.ActualWidth + extent * 2;
            ring.Height = Pill.ActualHeight + extent * 2;
            ring.CornerRadius = new CornerRadius(Pill.CornerRadius.TopLeft + extent);
        }
    }

    bool OutsidePill(nint coordinates)
    {
        if (Depth.Opacity == 0 || !IsLoaded || Pill.IsMouseCaptured) return false;
        var point = Pill.PointFromScreen(new Point((short)coordinates, (short)(coordinates >> 16)));
        return !(Pill.Clip?.FillContains(point) ?? new Rect(Pill.RenderSize).Contains(point));
    }

    [DllImport("user32")] static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32")] static extern nint GetAncestor(nint window, uint flags);
    const uint GA_ROOT = 2, SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    static readonly nint HWND_TOPMOST = -1;
    const int WS_EX_TOPMOST = 8;

    static nint WindowOver(FrameworkElement face)
    {
        if (!face.IsVisible || face.ActualWidth < 1 || face.ActualHeight < 1) return 0;
        var center = face.PointToScreen(new Point(face.ActualWidth / 2, face.ActualHeight / 2));
        var hit = WindowFromPoint(new System.Drawing.Point((int)Math.Round(center.X), (int)Math.Round(center.Y)));
        return hit == 0 ? 0 : GetAncestor(hit, GA_ROOT);
    }

    // Un jeu fenêtré peut passer devant une autre fenêtre « toujours visible ».
    // Ne corriger que le recouvrement réel, sans activer l'île ni déplacer le jeu.
    bool RestoreMusicLayer(nint front, int state)
    {
        if (front == 0 || state is QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE ||
            shuttingDown || hidden || !playing || expanded || toast != null || !IsVisible || Pill.IsMouseCaptured) return false;
        var bar = new WindowInteropHelper(this).Handle;
        if (front == bar || (GetWindowLongPtrW(front, GWL_EXSTYLE) & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return false;
        const uint flags = SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        bool RaiseIfCovered(nint hwnd, FrameworkElement face)
        {
            if (WindowOver(face) != front || GetWindowThreadProcessId(front, out var pid) == 0 || IsViseur(pid)) return false;
            return SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
        }
        var raised = RaiseIfCovered(bar, Pill);
        if (raised && glass != 0) Glass();
        foreach (var copy in mirrors)
            if (copy.Content is FrameworkElement face)
                raised |= RaiseIfCovered(new WindowInteropHelper(copy).Handle, face);
        return raised;
    }

    void CheckMusicLayer()
    {
        if (Trial.Test || !playing || expanded || hidden || toast != null || shuttingDown) return;
        var front = GetForegroundWindow();
        if (front == 0 || GetWindowThreadProcessId(front, out var pid) == 0 || pid == Environment.ProcessId) return;
        // La grande majorité des fenêtres restent derrière l'île, sans test de recouvrement.
        if ((GetWindowLongPtrW(front, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0 &&
            (GetWindowLongPtrW(new WindowInteropHelper(this).Handle, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0) return;
        if (SHQueryUserNotificationState(out var state) == 0) RestoreMusicLayer(front, state);
    }

    void RemoveGlass()
    {
        if (glass != 0) DestroyWindow(glass);
        glass = 0;
        glassShape = default;
    }

    void Glass()
    {
        if (shuttingDown || !settings.Frost || hidden || !IsLoaded || noBlur || !IsVisible || Pill.ActualWidth < 1)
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
        int w = (int)Math.Round(Pill.ActualWidth * scale.DpiScaleX), h = (int)Math.Round(Pill.ActualHeight * scale.DpiScaleY);
        int r = (int)Math.Round(size[2] * 2 * scale.DpiScaleX);
        // Un simple déplacement conserve la région déjà confiée à Windows.
        if (glassShape != (w, h, r))
        {
            var region = CreateRoundRectRgn(0, 0, w + 1, h + 1, r, r);
            if (region == 0 || SetWindowRgn(glass, region, true) == 0)
            { if (region != 0) DeleteObject(region); RemoveGlass(); return; }
            glassShape = (w, h, r);
        }
        if (!SetWindowPos(glass, new WindowInteropHelper(this).Handle, (int)where.X, (int)where.Y, w, h, 0x0050))
            RemoveGlass();
    }
}
