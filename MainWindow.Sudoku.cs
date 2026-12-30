using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    static string GridNumber(Sudoku grid) => T($"Grille {grid.Level + 1} sur {grid.Count}", $"Puzzle {grid.Level + 1} of {grid.Count}");

    void SaveSudoku(BonusGame item)
    {
        var grid = item.Sudoku;
        settings.LiteLevels[item.Id] = grid.Level;
        settings.LiteGrids[item.Slot(grid.Level)] = new string(grid.Cells);
        SaveGameProgress(defer:true);
    }

    void PickSudoku(BonusGame item, int index)
    {
        var grid = item.Sudoku;
        grid.Start(index,settings.LiteGrids.GetValueOrDefault(item.Slot(index)));
        grid.Choosing = false;
        SaveSudoku(item);
        DrawGames();
    }

    void SudokuKey(BonusGame item, Key key)
    {
        var grid = item.Sudoku;
        if (key == Key.P)
        {
            grid.Highlight = grid.Level;
            grid.Choosing = !grid.Choosing;
            DrawGames();
            return;
        }
        if (grid.Choosing)
        {
            if (key == Key.Enter) PickSudoku(item,grid.Highlight);
            else
            {
                var (x,y) = Direction(key);
                grid.Highlight = Math.Clamp(grid.Highlight+x+y*5,0,grid.Count-1);
                DrawGames();
            }
            return;
        }
        if (grid.Complete)
        {
            if (key == Key.Enter) PickSudoku(item,(grid.Level+1)%grid.Count);
            return;
        }
        var (dx,dy) = Direction(key);
        if (dx!=0 || dy!=0)
        {
            grid.Selected = MoveCell(grid.Selected,dx,dy,9,9);
            DrawGames();
            return;
        }
        bool edited = key switch
        {
            >= Key.D0 and <= Key.D9 => grid.Set((char)('0'+(key-Key.D0))),
            >= Key.NumPad0 and <= Key.NumPad9 => grid.Set((char)('0'+(key-Key.NumPad0))),
            Key.Back or Key.Delete => grid.Set('0'),
            Key.Z when Keyboard.Modifiers.HasFlag(ModifierKeys.Control) => grid.Undo(),
            Key.U => grid.Undo(),
            Key.H => grid.Hint(),
            _ => false
        };
        if (!edited) return;
        SaveSudoku(item);
        DrawGames();
    }

    void DrawSudoku(BonusGame item)
    {
        var grid = item.Sudoku;
        arcadeRecord.Text = GridNumber(grid);
        if (grid.Choosing)
        {
            for (int start=0; start<grid.Count; start+=5)
            {
                var title = GameText(T($"Grilles {start+1} à {Math.Min(start+5,grid.Count)}",
                    $"Puzzles {start+1} to {Math.Min(start+5,grid.Count)}"),13,true);
                title.Margin = new Thickness(4,8,0,4);
                GamesPanel.Children.Add(title);
                var choices = new UniformGrid { Columns = 5 };
                for (int n=start; n<Math.Min(start+5,grid.Count); n++)
                {
                    int j = n;
                    bool done = grid.Solved(j, settings.LiteGrids.GetValueOrDefault(item.Slot(j)));
                    var pick = ArcadeButton($"{j+1}" + (done ? "  ✓" : ""), () => PickSudoku(item,j), j == grid.Highlight);
                    pick.Margin = new Thickness(3);
                    choices.Children.Add(pick);
                }
                GamesPanel.Children.Add(choices);
            }
            var cancel = ArcadeButton(T("Retour à la grille","Back to puzzle"), () => { grid.Choosing=false; DrawGames(); });
            cancel.Margin = new Thickness(3,10,3,3);
            GamesPanel.Children.Add(cancel);
            return;
        }

        var board = new UniformGrid { Columns=3, Rows=3, Width=300, Height=300, HorizontalAlignment=HorizontalAlignment.Center };
        board.Background = GameInk(14, 21, 28);
        var boxes = new UniformGrid[9];
        for (int i=0; i<boxes.Length; i++)
        {
            boxes[i] = new UniformGrid { Columns=3, Rows=3, Width=94, Height=94 };
            board.Children.Add(boxes[i]);
        }
        AutomationProperties.SetName(board,T("Grille de sudoku","Sudoku grid"));
        var relatedInk = GameInk(54, 72, 85);
        var defaultInk = GameInk(39, 49, 61);
        var matchInk = GameInk(35, 91, 82);
        var errorInk = GameInk(91, 44, 43);
        bool conflict=false;
        for (int i=0; i<81; i++)
        {
            int at=i;
            bool given=grid.Fixed(i), active=grid.Selected==i && !grid.Complete;
            bool error=grid.Conflict(i);
            conflict |= error;
            bool match=grid.Cells[i]!='0' && grid.Cells[i]==grid.Cells[grid.Selected];
            var digit = grid.Cells[i]=='0' ? "" : grid.Cells[i].ToString();
            var text = GameText(digit,16,given);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            text.Foreground = active ? DarkInk : error ? Brushes.LightSalmon : given ? Brushes.WhiteSmoke : MintInk;
            var cell = new Button
            {
                Style = (Style)FindResource("Flat"), Padding = new Thickness(0),
                Content = new Border
                {
                    Width=29, Height=29, CornerRadius=new CornerRadius(4), Child=text,
                    Background=active ? MintInk : error ? errorInk : match ? matchInk
                        : Sudoku.Related(i,grid.Selected) ? relatedInk : defaultInk,
                    BorderBrush=error ? Brushes.Salmon : null, BorderThickness=new Thickness(error ? 1 : 0)
                }
            };
            var value = digit.Length==0 ? T("vide","empty") : digit;
            AutomationProperties.SetName(cell,T($"Ligne {i/9+1}, colonne {i%9+1}, {value}",$"Row {i/9+1}, column {i%9+1}, {value}")
                + (given ? T(", indice fixe",", fixed clue") : ""));
            cell.Click += (_,_) => { grid.Selected=at; DrawGames(); GamesPanel.Focus(); };
            boxes[i/27*3 + i%9/3].Children.Add(cell);
        }
        GamesPanel.Children.Add(board);
        if (!grid.Complete)
        {
            var pad = new UniformGrid { Columns=9, Margin=new Thickness(7,7,7,2) };
            for (int i=1;i<=9;i++)
            {
                int n=i;
                var number = ArcadeButton($"{i}",()=> SudokuKey(item,Key.D0+n));
                number.FontSize=15;
                number.Padding = new Thickness(0,5,0,5);
                number.Foreground=MintInk;
                EnableGameButton(number,!grid.Fixed(grid.Selected));
                pad.Children.Add(number);
            }
            GamesPanel.Children.Add(pad);
        }
        if (conflict || grid.Complete || grid.Fixed(grid.Selected))
        {
            var status = GameText(grid.Complete ? T("Grille réussie !","Puzzle complete!") :
                conflict ? T("Chiffre en double. Vérifie les cases encadrées.","Repeated digit. Check the outlined cells.") :
                T("Indice fixe. Choisis une autre case.","Fixed clue. Choose another cell."),12);
            status.Foreground=conflict ? Brushes.LightSalmon : Brushes.Gainsboro;
            status.HorizontalAlignment=HorizontalAlignment.Center;
            status.Margin=new Thickness(0,4,0,0);
            GamesPanel.Children.Add(status);
        }
        var bar = GameLine();
        var puzzles = ArcadeButton(T("Grilles","Puzzles"), () => SudokuKey(item,Key.P));
        puzzles.ToolTip = T("Choisir une grille (P)", "Pick a puzzle (P)");
        bar.Children.Add(puzzles);
        if (grid.Complete)
        {
            bar.Children.Add(ArcadeButton(T("Rejouer","Replay"),()=>{
                grid.Start(grid.Level);
                SaveSudoku(item);
                DrawGames();
            }));
            bar.Children.Add(ArcadeButton(T("Grille suivante","Next puzzle"), () => SudokuKey(item,Key.Enter),true));
        }
        else
        {
            var clear = ArcadeButton(T("Effacer","Erase"),()=> SudokuKey(item,Key.Delete));
            EnableGameButton(clear,!grid.Fixed(grid.Selected) && grid.Cells[grid.Selected]!='0');
            bar.Children.Add(clear);
            var undo = ArcadeButton(T("Annuler","Undo"),()=> SudokuKey(item,Key.U));
            undo.ToolTip="Ctrl + Z";
            EnableGameButton(undo,grid.CanUndo);
            bar.Children.Add(undo);
            var hint=ArcadeButton(T("Indice","Hint"),()=> SudokuKey(item,Key.H));
            hint.ToolTip=T("Révéler une case (H)","Reveal a cell (H)");
            bar.Children.Add(hint);
        }
        GamesPanel.Children.Add(bar);
    }
}
