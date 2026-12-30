using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

internal sealed class RouletteWheel : FrameworkElement
{
    const double Slice = 360d/37;
    static readonly Point Center = new(120,120);
    static readonly Typeface Face = new(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    static readonly DependencyProperty TravelProperty = DependencyProperty.Register("Travel",typeof(double),
        typeof(RouletteWheel),new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush Gold = Ink(235,197,122), Dark = Ink(25,33,38), Red = Ink(163,49,60),
        Green = Ink(23,120,87), Felt = Ink(15,54,49), Brass = Ink(155,113,62);
    readonly DrawingGroup ring = new();
    readonly Roulette table;
    double start, sweep;
    static SolidColorBrush Ink(byte r, byte g, byte b)
    {
        var ink = new SolidColorBrush(Color.FromRgb(r,g,b));
        ink.Freeze();
        return ink;
    }

    static Point PointAt(double angle, double radius)
    {
        var rad = angle * Math.PI / 180;
        return new Point(120+Math.Sin(rad)*radius,120-Math.Cos(rad)*radius);
    }

    static void Label(DrawingContext dc, string label, double top, double size, Brush ink)
    {
        var t = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,Face,size,ink,1);
        dc.DrawText(t,new Point(120-t.Width/2,top-t.Height/2));
    }

    internal RouletteWheel(Roulette table)
    {
        this.table=table;
        Width=Height=236;
        var wedge = new StreamGeometry();
        using (var shape = wedge.Open())
        {
            shape.BeginFigure(Center,true,true);
            shape.LineTo(PointAt(-Slice/2,106),true,false);
            shape.ArcTo(PointAt(Slice/2,106),new Size(106,106),0,false,SweepDirection.Clockwise,true,false);
        }
        var edge=new Pen(Brass,.7);
        using (var d=ring.Open())
        {
            d.DrawEllipse(Dark,new Pen(Gold,2),Center,115,115);
            d.DrawEllipse(Brass,new Pen(Gold,1),Center,107,107);
            for (int i=0;i<37;i++)
            {
                var n = table.Rules.Wheel[i];
                d.PushTransform(new RotateTransform(i*Slice,120,120));
                d.DrawGeometry(n==0?Green:table.Red(n)?Red:Dark,edge,wedge);
                Label(d,n.ToString(CultureInfo.CurrentCulture),26,9.7,Brushes.White);
                d.DrawLine(new Pen(Gold,1.3),PointAt(-Slice/2,68),PointAt(-Slice/2,82));
                d.Pop();
            }
            d.DrawEllipse(null,new Pen(Gold,1.1),Center,83,83);
            d.DrawEllipse(Felt,new Pen(Gold,1.8),Center,66,66);
            d.DrawEllipse(null,new Pen(Brass,1),Center,61,61);
            for (int i=0;i<8;i++) d.DrawEllipse(Gold,null,PointAt(45*i,54),1.6,1.6);
        }
        ring.Freeze();
        start=-table.Index*Slice;
    }

    internal void Animate(int from, TimeSpan time, Action done)
    {
        start=-from*Slice;
        sweep=3*360+((from-table.Index)*Slice+360)%360;
        var move = new DoubleAnimation(0,1,time) { FillBehavior=FillBehavior.Stop };
        move.Completed += (_,_)=>done();
        Timeline.SetDesiredFrameRate(move,60);
        BeginAnimation(TravelProperty, move);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double p=(double)GetValue(TravelProperty);
        double scale=ActualWidth/240;
        dc.PushTransform(new ScaleTransform(scale,scale));
        dc.PushTransform(new RotateTransform(start+sweep*(1-Math.Pow(1-p,3)),120,120));
        dc.DrawDrawing(ring);
        dc.Pop();
        double fall=Math.Clamp((p-.64)/.30,0,1);
        var point=PointAt(-360*5*(1-Math.Pow(1-p,2.1)),110-35*fall);
        dc.DrawEllipse(Dark,null,point+new Vector(1,1.5),4.8,4.8);
        dc.DrawEllipse(Brushes.WhiteSmoke,new Pen(Gold,1),point,4.5,4.5);
        if (table.Result>=0 && p>=1)
        {
            var n=table.Result;
            dc.DrawEllipse(n==0?Green:table.Red(n)?Red:Dark,new Pen(Gold,1.2),Center,35,35);
            Label(dc,n.ToString(CultureInfo.CurrentCulture),119,32,Brushes.White);
        }
        else
        {
            for (int i=0;i<4;i++)
            {
                var end=PointAt(90*i-45+p*360,30);
                dc.DrawLine(new Pen(Brass,5),Center,end);
                dc.DrawEllipse(Gold,null,end,6,6);
            }
            dc.DrawEllipse(Brass,new Pen(Gold,2),Center,13,13);
            dc.DrawEllipse(Gold,null,Center,7,7);
        }
        dc.Pop();
    }
}
