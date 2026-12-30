namespace IslandBar;

// Simulation native. Les dimensions, les formes et les règles viennent du jeu installé.
abstract class GridGame
{
    public const int Empty = 0, Dot = 1, Wall = 2, White = 3, Green = 4, Red = 5, Blue = 6, Dark = 12, Covered = 13;

    public abstract int Columns { get; }
    public abstract int Rows { get; }
    public int Score { get; protected set; }
    public bool Over { get; protected set; }
    public bool Won { get; protected set; } // finie parce que gagnée : le démineur
    public virtual string Summary => $"Score {Score}"; // sous le plateau : le score, les vies, les mines
    public virtual bool Timed => true; // faux : rien ne bouge tout seul, pas de pause ni de minuteur
    public virtual TimeSpan Pace => TimeSpan.Zero; // délai avant le pas suivant : il raccourcit avec le score
    public abstract int Cell(int x, int y);
    public virtual string Label(int x, int y) => null;
    public virtual int Ink(int x, int y) => White; // la couleur du Label
    public virtual void Turn(int dx, int dy) { }
    public virtual void Click(int x, int y, bool right) { }
    public virtual void Tick() { }
}

// Serpent : il grandit à chaque bouchée ; un mur ou sa propre queue l'arrête.
sealed class Snake : GridGame
{
    readonly Random random;
    readonly LinkedList<(int X, int Y)> body = new(); // la tête en premier
    (int X, int Y) heading = (1, 0), food;
    readonly Queue<(int X,int Y)> turns = new(2);
    internal (int X,int Y) Heading => heading;
    internal (int X,int Y) Tail => body.Last.Value;
    internal IEnumerable<(int X,int Y)> Body => body;
    internal (int X,int Y) Food => food;

    readonly ArcadeRules rules;
    public Snake(ArcadeRules rules, Random random = null)
    {
        this.random = random ?? Random.Shared;
        this.rules = rules;
        for (int i = 0; i < rules.Length; i++) body.AddFirst((Math.Max(0, Columns / 3 - rules.Length + 1) + i, Rows / 2));
        PlaceFood();
    }

    public override int Columns => rules.Width;
    public override int Rows => rules.Height;
    public override TimeSpan Pace => rules.Delay(Score);

    public override int Cell(int x, int y) =>
        (x, y) == body.First.Value ? White : body.Contains((x, y)) ? Green : (x, y) == food ? Red : Empty;

    // Pas de demi-tour : il se mordrait aussitôt.
    public override void Turn(int dx, int dy)
    {
        var last=turns.Count==0 ? heading : turns.Last();
        if(turns.Count<2 && dx*last.X+dy*last.Y==0 && Math.Abs(dx)+Math.Abs(dy)==1)
            turns.Enqueue((dx,dy));
    }

    public override void Tick()
    {
        if (Over) return;
        if(turns.TryDequeue(out var turn)) heading=turn;
        var head = (X: body.First.Value.X + heading.X, Y: body.First.Value.Y + heading.Y);
        var grows = head == food;
        if (head.X < 0 || head.Y < 0 || head.X >= Columns || head.Y >= Rows ||
            (grows || head!=body.Last.Value) && body.Contains(head))
        {
            Over = true;
            return;
        }
        if (!grows) body.RemoveLast();
        body.AddFirst(head);
        if (!grows) return;
        Score++;
        PlaceFood();
    }

    void PlaceFood()
    {
        var free = (from y in Enumerable.Range(0, Rows) from x in Enumerable.Range(0, Columns) where !body.Contains((x, y)) select (x, y)).ToList();
        if (free.Count == 0) Over = Won = true; // grille pleine : plus rien à manger
        else food = free[random.Next(free.Count)];
    }
}

