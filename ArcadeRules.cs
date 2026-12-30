using System.IO;

namespace IslandBar;

// Format 2. Paramètres de moteurs natifs uniquement. Aucune URL, ressource ou instruction à exécuter.
internal sealed class ArcadeRules
{
    public string Kind { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public int Length { get; init; }
    public int Interval { get; init; }
    public int Minimum { get; init; }
    public int Acceleration { get; init; }
    public string[] Pieces { get; init; }
    public string[] Map { get; init; }
    public int Lives { get; init; }
    public int Shield { get; init; }
    public int Mines { get; init; }
    public int Initial { get; init; }
    public int RareChance { get; init; }
    public int Bank { get; init; }
    public int Bet { get; init; }
    public int Stand { get; init; }
    public int[] Bets { get; init; }
    public int[] Wheel { get; init; }
    public int[] Reds { get; init; }
    public string[] Answers { get; init; }

    internal TimeSpan Delay(int stage) =>
        TimeSpan.FromMilliseconds(Math.Max(Minimum, Interval - (long)stage * Acceleration));

    internal void Validate(string[] levels)
    {
        bool validPace = Minimum is >= 55 and <= 2000 && Interval >= Minimum && Interval <= 2000
            && Acceleration is >= 0 and <= 80;
        bool valid = Kind switch
        {
            "snake" => validPace && Width is >= 10 and <= 26 && Height is >= 8 and <= 20
                && Length >= 2 && Length < Width / 2,
            "blocks" => validPace && Width is >= 8 and <= 12 && Height is >= 12 and <= 22
                && Pieces is { Length: >= 2 and <= 9 } && Pieces.All(ValidPiece),
            "maze" => validPace && Lives is >= 1 and <= 5 && Shield is >= 1 and <= 120 && ValidMap(),
            "mines" => Width is >= 5 and <= 18 && Height is >= 5 and <= 14
                && Mines > 0 && Mines <= Width * Height - 9,
            "merge" => Width is >= 3 and <= 6 && Initial is >= 1 and <= 4 && RareChance is >= 1 and <= 50,
            "blackjack" => Bank is >= 10 and <= 10000 && Bet >= 2 && Bet <= Bank && Bet % 2 == 0
                && Stand is >= 15 and <= 19,
            "roulette" => Bank is >= 10 and <= 10000 && Bets is { Length: >= 2 and <= 5 }
                && Bets[0] == 1 && Bets.All(v => v >= 1 && v <= Bank) && Bets.SequenceEqual(Bets.Distinct().Order())
                && Wheel is { Length: 37 } && Wheel.Order().SequenceEqual(Enumerable.Range(0,37))
                && Reds is { Length: 18 } && Reds.All(v => v is >= 1 and <= 36) && Reds.Distinct().Count() == 18,
            "sudoku" => ValidSudokus(levels),
            _ => false
        };
        if (!valid) throw new InvalidDataException();
    }

    static bool ValidPiece(string text)
    {
        if (text is not { Length: >= 2 and <= 9 } || text.Count(c => c == '@') != 1
            || text.Count(c => c == '+') is < 1 or > 3) return false;
        var rows = text.Split('/');
        return rows.Length <= 2 && rows[0].Length is >= 1 and <= 4
            && rows.All(s => s.Length == rows[0].Length && s.All(c => c is '@' or '+' or '.'));
    }

    internal static (int X, int Y)[] Piece(string shape)
    {
        var rows = shape.Split('/');
        int py = Array.FindIndex(rows, row => row.Contains('@'));
        int px = rows[py].IndexOf('@', StringComparison.Ordinal);
        return (from y in Enumerable.Range(0, rows.Length) from x in Enumerable.Range(0,rows[y].Length)
                where rows[y][x] != '.' select (x-px,y-py)).ToArray();
    }

    bool ValidMap()
    {
        if (Map is not { Length: >= 7 and <= 19 } || Map[0] is not { Length: >= 9 and <= 25 }
            || Map.Any(row => row == null || row.Length != Map[0].Length || row[0] != '#' || row[^1] != '#'
                || row.Any(c => c is not ('#' or '.' or '*' or 'X' or '@')))
            || Map[0].Any(c => c != '#') || Map[^1].Any(c => c != '#')) return false;
        string all = string.Concat(Map);
        if (all.Count(c => c == '@') != 1 || all.Count(c => c == 'X') is < 1 or > 5) return false;
        var start = all.IndexOf('@',StringComparison.Ordinal);
        var visited = new HashSet<int> { start };
        var queue = new Queue<int>([start]);
        int[] steps = [1,-1,Map[0].Length,-Map[0].Length];
        while (queue.TryDequeue(out var here))
            foreach (int d in steps)
                if (all[here+d] != '#' && visited.Add(here+d)) queue.Enqueue(here+d);
        return visited.Count == all.Count(c => c != '#');
    }

    bool ValidSudokus(string[] levels)
    {
        if (levels is not { Length: > 0 and <= 64 } || Answers?.Length != levels.Length) return false;
        for (int i = 0; i < levels.Length; i++)
        {
            var grid = levels[i];
            var answer = Answers[i];
            if (grid is not { Length: 81 } || answer is not { Length: 81 } || !grid.Contains('0')
                || grid.Count(c => c != '0') < 17) return false;
            var masks = new int[27];
            for (int j = 0; j < 81; j++)
            {
                if (answer[j] is < '1' or > '9' || grid[j] != '0' && grid[j] != answer[j]) return false;
                int digit = 1 << (answer[j] - '1');
                masks[j/9] |= digit;
                masks[9 + j%9] |= digit;
                masks[18 + j/27*3 + j%9/3] |= digit;
            }
            if (masks.Any(m => m != 511)) return false;
        }
        return true;
    }
}
