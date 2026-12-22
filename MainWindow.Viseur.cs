using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace IslandBar;

public partial class MainWindow
{
    [DllImport("user32")] static extern bool IsWindowVisible(nint window);

    readonly DispatcherTimer captureFocus = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(90) };
    nint viseurWindow;
    uint viseurPid;
    long focusDeadline;

    void StopCaptureFocus()
    {
        captureFocus.Stop();
        viseurWindow = 0;
        viseurPid = 0;
        focusDeadline = 0;
    }

    bool CanTrackCaptureFocus()
    {
        return expanded && !shuttingDown;
    }

    void CaptureFocusTick(object sender, EventArgs e)
    {
        if (IsActive || !CanTrackCaptureFocus()) StopCaptureFocus();
        else CheckCaptureFocus(GetForegroundWindow(), Environment.TickCount64);
    }

    // Après Deactivated, aucun autre événement WPF ne signale le passage de Viseur
    // à une application tierce. Surveiller uniquement pendant ce transfert de focus.
    void CheckCaptureFocus(nint front, long now)
    {
        if (KeepForCapture(front, now)) captureFocus.Start();
        else Collapse(restoreFocus: false);
    }

    bool KeepForCapture(nint front, long now)
    {
        // Windows peut encore renvoyer notre fenêtre ou zéro au début de la bascule.
        var transient = front == 0 || front == new WindowInteropHelper(this).Handle;
        if (!transient && GetWindowThreadProcessId(front, out var pid) != 0 && pid != 0)
        {
            if (pid == viseurPid || IsViseur(pid))
            {
                viseurPid = pid;
                viseurWindow = front;
                // La fenêtre rapide se masque 180 ms avant la capture, puis le sélecteur
                // prend la main. Laisser aussi le temps de copier les écrans et de revenir.
                focusDeadline = now + 1200;
                return true;
            }
        }
        if (viseurWindow != 0) return now < focusDeadline && (transient || !IsWindowVisible(viseurWindow));
        if (!transient) return false;
        if (focusDeadline == 0) focusDeadline = now + 230;
        return now < focusDeadline;
    }

    static bool IsViseur(uint pid)
    {
        try { return string.Equals(AppVolume.ProcessName(pid), "Viseur", StringComparison.OrdinalIgnoreCase); }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
