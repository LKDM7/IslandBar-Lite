using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;

namespace IslandBar;

public partial class MainWindow
{
    // Le banc d’essai lit le projet de jeux séparé. Aucun jeu n’est embarqué.
    async Task TestGames(Func<string, int, bool?, Task> snapshot)
    {
        if (!Trial.Test) throw new InvalidOperationException();
        var directory = Directory.CreateTempSubdirectory("IslandBar-Jeux-");
        try
        {
            var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var source = Environment.GetEnvironmentVariable("ISLANDBAR_GAMES_DIR")
                ?? Path.Combine(AppContext.BaseDirectory, "test-games");
            bool offline = false, slow = false;
            Task<byte[]> Fetch(string file, CancellationToken token)
            {
                if (offline) throw new IOException();
                if (slow && file == GameStore.Catalog)
                    return HoldRequest(token);
                requests.Enqueue(file);
                return File.ReadAllBytesAsync(Path.Combine(source, file), token);
            }
            static async Task<byte[]> HoldRequest(CancellationToken token)
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new TimeoutException();
            }
            gameStore = new GameStore(directory.FullName, Fetch);
            async Task Wait()
            {
                for (int i = 0; i < 80 && gameRequest != null; i++) await Task.Delay(50);
                if (gameRequest != null) throw new TimeoutException("Catalogue");
                await Task.WhenAll(gameCovers.Values.ToArray());
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void Press(Key key)
            {
                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent
                };
                RaiseEvent(e);
                if (!e.Handled) throw new InvalidOperationException($"Touche ignorée {key}");
            }
            Button Command(string label) => gameActions.First(b => Equals(b.Content, label));
            Button For(GameOffer game, string label) =>
                gameActions.Single(b => AutomationProperties.GetName(b) == label + " · " + game.Title);
            ShowTab(LiteGamesTab);
            await Wait();
            await snapshot("games-catalog", 420, null);
            if (Environment.GetCommandLineArgs().Contains("--arcade-test"))
            {
                await TestArcade(snapshot, Wait, Press);
                return;
            }
            if (!GamesButton.IsChecked.Value || library.Count != 0 || offers.Length < 2 ||
                requests.Count != 1 + offers.Length || requests.First() != GameStore.Catalog ||
                !offers.All(item => requests.Contains(item.CoverName)) || gameStore.LocalIds().Any() ||
                gameCovers.Values.Any(task => task.Result == null) ||
                gameActions.Any(b => Equals(b.Content, Strings.T("Jouer", "Play"))) ||
                LiteTabs.ActualWidth + GearButton.ActualWidth > LiteHeader.ActualWidth ||
                GamesButton.TranslatePoint(new Point(GamesButton.ActualWidth, 0),LiteHeader).X > GearButton.TranslatePoint(default,LiteHeader).X)
                throw new InvalidOperationException("En-tête ou catalogue");
            var first = offers[0];
            var second = offers[1];
            Click(For(first, Strings.T("Télécharger", "Download")));
            await Wait();
            await snapshot("games-installed", 420, null);
            if (library.Count != 1 || browsingCatalog || requests.Count != offers.Length + 2 || requests.Last() != first.FileName ||
                gameActions.Any(b => Equals(b.Tag, second.Id)) ||
                gameStore.LocalIds().Single() != first.Id) throw new InvalidOperationException("Installation sélective");
            ShowTab(LiteMusic);
            libraryLoaded = false;
            gameCovers.Clear();
            offers = [];
            offline = true;
            ShowTab(LiteGamesTab);
            await Wait();
            if (gameCovers.Count != 1 || gameCovers.Values.Single().Result == null) throw new InvalidOperationException("Vignette hors ligne");
            Click(Command(Strings.T("Jouer", "Play")));
            await snapshot("games-offline", 440, null);
            if (tiles?.Length != 9 || !LiteGamesTab.IsVisible) throw new InvalidOperationException("Jeu hors ligne");
            Click(tiles[4]);
            await snapshot("games-win", 420, null);
            Click(Command(Strings.T("Niveau suivant", "Next level")));
            if (library[openGame].Game.Level != 1 || settings.LiteLevels[openGame] != 1) throw new InvalidOperationException("Progression");
            Click(tiles[0]);
            Press(Key.R);
            if (library[openGame].Game.Moves != 0) throw new InvalidOperationException("Recommencer");
            Press(Key.Escape);
            if (openGame != null || !expanded) throw new InvalidOperationException("Retour au catalogue");
            offline = false;
            slow = true;
            var refresh = LoadLibrary();
            Click(Command(Strings.T("Annuler", "Cancel")));
            await refresh;
            if (gameRequest != null || library.Count != 1 || offers.Length < 2)
                throw new InvalidOperationException("Annulation de l’actualisation");
            slow = false;
            await LoadLibrary();
            Click(Command(Strings.T("Catalogue", "Catalog")));
            await Wait();
            await snapshot("games-more", 420, null);
            if (!browsingCatalog || gameActions.Any(b => Equals(b.Tag, first.Id)) || requests.Contains(second.FileName))
                throw new InvalidOperationException("Jeux disponibles uniquement");
            Click(For(second, Strings.T("Télécharger", "Download")));
            await Wait();
            if (library.Count != 2) throw new InvalidOperationException("Deux jeux");
            await snapshot("games-library", 410, null);
            Click(For(second, Strings.T("Jouer", "Play")));
            Click(tiles[1]);
            await snapshot("games-path", 410, null);
            Click(Command(Strings.T("Annuler", "Undo")));
            if (library[openGame].Game.Moves != 0) throw new InvalidOperationException("Annuler un coup");
            Press(Key.Escape);
            Click(For(first, Strings.T("Retirer", "Remove")));
            await snapshot("games-remove", 430, null);
            Click(Command(Strings.T("Annuler", "Cancel")));
            if (library.Count != 2 || pendingRemoval != null) throw new InvalidOperationException("Annuler le retrait");
            Click(For(first, Strings.T("Retirer", "Remove")));
            Click(For(first, Strings.T("Supprimer", "Remove")));
            if (library.Count != 1 || gameStore.LocalIds().Single() != second.Id) throw new InvalidOperationException("Retrait");
            Click(Command(Strings.T("Catalogue", "Catalog")));
            Click(For(first, Strings.T("Télécharger", "Download")));
            await Wait();
            if (library[first.Id].Game.Level != 1) throw new InvalidOperationException("Reprise après réinstallation");
            Unfold(SettingsMenu);
            ModulesHeader.IsChecked = true;
            ((Choice)ModuleChoices.Items[3]).Pick();
            await snapshot("games-module", 450, null);
            if (GamesButton.IsVisible || page != LiteMusic || gameStore.LocalIds().Count() != 2)
                throw new InvalidOperationException("Masquer les jeux");
        }
        finally { directory.Delete(true); }
    }
}
