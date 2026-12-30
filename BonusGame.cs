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

internal enum BetKind { Red, Black, Even, Odd, Number }

internal sealed class Roulette(ArcadeRules rules)
{
    internal ArcadeRules Rules { get; } = rules;
    internal BetKind Bet { get; set; } = BetKind.Red;
    internal int Selected { get; set; }
    internal int Stake { get; set; } = rules.Bets[0];
    internal int Balance { get; private set; } = rules.Bank;
    internal int Result { get; private set; } = -1;
    internal int Gain { get; private set; }
    internal bool Choosing { get; set; }
    internal bool Spinning { get; set; }
    internal int Index => Math.Max(0, Array.IndexOf(Rules.Wheel, Result));
    internal bool Red(int n) => Rules.Reds.Contains(n);
    internal bool Wins(int n) => Bet switch
    {
        BetKind.Red => Red(n),
        BetKind.Black => n != 0 && !Red(n),
        BetKind.Even => n != 0 && n % 2 == 0,
        BetKind.Odd => n % 2 != 0,
        BetKind.Number => n == Selected,
        _ => false
    };

    internal bool Spin(Random random)
    {
        if (Spinning || !Rules.Bets.Contains(Stake) || Selected is < 0 or > 36) return false;
        if (Balance == 0) Balance = Rules.Bank;
        if (Stake > Balance) return false;
        Result = Rules.Wheel[random.Next(Rules.Wheel.Length)];
        Gain = Wins(Result) ? Stake * (Bet == BetKind.Number ? 35 : 1) : -Stake;
        Balance += Gain;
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
