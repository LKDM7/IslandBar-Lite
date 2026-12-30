using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    readonly DispatcherTimer arcadeClock = new();
    readonly DispatcherTimer pendingGameSave = new() { Interval=TimeSpan.FromSeconds(1) };
    GameBoard arcadeBoard;
    TextBlock arcadeScore, arcadeRecord;
    Button arcadeMain, arcadeRestart, arcadeSwap, arcadeDrop;
    long restartDeadline;
    LibraryGame ActiveArcade => openGame != null && library.TryGetValue(openGame, out var item) && item.Game == null ? item : null;

    string GameCaption(LibraryGame entry)
    {
        if (entry.Game != null) return LevelText(entry.Game);
        if (entry.Sudoku is { } sdk) return GridNumber(sdk);
        if (entry.Grid is { } grid)
        {
            if (entry.Started && !grid.Over) return T("Partie en cours", "In progress");
            int best = settings.LiteScores.GetValueOrDefault(entry.Offer.Id);
            if (best > 0) return T($"Record {best}", $"Best {best}");
        }
        if (entry.Cards != null || entry.Table != null)
            return ChipText(entry.Cards?.Chips ?? entry.Table.Balance);
        return entry.Offer.Description;
    }

    void DrawArcade(LibraryGame item)
    {
        var header = new DockPanel { Margin = new Thickness(0,4,0,7) };
        var back = GameAction(T("‹  Jeux","‹  Games"), BackToGames);
        back.ToolTip = T("Mes jeux (G ou Échap)", "My games (G or Esc)");
        header.Children.Add(back);
        arcadeRecord = GameText("",12);
        arcadeRecord.Foreground = MintInk;
        DockPanel.SetDock(arcadeRecord,Dock.Right);
        header.Children.Add(arcadeRecord);
        var title = GameText(item.Offer.Title,15,true);
        title.Margin = new Thickness(12,0,4,0);
        header.Children.Add(title);
        GamesPanel.Children.Add(header);
        var help = GameText(item.Table != null ?
            T("Numéro 35:1 · Ligne entre deux numéros 17:1 · Carré 8:1", "Number 35:1 · Split on a line 17:1 · Corner 8:1")
            : T(item.Pack.Help,item.Pack.HelpEn));
        help.Margin = new Thickness(3,0,3,7);
        GamesPanel.Children.Add(help);
        if (item.Grid != null) DrawGridGame(item);
        else if (item.Sudoku != null) DrawSudoku(item);
        else if (item.Cards != null) DrawCards(item);
        else DrawRoulette(item);
    }

    void FlushGameProgress(object sender, EventArgs e) => SaveGameProgress();

    void SaveGameProgress(bool defer = false)
    {
        if (Trial.Test) return;
        pendingGameSave.Stop();
        pendingGameSave.Tick -= FlushGameProgress;
        if (defer)
        {
            pendingGameSave.Tick += FlushGameProgress;
            pendingGameSave.Start();
            return;
        }
        try { settings.Save(); }
        catch (Exception ex) { Log(ex); }
    }

    void RecordGame(BonusGame item, int score)
    {
        string id = item.Id;
        settings.LiteRounds[id] = settings.LiteRounds.GetValueOrDefault(id) + 1;
        settings.LiteScores[id] = Math.Max(score,settings.LiteScores.GetValueOrDefault(id));
        SaveGameProgress();
    }

    void PauseArcade()
    {
        arcadeClock.Stop();
        arcadeClock.Tick -= ArcadeStep;
        if (pendingGameSave.IsEnabled) SaveGameProgress();
        restartDeadline = 0;
        if (arcadeBoard != null)
        {
            if (arcadeBoard.IsMouseCaptured) arcadeBoard.ReleaseMouseCapture();
            arcadeBoard.EndMove();
            arcadeBoard = null;
        }
        if (ActiveArcade?.Table is { } table) table.Spinning = false;
    }

    void ArcadeStep(object sender, EventArgs e)
    {
        if (ActiveArcade is not { Grid: { Timed:true, Over:false } board } item || !expanded ||
            !LiteGamesTab.IsVisible || arcadeBoard?.Game != board)
        {
            PauseArcade();
            return;
        }
        arcadeBoard.Advance(Pace > 0);
        UpdateGridGame(item);
    }

    void DrawGridGame(LibraryGame item)
    {
        var grid = item.Grid;
        var view = arcadeBoard = new GameBoard
        {
            Game = grid, Height = grid switch { Blocks => 314, Merge => 260, Mines => 229, _ => 261 },
            Cursor = grid is Mines ? Cursors.Hand : Cursors.Arrow,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(view, item.Offer.Title);
        Point origin = default;
        view.MouseDown += (_,e) =>
        {
            if (ActiveArcade != item || grid.Over) return;
            e.Handled = true;
            GamesPanel.Focus();
            var point = e.GetPosition(view);
            if (grid is Mines)
            {
                if (view.CellAt(point) is not { } pos) return;
                item.Cursor = pos.Y * grid.Columns + pos.X;
                MineAction(item, e.ChangedButton == MouseButton.Right || item.Flags);
            }
            else if (e.ChangedButton == MouseButton.Left)
            {
                if (grid is Blocks && point.X < 83 && Math.Abs(point.Y - view.ActualHeight*.31) <= 32)
                    GridInput(item,Key.C);
                else if (view.CaptureMouse()) origin = point;
            }
        };
        view.MouseRightButtonUp += (_,e) => e.Handled = true;
        view.MouseLeftButtonUp += (_,e) =>
        {
            if (!view.IsMouseCaptured) return;
            e.Handled = true;
            view.ReleaseMouseCapture();
            if (grid.Over || ActiveArcade != item) return;
            var delta = e.GetPosition(view) - origin;
            if (delta.Length < 12)
            {
                if (grid.Timed && !arcadeClock.IsEnabled) GridInput(item,Key.Space);
                else if (grid is Blocks) GridInput(item,Key.Up);
                return;
            }
            GridInput(item,Math.Abs(delta.X)>Math.Abs(delta.Y) ? delta.X>0 ? Key.Right : Key.Left :
                delta.Y<0 ? Key.Up : grid is Blocks ? Key.Enter : Key.Down);
        };
        GamesPanel.Children.Add(view);
        arcadeScore = GameText("",13,true);
        arcadeScore.HorizontalAlignment=HorizontalAlignment.Center;
        arcadeScore.Margin=new Thickness(0,6,0,0);
        GamesPanel.Children.Add(arcadeScore);
        var bar = GameLine();
        arcadeMain = ArcadeButton("", () => GridInput(item, grid is Merge { Over:false } ? Key.Back : Key.Space),true);
        bar.Children.Add(arcadeMain);
        if (grid is Blocks)
        {
            arcadeSwap = ArcadeButton(T("Réserve","Hold"), () => GridInput(item,Key.C));
            arcadeDrop = ArcadeButton(T("Chute","Drop"), () => GridInput(item,Key.Enter));
            bar.Children.Add(arcadeSwap);
            bar.Children.Add(arcadeDrop);
        }
        arcadeRestart = ArcadeButton(T("Recommencer","Restart"), () => RestartGrid(item));
        bar.Children.Add(arcadeRestart);
        GamesPanel.Children.Add(bar);
        UpdateGridGame(item);
    }

    void UpdateGridGame(LibraryGame item)
    {
        var grid = item.Grid;
        if (grid.Over)
        {
            arcadeClock.Stop();
            if (!item.Counted)
            {
                item.Counted = true;
                RecordGame(item,grid.Score);
            }
        }
        if (arcadeClock.IsEnabled && arcadeClock.Interval != grid.Pace) arcadeClock.Interval = grid.Pace;
        int best = settings.LiteScores.GetValueOrDefault(item.Offer.Id);
        if (grid.Score > best)
        {
            settings.LiteScores[item.Offer.Id] = best = grid.Score;
            SaveGameProgress(defer:true);
        }
        arcadeRecord.Text = T($"Record {best}", $"Best {best}");
        int rounds = settings.LiteRounds.GetValueOrDefault(item.Offer.Id);
        arcadeRecord.ToolTip = T($"Parties terminées · {rounds}", $"Completed rounds · {rounds}");
        string info = grid switch
        {
            Maze m => m.Summary + (m.Shield>0 ? T($"  ·  Protection {m.Shield}",$"  ·  Shield {m.Shield}") : T($"  ·  Niv. {m.Level}",$"  ·  Lv. {m.Level}")),
            Mines m => $"{m.Summary}  ·  {m.Score}/{m.SafeCells}",
            Merge m => m.Summary + T($"  ·  Tuile {m.Largest}",$"  ·  Tile {m.Largest}"),
            _ => grid.Summary
        };
        bool running = arcadeClock.IsEnabled;
        string state = grid.Over ? (grid.Won ? T("Gagné", "Won") : T("Partie terminée","Game over"))
            : grid.Timed && item.Started && !running ? T("En pause","Paused") : null;
        arcadeScore.Text = state == null ? info : state + "  ·  " + info;
        var action = grid switch
        {
            { Over:true } => T("Rejouer","Play again"),
            Merge => T("Annuler le coup","Undo move"),
            Mines => item.Flags ? T("Drapeaux actifs","Flags on") : T("Drapeaux","Flags"),
            _ => running ? "Pause" : item.Started ? T("Reprendre","Resume") : T("Jouer","Play")
        };
        arcadeMain.Content = action;
        AutomationProperties.SetName(arcadeMain, action);
        EnableGameButton(arcadeMain, grid.Over || grid is not Merge { CanUndo:false });
        if (grid is Blocks blocks)
        {
            arcadeSwap.Visibility = arcadeDrop.Visibility = VisibleIf(!blocks.Over);
            EnableGameButton(arcadeSwap,blocks.CanHold);
        }
        arcadeRestart.Visibility = VisibleIf(!grid.Over);
        arcadeRestart.Content = restartDeadline > Environment.TickCount64 ? T("Confirmer","Confirm") : T("Recommencer","Restart");
        arcadeBoard.InvalidateVisual();
    }

    async void RestartGrid(LibraryGame item)
    {
        if (item.Started && !item.Grid.Over && restartDeadline <= Environment.TickCount64)
        {
            arcadeClock.Stop();
            long until = restartDeadline = Environment.TickCount64 + 3000;
            UpdateGridGame(item);
            await Task.Delay(3000);
            if (restartDeadline == until && ActiveArcade == item && arcadeBoard != null)
            {
                restartDeadline = 0;
                UpdateGridGame(item);
            }
            return;
        }
        PauseArcade();
        item.Reset();
        DrawGames();
        GamesPanel.Focus();
    }

    void MineAction(LibraryGame item, bool flag)
    {
        item.Started=true;
        restartDeadline=0;
        var grid=item.Grid;
        if (item.Cursor<0) item.Cursor=0;
        grid.Click(item.Cursor%grid.Columns, item.Cursor/grid.Columns, flag);
        UpdateGridGame(item);
    }

    void GridInput(LibraryGame item, Key key)
    {
        if (arcadeBoard == null || item.Grid != arcadeBoard.Game) return;
        restartDeadline = 0;
        var grid = item.Grid;
        if (grid.Over)
        {
            if (key == Key.Space) RestartGrid(item);
            return;
        }
        var (dx,dy) = Direction(key);
        if (grid is Mines)
        {
            if (key == Key.Space) item.Flags = !item.Flags;
            else if (key is Key.F or Key.Enter) MineAction(item,item.Flags || key == Key.F);
            else if (dx!=0 || dy!=0)
            {
                item.Cursor = MoveCell(Math.Max(item.Cursor,0),dx,dy,grid.Columns,grid.Rows);
                arcadeBoard.Mark(item.Cursor%grid.Columns,item.Cursor/grid.Columns);
            }
        }
        else if (grid is Merge fusion)
        {
            if (key == Key.Back)
            {
                arcadeBoard.EndMove();
                fusion.Undo();
            }
            else if (dx!=0 || dy!=0)
            {
                item.Started = true;
                arcadeBoard.Slide(fusion,dx,dy,Motion(145));
            }
        }
        else if (key == Key.Space && arcadeClock.IsEnabled)
        {
            arcadeClock.Stop();
            arcadeBoard.EndMove();
        }
        else
        {
            if (grid is Blocks blocks && key is Key.C or Key.Enter)
            {
                if (key == Key.C) blocks.Hold();
                else blocks.Drop();
                arcadeClock.Stop();
            }
            else if (dx!=0 || dy!=0) grid.Turn(dx,dy);
            else if (key != Key.Space) return;
            item.Started = true;
            if (!arcadeClock.IsEnabled && !grid.Over)
            {
                arcadeClock.Tick -= ArcadeStep;
                arcadeClock.Tick += ArcadeStep;
                arcadeClock.Interval = grid.Pace;
                arcadeClock.Start();
            }
        }
        UpdateGridGame(item);
    }

    bool ArcadeKey(LibraryGame item, Key key, bool repeat)
    {
        if (repeat && Direction(key) == (0,0)) return true;
        if (item.Grid != null)
        {
            if (key == Key.R) RestartGrid(item);
            else GridInput(item,key);
        }
        else if (item.Sudoku != null) SudokuKey(item,key);
        else if (item.Cards != null) CardKey(item,key);
        else if (item.Table != null) RouletteKey(item,key);
        return true;
    }
}
