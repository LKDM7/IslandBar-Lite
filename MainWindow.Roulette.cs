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
    static string ChipText(int n) => T($"{n} jeton{(n>1?"s":"")}",$"{n} chip{(n==1?"":"s")}");
    static string ChipResult(int change) => change switch
    {
        > 0 => T($"Gagné +{change}",$"Win +{change}"),
        < 0 => T($"Perdu −{-change}",$"Loss −{-change}"),
        _ => T("Égalité","Push")
    };

    static void ResultText(Panel panel, string text, int change = 0)
    {
        var row = GameText(text,14,true);
        row.HorizontalAlignment=HorizontalAlignment.Center;
        row.Margin=new Thickness(0,8,0,2);
        AutomationProperties.SetLiveSetting(row,AutomationLiveSetting.Polite);
        if (change != 0) row.Foreground = change > 0 ? MintInk : Brushes.LightSalmon;
        panel.Children.Add(row);
    }

    RouletteWheel wheel;

    void SpinWheel(BonusGame item)
    {
        var table = item.Table;
        int previous = table.Index;
        if (!table.Spin(Random.Shared)) return;
        RecordGame(item,Math.Max(table.Balance,table.Rules.Bank));
        table.Choosing = false;
        var duration = Motion(2550);
        table.Spinning = duration > TimeSpan.Zero;
        DrawGames();
        if (!table.Spinning) return;
        var current = wheel;
        current.Animate(previous,duration,() =>
        {
            if (wheel != current || !table.Spinning) return;
            table.Spinning = false;
            if (item == ActiveArcade && !shuttingDown) DrawGames();
        });
    }

    void RouletteKey(BonusGame item,Key key)
    {
        var table=item.Table;
        if (table.Spinning) return;
        if (key is Key.Space or Key.Enter)
        {
            if (!table.Choosing) SpinWheel(item);
            else { table.Choosing=false; DrawGames(); }
            return;
        }
        var (dx,dy) = Direction(key);
        if (dx==0 && dy==0) return;
        if (table.Choosing) table.Selected = (table.Selected+dx+dy*6+37)%37;
        else if (dy!=0) table.Bet = (BetKind)(((int)table.Bet+dy+5)%5);
        else if (table.Bet == BetKind.Number) table.Selected=(table.Selected+37+dx)%37;
        else
        {
            var chips=table.Rules.Bets.Where(b=>b<=table.Balance || table.Balance==0).ToArray();
            table.Stake=chips[(Array.IndexOf(chips,table.Stake)+chips.Length+dx)%chips.Length];
        }
        DrawGames();
    }

    void DrawRoulette(BonusGame item)
    {
        var table = item.Table;
        if (table.Spinning) arcadeRecord.Text = T("En jeu", "Spinning");
        else ChipHeader(item,table.Balance);
        var area=new DockPanel { Margin=new Thickness(1,2,1,2) };
        var options=new StackPanel { Width=122, VerticalAlignment=VerticalAlignment.Center };
        DockPanel.SetDock(options,Dock.Right);
        area.Children.Add(options);
        void Choice(BetKind bet, string name, Brush dot)
        {
            bool selected = table.Bet == bet;
            var button = ArcadeButton(name, () =>
            {
                table.Bet=bet;
                table.Choosing=bet == BetKind.Number && !table.Choosing;
                DrawGames();
            },selected);
            button.Margin=new Thickness(0,3,0,3);
            button.MinHeight=35;
            var face=new StackPanel { Orientation=Orientation.Horizontal, Width=91 };
            face.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Height=11,Width=11,Fill=dot,Stroke=selected?DarkInk:Brushes.Gainsboro,StrokeThickness=1,
                Margin=new Thickness(0,0,10,0)
            });
            var caption=GameText(name,13,true);
            caption.Foreground=selected?DarkInk:Brushes.WhiteSmoke;
            face.Children.Add(caption);
            button.Content=face;
            EnableGameButton(button,!table.Spinning);
            options.Children.Add(button);
        }
        Choice(BetKind.Red,T("Rouge","Red"),GameInk(201,56,70));
        Choice(BetKind.Black,T("Noir","Black"),GameInk(19,22,29));
        Choice(BetKind.Even,T("Pair","Even"),table.Bet==BetKind.Even?DarkInk:Brushes.Transparent);
        Choice(BetKind.Odd,T("Impair","Odd"),table.Bet==BetKind.Odd?DarkInk:Brushes.Transparent);
        Choice(BetKind.Number,T($"N° {table.Selected}", $"No. {table.Selected}"),WarmInk);
        options.Children.OfType<Button>().Last().ToolTip = T("Choisir un numéro", "Pick a number");
        if (table.Choosing)
        {
            var numbers = new UniformGrid { Columns=6,Rows=6 };
            var picker = new DockPanel { Width=228, Height=236 };
            for (int i=0;i<=36;i++)
            {
                int n=i;
                var number=ArcadeButton($"{n}",()=>{ table.Selected=n; table.Choosing=false; DrawGames(); },n==table.Selected);
                number.Padding = new Thickness(0,2,0,2);
                number.Margin=new Thickness(1);
                if (n!=table.Selected) number.Background=n==0 ? GameInk(18,103,78) : table.Red(n) ? GameInk(152,43,58) : MutedInk;
                if (i==0)
                {
                    DockPanel.SetDock(number,Dock.Top);
                    picker.Children.Add(number);
                }
                else numbers.Children.Add(number);
            }
            picker.Children.Add(numbers);
            area.Children.Add(picker);
        }
        else
        {
            wheel=new RouletteWheel(table);
            area.Children.Add(wheel);
        }
        GamesPanel.Children.Add(area);
        var stakes=GameLine(3);
        stakes.Children.Add(GameText(T("Mise  ","Bet  "),13,true));
        foreach (var amount in table.Rules.Bets)
        {
            var chip=ArcadeButton($"{amount}",()=>{table.Stake=amount; DrawGames();}, amount==table.Stake);
            chip.MinWidth=45;
            EnableGameButton(chip,!table.Spinning && (table.Balance==0 || table.Balance>=amount));
            stakes.Children.Add(chip);
        }
        GamesPanel.Children.Add(stakes);
        var result=table.Result;
        var category = result==0 ? T("vert","green") : table.Red(result) ? T("rouge","red") : T("noir","black");
        string status = table.Spinning ? T("La roue tourne…","Spinning…")
            : table.Choosing ? T("Choisis un numéro de 0 à 36","Pick a number from 0 to 36")
            : result < 0 ? T("Choisis ta mise, puis lance la roue.","Choose a bet, then spin the wheel.")
            : $"{result} {category}  ·  {ChipResult(table.Gain)}";
        ResultText(GamesPanel, status, table.Spinning || table.Choosing ? 0 : table.Gain);
        var spin=ArcadeButton(table.Balance==0 && !table.Spinning ?
            T($"Relancer avec {ChipText(table.Rules.Bank)}",$"Play again with {ChipText(table.Rules.Bank)}") :
            T("Lancer","Spin"),()=>SpinWheel(item),true);
        spin.Margin=new Thickness(0,8,0,5);
        spin.MinWidth=136;
        spin.HorizontalAlignment=HorizontalAlignment.Center;
        spin.ToolTip=T("Lancer (Espace)", "Spin (Space)");
        EnableGameButton(spin,!table.Spinning && !table.Choosing);
        GamesPanel.Children.Add(spin);
    }
}