// Blocs : des pièces de trois ou quatre cases tombent dans un puits ; une ligne pleine disparaît.
sealed class Blocks : GridGame
{
    readonly ArcadeRules rules;
    readonly int Wide, High;
    readonly (int X, int Y)[][] Shapes;
    readonly Random random;
    readonly int[,] well;
    (int X, int Y)[] piece;
    (int X, int Y) at;
    int kind, lines;
    internal int Lines => lines;
    internal int Next { get; private set; }
    internal int Held { get; private set; } = -1;
    internal bool CanHold { get; private set; }
    internal ReadOnlySpan<(int X,int Y)> Shape(int index) => Shapes[index];
    internal int LandingY
    {
        get
        {
            int y=at.Y;
            while(Fits(piece,(at.X,y+1))) y++;
            return y;
        }
    }
    internal int Column => at.X;
    internal ReadOnlySpan<(int X,int Y)> Active => piece;
    internal int Color => kind+White;

    public Blocks(ArcadeRules rules, Random random = null)
    {
        this.rules = rules;
        Wide = rules.Width;
        High = rules.Height;
        well = new int[Wide,High];
        Shapes = rules.Pieces.Select(ArcadeRules.Piece).ToArray();
        this.random = random ?? Random.Shared;
        Next=this.random.Next(Shapes.Length);
        Spawn();
    }

    public override int Columns => Wide;
    public override int Rows => High;
    public override TimeSpan Pace => rules.Delay(lines);

    // Une couleur par forme : les rangs 3 à 11 de la palette.
    public override int Cell(int x, int y)
    {
        foreach(var c in piece) if(at.X+c.X==x && at.Y+c.Y==y) return Color;
        return well[x,y];
    }

    // Au-dessus du puits (une pièce tournée tout en haut), rien ne gêne.
    bool Fits((int X, int Y)[] cells, (int X, int Y) origin) => cells.All(c =>
        origin.X + c.X >= 0 && origin.X + c.X < Wide && origin.Y + c.Y < High && (origin.Y + c.Y < 0 || well[origin.X + c.X, origin.Y + c.Y] == 0));

    // ← → déplacent, ↑ tourne d'un quart de tour, ↓ fait descendre d'une case.
    public override void Turn(int dx, int dy)
    {
        if (Over) return;
        if (dy > 0) Tick();
        else if (dy == 0)
        {
            if (Fits(piece, (at.X + dx, at.Y))) at.X += dx;
        }
        else if (piece.Length != 4 || piece.Max(c=>c.X)-piece.Min(c=>c.X) != 1 || piece.Max(c=>c.Y)-piece.Min(c=>c.Y) != 1)
        {
            var turned=piece.Select(c=>(-c.Y,c.X)).ToArray();
            foreach(int shift in new[]{0,-1,1,-2,2})
                if(Fits(turned,(at.X+shift,at.Y))) { piece=turned; at.X+=shift; break; }
        }
    }

    internal void Drop()
    {
        if(Over) return;
        at.Y=LandingY;
        Tick();
    }

    internal void Hold()
    {
        if(!CanHold || Over) return;
        int previous=Held;
        Held=kind;
        Spawn(previous);
        CanHold=false;
    }

    public override void Tick()
    {
        if (Over) return;
        if (Fits(piece, (at.X, at.Y + 1)))
        {
            at.Y++;
            return;
        }
        if (piece.Any(c => at.Y + c.Y < 0)) // posée en dépassant du puits
        {
            Over = true;
            return;
        }
        foreach (var c in piece) well[at.X + c.X, at.Y + c.Y] = kind + White;
        Clear();
        Spawn();
    }

    void Clear()
    {
        var cleared = 0;
        for (var y = High - 1; y >= 0; y--)
        {
            if (Enumerable.Range(0, Wide).Any(x => well[x, y] == 0)) continue;
            for (var row = y; row >= 0; row--)
                for (var x = 0; x < Wide; x++) well[x, row] = row == 0 ? 0 : well[x, row - 1];
            cleared++;
            y++; // la ligne descendue à cette place est à regarder aussi
        }
        lines += cleared;
        Score += cleared * cleared * 10; // deux lignes d'un coup en valent quatre
    }

    void Spawn(int stored=-1)
    {
        kind=stored<0 ? Next : stored;
        if(stored<0) Next=random.Next(Shapes.Length);
        CanHold=true;
        (piece, at) = (Shapes[kind], (Wide / 2 - 1, 0));
        Over = !Fits(piece, at); // puits plein
    }
}

