using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace IslandBar;

public record AudioOutput(string Id, string Name);

// Volume d'une seule application, celui du mélangeur de volume Windows : le volume général n'est jamais modifié.
static class AppVolume
{
    const int eRender = 0, eCapture = 1, eConsole = 0, eMultimedia = 1, eCommunications = 2, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23, STGM_READ = 0;
    const int AudioSessionStateActive = 1, AudioSessionStateExpired = 2;

    static IMMDeviceEnumerator captureEnumerator;
    static SessionListener listener;
    static List<IAudioSessionManager2> microphones = [];
    static List<string> microphoneIds = [];
    static List<IAudioSessionControl2> captures = [];
    static readonly ConcurrentQueue<IAudioSessionControl2> created = new();

    [DllImport("ole32")] internal static extern int PropVariantClear(ref PropVariant value);

    // Les flux de son de l'appli, à garder pour lire et régler son volume sans reparcourir les sessions, voir Capturing
    // pour le coût de ce parcours.
    public static List<ISimpleAudioVolume> Volumes(string sourceApp) => Sessions<ISimpleAudioVolume>(sourceApp).ToList();

    // Mixeur : les applis qui ont un flux de son ouvert, une entrée par processus (Chrome en ouvre plusieurs).
    // Les flux sont rendus pour être réglés ensuite sans relire les sessions, voir Capturing pour le coût de cette lecture.
    sealed class MixWatch : IAudioSessionNotification
    {
        public int OnSessionCreated(IAudioSessionControl2 session) { Interlocked.Increment(ref revision); return 0; }
    }
    static int revision;
    static readonly MixWatch mixWatch = new();
    static readonly List<IAudioSessionManager2> mixManagers = [];
    public static int Revision => Volatile.Read(ref revision);

    public static void StopMixer()
    {
        foreach (var m in mixManagers)
        {
            try { m.UnregisterSessionNotification(mixWatch); }
            catch (COMException) { }
        }
        mixManagers.Clear();
    }

    public static bool Active(List<ISimpleAudioVolume> list) => list.Any(volume =>
    {
        ((IAudioSessionControl2)volume).GetState(out var state);
        return state == AudioSessionStateActive;
    });

