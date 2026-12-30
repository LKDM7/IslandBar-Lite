using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IslandBar;

static class GameTests
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    static async Task Reject(Func<Task> run)
    {
        try { await run(); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or OperationCanceledException) { return; }
        throw new InvalidOperationException("Jeu invalide accepté");
    }

    // Les tests de Lite restent autonomes, sans dépendance au dépôt public ni copie de ses jeux.
    static (GameOffer Offer, byte[] Bytes) Fixture(string id)
    {
        var rule = new TileRule(".", "@", "@", "+", true, [[1,0],[0,1],[-1,0],[0,-1]]);
        var pack = new GamePack(1, id, 1, "Test", "Test", ".", rule, ["@./.."]);
        var content = JsonSerializer.SerializeToUtf8Bytes(pack, Options);
        var offer = new GameOffer(id, 1, id, id, "Test", "Test", content.Length,
            Convert.ToHexString(SHA256.HashData(content)), new string('a',64));
        return (offer,content);
    }

    internal static async Task Run()
    {
        var root = Directory.CreateTempSubdirectory("IslandBar-Jeux-");
        try
        {
            var requests = new List<string>();
            var (first, content) = Fixture("test-a");
            var (second, other) = Fixture("test-b");
            var catalog = new GameCatalog(1, [first, second]);
            var files = new Dictionary<string, byte[]>
            {
                [GameStore.Catalog] = JsonSerializer.SerializeToUtf8Bytes(catalog, Options),
                ["games/test-a-1.json"] = content,
                ["games/test-b-1.json"] = other,
                ["covers/test-a-1.png"] = new byte[48]
            };
            var store = new GameStore(root.FullName, (file, token) =>
            {
                requests.Add(file);
                token.ThrowIfCancellationRequested();
                return Task.FromResult(files[file]);
            });
            var games = await store.Offers(true, default);
            Check(games.SequenceEqual(catalog.Games) && requests.SequenceEqual([GameStore.Catalog]), "Catalogue seul");
            await Reject(() => store.Cover(first, default));
            Check(requests.SequenceEqual([GameStore.Catalog,first.CoverName]) && !store.LocalIds().Any(), "Vignette sans jeu");
            Check(await store.Cover(first with { CoverSha256 = null },default) == null, "Ancien catalogue");
            await store.Install(first, default);
            Check(requests.SequenceEqual([GameStore.Catalog,first.CoverName,first.FileName])
                && store.LocalIds().Single() == first.Id, "Un seul jeu");

            var offline = new GameStore(root.FullName, (_, _) => throw new IOException("Hors ligne"));
            Check((await offline.Offers(false, default)).Length == games.Length, "Catalogue en cache");
            var one = (await offline.Open(first.Id, default)).Pack;
            Check(one.Id == first.Id && one.Version == first.Version, "Hors ligne");
            var broken = new GameStore(root.FullName, (_,_) => Task.FromResult(new byte[first.Bytes]));
            await Reject(() => broken.Install(first with { Version = 2 }, default));
            await Reject(() => store.Install(first with { Id = "../jeu" }, default));
            await Reject(() => store.Install(first with { Id = "jeu:2" }, default));
            await Reject(() => store.Install(first with { Bytes = 999999 }, default));
            await Reject(() => store.Cover(first with { Id = "../jeu" }, default));
            foreach (var invalid in new ArcadeRules[] {
                new() { Kind="unknown" }, new() { Kind="maze", Map=["."] },
                new() { Kind="roulette", Bank=100, Bets=[1,10], Wheel=new int[37], Reds=new int[18] },
                new() { Kind="sudoku", Answers=[new string('1',81)] },
                new() { Kind="mines", Width=6, Height=6, Mines=31 }
            }) await Reject(() => { invalid.Validate([new string('0',81)]); return Task.CompletedTask; });
            await Reject(() => store.Cover(first with { CoverSha256 = "abc" }, default));
            await Reject(() => Task.FromResult(GameStore.ParseCatalog(Encoding.UTF8.GetBytes("""{"format":1,"games":[null]}"""))));
            await Reject(() => Task.FromResult(GameStore.ParseCatalog(JsonSerializer.SerializeToUtf8Bytes(
                new GameCatalog(1,[first,first]), Options))));
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            await Reject(() => store.Install(first, cancel.Token));
            Check((await offline.Open(first.Id, default)).Offer == first, "Conserver le jeu en cas d'échec");
            await Reject(() =>
            {
                (one with { Levels = ["@../.."] }).Validate();
                return Task.CompletedTask;
            });
            await store.Install(second with { CoverSha256 = null }, default);
            var board = new Puzzle((await offline.Open(second.Id, default)).Pack);
            Check(!board.Play(-1) && !board.Play(4) && !board.Play(3) && !board.Play(0), "Coup interdit");
            string initial = board.Cells;
            Check(board.Play(1) && board.Moves == 1, "Premier coup");
            board.Undo();
            Check(initial == board.Cells && board.Moves == 0, "Annuler");
            Check(board.Play(1) && board.Play(3) && board.Play(2) && board.Won && !board.Play(1), "Fin du niveau");
            store.Remove(first.Id);
            Check(offline.LocalIds().Single() == second.Id, "Retrait isolé");
            Check(Settings.Parse("{}").LiteGames && !Settings.Parse("""{"LiteGames":false}""").LiteGames,
                "Activation du module");
            if (Environment.GetEnvironmentVariable("ISLANDBAR_GAMES_DIR") is { Length: > 0 } source)
                await VerifyCatalog(source, root.FullName);
        }
        finally { root.Delete(true); }
    }

    static void CheckArcade(GameOffer item, GamePack pack)
    {
        var entry = new LibraryGame(item, pack, new Settings());
        var rules = pack.Options;
        switch (rules.Kind)
        {
            case "snake":
                var snake = new Snake(rules,new Random(6));
                snake.Turn(-1,0);
                snake.Tick();
                Check(snake.Heading==(1,0), "Pas de demi-tour");
                snake.Turn(0,-1);
                snake.Turn(-1,0);
                snake.Tick();
                snake.Tick();
                Check(snake.Heading==(-1,0),"Deux virages");
                for (int i=0;i<100;i++) snake.Tick();
                Check(snake.Over,"Mur du serpent");
                break;
            case "blocks":
                var blocks = new Blocks(rules,new Random(3));
                blocks.Hold();
                var held = blocks.Held;
                blocks.Hold();
                Check(!blocks.CanHold && blocks.Held==held,"Réserve");
                blocks.Turn(0,-1);
                blocks.Drop();
                Check(blocks.CanHold,"Échange après la chute");
                for (int i=0;i<100 && !blocks.Over;i++) blocks.Drop();
                Check(blocks.Over,"Puits plein");
                break;
            case "maze":
                var maze = new Maze(rules,new Random(42));
                var before = maze.Remaining;
                maze.Turn(1,0);
                maze.Tick();
                Check(maze.Remaining+1==before && maze.Score==1,"Labyrinthe");
                for(int i=0;i<2000 && !maze.Over;i++)
                {
                    if(i%13==0) maze.Turn(0,-1);
                    if(i%17==0) maze.Turn(-1,0);
                    maze.Tick();
                }
                break;
            case "mines":
                foreach(int i in new[]{0,rules.Width-1,rules.Width*rules.Height/2,rules.Width*rules.Height-1})
                {
                    var board=new Mines(rules,new Random(i));
                    board.Click(i%rules.Width,i/rules.Width,true);
                    board.Click(i%rules.Width,i/rules.Width,false);
                    Check(board.Score==0,"Marque");
                    board.Click(i%rules.Width,i/rules.Width,true);
                    board.Click(i%rules.Width,i/rules.Width,false);
                    Check(board.Score>=4 && (!board.Over || board.Won),"Premier clic sûr");
                }
                break;
            case "merge":
                var (line,gain) = Merge.Slide([2,2,2,2]);
                Check(line.SequenceEqual([4,4,0,0]) && gain==8,"Fusion unique par coup");
                var fusion = (Merge)entry.Grid;
                fusion.Turn(1,0);
                if (!fusion.CanUndo) fusion.Turn(-1,0);
                fusion.Undo();
                Check(fusion.Score==0 && !fusion.CanUndo,"Retour arrière");
                break;
            case "blackjack":
                var hand = entry.Cards;
                static Card C(int n) => new(n,'♠');
                hand.Deal([C(1),C(10),C(13),C(7)]);
                Check(!hand.Playing && hand.Won==rules.Bet*3/2,"Blackjack naturel");
                hand.Deal([C(5),C(10),C(6),C(8),C(10)]);
                Check(hand.CanDouble && hand.Dealer[1].Hidden,"Distribution");
                hand.DoubleDown();
                Check(hand.Won==2*rules.Bet && !hand.Playing && !hand.Dealer[1].Hidden,"Doubler");
                hand.Deal([C(10),C(10),C(10),C(10)]);
                hand.Stand();
                Check(hand.Won==0,"Égalité");
                break;
            case "roulette":
                var table=entry.Table;
                var cells=(from y in Enumerable.Range(0,5) from x in Enumerable.Range(0,14) select Roulette.Cell(x,y)).Distinct().ToList();
                Check(cells.Count==49 && cells.All(b=>b.Valid),"Tapis complet");
                foreach(var bet in cells)
                {
                    int count=Enumerable.Range(0,37).Count(n=>table.Wins(bet,n));
                    Check(count*(bet.Odds+1)==36 && table.Wins(bet,0)==(bet==new Wager(BetKind.Number,0)),"Chances et zéro");
                }
                var junctions=Roulette.Junctions().ToArray();
                Check(junctions.Select(j=>j.Bet).Distinct().Count()==82,"60 chevaux et 22 carrés");
                foreach (var (bet,x,y,w,h) in junctions)
                {
                    var covered=from dx in Enumerable.Range(0,w) from dy in Enumerable.Range(0,h)
                                select Roulette.Cell(x+dx,y+dy).Value;
                    Check(bet.Valid && bet.Odds==(w*h==2 ? 17 : 8) &&
                        covered.Order().SequenceEqual(Enumerable.Range(0,37).Where(n=>table.Wins(bet,n))),"Jonction du tapis");
                }
                Check(!table.Place(new(BetKind.Split,3,4)) && !table.Place(new(BetKind.Split,0,4))
                    && !table.Place(new(BetKind.Corner,33)) && !table.Place(new(BetKind.Corner,3)),"Cases non voisines");
                Check(!table.Spin(new Random()),"Pas de tour à vide");
                for(int n=0;n<37;n++)
                {
                    table.Place(new(BetKind.Number,n));
                    int prev=table.Balance;
                    Check(table.Spin(new Pocket(Array.IndexOf(rules.Wheel,n))) && table.Result==n
                        && table.Balance==prev+35 && table.Gain==35,"Paiement d’un numéro");
                }
                table.SelectChip(5);
                table.Place(new(BetKind.Black));
                Check(table.Spin(new Pocket(Array.IndexOf(rules.Wheel,0))) && table.Gain==-5,"Zéro perdant sur noir");
                table.Spinning=true;
                Check(!table.Spin(new Random()),"Blocage du double lancer");
                break;
            case "sudoku":
                var puzzle=entry.Sudoku;
                for(int level=0;level<puzzle.Count;level++)
                {
                    puzzle.Start(level);
                    puzzle.Selected = Enumerable.Range(0,81).First(puzzle.Fixed);
                    Check(!puzzle.Set('0'),"Indices immuables");
                    int empty = puzzle.Clues.IndexOf('0',StringComparison.Ordinal);
                    puzzle.Selected = empty;
                    Check(puzzle.Hint() && puzzle.Undo() && puzzle.Cells[empty]=='0',"Indice réversible");
                    for(int i=0;i<81;i++) if(!puzzle.Fixed(i))
                    {
                        puzzle.Selected=i;
                        Check(puzzle.Set(puzzle.Answer[i]),"Saisie");
                    }
                    Check(puzzle.Complete && !Enumerable.Range(0,81).Any(puzzle.Conflict), "Grille complète");
                }
                break;
            default: throw new InvalidDataException();
        }
    }

    sealed class Pocket(int index) : Random
    {
        public override int Next(int maxValue) => index;
    }

    // Vérification facultative de tous les niveaux du dépôt séparé avec le moteur de production.
    static async Task VerifyCatalog(string source, string root)
    {
        var path = Path.Combine(root, "external");
        var store = new GameStore(path, (file, token) => File.ReadAllBytesAsync(Path.Combine(source, file), token));
        var solutions = JsonSerializer.Deserialize<Dictionary<string, int[][]>>(
            await File.ReadAllBytesAsync(Path.Combine(source, "tests", "solutions.json")));
        var offers = await store.Offers(true, default);
        foreach (var item in offers)
        {
            var key = $"{item.Id}-{item.Version}";
            Check(await store.Cover(item, default) != null && !store.LocalIds().Any(), key);
            var offline = new GameStore(path, (_,_) => throw new IOException("Hors ligne"));
            Check(await offline.Cover(item, default) != null, "Vignette en cache");
            await store.Install(item, default);
            var pack=(await offline.Open(item.Id, default)).Pack;
            if (pack.Format == 2)
            {
                CheckArcade(item,pack);
                store.Remove(item.Id);
                continue;
            }
            var board = new Puzzle(pack);
            var paths = solutions[key];
            Check(paths.Length == board.Pack.Levels.Length, key);
            for (int level = 0; level < paths.Length; level++)
            {
                board.Start(level);
                foreach (int cell in paths[level]) Check(board.Play(cell), $"{key} · {level + 1} · {cell}");
                Check(board.Won, key);
            }
            store.Remove(item.Id);
        }
    }
}