// Labyrinthe : ramasser toutes les pastilles sans se faire rattraper par les trois poursuivants.
sealed class Maze : GridGame
{
    readonly ArcadeRules rules;
    string[] Plan => rules.Map;
    static readonly (int X, int Y)[] Ways = [(1,0), (-1,0), (0,1), (0,-1)];
    readonly (int X, int Y)[] Dens;
    readonly (int X, int Y) Home;
    readonly Random random;
    readonly HashSet<(int X, int Y)> dots = [];
    (int X, int Y) player, heading, wanted;
    (int X, int Y)[] chasers, chaserWays;
    int lives, level = 1, steps;
    internal int Level => level;
    internal int Remaining => dots.Count;
    internal int Shield { get; private set; }
    internal bool Crystal(int x,int y) => Plan[y][x] == '*' && dots.Contains((x,y));

    public Maze(ArcadeRules rules, Random random = null)
    {
        this.rules=rules;
        lives=rules.Lives;
        var positions=from y in Enumerable.Range(0,Rows) from x in Enumerable.Range(0,Columns) select (x,y);
        Home = positions.Single(p=>Plan[p.y][p.x]=='@');
        Dens = positions.Where(p=>Plan[p.y][p.x]=='X').ToArray();
        this.random = random ?? Random.Shared;
        Fill();
        Place();
    }

    public override int Columns => Plan[0].Length;
    public override int Rows => Plan.Length;
    public override TimeSpan Pace => rules.Delay(level);
    public override string Summary => $"{base.Summary}  {new string('♥', lives)}";

    bool Open(int x, int y) => Plan[y][x] != '#'; // le mur d'enceinte garde x et y dans le plan

    public override int Cell(int x, int y) =>
        !Open(x, y) ? Wall : (x, y) == player ? White : chasers.Contains((x, y)) ? Red : dots.Contains((x, y)) ? Dot : Empty;

    void Fill()
    {
        for (var y = 0; y < Rows; y++)
            for (var x = 0; x < Columns; x++)
                if (Open(x, y)) dots.Add((x, y));
        dots.Remove(Home);
    }

    void Place()
    {
        Shield=0;
        player = Home;
        heading = wanted = (0, 0);
        chasers = [.. Dens];
        chaserWays = new (int X, int Y)[Dens.Length];
    }

    // Gardé jusqu'au prochain croisement : on peut tourner un peu avant d'y être.
    public override void Turn(int dx, int dy) => wanted = (dx, dy);

    public override void Tick()
    {
        if (Over) return;
        if (Open(player.X + wanted.X, player.Y + wanted.Y)) heading = wanted;
        if (Open(player.X + heading.X, player.Y + heading.Y)) player = (player.X + heading.X, player.Y + heading.Y);
        if(Shield>0) Shield--;
        if(Crystal(player.X,player.Y)) Shield=rules.Shield;
        if (dots.Remove(player)) Score++;
        if (Caught()) return;
        if (++steps % 3 != 0) // un pas de retard sur trois : à trois contre un, il faut pouvoir les semer
            for (var i = 0; i < chasers.Length; i++) Chase(i);
        if (Caught() || dots.Count > 0) return;
        level++; // tout ramassé : on recommence, plus vite
        Fill();
        Place();
    }

    bool Caught()
    {
        if (Shield>0 || !chasers.Contains(player)) return false;
        if (--lives == 0) Over = true;
        else Place();
        return true;
    }

    // Vers le joueur trois fois sur quatre, au hasard sinon ; jamais de demi-tour, sauf au fond d'une impasse.
    void Chase(int i)
    {
        var (from, back) = (chasers[i], (-chaserWays[i].X, -chaserWays[i].Y));
        var ways = Ways.Where(w => w != back && Open(from.X + w.X, from.Y + w.Y)).ToList();
        if (ways.Count == 0) ways = [back];
        var way = random.Next(4) == 0 ? ways[random.Next(ways.Count)]
            : ways.MinBy(w => Math.Abs(from.X + w.X - player.X) + Math.Abs(from.Y + w.Y - player.Y));
        (chasers[i], chaserWays[i]) = ((from.X + way.X, from.Y + way.Y), way);
    }
}

