using System.Diagnostics;
using System.IO;

namespace IslandBar;

static class Trial
{
    internal static readonly bool Test = Environment.GetCommandLineArgs().Contains("--bench");
#if LOCAL_PREVIEW
    internal static bool Preview => !Test;
#else
    internal static bool Preview => false;
#endif
    internal static readonly bool Isolated = Test || Preview;
    public static string Profile => Test ? "IslandBar.Lite.Bench" : Preview ? "IslandBar.Lite.Preview" : "IslandBar";

    static readonly string StopEvent = @"Local\IslandBar.Close." + Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.ProcessPath.ToUpperInvariant())));
    static EventWaitHandle exit;
    static RegisteredWaitHandle handler;
    static EventWaitHandle open;
    static RegisteredWaitHandle openHandler;
    static string OpenEvent => @"Local\" + Profile + ".Show";

    public static int Reopen()
    {
        if (!Preview || !EventWaitHandle.TryOpenExisting(OpenEvent, out var signal)) return 1;
        using (signal) signal.Set();
        return 0;
    }

    public static int Stop()
    {
        if (!EventWaitHandle.TryOpenExisting(StopEvent, out var signal)) return 1;
        using (signal) signal.Set();
        using var main = new Mutex(false, @"Local\" + Profile + ".Main");
        try { if (!main.WaitOne(TimeSpan.FromSeconds(8))) return 2; }
        catch (AbandonedMutexException) { return 0; }
        main.ReleaseMutex();
        return 0;
    }
    public static void Listen(MainWindow window)
    {
        exit = new EventWaitHandle(false, EventResetMode.AutoReset, StopEvent);
        handler = ThreadPool.RegisterWaitForSingleObject(exit, (_, _) => window.Dispatcher.BeginInvoke(window.Close), null, -1, true);
        if (Preview)
        {
            open = new EventWaitHandle(false, EventResetMode.AutoReset, OpenEvent);
            openHandler = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => window.Dispatcher.BeginInvoke(window.OpenPreview), null, -1, false);
        }
    }

    static EventWaitHandle clean;
    static string GuardEvent(int pid,long start) => $@"Local\IslandBar.Guard.{pid}.{start}";
    public static void CleanExit() => clean?.Set();

    public static void StartGuard()
    {
        if (Isolated) return; // l'essai ne prend ni les bannières ni la barre des tâches
        using var current = Process.GetCurrentProcess();
        clean = new EventWaitHandle(false,EventResetMode.ManualReset,GuardEvent(current.Id,current.StartTime.ToUniversalTime().Ticks));
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath)
        {
            ArgumentList = { "--guardian", current.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), current.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    // Le nouveau processus principal et le gardien s'excluent pendant la restitution.
    public static int Guard(int pid, long ticks)
    {
        try
        {
            using var owner = Process.GetProcessById(pid);
            if (owner.StartTime.ToUniversalTime().Ticks != ticks || owner.MainModule?.FileName != Environment.ProcessPath) return 1;
            using var signal=EventWaitHandle.OpenExisting(GuardEvent(pid,ticks));
            owner.WaitForExit();
            if (signal.WaitOne(0)) return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or WaitHandleCannotBeOpenedException or InvalidOperationException or System.ComponentModel.Win32Exception) { return 1; }
        using var mutex = new Mutex(false, @"Local\" + Profile + ".Main");
        try { if (!mutex.WaitOne(0)) return 0; }
        catch (AbandonedMutexException) { }
        var settings = Settings.Load();
        try { settings.SetBanners(true); } catch (Exception ex) { Trace.WriteLine(ex); return 1; }
        return 0;
    }
}
