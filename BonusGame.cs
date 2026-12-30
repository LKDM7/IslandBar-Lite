namespace IslandBar;

// Même progression, que les grilles soient intégrées ou installées depuis le catalogue.
internal class BonusGame
{
    internal string Id { get; }
    internal int Version { get; }
    internal Roulette Table { get; }
    internal Sudoku Sudoku { get; }
    internal string Slot(int level) => $"{Id}.{Version}.{level}";

    internal BonusGame(string id, int version, string[] levels, ArcadeRules rules, Settings settings)
    {
        Id = id;
        Version = version;
        if (rules?.Kind == "roulette") Table = new Roulette(rules);
        if (rules?.Kind != "sudoku") return;
        Sudoku = new Sudoku(levels, rules.Answers);
        int level = Math.Clamp(settings.LiteLevels.GetValueOrDefault(id), 0, levels.Length - 1);
        Sudoku.Start(level, settings.LiteGrids.GetValueOrDefault(Slot(level)));
    }
}

internal enum BetKind { Number, Split, Corner, Red, Black, Even, Odd, Low, High, Dozen, Column }

internal readonly record struct Wager(BetKind Kind, int Value = 0, int Other = 0)
{
    internal int Odds => Kind switch
    {
        BetKind.Number => 35, BetKind.Split => 17, BetKind.Corner => 8,
        BetKind.Dozen or BetKind.Column => 2, _ => 1
    };
    internal bool Valid => (Kind == BetKind.Split || Other == 0) && Kind switch
    {
        BetKind.Split => Value == 0 ? Other is >= 1 and <= 3 :
            Value is >= 1 and < 36 && Other <= 36 && (Other == Value+3 || Value%3 != 0 && Other == Value+1),
        BetKind.Corner => Value is >= 1 and <= 32 && Value%3 != 0,
        BetKind.Number => Value is >= 0 and <= 36,
        BetKind.Dozen or BetKind.Column => Value is >= 1 and <= 3,
        _ => Enum.IsDefined(Kind) && Value == 0
    };
}

internal sealed class Roulette(ArcadeRules rules)
{
    internal ArcadeRules Rules { get; } = rules;
    internal int Stake { get; private set; } = rules.Bets[0];
    internal int Balance { get; private set; } = rules.Bank;
    internal int Result { get; private set; } = -1;
    internal int Gain { get; private set; }
    internal bool Refilled { get; private set; }
    internal bool Spinning { get; set; }
    internal int Index => Math.Max(0, Array.IndexOf(Rules.Wheel, Result));
    internal bool Red(int n) => Rules.Reds.Contains(n);
    internal int Rotation { get; private set; }
    internal (int X,int Y)? Cursor { get; set; }
    static readonly BetKind[] Simple=[BetKind.Low,BetKind.Even,BetKind.Red,BetKind.Black,BetKind.Odd,BetKind.High];
    internal static Wager Cell(int x,int y) => y switch
    {
        4 => new(Simple[Math.Clamp(x-1,0,11)/2]),
        3 => new(BetKind.Dozen, Math.Clamp(x-1,0,11)/4+1),
        _ when x == 0 => new(BetKind.Number,0),
        _ when x == 13 => new(BetKind.Column,3-y),
        _ => new(BetKind.Number,3*x-y)
    };
    // Les coordonnées indiquent les cases dont on partage le bord ou le coin.
    internal static IEnumerable<(Wager Bet,int X,int Y,int Width,int Height)> Junctions()
    {
        for (int y=0;y<3;y++)
        {
            yield return (new(BetKind.Split,0,3-y),0,y,2,1);
            for (int x=1;x<=12;x++)
            {
                int n=Cell(x,y).Value;
                if (x<12) yield return (new(BetKind.Split,n,n+3),x,y,2,1);
                if (y<2) yield return (new(BetKind.Split,n-1,n),x,y,1,2);
                if (x<12 && y<2) yield return (new(BetKind.Corner,n-1),x,y,2,2);
            }
        }
    }

    internal Wager FocusBet => Cursor is { } pos ? Cell(pos.X,pos.Y) : new(BetKind.Red);
    internal void Navigate(int dx, int dy)
    {
        var (x,y) = Cursor ?? (5,4);
        if (dy!=0)
        {
            // Le zéro occupe les trois rangées de numéros.
            y = x==0 ? (dy>0 ? 3 : 4) : (y+dy+5)%5;
            if (y>=3) x=Math.Clamp(x,1,12);
        }
        else if (y<3) x=(x+dx+14)%14;
        else x=1+(x-1+dx*(y==3 ? 4 : 2)+12)%12;
        Cursor=(x,y);
    }

    readonly List<(Wager Bet, int Value)> bets = [];
    (Wager Bet, int Value)[] previous = [];
    readonly List<int> history = [];
    internal IEnumerable<int> History => history.Skip(Spinning ? 1 : 0).Take(5);
    internal int Total { get; private set; }
    internal int LastTotal { get; private set; }
    internal int Left => Balance - Total;
    internal bool CanRepeat => !Spinning && Total == 0 && LastTotal > 0 && LastTotal <= Balance;
    internal Dictionary<Wager,(int Total,int Top)> Markers() => (Spinning ? previous.AsEnumerable() : bets)
        .GroupBy(b => b.Bet).ToDictionary(g => g.Key, g => (g.Sum(b => b.Value),g.Last().Value));