// Démineur : ouvrir toutes les cases sans mine. Un chiffre compte les mines autour ; clic droit pour planter un drapeau.
sealed class Mines : GridGame
{
    readonly int Wide, High, Count;
    static readonly int[] Inks = [Blue, Green, Red, 8, 11, 9, 10, 7]; // la couleur d'un chiffre, de 1 à 8

    readonly Random random;
    readonly bool[,] mine, open, flag;
    bool laid;
    int opened, flags;

    public Mines(ArcadeRules rules, Random random = null)
    {
        this.random = random ?? Random.Shared;
        Wide=rules.Width;
        High=rules.Height;
        Count=rules.Mines;
        mine=new bool[Wide,High];
        open=new bool[Wide,High];
        flag=new bool[Wide,High];
    }

    public override int Columns => Wide;
    public override int Rows => High;
    public override bool Timed => false;
    internal int SafeCells=>Wide*High-Count;
    public override string Summary => $"Mines {Count - flags}";

    IEnumerable<(int X, int Y)> Around(int x, int y) =>
        from dy in new[] { -1, 0, 1 } from dx in new[] { -1, 0, 1 }
        where (dx, dy) != (0, 0) && x+dx >= 0 && x+dx < Wide && y+dy >= 0 && y+dy < High
        select (x + dx, y + dy);

    int Near(int x, int y) => Around(x, y).Count(c => mine[c.X, c.Y]);

    // Fermée : une tuile. Ouverte : le fond, où se lit le chiffre. À la fin, les mines se montrent : vertes si on a gagné.
    public override int Cell(int x, int y) => open[x, y] ? Empty : Over && mine[x, y] ? (Won ? Green : Red) : Covered;

    public override string Label(int x, int y) =>
        open[x, y] ? (Near(x, y) is > 0 and var near ? near.ToString(System.Globalization.CultureInfo.CurrentCulture) : null) : flag[x, y] && !(Over && mine[x, y]) ? "⚑" : null;

    public override int Ink(int x, int y) => open[x, y] ? Inks[Near(x, y) - 1] : Red;

    public override void Click(int x, int y, bool right)
    {
        if (Over || x<0 || y<0 || x>=Wide || y>=High) return;
        if(open[x,y])
        {
            if(right || Near(x,y)==0 || Around(x,y).Count(c=>flag[c.X,c.Y])!=Near(x,y)) return;
            foreach(var c in Around(x,y))
                if(!open[c.X,c.Y] && !flag[c.X,c.Y]) Click(c.X,c.Y,false);
            return;
        }
        if (right)
        {
            if(!flag[x,y] && flags==Count) return;
            flag[x, y] ^= true;
            flags += flag[x, y] ? 1 : -1;
            return;
        }
        if (flag[x, y]) return; // un drapeau protège du clic de trop
        if (!laid) Lay(x, y);
        if (mine[x, y])
        {
            Over = true;
            return;
        }
        // Une case sans mine autour ouvre ses voisines, de proche en proche.
        var todo = new Stack<(int X, int Y)>([(x, y)]);
        while (todo.TryPop(out var cell))
        {
            if (open[cell.X, cell.Y] || flag[cell.X, cell.Y]) continue;
            open[cell.X, cell.Y] = true;
            opened++;
            if (Near(cell.X, cell.Y) == 0)
                foreach (var next in Around(cell.X, cell.Y)) todo.Push(next);
        }
        Score = opened;
        Over = Won = opened == SafeCells;
    }

