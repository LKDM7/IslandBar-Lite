using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace IslandBar;

public partial class MainWindow
{
    void PickPlayer(object sender, RoutedEventArgs e)
    {
        Unfold(PlayerDrawer);
        if (PlayerDrawer.IsVisible)
        {
            UpdateLayout();
            PlayerDrawer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
        else Focus();
    }

    void ChoosePlayer(PlayerId? id)
    {
        Unfold(null);
        Focus();
        if (id == preferredPlayer) return;
        preferredPlayer = id;
        ShowPlayerName();
        // Une réponse tardive de l'ancien lecteur ne doit remplacer ni le titre ni la pochette.
        session = null;
        time = null;
        StopProgress();
        ClearTrack();
        ForgetVolumes();
        TimeRow.Visibility = Visibility.Collapsed;
        MusicMoved(now: false);
        Poll();
    }

    void ShowPlayerName() => PlayerName.Text = preferredPlayer is { } id
        ? AppVolume.ProcessOf(id.Source) : Strings.AutoPlayer;

    void ListPlayers()
    {
        var choices = new ObservableCollection<Choice>
        {
            new(Strings.Automatic, preferredPlayer == null, () => ChoosePlayer(null))
        };
        PlayerList.ItemsSource = choices;
        EmptyPlayers.Visibility = VisibleIf(followed.Count == 0);
        foreach (var group in followed.GroupBy(p => p.SourceAppUserModelId))
        {
            var index = 0;
            foreach (var player in group)
            {
                var id = new PlayerId(group.Key, index++);
                var label = AppVolume.ProcessOf(id.Source);
                var choice = new Choice(label, preferredPlayer == id, () => ChoosePlayer(id));
                choices.Add(choice);
                _ = PlayerTitle(player, choices.Count - 1, choice);
            }
        }

        async Task PlayerTitle(Session player, int row, Choice choice)
        {
            try
            {
                var meta = await player.TryGetMediaPropertiesAsync().AsTask().WaitAsync(PlayerTimeout);
                if (PlayerList.ItemsSource != choices || string.IsNullOrWhiteSpace(meta?.Title)) return;
                var label = $"{choice.Name}  ·  {meta.Title.ReplaceLineEndings(" ")}";
                choices[row] = choice with { Name = label, Hint = label };
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException
                or ObjectDisposedException or TimeoutException or OperationCanceledException) { } // conserver le nom de l'appli
            catch (Exception ex) { Log(ex); }
        }
    }
}
