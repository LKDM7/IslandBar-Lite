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
    static readonly Brush CasinoRed=GameInk(167,43,59), CasinoBlack=GameInk(24,31,37),
        CasinoGreen=GameInk(15,107,79), FeltInk=GameInk(21,70,60);
    static Brush PocketColor(Roulette table,int n) => n==0 ? CasinoGreen : table.Red(n) ? CasinoRed : CasinoBlack;

    void SpinWheel(BonusGame item)
    {
        var table=item.Table;
        int previous=table.Index, angle=table.Rotation;
        if (table.Spinning) return;
        if (!table.Spin(Random.Shared)) return;
        RecordGame(item,Math.Max(table.Balance,table.Rules.Bank));
        var duration=Motion(2550);
        table.Spinning=duration>TimeSpan.Zero;
        DrawGames();
        if (!table.Spinning) return;
        var current=wheel;
        current.Animate(previous,angle,duration,() =>
        {
            if (wheel!=current || !table.Spinning) return;
            table.Spinning=false;
            if (item==ActiveArcade && !shuttingDown) DrawGames();
        });
    }

    void RouletteKey(BonusGame item,Key key)
    {
        var table=item.Table;
        if (table.Spinning) return;
        var (dx,dy)=Direction(key);
        if (dx!=0 || dy!=0) table.Navigate(dx,dy);
        else if (key==Key.Space) { SpinWheel(item); return; }
        else if (key==Key.Enter) { table.Cursor ??= (5,4); table.Place(table.FocusBet); }
        else if (key==Key.Back) table.Undo();
        else if (key==Key.Delete) table.Clear();
        else if (key==Key.R) table.Repeat();
        else if (key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus)
        {
            var chips=table.Rules.Bets.Where(b=>b<=table.Left).ToArray();
            if (chips.Length==0) return;
            int delta=key is Key.Add or Key.OemPlus ? 1 : -1;
            table.SelectChip(chips[(Array.IndexOf(chips,table.Stake)+delta+chips.Length)%chips.Length]);
        }
        else return;
        DrawGames();
    }

    static string WagerName(Wager bet) => bet.Kind switch
    {
        BetKind.Split => T("Cheval","Split")+$" {bet.Value} / {bet.Other}",
        BetKind.Corner => T("Carré","Corner")+$" {bet.Value} / {bet.Value+1} / {bet.Value+3} / {bet.Value+4}",
        BetKind.Red => T("Rouge","Red"), BetKind.Black => T("Noir","Black"),
        BetKind.Even => T("Pair","Even"), BetKind.Odd => T("Impair","Odd"),
        BetKind.Low => "1–18", BetKind.High => "19–36",
        BetKind.Dozen => $"{bet.Value*12-11}–{bet.Value*12}",
        BetKind.Column => T($"Colonne {bet.Value}",$"Column {bet.Value}"),
        _ => bet.Value.ToString()
    };

    static readonly Brush[] ChipColors = [
        GameInk(255,215,132), GameInk(255,136,127), GameInk(127,196,255), GameInk(100,224,175), GameInk(224,195,255)
    ];

    static Brush ChipColor(Roulette table,int value) => ChipColors[Array.IndexOf(table.Rules.Bets,value)];

    static Border ChipMark(Roulette table,(int Total,int Top) mark)
    {
        var count=GameText(mark.Total.ToString(),10,true);
        count.Foreground=DarkInk;
        return new Border {
            Background=ChipColor(table,mark.Top), CornerRadius=new CornerRadius(8),
            BorderBrush=DarkInk, BorderThickness=new Thickness(1), IsHitTestVisible=false,
            Width=mark.Total<10 ? 14 : 16, Height=14,
            VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center,
            Child=new Viewbox { StretchDirection=StretchDirection.DownOnly,Child=count }
        };
    }

    Grid BettingFelt(Roulette table)
    {
        var grid=new Grid { Background=GameInk(12,48,41), Margin=new Thickness(0,5,0,5) };
        for(int i=0;i<14;i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for(int i=0;i<5;i++) grid.RowDefinitions.Add(new RowDefinition { Height=new GridLength(30) });
        var marks=table.Markers();
        var numbers=new Button[37];
        void Wire(Button button,Wager bet,int x,int y,int width,int height)
        {
            int amount=marks.GetValueOrDefault(bet).Total;
            string detail=$"{WagerName(bet)} · {bet.Odds}:1" + (amount>0 ? " · "+ChipText(amount) : "");
            button.ToolTip=detail+(amount>0?T("\nClic droit pour retirer un jeton","\nRight-click to remove a chip"):"");
            AutomationProperties.SetName(button,detail);
            ToolTipService.SetInitialShowDelay(button,220);
            button.IsEnabled=!table.Spinning;
            button.Click+=(_,_)=>{ table.Cursor=null; table.Place(bet); DrawGames(); };
            button.MouseRightButtonUp+=(_,e)=>{ e.Handled=true; table.Cursor=null; table.Undo(bet); DrawGames(); };
            Grid.SetRow(button,y); Grid.SetColumn(button,x);
            Grid.SetColumnSpan(button,width); Grid.SetRowSpan(button,height);
            grid.Children.Add(button);
        }
        void Add(int x,int y,int width=1,int height=1)
        {
            var bet=Roulette.Cell(x,y);
            string name=WagerName(bet);
            var mark=marks.GetValueOrDefault(bet);
            bool number=bet.Kind==BetKind.Number;
            bool picked=table.Cursor!=null && table.FocusBet==bet;
            bool landed=number && !table.Spinning && table.Result==bet.Value;
            var button=new Button {
                Style=(Style)FindResource("RouletteCell"),
                Background=number ? PocketColor(table,bet.Value) : bet.Kind switch
                {
                    BetKind.Red=>CasinoRed, BetKind.Black=>CasinoBlack, _=>FeltInk
                },
                BorderBrush=picked ? MintInk : landed ? WarmInk : mark.Total>0 ? ChipColor(table,mark.Top) : Brushes.Transparent
            };
            var face=new Grid();
            var text=GameText(bet.Kind==BetKind.Column ? "2:1" : name,number?12.5:11.5,true);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            text.TextWrapping=TextWrapping.NoWrap;
            if (mark.Total>0)
            {
                text.Margin=new Thickness(0,0,0,12);
                text.FontSize=10.5;
                var chip=ChipMark(table,mark);
                chip.Margin=new Thickness(0,12,0,0);
                face.Children.Add(chip);
            }
            face.Children.Add(text);
            if (number)
            {
                numbers[bet.Value]=button;
                // Un cheval au-dessus ou en dessous ne doit pas masquer la mise sur le numéro.
                int n=bet.Value;
                bool above=n>0 && y>0 && marks.ContainsKey(new(BetKind.Split,n,n+1));
                bool below=n>0 && y<2 && marks.ContainsKey(new(BetKind.Split,n-1,n));
                if (mark.Total>0 && (above || below))
                {
                    button.Content=new Viewbox { Child=face, StretchDirection=StretchDirection.DownOnly,
                        Margin=new Thickness(0,above?6:0,0,below?6:0) };
                }
            }
            button.Content ??= face;
            Wire(button,bet,x,y,width,height);
        }
        Add(0,0,1,3);
        for(int y=0;y<3;y++) for(int x=1;x<=13;x++) Add(x,y);
        for(int i=0;i<3;i++) Add(1+i*4,3,4);
        for(int i=0;i<6;i++) Add(1+i*2,4,2);

        // Le centre d'une zone de deux ou quatre cases reste sur la jonction à toute échelle.
        foreach (var (bet,x,y,w,h) in Roulette.Junctions())
        {
            var target=new Button {
                Style=(Style)FindResource("RouletteCell"), Margin=new Thickness(0),
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                Width=w==2 ? 11 : 16, Height=h==2 ? 11 : 20,
                Background=Brushes.Transparent, BorderBrush=Brushes.Transparent
            };
            var covered=numbers.Where((_,n)=>table.Wins(bet,n)).Select(b=>(Cell:b,Original:b.BorderBrush)).ToArray();
            target.MouseEnter+=(_,_)=>{ foreach (var part in covered) part.Cell.BorderBrush=Brushes.White; };
            target.MouseLeave+=(_,_)=>{ foreach (var part in covered) part.Cell.BorderBrush=part.Original; };
            Wire(target,bet,x,y,w,h);
            Panel.SetZIndex(target,bet.Kind==BetKind.Corner ? 2 : 1);
            if (marks.TryGetValue(bet,out var mark))
            {
                var chip=ChipMark(table,mark);
                Grid.SetRow(chip,y); Grid.SetColumn(chip,x);
                Grid.SetColumnSpan(chip,w); Grid.SetRowSpan(chip,h);
                Panel.SetZIndex(chip,3);
                grid.Children.Add(chip);
            }
        }
        return grid;
    }

    StackPanel RoundInfo(Roulette table)
    {
        var info=new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(10,0,3,0) };
        int n=table.Result;
        bool play=table.Spinning;
        var title=GameText(play ? T("En jeu","Spinning") : n<0 ? T("Faites vos jeux","Place your bets")
            : $"{n}  "+(n==0?T("Vert","Green"):table.Red(n)?T("Rouge","Red"):T("Noir","Black")),17,true);
        title.Foreground=WarmInk;
        info.Children.Add(title);
        var message=GameText(play ? T("La roue tourne…","Bets are closed") : n<0 ?
            table.Total>0 ? T("Clic droit pour retirer un jeton.","Right-click to remove a chip.") :
            T("Choisis un jeton et mise sur le tapis.","Pick a chip and place it on the table.") :
            table.Refilled ? ChipResult(table.Gain)+"\n"+T("Solde rétabli","Balance restored") : ChipResult(table.Gain),12.5,n>=0);
        message.MinHeight=36;
        AutomationProperties.SetLiveSetting(message,AutomationLiveSetting.Polite);
        if (!play && n>=0) message.Foreground=table.Gain>0 ? MintInk : table.Gain<0 ? Brushes.LightSalmon : Brushes.White;
        info.Children.Add(message);
        var recent=GameText(T("Derniers tirages","Recent spins"));
        recent.Margin=new Thickness(0,10,0,5);
        info.Children.Add(recent);
        var history=new UniformGrid { Rows=1, Columns=5, Height=27 };
        var last=table.History.ToArray();
        for(int i=0;i<5;i++)
        {
            var value=GameText(i<last.Length ? last[i].ToString() : "–",12,true);
            value.HorizontalAlignment=HorizontalAlignment.Center;
            history.Children.Add(new Border { Background=i<last.Length ? PocketColor(table,last[i]) : MutedInk,
                Child=value,Margin=new Thickness(0,0,3,0),CornerRadius=new CornerRadius(6),
                BorderBrush=i==0 && last.Length>0?WarmInk:Brushes.Transparent, BorderThickness=new Thickness(1) });
        }
        info.Children.Add(history);
        var caption=play ? T("Mise totale","Total bet")
            : table.Left==0 ? T("Tout est misé","All chips placed")
            : table.Stake>table.Left ? T("Jeton trop élevé","Pick a smaller chip")
            : T("Mise totale","Total bet");
        var total=GameText(caption,12);
        total.Margin=new Thickness(0,12,0,0);
        info.Children.Add(total);
        int sum=play ? table.LastTotal : table.Total;
        var amount=GameText(ChipText(sum),18,true);
        amount.Foreground=MintInk;
        info.Children.Add(new Viewbox { Child=amount, Height=26, StretchDirection=StretchDirection.DownOnly, HorizontalAlignment=HorizontalAlignment.Left });
        return info;
    }

    static Grid ChipToken(int amount, Brush color, bool selected)
    {
        var token=new Grid { Width=38,Height=38 };
        if (selected) token.Children.Add(new System.Windows.Shapes.Ellipse { Stroke=Brushes.White, StrokeThickness=2 });
        token.Children.Add(new System.Windows.Shapes.Ellipse { Fill=color, Margin=new Thickness(3) });
        token.Children.Add(new System.Windows.Shapes.Ellipse { Margin=new Thickness(5), Stroke=DarkInk,
            StrokeThickness=2.5,StrokeDashArray=new DoubleCollection {1.5,2.5} });
        var value=GameText(amount.ToString(),12,true);
        value.Foreground=DarkInk;
        token.Children.Add(new Viewbox { Child=value,Margin=new Thickness(7),StretchDirection=StretchDirection.DownOnly });
        return token;
    }

    void DrawRoulette(BonusGame item)
    {
        var table=item.Table;
        bool play=table.Spinning;
        if (play) arcadeRecord.Text=T("Paris fermés","Bets closed");
        else ChipHeader(item,table.Balance);
        var area=new DockPanel();
        wheel=new RouletteWheel(table);
        area.Children.Add(wheel);
        area.Children.Add(RoundInfo(table));
        GamesPanel.Children.Add(area);
        GamesPanel.Children.Add(BettingFelt(table));
        var stakes=GameLine(0);
        foreach (var amount in table.Rules.Bets)
        {
            bool selected=table.Stake==amount;
            var chip=ArcadeButton(amount.ToString(),()=>{table.SelectChip(amount); DrawGames();});
            chip.Margin=new Thickness(4,0,4,0);
            chip.Padding=new Thickness(0);
            chip.Width=chip.Height=38;
            chip.Background=Brushes.Transparent;
            chip.Content=ChipToken(amount,ChipColor(table,amount),selected);
            AutomationProperties.SetName(chip,ChipText(amount)+(selected?T(", sélectionné",", selected"):""));
            chip.ToolTip=amount>table.Left ? T("Solde disponible : ","Available balance: ")+ChipText(table.Left) : ChipText(amount)+"  (+/−)";
            ToolTipService.SetShowOnDisabled(chip,true);
            EnableGameButton(chip,!play && amount<=table.Left);
            stakes.Children.Add(chip);
        }
        GamesPanel.Children.Add(stakes);
        var actions=new Grid { Margin=new Thickness(0,4,0,3) };
        void ActionButton(string caption, string tip, Action click, bool enabled, double weight, bool primary=false)
        {
            var button=ArcadeButton(caption,click,primary);
            button.Margin=new Thickness(actions.Children.Count==0?0:5,0,0,0);
            button.Padding=new Thickness(4,6,4,6);
            button.ToolTip=tip;
            ToolTipService.SetShowOnDisabled(button,true);
            EnableGameButton(button,!play && enabled);
            Grid.SetColumn(button,actions.Children.Count);
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(weight,GridUnitType.Star) });
            actions.Children.Add(button);
        }
        bool placed=table.Total>0;
        ActionButton(T("Annuler","Undo"),T("Retirer le dernier jeton · Retour arrière","Remove last chip · Backspace"),
            ()=>{table.Undo();DrawGames();},placed,1);
        if (placed || play) ActionButton(T("Effacer","Clear"),T("Retirer toutes les mises · Suppr","Clear bets · Delete"),
            ()=>{table.Clear();DrawGames();},placed,1.12);
        else ActionButton(T("Même mise","Rebet"),T("Reprendre les mises du tour précédent · R","Repeat the last bets · R"),
            ()=>{table.Repeat();DrawGames();},table.CanRepeat,1.12);
        string label=play ? T("En jeu…","Spinning…") : T("Lancer","Spin");
        ActionButton(label,!placed && !play ? T("Place un jeton sur le tapis","Place a chip first") :
            T("Lancer · Espace","Spin · Space"),()=>SpinWheel(item),placed,1.55,true);
        GamesPanel.Children.Add(actions);
    }
}
