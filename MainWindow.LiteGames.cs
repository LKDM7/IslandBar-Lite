using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    public static string GameTabName => T("Jeux", "Games");

    GameStore gameStore;
    GameOffer[] offers = [];
    Dictionary<string, LibraryGame> library = new(StringComparer.Ordinal);
    HashSet<string> damaged = new(StringComparer.Ordinal);
    CancellationTokenSource gameRequest;
    string pendingRemoval, openGame, downloading, gameMessage;
    bool libraryLoaded;
    readonly List<Button> gameActions = [];
    Button[] tiles;

    static bool GameError(Exception e) => e is IOException or InvalidDataException or HttpRequestException
        or UnauthorizedAccessException or JsonException or OperationCanceledException;

    void ShowGameLibrary()
    {
        gameStore ??= GameStore.Default();
        if (!libraryLoaded && gameRequest == null) _ = LoadLibrary();
        else if (ActiveArcade?.Table is not { Spinning:true }) DrawGames();
    }

    void LeaveGameLibrary()
    {
        PauseArcade();
        gameRequest?.Cancel();
        coverSession?.Cancel();
        coverSession?.Dispose();
        coverSession = null;
        gameCovers.Clear();
        browsingCatalog = false;
        pendingRemoval = openGame = null;
    }

    async Task LoadLibrary()
    {
        if (gameRequest != null) return;
        using var request = new CancellationTokenSource();
        gameRequest = request;
        var token = request.Token;
        gameMessage = null;
        pendingRemoval = null;
        DrawGames();
        try
        {
            if (!libraryLoaded)
            {
                // L’annulation concerne la requête en ligne. Les jeux locaux restent accessibles.
                var installed = new Dictionary<string, LibraryGame>(StringComparer.Ordinal);
                var invalid = new HashSet<string>(StringComparer.Ordinal);
                foreach (var id in gameStore.LocalIds())
                {
                    try
                    {
                        var (offer, pack) = await gameStore.Open(id, CancellationToken.None);
                        installed[id] = new LibraryGame(offer, pack, settings);
                    }
                    catch (Exception ex) when (GameError(ex)) { invalid.Add(id); }
                }
                try { offers = await gameStore.Offers(false, CancellationToken.None); }
                catch (Exception ex) when (GameError(ex)) { offers = []; }
                library = installed;
                damaged = invalid;
                libraryLoaded = true;
                if (!token.IsCancellationRequested && openGame == null) DrawGames();
            }
            token.ThrowIfCancellationRequested();
            offers = await gameStore.Offers(true, token);
            var active = offers.Select(x => x.CoverSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, task) in gameCovers.ToArray())
                if (!active.Contains(key) || task.IsCompletedSuccessfully && task.Result == null) gameCovers.Remove(key);
        }
        catch (Exception ex) when (GameError(ex))
        {
            if (!token.IsCancellationRequested)
                gameMessage = library.Count > 0
                    ? T("Catalogue indisponible. Tes jeux installés restent jouables.", "Catalog unavailable. You can still play your installed games.")
                    : T("Catalogue indisponible. Réessaie quand tu es en ligne.", "Catalog unavailable. Try again when you’re online.");
        }
        finally
        {
            gameRequest = null;
            if (openGame == null) DrawGames();
        }
    }

    async Task InstallGame(GameOffer item)
    {
        if (gameRequest != null) return;
        using var request = new CancellationTokenSource();
        gameRequest = request;
        bool success = false;
        downloading = item.Id;
        pendingRemoval = gameMessage = null;
        DrawGames();
        try
        {
            var pack = await gameStore.Install(item, request.Token);
            library[item.Id] = new LibraryGame(item, pack, settings);
            damaged.Remove(item.Id);
            success = true;
            browsingCatalog = false;
            gameMessage = T($"{item.Title} est disponible hors ligne.", $"{item.Title} is ready to play offline.");
        }
        catch (Exception ex) when (GameError(ex))
        {
            if (!request.IsCancellationRequested)
                gameMessage = T($"Impossible d’installer {item.Title}. Actualise le catalogue et réessaie.",
                    $"Couldn’t install {item.Title}. Refresh the catalog and try again.");
        }
        finally
        {
            gameRequest = null;
            downloading = null;
            if (openGame == null)
            {
                DrawGames();
                if (success && !shuttingDown && expanded && LiteGamesTab.IsVisible && IsActive)
                    gameActions.FirstOrDefault(b => Equals(b.Tag, item.Id))?.Focus();
            }
        }
    }

    void RemoveGame(string id)
    {
        if (gameRequest != null) return;
        try
        {
            gameStore.Remove(id);
            library.Remove(id);
            damaged.Remove(id);
            gameMessage = T("Jeu supprimé. Le niveau atteint est conservé.", "Game removed. Your level was saved.");
        }
        catch (Exception ex) when (GameError(ex))
        {
            gameMessage = T("Suppression impossible. Réessaie.", "Can’t remove the game. Try again.");
        }
        pendingRemoval = null;
        DrawGames();
    }

    Button GameAction(string label, Action click, bool primary = false, string name = null)
    {
        var b = MakeGameButton(label, click, primary, name);
        gameActions.Add(b);
        return b;
    }

    void DrawGames()
    {
        if (shuttingDown || !expanded || LiteGamesTab.Visibility != Visibility.Visible) return;
        var focus = Keyboard.FocusedElement as Button;
        int previous = focus == null ? -1 : gameActions.IndexOf(focus);
        gameActions.Clear();
        GamesPanel.Children.Clear();
        tiles = null;
        if (openGame != null && library.TryGetValue(openGame, out var selected))
        {
            if (selected.Game != null) DrawPuzzle(selected.Offer, selected.Game);
            else DrawArcade(selected);
        }
        else DrawCatalog();
        GamesPanel.UpdateLayout();
        Apply();
        if (previous >= 0 && gameActions.Count > 0) gameActions[Math.Min(previous, gameActions.Count - 1)].Focus();
    }

    bool browsingCatalog;
    readonly Dictionary<string, Task<BitmapSource>> gameCovers = new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim CoverSlots = new(4);
    CancellationTokenSource coverSession;

    async Task<BitmapSource> LoadGameCover(GameOffer item, CancellationToken token)
    {
        try
        {
            await CoverSlots.WaitAsync(token);
            try
            {
                var png = await gameStore.Cover(item, token);
                token.ThrowIfCancellationRequested();
                if (png == null) return null;
                using var input = new MemoryStream(png, false);
                var decoder = new PngBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];
                frame.Freeze();
                return frame;
            }
            finally { CoverSlots.Release(); }
        }
        catch (Exception ex) when (GameError(ex) || ex is FormatException or NotSupportedException
            or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Une vignette absente ne doit pas bloquer le jeu.
            return null;
        }
    }

    Grid GameCover(GameOffer item, double side)
    {
        var preview = new Grid { Width = side, Height = side, IsHitTestVisible = false };
        var fallback = GameText(System.Globalization.StringInfo.GetNextTextElement(item.Title), side * .45, true);
        fallback.HorizontalAlignment = HorizontalAlignment.Center;
        preview.Children.Add(fallback);
        if (item.CoverSha256 == null) return preview;
        coverSession ??= new CancellationTokenSource();
        if (!gameCovers.TryGetValue(item.CoverSha256, out var task))
            gameCovers[item.CoverSha256] = task = LoadGameCover(item, coverSession.Token);

        async Task Display()
        {
            var bitmap = await task;
            if (bitmap == null || shuttingDown) return;
            var image = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            preview.Children.Clear();
            preview.Children.Add(image);
        }
        _ = Display();
        return preview;
    }

    void BrowseGames(bool catalog)
    {
        browsingCatalog = catalog;
        pendingRemoval = gameMessage = null;
        LiteGamesTab.ScrollToTop();
        DrawGames();
        gameActions.FirstOrDefault(b => b.IsEnabled && b.Tag is string)?.Focus();
    }

    Button GameThumbnail(GameOffer item, bool compact)
    {
        bool waiting = downloading == item.Id;
        var verb = damaged.Contains(item.Id) ? T("Réparer", "Repair") : T("Télécharger", "Download");
        var name = verb + " · " + item.Title;
        var button = GameAction(item.Title, () => _ = InstallGame(item), name: name);
        button.Tag = item.Id;
        button.IsEnabled = gameRequest == null;
        button.Margin = new Thickness(4);
        button.Padding = new Thickness(0);
        button.ToolTip = $"{name}\n{item.Description}  ·  " + T($"{item.Bytes:N0} o", $"{item.Bytes:N0} B");
        AutomationProperties.SetHelpText(button, item.Description);
        var content = new StackPanel { Width = compact ? 103 : 154, Margin = compact ? new Thickness(0,7,0,6) : new Thickness(0,14,0,10) };
        content.Children.Add(GameCover(item, compact ? 64 : 94));
        var caption = new DockPanel { Margin = new Thickness(1,compact ? 7 : 10,1,0) };
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M8 1 V11 M3 6 L8 11 13 6 M1 12 V15 H15 V12"),
            Stroke = new SolidColorBrush(Color.FromRgb(151,231,207)), StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6,0,2,0), Visibility = VisibleIf(!waiting)
        };
        DockPanel.SetDock(icon, Dock.Right);
        caption.Children.Add(icon);
        var title = GameText(waiting ? T("Installation…", "Installing…") : item.Title, compact ? 12.5 : 14, true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        caption.Children.Add(title);
        content.Children.Add(caption);
        button.Content = content;
        return button;
    }

    void DrawCatalog()
    {
        bool catalog = browsingCatalog || library.Count == 0;
        bool busy = gameRequest != null;
        var header = new DockPanel { Margin = new Thickness(3, 5, 0, 9) };
        if (busy || catalog)
        {
            var refresh = busy
                ? GameAction(T("Annuler", "Cancel"), () => gameRequest?.Cancel())
                : GameAction(T("Actualiser", "Refresh"), () => _ = LoadLibrary());
            DockPanel.SetDock(refresh, Dock.Right);
            header.Children.Add(refresh);
        }
        if (library.Count != 0)
        {
            var toggle = GameAction(catalog ? T("‹  Mes jeux", "‹  My games") : T("Catalogue", "Catalog"),
                () => BrowseGames(!catalog));
            toggle.Margin = catalog ? new Thickness(0,0,12,0) : new Thickness(0,0,busy ? 6 : 0,0);
            DockPanel.SetDock(toggle, catalog ? Dock.Left : Dock.Right);
            header.Children.Add(toggle);
        }
        header.Children.Add(GameText(catalog ? T("Catalogue", "Catalog") : T("Mes jeux", "My games"), 16, true));
        GamesPanel.Children.Add(header);
        var packs=MakeGameButton(PacksTitle,()=>ShowPacks(GamesPanel));
        packs.Margin=new Thickness(3,0,0,8);
        GamesPanel.Children.Add(packs);

        string status = busy ? downloading == null ? T("Actualisation du catalogue…", "Refreshing catalog…")
            : T("Téléchargement et vérification…", "Downloading and verifying…") : gameMessage;
        if (catalog)
        {
            var available = offers.Where(item => !library.ContainsKey(item.Id)).ToList();
            bool compact = available.Count > 4;
            var gallery = new UniformGrid { Columns = compact ? 3 : 2, Margin = new Thickness(-4,0,-4,0) };
            foreach (var item in available) gallery.Children.Add(GameThumbnail(item,compact));
            if (gallery.Children.Count > 0) GamesPanel.Children.Add(gallery);
            else status ??= offers.Length == 0
                ? T("Aucun jeu pour le moment. Actualise le catalogue plus tard.", "No games yet. Refresh the catalog later.")
                : T("Tu as installé tous les jeux du catalogue.", "All games in the catalog are installed.");
        }
        else
        {
            foreach (var entry in library.Values.OrderBy(e => e.Offer.Title, StringComparer.CurrentCultureIgnoreCase))
                DrawInstalledGame(entry, offers.FirstOrDefault(g => g.Id == entry.Offer.Id));
        }
        if (status == null) return;
        var footer = GameText(status, 11.5);
        footer.Margin = new Thickness(3,10,3,7);
        AutomationProperties.SetLiveSetting(footer, AutomationLiveSetting.Polite);
        GamesPanel.Children.Add(footer);
    }

    void DrawInstalledGame(LibraryGame entry, GameOffer listed)
    {
        var item = entry.Offer;
        bool busy = gameRequest != null;
        string id = item.Id;
        var row = new DockPanel { Margin = library.Count >= 8 ? new Thickness(3,4,0,4) : new Thickness(3,7,0,7) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        void Action(string text, Action run, bool main = false, bool enabled = true)
        {
            var b = GameAction(text, run, main, text + " · " + item.Title);
            if (main) b.Tag = item.Id;
            b.Margin = new Thickness(6,0,0,0);
            b.IsEnabled = enabled;
            if (!enabled) b.Opacity = .65;
            actions.Children.Add(b);
        }
        bool update = listed != null && listed.Version > item.Version;
        if (pendingRemoval == id)
        {
            Action(T("Annuler", "Cancel"), () => { pendingRemoval = null; DrawGames(); });
            Action(T("Supprimer", "Remove"), () => RemoveGame(id));
            ((Button)actions.Children[^1]).Foreground = Brushes.LightSalmon;
        }
        else
        {
            Action(T("Retirer", "Remove"), () => { gameMessage = null; pendingRemoval = id; DrawGames(); }, enabled: !busy);
            if (update)
                Action(downloading == id ? "…" : T("Mettre à jour", "Update"), () => _ = InstallGame(listed), enabled: !busy);
            bool resume = entry.Started && entry.Grid is { Over:false } || entry.Cards is { Playing:true }
                || entry.Sudoku is { InProgress: true };
            Action(resume ? T("Reprendre","Resume") : T("Jouer", "Play"), () =>
            {
                openGame = id;
                pendingRemoval = gameMessage = null;
                LiteGamesTab.ScrollToTop();
                DrawGames();
                FocusFirstMove();
                if (resume && entry.Grid is { Timed:true } && !arcadeClock.IsEnabled) GridInput(entry, Key.Space);
            }, true, downloading != id);
        }
        if (!update)
        {
            var icon = GameCover(listed ?? item, library.Count >= 8 ? 34 : 38);
            icon.Margin = new Thickness(0,0,11,0);
            row.Children.Add(icon);
        }
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(GameText(item.Title, 14, true));
        body.Children.Add(GameText(pendingRemoval == id ? T("Retirer ce jeu du PC ?", "Remove this game from this PC?") : GameCaption(entry)));
        row.Children.Add(body);
        GamesPanel.Children.Add(row);
    }

    static string LevelText(Puzzle game) =>
        T($"Niveau {game.Level + 1} sur {game.Pack.Levels.Length}", $"Level {game.Level + 1} of {game.Pack.Levels.Length}");

    void BackToGames()
    {
        PauseArcade();
        var last = openGame;
        openGame = null;
        pendingRemoval = null;
        DrawGames();
        (gameActions.FirstOrDefault(b => last != null && Equals(b.Tag,last)) ?? gameActions.FirstOrDefault())?.Focus();
    }

    void FocusFirstMove()
    {
        if (openGame != null && library[openGame].Game == null) { GamesPanel.Focusable = true; GamesPanel.Focus(); return; }
        if (tiles != null && openGame != null)
        {
            var game = library[openGame].Game;
            int first = Array.FindIndex(tiles,b => b != null && game.CanPlay((int)b.Tag));
            if (first >= 0) tiles[first].Focus();
        }
    }

    void DrawPuzzle(GameOffer item, Puzzle game)
    {
        var header = new DockPanel { Margin = new Thickness(0,4,0,9) };
        var back = GameAction(T("‹  Jeux", "‹  Games"), BackToGames);
        back.ToolTip = T("Retour aux jeux (Échap)", "Back to games (Esc)");
        header.Children.Add(back);
        var level = GameText(LevelText(game));
        DockPanel.SetDock(level, Dock.Right);
        header.Children.Add(level);
        var title = GameText(item.Title, 15, true);
        title.Margin = new Thickness(12,0,4,0);
        header.Children.Add(title);
        GamesPanel.Children.Add(header);
        var help = GameText(T(game.Pack.Help, game.Pack.HelpEn), 12.5);
        help.Margin = new Thickness(3,0,3,7);
        GamesPanel.Children.Add(help);
        int width = game.Columns, height = game.Cells.Length / width;
        double side = Math.Min(63, 260d / Math.Max(width,height));
        var grid = new UniformGrid
        {
            Columns = width, Rows = height, Width = width * side, Height = height * side,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,6,0,9)
        };
        tiles = new Button[game.Cells.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            int at = i;
            char state = game.Cells[i];
            if (state == '#') { grid.Children.Add(new Border()); continue; }
            bool available = game.CanPlay(i);
            bool filled = state == '+';
            bool token = state == '@';
            var cell = new Button
            {
                Tag = i, Margin = new Thickness(3), Style = (Style)FindResource("Row"),
                Background = new SolidColorBrush(token ? Color.FromRgb(255,209,120)
                    : filled ? Color.FromRgb(135,226,194)
                    : available ? Color.FromRgb(62,78,87) : Color.FromRgb(40,49,56)),
                Focusable = true, Cursor = available ? Cursors.Hand : Cursors.Arrow,
                Content = new System.Windows.Shapes.Rectangle
                {
                    Fill = token || filled ? Brushes.Black : Brushes.White,
                    Opacity = token ? .78 : filled ? .43 : available ? .92 : .24,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    RadiusX = token ? 1 : 7, RadiusY = token ? 1 : 7,
                    Width = token ? 13 : filled ? 12 : 5, Height = token ? 13 : filled ? 12 : 5,
                    RenderTransformOrigin = new Point(.5,.5), RenderTransform = new RotateTransform(token ? 45 : 0)
                }
            };
            var description = token ? T("Position actuelle", "Current position") : filled ? T("Allumée", "Lit") : T("Vide", "Empty");
            AutomationProperties.SetName(cell, T($"Ligne {at / width + 1}, colonne {at % width + 1}, {description}",
                $"Row {at / width + 1}, column {at % width + 1}, {description}"));
            cell.Click += (_,_) =>
            {
                if (!game.Play(at)) return;
                DrawGames();
                if (game.Won || game.Stuck) gameActions[^1].Focus();
                else tiles[at].Focus();
            };
            tiles[i] = cell;
            grid.Children.Add(cell);
        }
        GamesPanel.Children.Add(grid);
        var bar = new DockPanel { Margin = new Thickness(3,3,0,6) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(controls, Dock.Right);
        bar.Children.Add(controls);
        var moves = T($"{game.Moves} coup{(game.Moves > 1 ? "s" : "")}", $"{game.Moves} move{(game.Moves == 1 ? "" : "s")}");
        bool last = game.Level + 1 == game.Pack.Levels.Length;
        var result = game.Won ? (last ? T("Jeu terminé", "Game complete") : T("Niveau réussi", "Level clear")) + " · " + moves
            : game.Stuck ? T("Impasse. Annule un coup.", "Dead end. Undo a move.") : moves;
        var info = GameText(result, 12.5, game.Won || game.Stuck);
        AutomationProperties.SetLiveSetting(info, AutomationLiveSetting.Polite);
        bar.Children.Add(info);
        if (game.Won)
        {
            var next = GameAction(last ? T("Rejouer", "Play again") : T("Niveau suivant", "Next level"), () =>
            {
                game.Start(last ? 0 : game.Level + 1);
                settings.LiteLevels[item.Id] = game.Level;
                SaveSettings();
                DrawGames();
                FocusFirstMove();
            }, true);
            controls.Children.Add(next);
        }
        else
        {
            var reset = GameAction(T("Recommencer", "Restart"), () => { game.Start(game.Level); DrawGames(); FocusFirstMove(); });
            reset.ToolTip = T("Recommencer (R)", "Restart (R)");
            reset.Margin = new Thickness(5,0,0,0);
            var undo = GameAction(T("Annuler", "Undo"), () => { game.Undo(); DrawGames(); FocusFirstMove(); });
            undo.ToolTip = T("Annuler un coup (Ctrl + Z)", "Undo a move (Ctrl + Z)");
            undo.IsEnabled = game.Moves > 0;
            if (!undo.IsEnabled) undo.Opacity = .55;
            controls.Children.Add(undo);
            controls.Children.Add(reset);
        }
        GamesPanel.Children.Add(bar);
    }

    bool HandleGameKey(KeyEventArgs e)
    {
        if (e.Key is Key.Tab or Key.System || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return false;
        if (e.Key == Key.Escape)
        {
            if (ActiveArcade?.Sudoku is { Choosing:true } grid) { grid.Choosing=false; DrawGames(); return true; }
            if (ActiveArcade?.Table is { Cursor:not null } table) { table.Cursor=null; DrawGames(); return true; }
            if (browsingCatalog && library.Count > 0) { BrowseGames(false); return true; }
            if (openGame == null && pendingRemoval == null) return false;
            BackToGames();
            return true;
        }
        if (openGame != null)
        {
            var entry = library[openGame];
            if (e.Key == Key.G) { BackToGames(); return true; }
            var game = entry.Game;
            if (game == null) return ArcadeKey(entry, e.Key, e.IsRepeat);
            if (e.Key == Key.R || e.Key == Key.Z && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                if (e.Key == Key.R) game.Start(game.Level);
                else game.Undo();
                DrawGames(); FocusFirstMove();
                return true;
            }
        }
        if (e.Key is Key.Enter or Key.Space)
        {
            if (!e.IsRepeat) gameActions.FirstOrDefault()?.Focus();
            return true;
        }
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            if (!LiteGamesTab.IsKeyboardFocusWithin) gameActions.FirstOrDefault()?.Focus();
            else if (Keyboard.FocusedElement is UIElement element)
            {
                var direction = e.Key switch
                {
                    Key.Up => FocusNavigationDirection.Up, Key.Left => FocusNavigationDirection.Left,
                    Key.Right => FocusNavigationDirection.Right, _ => FocusNavigationDirection.Down
                };
                element.MoveFocus(new TraversalRequest(direction));
            }
            return true;
        }
        return false;
    }
}
