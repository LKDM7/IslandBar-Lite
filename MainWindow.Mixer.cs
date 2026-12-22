using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IslandBar;

// Une ligne du mixeur. Ses flux restent ouverts tant que la liste est affichée : régler le volume ne relit pas les sessions.
public sealed class MixRow : INotifyPropertyChanged
{
    internal MixRow(string name, ImageSource icon, bool playing, List<AppVolume.ISimpleAudioVolume> volumes) =>
        (Name, Icon, Playing, Volumes, meters) = (name, icon, playing, volumes, volumes.OfType<AppVolume.IAudioMeterInformation>().ToList());

    const double Fall = .06; // par relevé : le vert retombe en douceur au lieu de trembler avec chaque crête
    readonly List<AppVolume.IAudioMeterInformation> meters; // l'autre face des mêmes flux, voir AppVolume.Sessions

    internal string ProcessKey { get; init; }
    public string Name { get; }
    public string Initial => StringInfo.GetNextTextElement(Name).ToUpperInvariant();
    public ImageSource Icon { get; }
    public bool Playing { get; }
    public double Level { get; private set; }
    public bool Muted { get; private set; }
    public string Percent => Strings.Percent(Level * 100);
    public double Sound { get; private set; } // le son produit à l'instant, en part de la jauge : jamais plus que le volume, voir Listen
    internal List<AppVolume.ISimpleAudioVolume> Volumes { get; }

    public event PropertyChangedEventHandler PropertyChanged;

    public void Show(double level, bool muted)
    {
        (Level, Muted) = (level, muted);
        PropertyChanged?.Invoke(this, new(null)); // null : toutes les propriétés
    }

    // La crête d'un flux, de 0 à 1, sur une échelle d'oreille : une musique douce (0,03, soit −30 dB) remplit déjà la moitié,
    // là où l'échelle brute ne montrerait que 3 % de vert. Sous −60 dB, rien.
    public static double Loudness(double peak) => Math.Clamp(1 + Math.Log10(Math.Max(peak, 1e-9)) / 3, 0, 1);

    // Le vert reste dans le blanc du volume : plein, l'appli joue aussi fort que son réglage le permet. Rien si elle est muette.
    public void Listen()
    {
        var heard = Muted ? 0 : Level * Loudness(AppVolume.Peak(meters) ?? 0);
        var sound = Math.Max(heard, Sound - Fall);
        if (sound == Sound) return;
        Sound = sound;
        PropertyChanged?.Invoke(this, new(nameof(Sound))); // elle seule : quinze fois par seconde
    }
}

// Mixeur : le volume de chaque appli, comme le mélangeur de volume de Windows. Le volume général n'est jamais touché.
// Un onglet dans la complète, une section dépliée sous la musique dans la Lite.
public partial class MainWindow
{
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfoW(string path, uint attributes, ref ShellFileInfo info, uint size, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0; // 32 px, l'icône de l'Explorateur en grandes icônes

    DispatcherTimer mixMeter; // le son de chaque appli, tant que le mixeur est affiché

    // L'icône de l'Explorateur pour un fichier, un dossier ou un exe ; null si Windows n'en donne pas.
    // Aussi hors du fil de l'interface : l'image rendue est gelée.
    static BitmapSource FileIcon(string path)
    {
        var info = new ShellFileInfo();
        if (SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), SHGFI_ICON | SHGFI_LARGEICON) == 0 || info.Icon == 0) return null;
        try
        {
            var icon = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            icon.Freeze();
            return icon;
        }
        finally { DestroyIcon(info.Icon); }
    }

    void MixClick(object sender, RoutedEventArgs e) => Unfold(MixTab);

    long nextMix;
    int mixRevision;
    readonly Dictionary<uint,(string Name, ImageSource Icon)> mixIcons = [];
    void UpdateMixer()
    {
        if (!expanded || !MixTab.IsVisible || Mouse.Captured != null) return;
        if (mixMeter?.IsEnabled!=true) { RefreshMixer(); return; }
        bool dirty = AppVolume.Revision != mixRevision || Environment.TickCount64 >= nextMix;
        if (!dirty && MixList.ItemsSource is List<MixRow> rows)
        {
            try
            {
                foreach (var row in rows)
                {
                    if (row.Playing != AppVolume.Active(row.Volumes)) { dirty = true; break; }
                    var (level, muted) = AppVolume.Read(row.Volumes);
                    if (Math.Abs(level-row.Level) > .001 || muted != row.Muted) row.Show(level,muted);
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { dirty = true; }
        }
        if (!dirty) return;
        RefreshMixer();
        UpdateLayout();
    }
    void RefreshMixer()
    {
        mixRevision = AppVolume.Revision;
        nextMix = Environment.TickCount64 + 15000;
        mixMeter ??= new DispatcherTimer(TimeSpan.FromSeconds(1.0 / BarFps), DispatcherPriority.Render, (_, _) => HearMixer(), Dispatcher);
        mixMeter.Start();
        List<MixRow> rows = [];
        HashSet<uint> keep = [];
        try
        {
            foreach (var (process, pid, playing, volumes) in AppVolume.Mixer())
            {
                keep.Add(pid);
                if (!mixIcons.TryGetValue(pid, out var info))
                {
                    var (name, exe) = pid == 0 ? (Strings.SystemSounds, null) : Sensors.App(pid);
                    if (name == null) continue;
                    mixIcons[pid] = info = (name, exe == null ? null : FileIcon(exe));
                }
                var row = new MixRow(info.Name, info.Icon, playing, volumes) { ProcessKey = process };
                var (level, muted) = AppVolume.Read(volumes);
                row.Show(level, muted);
                rows.Add(row);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { Log(ex); } // carte son débranchée : la liste lue jusque-là
        foreach (var old in mixIcons.Keys.Except(keep).ToArray()) mixIcons.Remove(old);
        MixList.ItemsSource = rows.OrderByDescending(r => r.Playing).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        NoMixText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // S'arrête de lui-même dès que le panneau se ferme ou que le mixeur est quitté : RefreshMixer le relance.
    void HearMixer()
    {
        if (!expanded || MixTab.Visibility != Visibility.Visible || MixList.ItemsSource is not List<MixRow> rows)
        {
            mixMeter?.Stop();
            AppVolume.StopMixer();
            MixList.ItemsSource = null;
            mixIcons.Clear();
            return;
        }
        foreach (var row in rows) if (row.Playing || row.Sound > 0) row.Listen();
    }

    // Bouger le curseur remet le son : on veut entendre le volume qu'on choisit.
    void SetMix(MixRow row, double level, bool muted)
    {
        try
        {
            AppVolume.Write(row.Volumes, (float)level, muted);
            row.Show(level, muted);
        }
        catch (COMException ex) { Log(ex); } // appli fermée entre-temps
    }

    void MixFromMouse(FrameworkElement track, MouseEventArgs e) => SetMix((MixRow)track.DataContext, Fraction(e, track), muted: false);

    void MixDown(object sender, MouseButtonEventArgs e)
    {
        var track = (FrameworkElement)sender;
        track.CaptureMouse();
        MixFromMouse(track, e);
    }

    void MixDrag(object sender, MouseEventArgs e)
    {
        if (((UIElement)sender).IsMouseCaptured) MixFromMouse((FrameworkElement)sender, e);
    }

    void MixUp(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    void MixMute(object sender, RoutedEventArgs e)
    {
        var row = (MixRow)((FrameworkElement)sender).DataContext;
        SetMix(row, row.Level, !row.Muted);
    }
}
