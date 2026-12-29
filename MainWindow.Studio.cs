using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    [DllImport("user32")] static extern bool UnregisterHotKey(nint hwnd, int id);
    readonly List<Window> mirrors = [];
    readonly LinearGradientBrush surface = new() { StartPoint = new(0, 0), EndPoint = new(.85, 1) };
    readonly LinearGradientBrush edge = new() { StartPoint = new(0, 0), EndPoint = new(0, 1) };
    readonly RadialGradientBrush halo = new()
    {
        Center = new(.25, .5), GradientOrigin = new(.25, .5), RadiusX = .72, RadiusY = .5,
        GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 1) }
    };
    Color? artwork;
    Button shortcut;
    Key? assigning;
    readonly Dictionary<Key, Button> keyButtons = [];
    static readonly Key[] controls = [Key.Space, Key.Left, Key.Right, Key.Up, Key.Down, Key.S, Key.P];
    Key Custom(Key key) => (Key)settings.Keys.GetValueOrDefault(key.ToString(), (int)key);
    Key CommandFor(Key key)
    {
        foreach (var action in controls) if (Custom(action) == key) return action;
        return controls.Contains(key) ? Key.None : key;
    }
    static string KeyName(Key key) => key switch
    {
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Space => T("Espace", "Space"),
        _ => key.ToString()
    };

    void ResetKeyLabels()
    {
        recording = false;
        assigning = null;
        foreach (var (k, button) in keyButtons) button.Content = KeyName(Custom(k));
        shortcut.Content = ShortcutName();
        PlayerShortcut();
    }

    void PlayerShortcut()
    {
        var key = KeyName(Custom(Key.P));
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(PlayerPick, key);
        PlayerPick.ToolTip = T($"Choisir le lecteur ({key})", $"Choose the player ({key})");
    }
    bool recording;
    int bindingId;
    static uint defaultKey => Trial.Isolated && !Trial.Test ? 0x49u : MapVirtualKeyW(ScanCodeSquare, MAPVK_VSC_TO_VK);
    uint ActiveKey => settings.Shortcut == 0 ? defaultKey : settings.Shortcut;
    double Pace => !SystemParameters.ClientAreaAnimation ? 0 : settings.Motion switch { 0 => 0, 2 => .62, _ => 1 };
    TimeSpan Motion(double ms) => TimeSpan.FromMilliseconds(ms * Pace);
    static Visibility VisibleIf(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    bool Bind(uint mods, uint vk)
    {
        if (Trial.Test) return true;
        var hwnd = new WindowInteropHelper(this).Handle;
        int next = bindingId == 1 ? 2 : 1;
        if (!RegisterHotKey(hwnd, next, mods | MOD_NOREPEAT, vk)) return false;
        if (bindingId != 0) UnregisterHotKey(hwnd, bindingId);
        bindingId = next;
        return true;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetKeyNameTextW(int param, [Out] char[] text, int size);

    static string DefaultKeyName()
    {
        if (Trial.Isolated && !Trial.Test) return "I";
        // Le même emplacement physique peut porter ², ` ou une autre touche selon le clavier.
        var name = new char[64];
        var length = GetKeyNameTextW((int)ScanCodeSquare << 16, name, name.Length);
        return length > 0 ? new string(name, 0, length) : T("touche à gauche du 1", "key left of 1");
    }

    string ShortcutName() => settings.Shortcut == 0 ? "Ctrl + Alt + " + DefaultKeyName()
        : $"{(ModifierKeys)settings.Mods}".Replace(", ", " + ") + " + " + KeyInterop.KeyFromVirtualKey((int)ActiveKey);

    void CaptureKey(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var action = assigning;
        ResetKeyLabels();
        if (action is Key choice)
        {
            if (key == Key.Escape) return;
            if (key is Key.None or Key.Tab or Key.Enter or Key.Delete || Keyboard.Modifiers != ModifierKeys.None)
            { keyButtons[choice].Content = T("Touche réservée", "Reserved key"); return; }
            foreach (var other in controls.Where(c => c != choice && Custom(c) == key))
                settings.Keys[other.ToString()] = (int)Custom(choice);
            settings.Keys[choice.ToString()] = (int)key;
            SaveSettings();
            ResetKeyLabels();
            return;
        }
        if (key == Key.Escape) return;
        uint mods = (uint)Keyboard.Modifiers, vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (mods == settings.Mods && vk == ActiveKey) return;
        if ((mods & 11) == 0 || vk == 0 || !Bind(mods, vk))
        {
            shortcut.Content = T("Indisponible · réessayer", "Unavailable · try again");
            return;
        }
        (settings.Mods, settings.Shortcut) = (mods, vk);
        shortcut.Content = ShortcutName();
        SaveSettings();
    }

    Button ActionRow(string label, Action click)
    {
        var b = new Button
        {
            Style = (Style)FindResource("Flat"),
            Content = label,
            Padding = new Thickness(9, 5, 9, 5),
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontSize = 12.5,
            Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255))
        };
        b.Click += (_, _) => click();
        return b;
    }

    void Studio()
    {
        StudioPanel.Children.Clear();
        keyButtons.Clear();
        void Line(string name, FrameworkElement control)
        {
            var grid = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var title = new TextBlock { Text = name, Width = 152, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            grid.Children.Add(title);
            grid.Children.Add(control);
            StudioPanel.Children.Add(grid);
        }
        void Toggle(string name, Func<bool> get, Action<bool> set, string hint = null)
        {
            var row = new ContentControl { ContentTemplate = (DataTemplate)FindResource("SwitchRow"), Focusable = false, Margin = new Thickness(-12, 0, -12, 0) };
            Choice State() => new(name, get(), () =>
            {
                set(!get());
                row.Content = State();
                Changed();
            }, hint);
            row.Content = State();
            StudioPanel.Children.Add(row);
        }
        void Range(string name, int min, int max, int value, Action<int> set)
        {
            var slider = new Slider { Style = (Style)FindResource("StudioSlider"), Minimum = min, Maximum = max, Value = value, TickFrequency = 1, IsSnapToTickEnabled = true, AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft };
            slider.ValueChanged += (_, _) => { set((int)slider.Value); Paint(); Apply(); };
            slider.LostMouseCapture += (_, _) => SaveSettings();
            slider.KeyUp += (_, _) => SaveSettings();
            Line(name, slider);
        }
        void Changed() { SaveSettings(); Paint(); Apply(); }
        var palette = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in new[] { "#83E3C0", "#95C8FF", "#B6A1FF", "#FF9DA9", "#FFC078", "#E0E2E9" })
        {
            var b = ActionRow("", () => { settings.Theme = hex; settings.AlbumTint = false; Changed(); Studio(); });
            b.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Width = b.Height = 22;
            b.Margin = new Thickness(0, 0, 7, 0);
            b.ToolTip = hex;
            b.Foreground = Brushes.Black;
            b.Padding = new Thickness(0);
            if (settings.Theme == hex) b.Content = "✓";
            palette.Children.Add(b);
        }
        Line(T("Teinte", "Tint"), palette);
        Toggle(T("Couleur de la pochette", "Artwork tint"), () => settings.AlbumTint, x => settings.AlbumTint = x);
        Toggle(T("Verre dépoli", "Frosted glass"), () => settings.Frost, x => settings.Frost = x);
        Range(T("Opacité (%)", "Opacity (%)"), 65, 100, settings.Opacity, x => settings.Opacity = x);
        Range(T("Arrondi du panneau", "Panel radius"), 12, 36, settings.Radius, x => settings.Radius = x);
        string Speed() => new[] { T("Réduites", "Reduced"), T("Fluides", "Smooth"), T("Rapides", "Quick") }[settings.Motion];
        Button speed = null;
        speed = ActionRow(Speed(), () => { settings.Motion = (settings.Motion + 1) % 3; speed.Content = Speed(); Changed(); });
        Line("Animations", speed);
        Toggle("Ultra-compact", () => settings.Tiny, x => settings.Tiny = x);
        Toggle(Strings.MediaOnHover, () => settings.MediaOnHover, x => settings.MediaOnHover = x, Strings.MediaOnHoverHint);
        Toggle(T("Tous les écrans", "All displays"), () => settings.Mirrors, x => { settings.Mirrors = x; RefreshMirrors(); });
        shortcut = ActionRow(ShortcutName(), () => { ResetKeyLabels(); recording = true; shortcut.Content = T("Tape une combinaison…", "Press a combination…"); });
        Line(T("Ouvrir ou fermer", "Open or close"), shortcut);
        var names = new[] { Strings.PlayPause, Strings.Previous, Strings.Next, "Volume +", "Volume −", T("Sorties audio", "Audio outputs"), T("Lecteur multimédia", "Media player") };
        PlayerShortcut();
        foreach (var (key, name) in controls.Zip(names))
        {
            keyButtons[key] = ActionRow(KeyName(Custom(key)), () =>
            {
                ResetKeyLabels();
                recording = true; assigning = key;
                keyButtons[key].Content = T("Tape une touche…", "Press a key…");
            });
            Line(name, keyButtons[key]);
        }
        StudioPanel.Children.Add(ActionRow(T("Rétablir les touches", "Restore key bindings"), () =>
        {
            if (ActiveKey != defaultKey || settings.Mods != 3)
            {
                if (!Bind(3, defaultKey)) { shortcut.Content = T("Déjà utilisé", "Already in use"); return; }
            }
            settings.Keys.Clear();
            (settings.Shortcut, settings.Mods) = (0, 3);
            ResetKeyLabels();
            SaveSettings();
        }));
        StudioPanel.Children.Add(new Border { Height = 6 });
        StudioPanel.Children.Add(ActionRow(T("Réinitialiser l’apparence", "Reset appearance"), () =>
        {
            settings.Theme = "#83E3C0"; settings.AlbumTint = true; settings.Opacity = 95; settings.Radius = 28;
            settings.Motion = 1; settings.Frost = settings.Tiny = settings.Mirrors = false;
            RefreshMirrors(); Changed(); Studio();
        }));
    }

    internal static Color ThemeColor(string value) =>
        value?.Length == 7 && value[0] == '#' && uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : Color.FromRgb(131, 227, 192);

    void Paint(bool transition = false)
    {
        void Shade(GradientStop stop, Color color)
        {
            var before = stop.Color;
            stop.Color = color;
            stop.BeginAnimation(GradientStop.ColorProperty, transition && Pace > 0 && before != color
                ? new ColorAnimation(before, color, Motion(280)) { FillBehavior = FillBehavior.Stop } : null);
        }
        Color c = settings.AlbumTint && artwork.HasValue ? artwork.Value : ThemeColor(settings.Theme);
        byte alpha = (byte)(settings.Opacity * 2.55 + .5);
        static byte Mix(int a, int b, double x) => (byte)(a * (1 - x) + b * x);
        Color Tint(double x) => Color.FromArgb(alpha, Mix(13, c.R, x), Mix(15, c.G, x), Mix(20, c.B, x));
        Color readable = Color.FromRgb(Mix(255, c.R, .76), Mix(255, c.G, .76), Mix(255, c.B, .76));
        Resources["Tint"] = new SolidColorBrush(readable);
        accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(readable, Motion(340)));
        if (settings.Frost) alpha = (byte)Math.Max(145, alpha - 38);
        if (surface.GradientStops.Count == 0)
            foreach (var offset in new[] { 0, .42, 1 }) surface.GradientStops.Add(new(Colors.Transparent, offset));
        Shade(surface.GradientStops[0], Tint(settings.Frost ? .22 : .125));
        Shade(surface.GradientStops[1], Tint(.038));
        Shade(surface.GradientStops[2], Tint(.012));
        Pill.Background = surface;
        var glow = settings.AlbumTint && artwork.HasValue ? (byte)52 : (byte)0;
        Shade(halo.GradientStops[0], Color.FromArgb(glow, c.R, c.G, c.B));
        Shade(halo.GradientStops[1], Color.FromArgb(0, c.R, c.G, c.B));
        ArtLight.Fill = halo;
        var rim = Color.FromArgb(settings.Frost ? (byte)160 : (byte)85, readable.R, readable.G, readable.B);
        edge.GradientStops.Clear();
        edge.GradientStops.Add(new(Color.FromArgb(172, 245, 251, 255), 0));
        edge.GradientStops.Add(new(rim, .095));
        edge.GradientStops.Add(new(Color.FromArgb((byte)(rim.A * .48), rim.R, rim.G, rim.B), .78));
        edge.GradientStops.Add(new(rim, 1));
        Pill.BorderBrush = edge;
        Glass();
    }

    void AnimatePage(FrameworkElement page)
    {
        page.BeginAnimation(OpacityProperty, null);
        page.RenderTransform = Transform.Identity;
        if (!expanded || Pace == 0 || InputManager.Current.MostRecentInputDevice is KeyboardDevice) return;
        var offset = new TranslateTransform();
        page.RenderTransform = offset;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(5, 0, Motion(155)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(.55, 1, Motion(130)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    void RefreshMirrors()
    {
        foreach (var mirror in mirrors.ToArray()) mirror.Close();
        mirrors.Clear();
        if (!settings.Mirrors || !IsLoaded || shuttingDown) return;
        var monitors = Monitors.All();
        foreach (var screen in monitors.Where(s => s != Chosen(monitors)))
        {
            var copy = new Window
            {
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Topmost = true,
                Focusable = false,
                Width = Width,
                Height = Height,
                Background = Brushes.Transparent,
                Owner = this
            };
            (copy.Left, copy.Top) = Monitors.Place(screen, Width, Scale(monitors));
            if (Trial.Test) copy.Left=copy.Top=-16000;
            var face = new Border
            {
                Background = new VisualBrush(Pill) { Stretch = Stretch.Fill },
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Cursor = Cursors.Hand
            };
            face.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = Pill });
            face.SetBinding(HeightProperty, new System.Windows.Data.Binding("ActualHeight") { Source = Pill });
            face.SetBinding(IsHitTestVisibleProperty, new System.Windows.Data.Binding("IsHitTestVisible") { Source = Pill });
            face.SetBinding(OpacityProperty, new System.Windows.Data.Binding("Opacity") { Source = Pill });
            face.MouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(() => { ChooseScreen(screen); if (!expanded) Expand(); });
            copy.Content = face;
            mirrors.Add(copy);
            copy.Show();
        }
    }
}