    internal bool Wins(Wager bet, int n) => bet.Kind switch
    {
        BetKind.Number => n == bet.Value,
        BetKind.Split => n == bet.Value || n == bet.Other,
        BetKind.Corner => n-bet.Value is 0 or 1 or 3 or 4,
        _ when n == 0 => false,
        BetKind.Red => Red(n),
        BetKind.Black => !Red(n),
        BetKind.Even => n % 2 == 0,
        BetKind.Odd => n % 2 != 0,
        BetKind.Low => n <= 18,
        BetKind.High => n >= 19,
        BetKind.Dozen => (n-1)/12+1 == bet.Value,
        BetKind.Column => (n-1)%3+1 == bet.Value,
        _ => false
    };

    internal void SelectChip(int value)
    {
        if (!Spinning && value <= Left && Rules.Bets.Contains(value)) Stake = value;
    }

    internal bool Place(Wager bet)
    {
        if (Spinning || !bet.Valid || Stake > Left) return false;
        bets.Add((bet, Stake));
        Total += Stake;
        return true;
    }

    internal void Undo(Wager? bet = null)
    {
        if (Spinning) return;
        int i = bet == null ? bets.Count-1 : bets.FindLastIndex(b => b.Bet == bet);
        if (i < 0) return;
        Total -= bets[i].Value;
        bets.RemoveAt(i);
    }

    internal void Clear()
    {
        if (Spinning) return;
        bets.Clear();
        Total = 0;
    }

    internal void Repeat()
    {
        if (!CanRepeat) return;
        bets.AddRange(previous);
        Total = LastTotal;
    }

    internal bool Spin(Random random)
    {
        if (Spinning || Total == 0 || Total > Balance) return false;
        Result = Rules.Wheel[random.Next(Rules.Wheel.Length)];
        // Le tirage décide seul du gain. La position d'arrêt ne sert qu'au dessin.
        Rotation = (Rotation + 185 + Random.Shared.Next(160)) % 360;
        long change = bets.Sum(b => (long)b.Value * (Wins(b.Bet,Result) ? b.Bet.Odds : -1));
        Gain = (int)Math.Min(change, int.MaxValue - Balance);
        Balance += Gain;
        Refilled = Balance == 0;
        if (Refilled) Balance = Rules.Bank;
        previous = bets.ToArray();
        LastTotal = Total;
        history.Insert(0, Result);
        if (history.Count > 6) history.RemoveAt(6);
        Clear();
        Cursor = null;
        if (Stake > Balance) Stake = Rules.Bets[0];
        return true;
    }
}

internal sealed class Sudoku(string[] levels, string[] answers)
{
    readonly Stack<(int Cell, char Previous)> undo = [];
    internal int Level { get; private set; }
    internal int Selected { get; set; }
    internal bool Choosing { get; set; }
    internal int Highlight { get; set; }
    internal int Count => levels.Length;
    internal string Clues => levels[Level];
    internal string Answer => answers[Level];
    internal char[] Cells { get; private set; }
    internal bool Solved(int index, string saved) => saved == answers[index];
    internal bool Complete => Cells.AsSpan().SequenceEqual(Answer);
    internal bool InProgress => !Complete && !Cells.AsSpan().SequenceEqual(Clues);
    internal bool CanUndo => undo.Count != 0;
    internal bool Fixed(int i) => Clues[i] != '0';
    internal static bool Related(int i, int j) => i/9 == j/9 || i%9 == j%9 || i/27 == j/27 && i%9/3 == j%9/3;
    internal bool Conflict(int i)
    {
        if (Cells[i] == '0') return false;
        for (int j=0; j<81; j++)
            if (i != j && Cells[j] == Cells[i] && Related(i,j)) return true;
        return false;
    }

    internal void Start(int level, string saved = null)
    {
        Level = level;
        undo.Clear();
        bool valid = saved is { Length: 81 } && saved.All(char.IsAsciiDigit)
            && Enumerable.Range(0,81).All(i => !Fixed(i) || saved[i] == Clues[i]);
        Cells = (valid ? saved : Clues).ToCharArray();
        Selected = Array.IndexOf(Cells,'0');
        if (Selected == -1) Selected = Clues.IndexOf('0',StringComparison.Ordinal);
    }

    internal bool Set(char digit)
    {
        if (Complete || digit is < '0' or > '9' || Fixed(Selected) || Cells[Selected] == digit) return false;
        undo.Push((Selected,Cells[Selected]));
        Cells[Selected] = digit;
        return true;
    }

    internal bool Hint()
    {
        if (Complete) return false;
        if (Cells[Selected] == Answer[Selected])
            Selected = Enumerable.Range(0,81).First(i => Cells[i] != Answer[i]);
        return Set(Answer[Selected]);
    }

    internal bool Undo()
    {
        if (Complete || !undo.TryPop(out var previous)) return false;
        Selected = previous.Cell;
        Cells[Selected] = previous.Previous;
        return true;
    }
}
