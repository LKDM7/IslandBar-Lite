using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IslandBar;

public partial class MainWindow
{
    // Échantillons du plateau affiché, à la taille des vignettes du catalogue.
    static void CaptureGameBoard(FrameworkElement board, string name)
    {
        board.UpdateLayout();
        var bitmap = new RenderTargetBitmap(320,320,96,96,PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var d = visual.RenderOpen()) d.DrawRectangle(new VisualBrush(board),null,new Rect(0,0,320,320));
        bitmap.Render(visual);
        using var output = File.Create(Path.Combine(AppContext.BaseDirectory, $"cover-{name}.png"));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(output);
    }

    async Task TestArcade(Func<string,int,bool?,Task> snapshot, Func<Task> wait, Action<Key> key)
    {
        static void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
        }
        foreach(var offer in offers)
        {
            if (library.Count!=0) BrowseGames(true);
            var thumbnail=gameActions.Single(b=>Equals(b.Tag,offer.Id));
            thumbnail.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await wait();
            Check(library.ContainsKey(offer.Id),offer.Id+" · "+gameMessage);
            var row=library[offer.Id];
            if (row.Game != null) continue;
            var play=gameActions.Single(b=>Equals(b.Tag,offer.Id));
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(ActiveArcade==row,"Jouer");
            await snapshot("games-"+offer.Id,320,null);
            switch (row.Pack.Options.Kind)
            {
                case "snake":
                    key(Key.Up);
                    Check(arcadeClock.IsEnabled,"Serpent");
                    ShowTab(LiteMusic);
                    Check(!arcadeClock.IsEnabled,"Pause sur changement de page");
                    ShowTab(LiteGamesTab);
                    key(Key.Space);
                    key(Key.Space);
                    Check(!arcadeClock.IsEnabled,"Pause");
                    break;
                case "blocks":
                    key(Key.C);
                    Check(row.Grid is Blocks { Held: >=0,CanHold:false },"Réserve");
                    key(Key.Enter);
                    Check(row.Grid is Blocks { CanHold:true },"Chute");
                    key(Key.Space);
                    break;
                case "maze":
                    key(Key.Left);
                    ArcadeStep(this,EventArgs.Empty);
                    Check(row.Grid.Score>0,"Pastille");
                    key(Key.Space);
                    break;
                case "mines":
                    key(Key.Right);
                    key(Key.F);
                    key(Key.F);
                    key(Key.Enter);
                    Check(row.Grid.Score>0,"Démineur");
                    await snapshot("games-mines-play",270,null);
                    break;
                case "merge":
                    foreach (var direction in new[]{Key.Left,Key.Down,Key.Right,Key.Up}) key(direction);
                    Check(row.Grid is Merge {CanUndo:true},"Fusion");
                    key(Key.Back);
                    Check(row.Grid is Merge {CanUndo:false},"Annulation");
                    break;
                case "blackjack":
                    key(Key.Space);
                    Check(row.Cards.Player.Count==2,"Donne");
                    await snapshot("games-cards-play",330,null);
                    if(row.Cards.Playing) key(Key.Enter);
                    Check(!row.Cards.Playing && row.Cards.Dealer.All(c=>!c.Hidden),"Rester");
                    break;
                case "roulette":
                    CaptureGameBoard(wheel,offer.Id);
                    row.Table.Choosing=true;
                    row.Table.Bet=BetKind.Number;
                    DrawGames();
                    await snapshot("games-numbers",310,null);
                    key(Key.Right);
                    key(Key.Enter);
                    key(Key.Space);
                    await Task.Delay(TimeSpan.FromMilliseconds(2800));
                    Check(row.Table.Result is >=0 and <=36 && !row.Table.Spinning,"Lancer");
                    await snapshot("games-spin",310,null);
                    break;
                case "sudoku":
                    CaptureGameBoard(GamesPanel.Children.OfType<UniformGrid>().First(),offer.Id);
                    var puzzle=row.Sudoku;
                    key(Key.P);
                    key(Key.Right);
                    key(Key.Enter);
                    Check(puzzle.Level == 1 && !puzzle.Choosing,"Sélection d’une autre grille");
                    int at=puzzle.Selected;
                    key(Key.H);
                    Check(puzzle.Cells[at]==puzzle.Answer[at],"Indice");
                    key(Key.U);
                    Check(puzzle.Cells[at]=='0',"Annuler");
                    key(Key.D0+(puzzle.Answer[at]-'0'));
                    var restored=new LibraryGame(offer,row.Pack,settings);
                    Check(restored.Sudoku.Cells.SequenceEqual(puzzle.Cells),"Reprendre la grille");
                    break;
            }
            key(Key.Escape);
            Check(openGame==null && !arcadeClock.IsEnabled,"Retour à Mes jeux");
        }
        Check(library.Count==offers.Length,"Installations");
        LiteGamesTab.ScrollToTop();
        await snapshot("games-all",380,null);
    }
}
