using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static IslandBar.Strings;

namespace IslandBar;

public sealed record MixLevel(float Level, bool Muted);

public partial class MainWindow
{
    readonly TextBlock profileStatus = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly StackPanel presets = new();
    readonly DockPanel profileEditor = new() { Visibility = Visibility.Collapsed, Margin = new(0, 5, 0, 0) };
    TextBox profileName;
    Button profileSave;
    string replacing;
    long replaceUntil;

    static TextBox PanelInput(string hint, int limit)
    {
        var box = new TextBox
        {
            FontSize = 12.5, Foreground = Brushes.White, Background = Brushes.Transparent, CaretBrush = Brushes.White,
            BorderThickness = new(0,0,0,1), Padding = new(6,4,6,4), MaxLength = limit, ToolTip = hint
        };
        box.SetResourceReference(BorderBrushProperty, "Tint");
        System.Windows.Automation.AutomationProperties.SetName(box, hint);
        return box;
    }

    static Grid InputWithHint(TextBox input, string hint)
    {
        var grid = new Grid();
        grid.Children.Add(input);
        var label = new TextBlock { Text = hint, Margin = new(6,0,0,0), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        label.SetResourceReference(ForegroundProperty,"Faint");
        grid.Children.Add(label);
        label.Visibility = VisibleIf(input.Text.Length == 0);
        input.TextChanged += (_,_) => label.Visibility = VisibleIf(input.Text.Length == 0);
        return grid;
    }

    void BuildProfiles()
    {
        var heading = new DockPanel();
        var add = ActionRow(T("+  Profil", "+  Profile"), () =>
        {
            bool open = profileEditor.Visibility != Visibility.Visible;
            profileEditor.Visibility = VisibleIf(open);
            profileName.Clear();
            if (open) profileName.Focus();
            else Keyboard.ClearFocus();
            profileStatus.Text = open ? T("Nom du profil", "Profile name") : T("Profils audio", "Audio profiles");
            UpdateLayout();
            Apply();
        });
        DockPanel.SetDock(add,Dock.Right);
        heading.Children.Add(add);
        profileStatus.Text = T("Profils audio", "Audio profiles");
        profileStatus.SetResourceReference(ForegroundProperty,"Dim");
        heading.Children.Add(profileStatus);
        ProfilePanel.Children.Add(heading);
        profileName = PanelInput(T("Ex. Jeu, musique, travail", "e.g. Games, music, work"),24);
        profileSave = ActionRow(T("Enregistrer","Save"), SaveProfile);
        profileSave.SetResourceReference(ForegroundProperty,"Tint");
        profileSave.Margin = new(8,0,0,0);
        DockPanel.SetDock(profileSave,Dock.Right);
        profileEditor.Children.Add(profileSave);
        profileEditor.Children.Add(InputWithHint(profileName, T("Jeu, musique, travail…","Games, music, work…")));
        profileName.TextChanged += (_,_) => { replacing = null; profileSave.Content = T("Enregistrer","Save"); };
        profileName.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SaveProfile(); } };
        ProfilePanel.Children.Add(profileEditor);
        ProfilePanel.Children.Add(new ScrollViewer { Content = presets, MaxHeight = 76, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        ListProfiles();
    }

    void ListProfiles()
    {
        presets.Children.Clear();
        WrapPanel line = null;
        int n = 0;
        foreach (var (name, levels) in settings.AudioProfiles)
        {
            if (n++ % 2 == 0) presets.Children.Add(line = new WrapPanel());
            var apply = ActionRow("", () => ApplyProfile(name));
            apply.Width = 150;
            apply.Content = new TextBlock { Text = name, MaxWidth = 128, TextTrimming = TextTrimming.CharacterEllipsis };
            apply.ToolTip = T("Appliquer", "Apply") + " · " + name + "\n" + string.Join(", ", levels.Keys.Order());
            apply.SetResourceReference(ForegroundProperty,"Tint");
            line.Children.Add(apply);
            long confirmUntil = 0;
            var remove = ActionRow("×", () =>
            {
                if (Environment.TickCount64 > confirmUntil)
                {
                    confirmUntil = Environment.TickCount64 + 3500;
                    profileStatus.Text = T("Reclique sur × pour supprimer ", "Click × again to delete ") + name;
                    return;
                }
                settings.AudioProfiles.Remove(name);
                SaveSettings();
                profileStatus.Text = T("Profil supprimé", "Profile deleted");
                ListProfiles();
                UpdateLayout();
                Apply();
            });
            remove.ToolTip = T("Supprimer ", "Delete ") + name;
            remove.Background = Brushes.Transparent;
            remove.Width = 28;
            foreach (var b in new[] { apply, remove }) b.Margin = new(0,4,0,0);
            line.Children.Add(remove);
        }
    }

    internal static Dictionary<string, MixLevel> CaptureLevels(IEnumerable<MixRow> rows) =>
        rows.ToDictionary(r => r.ProcessKey, r => new MixLevel((float)r.Level, r.Muted), StringComparer.OrdinalIgnoreCase);

    void SaveProfile()
    {
        var name = profileName.Text.Trim();
        if (name.Length == 0) { profileName.Focus(); return; }
        RefreshMixer();
        if (MixList.ItemsSource is not List<MixRow> { Count: > 0 } rows)
        {
            profileStatus.Text = T("Aucune application audio", "No audio apps");
            return;
        }
        if (settings.AudioProfiles.ContainsKey(name) && (replacing != name || Environment.TickCount64 > replaceUntil))
        {
            replacing = name;
            replaceUntil = Environment.TickCount64 + 4000;
            profileSave.Content = T("Remplacer ?", "Replace?");
            return;
        }
        settings.AudioProfiles[name] = CaptureLevels(rows);
        SaveSettings();
        profileEditor.Visibility = Visibility.Collapsed;
        Keyboard.ClearFocus();
        profileName.Clear();
        profileStatus.Text = T("Enregistré · ", "Saved · ") + name;
        ListProfiles();
        UpdateLayout();
        Apply();
    }

    internal static int RestoreLevels(IEnumerable<MixRow> open, Dictionary<string, MixLevel> saved,
        Action<MixRow, MixLevel> write, Action<Exception> failed)
    {
        int applied = 0;
        foreach (var row in open)
        {
            if (!saved.TryGetValue(row.ProcessKey, out var value)) continue;
            try
            {
                write(row, value);
                row.Show(value.Level, value.Muted);
                applied++;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { failed(ex); }
        }
        return applied;
    }

    void ApplyProfile(string name)
    {
        if (!settings.AudioProfiles.TryGetValue(name, out var saved)) return;
        RefreshMixer();
        int applied = RestoreLevels((List<MixRow>)MixList.ItemsSource, saved,
            (row, value) => AppVolume.Write(row.Volumes, value.Level, value.Muted), Log);
        profileStatus.Text = $"{name}   ·   {applied}/{saved.Count} " + T("applis réglées","apps adjusted");
        ForgetVolumes();
        RefreshVolume();
        UpdateLayout();
        Apply();
    }
}
