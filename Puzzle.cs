using System.IO;

namespace IslandBar;

// Chaque jeu décrit les cases modifiées par un clic. Les règles ne touchent qu'à la grille.
internal sealed record TileRule(string From, string To, string NeighborFrom, string NeighborTo, bool RequireNeighbor, int[][] Offsets);
internal sealed record GamePack(int Format, string Id, int Version, string Help, string HelpEn,
    string Remaining, TileRule Rule, string[] Levels, ArcadeRules Options = null, string Html = null)
{
    internal void Validate()
    {
        if (Format == 2 && Options != null && GameStore.Label(Help,145) && GameStore.Label(HelpEn,145))
        {
            Options.Validate(Levels);
            return;
        }
        if (Options != null) throw new InvalidDataException();
        static bool States(string s) => s is { Length: > 0 and <= 3 } && s.All(c => c is '.' or '+' or '@');
        if (Format != 1 || !GameStore.Label(Help, 145) || !GameStore.Label(HelpEn, 145)
            || Levels is not { Length: > 0 and <= 64 } || Remaining is not { Length: 1 } || !States(Remaining)
            || Rule is not { Offsets.Length: > 0 and <= 8 } || !States(Rule.From) || !States(Rule.To)
            || !States(Rule.NeighborFrom) || !States(Rule.NeighborTo)
            || Rule.From.Length != Rule.To.Length || Rule.NeighborFrom.Length != Rule.NeighborTo.Length
            || Rule.Offsets.Any(p => p is not { Length: 2 } || p.Any(n => n is < -1 or > 1) || p[0] == 0 && p[1] == 0)
            || Rule.Offsets.Select(p => (p[0], p[1])).Distinct().Count() != Rule.Offsets.Length)
            throw new InvalidDataException();
        foreach (var level in Levels)
        {
            if (level is not { Length: >= 5 and <= 42 }) throw new InvalidDataException();
            var rows = level.Split('/');
            if (rows.Length is < 2 or > 6 || rows[0].Length is < 2 or > 6 ||
                rows.Any(row => row.Length != rows[0].Length || row.Any(c => c is not ('.' or '+' or '@' or '#')))
                || !level.Contains(Remaining, StringComparison.Ordinal)) throw new InvalidDataException();
        }
    }
}

internal sealed class Puzzle(GamePack pack)
{
    public GamePack Pack { get; } = pack;
    public int Level { get; private set; }
    public int Columns => Pack.Levels[Level].IndexOf('/', StringComparison.Ordinal);
    public string Cells { get; private set; } = pack.Levels[0].Replace("/", "", StringComparison.Ordinal);
    readonly Stack<string> undo = new();
    public int Moves => undo.Count;
    public bool Won => !Cells.Contains(Pack.Remaining, StringComparison.Ordinal);
    public bool Stuck => !Won && !Enumerable.Range(0, Cells.Length).Any(CanPlay);

    public void Start(int level)
    {
        Level = level;
        Cells = Pack.Levels[level].Replace("/", "", StringComparison.Ordinal);
        undo.Clear();
    }

    IEnumerable<int> Neighbors(int at)
    {
        int width = Columns;
        foreach (var step in Pack.Rule.Offsets)
        {
            int x = at % width + step[0], y = at / width + step[1];
            if (x >= 0 && x < width && y >= 0 && y < Cells.Length / width) yield return y * width + x;
        }
    }

    public bool CanPlay(int index) => !Won && index >= 0 && index < Cells.Length && Pack.Rule.From.Contains(Cells[index])
        && (!Pack.Rule.RequireNeighbor || Neighbors(index).Any(i => Pack.Rule.NeighborFrom.Contains(Cells[i])));

    public bool Play(int index)
    {
        if (!CanPlay(index)) return false;
        var rule = Pack.Rule;
        var next = Cells.ToCharArray();
        next[index] = rule.To[rule.From.IndexOf(Cells[index], StringComparison.Ordinal)];
        foreach (int i in Neighbors(index))
        {
            var n = rule.NeighborFrom.IndexOf(Cells[i], StringComparison.Ordinal);
            if (n >= 0) next[i] = rule.NeighborTo[n];
        }
        undo.Push(Cells);
        Cells = new string(next);
        return true;
    }

    public void Undo()
    {
        if (undo.TryPop(out var previous)) Cells = previous;
    }
}
