using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    static SolidColorBrush GameInk(byte r, byte g, byte b)
    {
        var ink = new SolidColorBrush(Color.FromRgb(r,g,b));
        ink.Freeze();
        return ink;
    }

    static readonly SolidColorBrush MintInk = GameInk(151,231,207), DarkInk = GameInk(14,33,31),
        MutedInk = GameInk(44,55,64), WarmInk = GameInk(255,209,120);

    static TextBlock GameText(string text, double size = 12, bool heading = false)
        => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size,
            Foreground = heading ? Brushes.White : Brushes.Gainsboro,
            FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };

    Button MakeGameButton(string label, Action click, bool primary = false, string name = null)
    {
        var b = ActionRow(label, click);
        b.Focusable = true;
        b.MinHeight = 29;
        b.Padding = new Thickness(11, 5, 11, 5);
        b.FontWeight = FontWeights.SemiBold;
        if (primary)
        {
            b.Foreground = DarkInk;
            b.Background = MintInk;
        }
        AutomationProperties.SetName(b, name ?? label);
        return b;
    }

    // Le bouton garde le focus sur le jeu afin de ne pas envoyer les flèches au lecteur.
    Button ArcadeButton(string label, Action click, bool primary = false)
    {
        var button = MakeGameButton(label, () =>
        {
            click();
            if (ActiveArcade != null && GamesPanel.IsVisible) GamesPanel.Focus();
        }, primary);
        button.Margin = new Thickness(4,0,0,0);
        button.Padding = new Thickness(9,5,9,5);
        return button;
    }

    static StackPanel GameLine(double top = 7) => new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0,top,0,3)
    };

    static void EnableGameButton(Button button, bool enabled)
    {
        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : .47;
    }

    static int MoveCell(int cell, int dx, int dy, int width, int height) =>
        Math.Clamp(cell%width+dx,0,width-1) + Math.Clamp(cell/width+dy,0,height-1)*width;

    static (int X,int Y) Direction(Key key) => key switch
    {
        Key.Left => (-1,0), Key.Right => (1,0), Key.Up => (0,-1), Key.Down => (0,1), _ => (0,0)
    };
}
