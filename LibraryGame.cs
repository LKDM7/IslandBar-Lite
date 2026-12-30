using System.IO;

namespace IslandBar;

internal sealed class LibraryGame : BonusGame
{
    internal GameOffer Offer { get; }
    internal GamePack Pack { get; }
    internal Puzzle Game { get; }
    internal GridGame Grid { get; private set; }
    internal Blackjack Cards { get; }
    internal bool Started { get; set; }
    internal bool Flags { get; set; }
    internal bool Counted { get; set; }
    internal int Cursor { get; set; } = -1;

    internal LibraryGame(GameOffer offer, GamePack pack, Settings settings)
        : base(offer.Id, offer.Version, pack.Levels, pack.Options, settings)
    {
        Offer = offer;
        Pack = pack;
        var level = settings.LiteLevels.GetValueOrDefault(offer.Id);
        if (pack.Format == 1)
        {
            Game = new Puzzle(pack);
            Game.Start(Math.Clamp(level, 0, pack.Levels.Length - 1));
            return;
        }
        switch (pack.Options.Kind)
        {
            case "blackjack": Cards = new Blackjack(pack.Options); break;
            case "roulette" or "sudoku": break;
            default: Reset(); break;
        }
    }

    internal void Reset()
    {
        var rules = Pack.Options;
        Grid = rules.Kind switch
        {
            "snake" => new Snake(rules),
            "maze" => new Maze(rules),
            "blocks" => new Blocks(rules),
            "mines" => new Mines(rules),
            "merge" => new Merge(rules),
            _ => throw new InvalidDataException()
        };
        Started = Flags = Counted = false;
        Cursor = -1;
    }
}