    // Les mines ne sont posées qu'au premier clic, hors de sa case et de ses voisines : on ne saute jamais d'entrée.
    void Lay(int safeX, int safeY)
    {
        laid = true;
        var free = (from y in Enumerable.Range(0, High) from x in Enumerable.Range(0, Wide)
                    where Math.Abs(x - safeX) > 1 || Math.Abs(y - safeY) > 1 select (X: x, Y: y)).ToList();
        for (var i = 0; i < Count; i++)
        {
            var at = random.Next(free.Count);
            mine[free[at].X, free[at].Y] = true;
            free.RemoveAt(at);
        }
    }
}

// Fusion : les flèches font glisser toutes les tuiles ; deux tuiles égales qui se rencontrent n'en font qu'une, du double.
sealed class Merge : GridGame
{
    readonly int Side, rareChance;

    readonly Random random;
    int[,] tiles;
    int[,] previous;
    int previousScore;
    internal bool CanUndo => previous!=null && !Over;
    internal int NumberAt(int x, int y) => tiles[x,y];
    internal int Largest => tiles.Cast<int>().Max();
    internal void Undo()
    {
        if(!CanUndo) return;
        tiles=previous;
        Score=previousScore;
        previous=null;
    }

    public Merge(ArcadeRules rules, Random random = null)
    {
        this.random = random ?? Random.Shared;
        Side=rules.Width;
        tiles=new int[Side,Side];
        rareChance=rules.RareChance;
        for(int i=0;i<rules.Initial;i++) Add();
    }

    public override int Columns => Side;
    public override int Rows => Side;
    public override bool Timed => false;

    // Une couleur par valeur, en boucle sur les six teintes claires de la palette ; le chiffre s'y lit en sombre.
    public override int Cell(int x, int y) => tiles[x, y] == 0 ? Empty : Blue + (int.Log2(tiles[x, y]) - 1) % 6;
    public override string Label(int x, int y) => tiles[x, y] == 0 ? null : tiles[x, y].ToString(System.Globalization.CultureInfo.CurrentCulture);
    public override int Ink(int x, int y) => Dark;

    // Une rangée poussée vers son début : les vides sautent, deux égales voisines fusionnent une seule fois par coup.
    internal static (int[] Line, int Gained) Slide(int[] line)
    {
        var (slid, gained) = (new List<int>(), 0);
        var values = line.Where(value => value != 0).ToList();
        for (var i = 0; i < values.Count; i++)
        {
            var merged = i + 1 < values.Count && values[i] == values[i + 1];
            slid.Add(merged ? values[i++] * 2 : values[i]);
            if (merged) gained += slid[^1];
        }
        return ([.. slid, .. new int[line.Length - slid.Count]], gained);
    }

    public override void Turn(int dx, int dy)
    {
        if (Over) return;
        var saved=(int[,])tiles.Clone();
        int oldScore=Score;
        var moved = false;
        for (var row = 0; row < Side; row++)
        {
            // Les quatre cases de la rangée, en partant du bord vers lequel on pousse.
            var cells = Enumerable.Range(0, Side).Select(k => dx != 0 ? (X: dx > 0 ? Side - 1 - k : k, Y: row) : (X: row, Y: dy > 0 ? Side - 1 - k : k)).ToArray();
            var before = cells.Select(c => tiles[c.X, c.Y]).ToArray();
            var (after, gained) = Slide(before);
            for (var k = 0; k < Side; k++) tiles[cells[k].X, cells[k].Y] = after[k];
            moved |= !before.SequenceEqual(after);
            Score += gained;
        }
        if (!moved) return; // rien n'a bougé : le coup ne compte pas, aucune tuile n'arrive
        previous=saved;
        previousScore=oldScore;
        Add();
        Over = !Movable();
    }

    bool Movable()
    {
        for (var y = 0; y < Side; y++)
            for (var x = 0; x < Side; x++)
                if (tiles[x, y] == 0 || x + 1 < Side && tiles[x, y] == tiles[x + 1, y] || y + 1 < Side && tiles[x, y] == tiles[x, y + 1]) return true;
        return false;
    }

    // Une tuile de 2 (neuf fois sur dix) ou de 4 dans une case vide.
    void Add()
    {
        var free = (from y in Enumerable.Range(0, Side) from x in Enumerable.Range(0, Side) where tiles[x, y] == 0 select (X: x, Y: y)).ToList();
        var at = free[random.Next(free.Count)];
        tiles[at.X, at.Y] = random.Next(rareChance) == 0 ? 4 : 2;
    }
}

