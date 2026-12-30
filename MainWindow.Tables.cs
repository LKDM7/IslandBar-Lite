using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    void ChipHeader(BonusGame item, int balance)
    {
        arcadeRecord.Text = ChipText(balance);
        int score = settings.LiteScores.GetValueOrDefault(item.Id);
        int rounds = settings.LiteRounds.GetValueOrDefault(item.Id);
        arcadeRecord.ToolTip = T($"Record {score} · {rounds} parties terminées",$"Best {score} · {rounds} rounds completed");
    }

    void CardKey(LibraryGame item, Key key)
    {
        var hand = item.Cards;
        if (key == Key.Space && !hand.Playing) hand.Deal();
        else if (key == Key.Space) hand.Hit();
        else if (key == Key.Enter && hand.Playing) hand.Stand();
        else if (key == Key.D && hand.CanDouble) hand.DoubleDown();
        else return;
        if (!hand.Playing) RecordGame(item,hand.Chips);
        DrawGames();
    }

    static Border PlayingCard(Card card)
    {
        bool hidden = card == null || card.Hidden;
        var face = new Grid();
        if (hidden)
        {
            var back = new Border
            {
                BorderThickness=new Thickness(1.2), BorderBrush=GameInk(117,192,179),
                Margin=new Thickness(5), CornerRadius=new CornerRadius(5)
            };
            var diamond = new Border
            {
                Width=21,Height=21,BorderThickness=new Thickness(2), BorderBrush=MintInk,
                RenderTransform=new RotateTransform(45),RenderTransformOrigin=new Point(.5,.5),
                Child=new Border { Margin=new Thickness(4), Background=MintInk }
            };
            face.Children.Add(back);
            face.Children.Add(diamond);
        }
        else
        {
            var tint = card.Red ? GameInk(181,42,58) : GameInk(20,33,45);
            var rank = GameText(card.Face,18,true);
            rank.VerticalAlignment=VerticalAlignment.Top;
            rank.Margin=new Thickness(6,1,0,0);
            rank.Foreground=tint;
            var suit = GameText(card.Suit.ToString(),30,true);
            suit.Foreground=tint;
            suit.HorizontalAlignment=HorizontalAlignment.Center;
            suit.Margin=new Thickness(0,10,0,0);
            face.Children.Add(rank);
            face.Children.Add(suit);
        }
        var body = new Border
        {
            Width=61,Height=84,CornerRadius=new CornerRadius(8),Child=face,
            Background=hidden ? GameInk(22,80,74) : Brushes.WhiteSmoke,
            BorderBrush=hidden ? MintInk : Brushes.Gainsboro, BorderThickness=new Thickness(1)
        };
        AutomationProperties.SetName(body,hidden ? T("Carte cachée","Hidden card") : card.Text);
        return body;
    }

    static void DrawHand(Panel table,string label,List<Card> hand)
    {
        var text=GameText(hand.Count==0 ? label : $"{label} · {Blackjack.Value(hand.Where(c=>!c.Hidden))}",13,true);
        text.Margin=new Thickness(0,3,0,4);
        text.HorizontalAlignment=HorizontalAlignment.Center;
        table.Children.Add(text);
        int count=Math.Max(2,hand.Count);
        double spacing=Math.Min(68,278d/(count-1));
        var row=new Canvas { Width=61+spacing*(count-1),Height=87,HorizontalAlignment=HorizontalAlignment.Center };
        for(int i=0;i<count;i++)
        {
            var card=PlayingCard(i<hand.Count ? hand[i] : null);
            Canvas.SetLeft(card,i*spacing);
            row.Children.Add(card);
        }
        table.Children.Add(row);
    }

    void DrawCards(LibraryGame item)
    {
        var hand=item.Cards;
        ChipHeader(item, hand.Chips);
        var table = new StackPanel();
        DrawHand(table,T("Croupier","Dealer"),hand.Dealer);
        DrawHand(table,T("Toi","You"),hand.Player);
        GamesPanel.Children.Add(new Border
        {
            Background=GameInk(17,54,49), CornerRadius=new CornerRadius(14),
            Padding=new Thickness(4,6,4,8),Child=table
        });
        var bar=GameLine();
        if (hand.Playing)
        {
            ResultText(GamesPanel,T($"Mise · {ChipText(hand.Stake)}",$"Bet · {ChipText(hand.Stake)}"));
            bar.Children.Add(ArcadeButton(T("Tirer","Hit"),()=>CardKey(item,Key.Space),true));
            bar.Children.Add(ArcadeButton(T("Rester","Stand"),()=>CardKey(item,Key.Enter)));
            var doubleDown=ArcadeButton(T("Doubler","Double"),()=>CardKey(item,Key.D));
            EnableGameButton(doubleDown,hand.CanDouble);
            bar.Children.Add(doubleDown);
        }
        else
        {
            if(hand.Player.Count>0) ResultText(GamesPanel, ChipResult(hand.Won),hand.Won);
            else ResultText(GamesPanel,T($"Mise · {ChipText(hand.Bet)}",$"Bet · {ChipText(hand.Bet)}"));
            var caption=hand.Chips<hand.Bet ? T($"Repartir avec {ChipText(hand.Purse)}",$"Reset to {ChipText(hand.Purse)}") : T("Distribuer","Deal");
            bar.Children.Add(ArcadeButton(caption,()=>CardKey(item,Key.Space),true));
        }
        GamesPanel.Children.Add(bar);
    }

}
