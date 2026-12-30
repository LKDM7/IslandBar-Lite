using System.Windows;
using System.Windows.Media.Animation;

namespace IslandBar;

internal sealed partial class GameBoard
{
    // Un seul mouvement fini par coup. Les collisions et la saisie utilisent toujours l'état logique à jour.
    static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
        "Phase", typeof(double), typeof(GameBoard), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    (int X, int Y)? oldTail;
    readonly List<((int X, int Y) From, (int X, int Y) To, int Value)> slides = [];

    internal void EndMove()
    {
        if (HasAnimatedProperties) BeginAnimation(PhaseProperty, null);
        oldTail = null;
        slides.Clear();
    }

    void Move(TimeSpan duration)
    {
        var phase = new DoubleAnimation(0, 1, duration) { FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(phase, 60);
        BeginAnimation(PhaseProperty, phase);
    }

    internal void Advance(bool smooth)
    {
        if (Game is not Snake snake || !smooth) { Game.Tick(); return; }
        oldTail = snake.Tail;
        int score = snake.Score;
        snake.Tick();
        if (snake.Score != score) oldTail = null;
        if (!snake.Over) Move(snake.Pace);
    }

    internal void Slide(Merge merge, int dx, int dy, TimeSpan duration)
    {
        EndMove();
        if (duration == TimeSpan.Zero) { merge.Turn(dx, dy); return; }
        int side = merge.Columns;
        var before = new int[side,side];
        for (int x = 0; x < side; x++)
        for (int y = 0; y < side; y++) before[x,y] = merge.NumberAt(x,y);
        merge.Turn(dx, dy);
        // Le résultat du jeu dicte la destination : une tuile suffit ou deux se partagent la case.
        for (int row = 0; row < side; row++)
        {
            (int X, int Y) Cell(int i) => dx != 0 ? (dx > 0 ? side - 1 - i : i, row) : (row, dy > 0 ? side - 1 - i : i);
            int destination = 0, sum = 0;
            for (int i = 0; i < side; i++)
            {
                var cell = Cell(i);
                int number = before[cell.X, cell.Y];
                if (number == 0) continue;
                var target = Cell(destination);
                slides.Add((cell, target, number));
                sum += number;
                if (sum == merge.NumberAt(target.X, target.Y)) { destination++; sum = 0; }
            }
        }
        if (slides.Any(tile => tile.From != tile.To)) Move(duration);
    }
}