// Une carte du blackjack. Rank : 1 (as) à 13 (roi). Hidden : la seconde carte du croupier, face cachée tant qu'on joue.
internal sealed record Card(int Rank, char Suit, bool Hidden = false)
{
    public string Face => Rank switch { 1 => "A", 11 => Strings.T("V","J"), 12 => Strings.T("D","Q"), 13 => Strings.T("R","K"), _ => Rank.ToString(System.Globalization.CultureInfo.CurrentCulture) };
    public string Text => Face + Suit;
    public bool Red => Suit is '♥' or '♦';
}

// Jetons de démonstration propres à chaque table, conservés seulement en mémoire.
sealed class Blackjack(ArcadeRules rules, Random random = null)
{
    public int Bet => rules.Bet;
    public int Purse => rules.Bank;
    readonly Random random = random ?? Random.Shared;
    Stack<Card> deck;

    public List<Card> Player { get; } = [];
    public List<Card> Dealer { get; } = [];
    public int Chips { get; private set; } = rules.Bank;
    public bool Playing { get; private set; }
    public int Won { get; private set; }
    public int Stake { get; private set; } = rules.Bet;
    public bool CanDouble => Playing && Player.Count==2 && Chips>=Bet;

    // Les figures valent 10 ; un as vaut 11 tant que la main ne dépasse pas 21, sinon 1.
    public static int Value(IEnumerable<Card> cards)
    {
        var hand = cards.ToList();
        var total = hand.Sum(c => Math.Min(c.Rank, 10));
        return hand.Any(c => c.Rank == 1) && total + 10 <= 21 ? total + 10 : total;
    }

    static bool Natural(List<Card> hand) => hand.Count == 2 && Value(hand) == 21;

    // stacked : un paquet préparé, la première carte tirée en premier (autotest). Sinon 52 cartes battues à chaque donne.
    public void Deal(IEnumerable<Card> stacked = null)
    {
        if (Playing) return;
        if (Chips < Bet) Chips = Purse;
        Stake=Bet;
        Chips -= Stake;
        var cards = stacked?.ToArray() ?? Enumerable.Range(0, 52).Select(i => new Card(i % 13 + 1, "♠♥♦♣"[i / 13])).ToArray();
        if (stacked == null) random.Shuffle(cards);
        deck = new(Enumerable.Reverse(cards)); // une pile : la dernière posée sort la première
        Player.Clear();
        Dealer.Clear();
        Player.Add(deck.Pop());
        Dealer.Add(deck.Pop());
        Player.Add(deck.Pop());
        Dealer.Add(deck.Pop() with { Hidden = true });
        Playing = true;
        if (Natural(Player) || Natural(Dealer)) Settle();
    }

    public void DoubleDown()
    {
        if(!CanDouble) return;
        Chips-=Bet;
        Stake+=Bet;
        Hit();
        if(Playing) Stand();
    }

    public void Hit()
    {
        if (!Playing) return;
        Player.Add(deck.Pop());
        if (Value(Player) > 21) Settle(); // sauté : le croupier n'a pas à tirer
        else if (Value(Player) == 21) Stand();
    }

    public void Stand()
    {
        if (!Playing) return;
        if (!Natural(Player))
            while (Value(Dealer) < rules.Stand) Dealer.Add(deck.Pop());
        Settle();
    }

    void Settle()
    {
        Dealer[1] = Dealer[1] with { Hidden = false };
        Playing = false;
        var (mine, theirs) = (Value(Player), Value(Dealer));
        Won = mine > 21 ? -Stake
            : Natural(Player) != Natural(Dealer) ? (Natural(Player) ? Bet * 3 / 2 : -Bet) // un blackjack bat un 21 en trois cartes
            : theirs > 21 || mine > theirs ? Stake
            : mine == theirs ? 0 : -Stake;
        Chips += Stake + Won;
    }
}