    public static List<(string Process, uint Pid, bool Playing, List<ISimpleAudioVolume> Volumes)> Mixer()
    {
        StopMixer();
        var apps = new Dictionary<string, (uint Pid, bool Playing, List<ISimpleAudioVolume> Volumes)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (control, pid, process) in All(watch:true))
        {
            control.GetState(out var state);
            if (state == AudioSessionStateExpired || process == "") continue; // appli fermée
            if (!apps.TryGetValue(process, out var app)) app = (pid, false, []);
            app.Volumes.Add((ISimpleAudioVolume)control);
            apps[process] = app with { Playing = app.Playing || state == AudioSessionStateActive };
        }
        return apps.Select(pair => (pair.Key, pair.Value.Pid, pair.Value.Playing, pair.Value.Volumes)).ToList();
    }

    // Tous les flux d'une appli ont le même réglage : on lit le premier, on les règle ensemble.
    public static (float Level, bool Muted) Read(List<ISimpleAudioVolume> volumes)
    {
        volumes[0].GetMasterVolume(out var level);
        volumes[0].GetMute(out var muted);
        return (level, muted != 0);
    }

    // Un flux mort (sortie débranchée) n'empêche pas de régler les autres ; l'erreur ne remonte que si aucun n'a répondu.
    public static void Write(List<ISimpleAudioVolume> volumes, float level, bool muted)
    {
        var context = Guid.Empty;
        var failed = 0;
        foreach (var volume in volumes)
        {
            try
            {
                if (muted) volume.SetMute(1, ref context);
                volume.SetMasterVolume(level, ref context);
                if (!muted) volume.SetMute(0, ref context);
            }
            catch (COMException) when (++failed < volumes.Count) { }
        }
    }

    // Le flux le plus fort, de 0 à 1 ; null s'il n'y a aucun compteur ou qu'aucun ne répond plus (appli fermée).
    public static float? Peak(List<IAudioMeterInformation> meters)
    {
        float? peak = null;
        foreach (var meter in meters)
        {
            try
            {
                meter.GetPeakValue(out var value);
                peak = Math.Max(peak ?? 0, value);
            }
            catch (COMException) { } // flux fermé
        }
        return peak;
    }

    // sourceApp vaut par exemple "Chrome", "Spotify.exe" ou "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify".
    public static string ProcessOf(string sourceApp)
    {
        var app = sourceApp.Split('!')[^1];
        return app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app;
    }

    public static bool Matches(string sourceApp, string processName) =>
        ProcessOf(sourceApp).Equals(processName, StringComparison.OrdinalIgnoreCase);

    public static List<AudioOutput> Outputs()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out var devices);
        devices.GetCount(out var count);
        var outputs = new List<AudioOutput>();
        for (var d = 0; d < count; d++)
        {
            devices.Item(d, out var device);
            device.GetId(out var id);
            outputs.Add(new(id, FriendlyName(device)));
        }
        return outputs;
    }

    public static string DefaultOutput()
    {
        ((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(eRender, eMultimedia, out var device);
        device.GetId(out var id);
        return id;
    }

    // Change la sortie de tout le PC, comme le panneau Son de Windows : Discord suit aussi.
    public static void SetDefaultOutput(string id)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        foreach (var role in new[] { eConsole, eMultimedia, eCommunications }) policy.SetDefaultEndpoint(id, role);
    }

    static string FriendlyName(IMMDevice device)
    {
        device.OpenPropertyStore(STGM_READ, out var store);
        var key = new PropertyKey { Format = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; // PKEY_Device_FriendlyName
        store.GetValue(ref key, out var value);
        try { return Marshal.PtrToStringUni(value.Text); }
        finally { _ = PropVariantClear(ref value); }
    }

    // Le volume et le compteur sont deux faces de la même session.
    static IEnumerable<T> Sessions<T>(string sourceApp) =>
        All().Where(session => Matches(sourceApp, session.Process)).Select(session => (T)session.Control);

    // Parcourt toutes les sorties actives : une app peut être routée ailleurs que sur la sortie par défaut.
    static IEnumerable<(IAudioSessionControl2 Control, uint Pid, string Process)> All(bool watch=false)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out var devices);
        try
        {
            devices.GetCount(out var deviceCount);
            for (var d = 0; d < deviceCount; d++)
            {
                var manager = Manager(devices, d);
                if (watch)
                {
                    manager.RegisterSessionNotification(mixWatch);
                    mixManagers.Add(manager);
                }
                manager.GetSessionEnumerator(out var sessions);
                try
                {
                    sessions.GetCount(out var sessionCount);
                    for (var s = 0; s < sessionCount; s++)
                    {
                        sessions.GetSession(s, out var control);
                        control.GetProcessId(out var pid);
                        yield return (control, pid, ProcessName(pid));
                    }
                }
                finally { Marshal.ReleaseComObject(sessions); }
            }
        }
        finally { Marshal.ReleaseComObject(devices); Marshal.ReleaseComObject(enumerator); }
    }

    static IAudioSessionManager2 Manager(IMMDeviceCollection devices, int index)
    {
        devices.Item(index, out var device);
        var managerId = typeof(IAudioSessionManager2).GUID;
        device.Activate(ref managerId, CLSCTX_ALL, 0, out var manager);
        Marshal.ReleaseComObject(device);
        return (IAudioSessionManager2)manager;
    }

    // Processus qui écoutent un micro en ce moment. moved est appelé dès que Windows signale un changement : relire
    // les sessions à intervalle fixe n'est pas possible, GetSessionEnumerator garde 2 Ko de mémoire à chaque appel.
    // À appeler toujours depuis le même fil : Windows interdit d'inscrire une session depuis ses propres rappels.
    public static List<uint> Capturing(Action moved)
    {
        var pids = new List<uint>();
        try
        {
            listener ??= new(moved);
            captureEnumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumerator();
            captureEnumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out var devices);
            devices.GetCount(out var count);
            var ids = Ids(devices, count); // pas le nombre : un micro remplacé par un autre le laisse identique
            if (!ids.SequenceEqual(microphoneIds))
            {
                microphoneIds = ids;
                OpenMicrophones(devices, count);
            }
            Marshal.ReleaseComObject(devices);
            while (created.TryDequeue(out var session)) Follow(session);
            foreach (var session in captures.ToList())
            {
                session.GetState(out var state);
                session.GetProcessId(out var pid);
                if (state == AudioSessionStateActive) pids.Add(pid);
                else if (ProcessName(pid) == "") Unfollow(session); // notre référence empêche Windows d'expirer la session
            }
        }
        catch (COMException) { (microphones, microphoneIds, captures) = ([], [], []); } // micro débranché : on rouvre tout au prochain passage
        return pids;
    }

    static List<string> Ids(IMMDeviceCollection devices, int count)
    {
        var ids = new List<string>();
        for (var d = 0; d < count; d++)
        {
            devices.Item(d, out var device);
            device.GetId(out var id);
            Marshal.ReleaseComObject(device);
            ids.Add(id);
        }
        return ids;
    }

    static void OpenMicrophones(IMMDeviceCollection devices, int count)
    {
        foreach (var session in captures.ToList()) Unfollow(session);
        foreach (var manager in microphones) manager.UnregisterSessionNotification(listener);
        microphones = Enumerable.Range(0, count).Select(d => Manager(devices, d)).ToList();
        foreach (var manager in microphones)
        {
            manager.RegisterSessionNotification(listener);
            manager.GetSessionEnumerator(out var sessions);
            sessions.GetCount(out var sessionCount);
            for (var s = 0; s < sessionCount; s++)
            {
                sessions.GetSession(s, out var control);
                Follow(control);
            }
            Marshal.ReleaseComObject(sessions);
        }
    }

    static void Follow(IAudioSessionControl2 session)
    {
        session.RegisterAudioSessionNotification(listener);
        captures.Add(session);
    }

    static void Unfollow(IAudioSessionControl2 session)
    {
        session.UnregisterAudioSessionNotification(listener);
        captures.Remove(session);
        Marshal.ReleaseComObject(session);
    }

    // Une seule instance : Windows ne dit pas quelle session a bougé, et il suffit de tout relire.
    class SessionListener(Action moved) : IAudioSessionNotification, IAudioSessionEvents
    {
        public int OnSessionCreated(IAudioSessionControl2 session)
        {
            created.Enqueue(session);
            moved();
            return 0;
        }

        public int OnStateChanged(int state)
        {
            moved();
            return 0;
        }

        public int OnSessionDisconnected(int reason)
        {
            moved();
            return 0;
        }

        public int OnDisplayNameChanged(nint name, nint context) => 0;
        public int OnIconPathChanged(nint path, nint context) => 0;
        public int OnSimpleVolumeChanged(float volume, int muted, nint context) => 0;
        public int OnChannelVolumeChanged(int channels, nint volumes, int channel, nint context) => 0;
        public int OnGroupingParamChanged(nint group, nint context) => 0;
    }

    public static string ProcessName(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return ""; } // le processus vient de se fermer
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        void GetCount(out int count);
        void GetAt(int index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    internal struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    // PROPVARIANT réduit à ce qui sert ici : le type, puis le pointeur du texte à l'offset 8.
    [StructLayout(LayoutKind.Sequential, Size = 24)]
    internal struct PropVariant
    {
        public long Type;
        public nint Text;
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient;

    // Interface non documentée, la seule qui change la sortie par défaut : c'est celle du panneau Son de Windows.
    // L'ordre de la vtable compte : les méthodes inutilisées restent déclarées pour garder SetDefaultEndpoint à sa place.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(nint sessionId, int flags, out nint control);
        void GetSimpleAudioVolume(nint sessionId, int flags, out nint volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        void RegisterSessionNotification(IAudioSessionNotification client);
        void UnregisterSessionNotification(IAudioSessionNotification client);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionNotification
    {
        [PreserveSig] int OnSessionCreated(IAudioSessionControl2 session);
    }

    // L'ordre de la vtable compte, comme plus bas.
    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged(nint name, nint context);
        [PreserveSig] int OnIconPathChanged(nint path, nint context);
        [PreserveSig] int OnSimpleVolumeChanged(float volume, int muted, nint context);
        [PreserveSig] int OnChannelVolumeChanged(int channels, nint volumes, int channel, nint context);
        [PreserveSig] int OnGroupingParamChanged(nint group, nint context);
        [PreserveSig] int OnStateChanged(int state);
        [PreserveSig] int OnSessionDisconnected(int reason);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    // L'ordre de la vtable compte : les méthodes inutilisées restent déclarées pour garder GetProcessId à sa place.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName(out nint name);
        void SetDisplayName(nint name, ref Guid context);
        void GetIconPath(out nint path);
        void SetIconPath(nint path, ref Guid context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, ref Guid context);
        void RegisterAudioSessionNotification(IAudioSessionEvents client);
        void UnregisterAudioSessionNotification(IAudioSessionEvents client);
        void GetSessionIdentifier(out nint id);
        void GetSessionInstanceIdentifier(out nint id);
        void GetProcessId(out uint pid);
    }

    // Seule la première méthode sert : les suivantes de la vtable ne sont pas déclarées.
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute(int muted, ref Guid context);
        void GetMute(out int muted);
    }
}
