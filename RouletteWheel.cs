using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IslandBar;

internal sealed class RouletteWheel : FrameworkElement
{
    const double Slice = 360d/37;
    static readonly Point Center = new(120,120);
    static readonly Typeface Face = new(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
    static readonly DependencyProperty TravelProperty = DependencyProperty.Register("Travel",typeof(double),
        typeof(RouletteWheel),new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush Gold = Ink(239,201,133), Dark = Ink(19,27,32), Red = Ink(181,42,58),
        Green = Ink(12,132,88), Brass = Ink(143,94,44);
    static readonly Brush Metal = Freeze(new LinearGradientBrush(new GradientStopCollection {
        new(Ink(125,77,32).Color,0), new(Ink(255,230,174).Color,.28), new(Ink(173,112,54).Color,.51),
        new(Ink(245,201,120).Color,.78),new(Ink(120,72,32).Color,1)},45));
    static readonly Brush Ivory = Sphere(Colors.White, Color.FromRgb(197,184,158));
    static readonly Brush Cap = Sphere(Color.FromRgb(255,238,186),Color.FromRgb(139,78,24));
    static readonly ConditionalWeakTable<ArcadeRules,DrawingGroup> Rings = new();
    readonly DrawingGroup ring;
    readonly Roulette table;
    double start, sweep, launch, distance, lift;

    static T Freeze<T>(T value) where T:Freezable { value.Freeze(); return value; }
    static SolidColorBrush Ink(byte r, byte g, byte b) => Freeze(new SolidColorBrush(Color.FromRgb(r,g,b)));
    static Brush Sphere(Color inner, Color outer) => Freeze(new RadialGradientBrush(inner,outer)
        { GradientOrigin=new Point(.32,.23), RadiusX=.64, RadiusY=.64 });

    static Point PointAt(double angle, double radius)
    {
        var rad=angle*Math.PI/180;
        return new Point(120+Math.Sin(rad)*radius,120-Math.Cos(rad)*radius);
    }

    static DrawingGroup MakeRing(ArcadeRules rules)
    {
        var drawing = new DrawingGroup();
        var wedge = new StreamGeometry();
        using (var shape = wedge.Open())
        {
            shape.BeginFigure(Center,true,true);
            shape.LineTo(PointAt(-Slice/2,104),true,false);
            shape.ArcTo(PointAt(Slice/2,104),new Size(104,104),0,false,SweepDirection.Clockwise,true,false);
        }
        var edge=new Pen(Brass,.7);
        using (var d=drawing.Open())
        {
            for (int i=0;i<37;i++)
            {
                var n=rules.Wheel[i];
                d.PushTransform(new RotateTransform(i*Slice,120,120));
                d.DrawGeometry(n==0?Green:rules.Reds.Contains(n)?Red:Dark,edge,wedge);
                var t=new FormattedText(n.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,Face,10.8,Brushes.White,1.5);
                d.DrawText(t,new Point(120-t.Width/2,26-t.Height/2));
                d.DrawLine(new Pen(Gold,1.25),PointAt(-Slice/2,66),PointAt(-Slice/2,84));
                d.Pop();
            }
            d.DrawEllipse(null,new Pen(Gold,1.3),Center,104,104);
            d.DrawEllipse(null,new Pen(Gold,1.2),Center,84,84);
            d.DrawEllipse(Sphere(Color.FromRgb(29,102,79),Color.FromRgb(5,37,35)),new Pen(Metal,3),Center,65,65);
            d.DrawEllipse(null,new Pen(Brass,1),Center,60,60);
            d.DrawEllipse(null,new Pen(Brass,.8),Center,47,47);
            for (int i=0;i<8;i++) d.DrawEllipse(Cap,null,PointAt(45*i,54),2.1,2.1);
            for (int i=0;i<4;i++)
            {
                var end=PointAt(90*i-45,35);
                d.DrawLine(new Pen(Brass,7),Center,end);
                d.DrawLine(new Pen(Gold,3),Center,end);
                d.DrawEllipse(Cap,new Pen(Brass,1),end,6.6,6.6);
            }
            d.DrawEllipse(Metal,new Pen(Brass,1.5),Center,17,17);
            d.DrawEllipse(Cap,new Pen(Gold,1),Center,11,11);
        }
        return Freeze(drawing);
    }

    internal RouletteWheel(Roulette table)
    {
        this.table=table;
        Width=Height=212;
        ring=Rings.GetValue(table.Rules,MakeRing);
        start=table.Rotation;
    }

    internal void Animate(int from, int angle, TimeSpan time, Action done)
    {
        start=angle;
        sweep=720+(table.Rotation-angle+360)%360;
        launch=angle+from*Slice;
        lift=table.History.Any() ? 34 : 0;
        // La bille roule à contre-sens avant de se caler dans la case mobile.
        distance=1440+((from-table.Index)*Slice+360)%360;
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
        dc.DrawEllipse(Metal,null,Center,119,119);
        dc.DrawEllipse(Ink(52,36,28),new Pen(Brass,1),Center,115,115);
        dc.DrawEllipse(null,new Pen(Gold,.65),Center,113,113);
        double turn=sweep*(1-Math.Pow(1-p,2.3));
        dc.PushTransform(new RotateTransform(start+turn,120,120));
        dc.DrawDrawing(ring);
        dc.Pop();
        double fall=Math.Clamp((p-.57)/.25,0,1);
        double settle=Math.Clamp((p-.77)/.23,0,1);
        double bounce=Math.Sin(settle*3*Math.PI)*(1-settle);
        double radius=109-lift*Math.Pow(Math.Max(0,1-p/.07),2)-34*fall*fall*(3-2*fall)+Math.Abs(bounce)*9;
        double angle=launch+turn-distance*(1-Math.Pow(1-Math.Min(p/.83,1),2.05))+bounce*4;
        if (p>=1)
        {
            angle=table.Rotation+table.Index*Slice;
            if (table.Result>=0)
            {
                dc.PushTransform(new RotateTransform(angle,120,120));
                dc.DrawEllipse(null,new Pen(Gold,1.6),new Point(120,45),6.2,7.3);
                dc.Pop();
            }
            else radius=109;
        }
        var point=PointAt(angle,radius);
        dc.DrawEllipse(Dark,null,point+new Vector(.9,1.6),5,5);
        dc.DrawEllipse(Ivory,null,point,4.7,4.7);
        dc.Pop();
    }
}
