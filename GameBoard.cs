using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IslandBar;

// Dessin immédiat. Les cases n'ont ni contrôle WPF ni minuteur individuel.
internal sealed partial class GameBoard : FrameworkElement
{
    static SolidColorBrush Ink(uint rgb,byte alpha=255)
    {
        var b=new SolidColorBrush(Color.FromArgb(alpha,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
        b.Freeze();
        return b;
    }
    static Pen Line(Brush brush,double thickness)
    {
        var p=new Pen(brush,thickness) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    static readonly Brush[] Palette =
    [
        Ink(0x1C212F), Ink(0xFFDC94), Ink(0x344964), Ink(0xEDF9FF), Ink(0x74E4B2),
        Ink(0xFF7F84), Ink(0x92CEFF), Ink(0xFFB788), Ink(0xC5ACFF), Ink(0xFFDB7D),
        Ink(0x96E9D1), Ink(0xF796B5), Ink(0x122432), Ink(0x47566F)
    ];
    static readonly Brush Grass=Ink(0x0C2424), GrassAlt=Ink(0x13312E), Orchard=Ink(0x7DF5BE),
        Well=Ink(0x0B182A), Night=Ink(0x16132C), Clay=Ink(0x291F1B), Coal=Ink(0x131722),
        Eye=Ink(0xF3FFF5), Berry=Ink(0xFF697B), Orb=Ink(0xFF6983,54), Flare=Ink(0x70DFFF,54),
        WallLight=Ink(0xA6A1FF);
    static readonly Brush[] Fusion = [ Ink(0xFFF0C9), Ink(0xFFD16D), Ink(0xFF9C7F), Ink(0xFF778C), Ink(0xE2A3FF),
        Ink(0xB9AAFF), Ink(0x93C5FA), Ink(0x72E4D7), Ink(0xBCED87), Ink(0xD5F882), Ink(0xFFFFFF) ];
    static readonly Brush Back=Ink(0x0F1922), Glass=Ink(0xFFFFFF,22), Glint=Ink(0xFFFFFF,63),
        Shadow=Ink(0x07121F,68), Ice=Ink(0x62DCFF), Highlight=Ink(0xFFFFFF,42);
    static readonly Pen Rim=Line(Ink(0xC5E6FC,33),1), Ghost=Line(Ink(0xFFFFFF,145),1.1),
        Leaf=Line(Palette[4],2.4), Rail=Line(WallLight,2.4), RailLight=Line(Ink(0x433C93),5.5),
        FlagPole=Line(Eye,1.8), BombSpoke=Line(Back,1.8);
    static readonly Geometry Flag = Geometry.Parse("M-3 -8 L8 -4 -3 0Z");
    static readonly Pen[] Landings = Palette.Select(b => Line(b, 1.1)).ToArray();
    static readonly Typeface Face=new(new FontFamily("Segoe UI Variable Display, Segoe UI, Segoe UI Symbol"),
        FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);

    GridGame game;
    internal GridGame Game
    {
        get => game;
        set { game = value; hover = null; terrain = null; EndMove(); InvalidateVisual(); }
    }
    (int X,int Y)? hover;

    (double Size, double Left, double Top) Layout(GridGame game)
    {
        var size=Math.Floor(Math.Min((ActualWidth-8)/game.Columns,(ActualHeight-8)/game.Rows));
        return (size, Math.Round((ActualWidth-size*game.Columns)/2),Math.Round((ActualHeight-size*game.Rows)/2));
    }

    internal (int X,int Y)? CellAt(Point point)
    {
        if(Game is not { } game) return null;
        var (size,left,top)=Layout(game);
        if(size<1) return null;
        var x=(int)Math.Floor((point.X-left)/size);
        var y=(int)Math.Floor((point.Y-top)/size);
        return x>=0 && y>=0 && x<game.Columns && y<game.Rows ? (x,y) : null;
    }

    internal void Mark(int x, int y)
    {
        hover = (x,y);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(Game is not Mines { Over:false }) return;
        var next=CellAt(e.GetPosition(this));
        if(next==hover) return;
        hover=next;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if(hover!=null) { hover=null; InvalidateVisual(); }
    }

    static void Tile(DrawingContext dc,Rect cell,Brush fill,double rad)
    {
        dc.DrawRoundedRectangle(fill,null,cell,rad,rad);
        dc.DrawRoundedRectangle(Shadow,null,new Rect(cell.X+rad*.4,cell.Bottom-2,cell.Width-rad*.8,1.8),1,1);
        dc.DrawRoundedRectangle(Glint,null,new Rect(cell.X+rad*.6,cell.Y+1,cell.Width-rad*1.2,1.3),1,1);
    }

    DrawingGroup terrain;
    Rect terrainArea;

    // Sol et murs restent identiques pendant la partie, même quand le serpent avance à 60 images/s.
    DrawingGroup Terrain(GridGame grid, Rect area, double size)
    {
        if (terrain != null && terrainArea == area) return terrain;
        terrainArea = area;
        terrain = new DrawingGroup();
        using (var d = terrain.Open())
        {
            var rails = new StreamGeometry();
            using (var path = rails.Open())
            {
                bool Wall(int x, int y) => x >= 0 && y >= 0 && x < grid.Columns && y < grid.Rows && grid.Cell(x,y) == GridGame.Wall;
                for (int y = 0; y < grid.Rows; y++)
                for (int x = 0; x < grid.Columns; x++)
                {
                    var p = new Point(area.Left + x*size, area.Top + y*size);
                    if (grid is Snake && (x+y)%2 == 0)
                        d.DrawRoundedRectangle(GrassAlt, null, new Rect(p, new Size(size,size)), 2, 2);
                    if (grid is Blocks)
                        d.DrawRoundedRectangle(Glass, null, new Rect(p.X+.6,p.Y+.6,size-1.2,size-1.2), 2, 2);
                    if (grid is not Maze || !Wall(x,y)) continue;
                    p += new Vector(size/2,size/2);
                    void Segment(Vector length)
                    {
                        path.BeginFigure(p, false, false);
                        path.LineTo(p + length, true, false);
                    }
                    if (Wall(x+1,y)) Segment(new Vector(size,0));
                    if (Wall(x,y+1)) Segment(new Vector(0,size));
                    if (!Wall(x-1,y) && !Wall(x+1,y) && !Wall(x,y-1) && !Wall(x,y+1))
                        d.DrawEllipse(WallLight, null, p, size*.17, size*.17);
                }
            }
            if (grid is Maze)
            {
                d.DrawGeometry(null, RailLight, rails);
                d.DrawGeometry(null, Rail, rails);
            }
        }
        terrain.Freeze();
        return terrain;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        if(Game is not { } g) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var (s,left,top)=Layout(g);
        if(s<5) return;
        double dip=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var area=new Rect(left,top,s*g.Columns,s*g.Rows);
        var rim=area;
        rim.Inflate(4,4);
        var field = g switch { Snake => Grass, Blocks => Well, Maze => Night, Merge => Clay, _ => Coal };
        dc.DrawRoundedRectangle(field, Rim, rim, 11, 11);
        var phase = (double)GetValue(PhaseProperty);
        Point Center(int x,int y)=>new(left+(x+.5)*s,top+(y+.5)*s);
        void Text(string label,Point point,double size,Brush ink)
        {
            var text=new FormattedText(label,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Face,size,ink,dip);
            dc.DrawText(text,new Point(point.X-text.Width/2,point.Y-text.Height/2));
        }
        void Diamond(Point p,double r,Brush brush)
        {
            var rect=new Rect(p.X-r,p.Y-r,2*r,2*r);
            dc.PushTransform(new RotateTransform(45,p.X,p.Y));
            dc.DrawRoundedRectangle(brush,null,rect,r*.32,r*.32);
            dc.Pop();
        }

        if (g is Snake or Maze or Blocks) dc.DrawDrawing(Terrain(g,area,s));
        for(int y=0;g is not Snake && y<g.Rows;y++)
        for(int x=0;x<g.Columns;x++)
        {
            var cell=new Rect(left+x*s,top+y*s,s,s);
            Point p=Center(x,y);
            var value=g.Cell(x,y);
            if(g is Maze maze)
            {
                if (value==GridGame.Dot)
                {
                    if(maze.Crystal(x,y))
                    {
                        dc.DrawEllipse(Flare,null,p,s*.46,s*.46);
                        Diamond(p,s*.26,Ice);
                        Diamond(p,s*.11,Eye);
                    }
                    else dc.DrawEllipse(Palette[1],null,p,s*.102,s*.102);
                }
                else if(value==GridGame.White)
                {
                    if(maze.Shield>0) dc.DrawEllipse(Glass,Ghost,p,s*.49,s*.49);
                    dc.DrawEllipse(Flare, null, p, s*.55, s*.55);
                    Diamond(p,s*.34,maze.Shield>0?Ice:Orchard);
                    dc.DrawEllipse(Back,null,p,s*.10,s*.10);
                }
                else if(value==GridGame.Red)
                {
                    dc.DrawEllipse(Orb,null,p,s*.47,s*.47);
                    dc.DrawEllipse(Berry,null,p,s*.36,s*.36);
                    dc.DrawRoundedRectangle(Back,null,new Rect(p.X-s*.22,p.Y-s*.07,s*.44,s*.14),2,2);
                }
                continue;
            }
            if(g is Blocks)
            {
                if(value!=0) { cell.Inflate(-.7,-.7); Tile(dc,cell,Palette[value],3); }
                continue;
            }

            if (g is Merge)
            {
                cell.Inflate(-2.5, -2.5);
                dc.DrawRoundedRectangle(Glass, null, cell, 10, 10);
                continue;
            }

            // Démineur : cases ouvertes en retrait, fanions en relief et halo sur la case pointée.
            cell.Inflate(-1.1, -1.1);
            if (value == 0) dc.DrawRoundedRectangle(Palette[0],null,cell,4,4);
            else Tile(dc,cell,Palette[value],5);
            if (hover == (x,y) && !g.Over) dc.DrawRoundedRectangle(Highlight,Ghost,cell,5,5);
            if (g.Label(x,y) is { } mark)
            {
                if (mark == "⚑")
                {
                    dc.PushTransform(new TranslateTransform(p.X, p.Y));
                    dc.DrawGeometry(Berry, null, Flag);
                    dc.DrawLine(FlagPole, new Point(-3,-8), new Point(-3,7));
                    dc.DrawLine(FlagPole, new Point(-7,7), new Point(1,7));
                    dc.Pop();
                }
                else Text(mark,p,s*.55,Palette[g.Ink(x,y)]);
            }
            else if (value is GridGame.Green or GridGame.Red)
            {
                dc.DrawEllipse(Back,null,p,s*.215,s*.215);
                for (int i=0; i<4; i++)
                {
                    var r = new Vector(Math.Cos(i*Math.PI/4)*s*.31, Math.Sin(i*Math.PI/4)*s*.31);
                    dc.DrawLine(BombSpoke,p-r,p+r);
                }
                dc.DrawEllipse(Glint,null,p-new Vector(1.7,1.7),1.6,1.6);
            }
        }

        if (g is Merge merge)
        {
            void Number(int number, Point p, double scale)
            {
                double half = (s*.5 - 2.5) * scale;
                if (half < 4) return;
                var cell = new Rect(p.X-half, p.Y-half, half*2, half*2);
                Tile(dc,cell,Fusion[(int.Log2(number)-1) % Fusion.Length],Math.Min(11,half*.45));
                var label = number.ToString(System.Globalization.CultureInfo.CurrentCulture);
                Text(label, p, Math.Min(s*.51,s*1.35/label.Length)*scale,Palette[GridGame.Dark]);
            }
            if (phase < .73 && slides.Count > 0)
            {
                var t = 1 - Math.Pow(1 - phase/.73, 3);
                foreach (var tile in slides)
                {
                    var from = Center(tile.From.X, tile.From.Y);
                    var to = Center(tile.To.X, tile.To.Y);
                    Number(tile.Value, from + (to-from)*t, 1);
                }
            }
            else
            {
                for (int y=0;y<merge.Rows;y++)
                for (int x=0;x<merge.Columns;x++)
                {
                    var number = merge.NumberAt(x,y);
                    if (number == 0) continue;
                    var t = Math.Clamp((phase-.73)/.27,0,1);
                    double scale = 1;
                    if (t < 1 && slides.Count != 0)
                    {
                        int hits = slides.Count(tile => tile.To == (x,y));
                        scale = hits == 0 ? .55 + .45*t : hits > 1 ? 1+.08*Math.Sin(Math.PI*t) : 1;
                    }
                    Number(number, Center(x,y), scale);
                }
            }
        }
        if(g is Snake snake)
        {
            Point? previous=null;
            var (dx,dy) = snake.Heading;
            Point center = default;
            int index=0;
            foreach(var (x,y) in snake.Body)
            {
                Point p=Center(x,y);
                if (index == 0)
                {
                    p -= new Vector(dx, dy) * (s * (1 - phase));
                    center = p;
                }
                double radius=s*.39;
                if(previous is { } prev)
                {
                    var path=new Rect(prev,p);
                    path.Inflate(radius,radius);
                    dc.DrawRoundedRectangle(Palette[4],null,path,radius,radius);
                }
                if(index++>0) dc.DrawEllipse(Shadow,null,p,1.45,1.45);
                previous=p;
            }
            if (phase < 1 && oldTail is { } tail && previous is Point last)
            {
                Point origin = Center(tail.X, tail.Y);
                var join = new Rect(origin + (last-origin)*phase,last);
                join.Inflate(s*.39,s*.39);
                dc.DrawRoundedRectangle(Palette[4],null,join,s*.39,s*.39);
            }
            dc.DrawEllipse(Orchard,null,center,s*.49,s*.49);
            foreach (int side in new[] {-1,1})
            {
                var eye = center + new Vector(dx*.16 - dy*.205*side, dy*.16 + dx*.205*side)*s;
                dc.DrawEllipse(Eye,null,eye,s*.154,s*.154);
                dc.DrawEllipse(Back,null,eye + new Vector(dx,dy)*(.045*s),s*.09,s*.09);
            }
            if(!snake.Won)
            {
                var f=Center(snake.Food.X,snake.Food.Y);
                dc.DrawEllipse(Orb,null,f,s*.49,s*.49);
                dc.DrawLine(Leaf,new Point(f.X,f.Y-s*.23),new Point(f.X+s*.17,f.Y-s*.41));
                dc.DrawEllipse(Berry,null,f,s*.35,s*.34);
                dc.DrawEllipse(Palette[3],null,new Point(f.X-s*.12,f.Y-s*.1),s*.07,s*.07);
            }
        }
        if(g is Blocks blocks)
        {
            if(!blocks.Over)
            {
                var landing=blocks.LandingY;
                foreach(var (dx,dy) in blocks.Active)
                {
                    int x=blocks.Column+dx,y=landing+dy;
                    if(y<0 || blocks.Cell(x,y)!=0) continue;
                    dc.DrawRoundedRectangle(Glass,Landings[blocks.Color],new Rect(left+x*s+1.5,top+y*s+1.5,s-3,s-3),3,3);
                }
            }
            void Preview(double cx,string title,int kind)
            {
                double cy=area.Top+area.Height*.31;
                Text(title,new Point(cx,cy-38),11,Palette[3]);
                dc.DrawRoundedRectangle(Glass,Rim,new Rect(cx-37,cy-25,74,50),10,10);
                if(kind<0) { Text("–",new Point(cx,cy),16,Palette[3]); return; }
                var coords=blocks.Shape(kind);
                int min=0,max=0,bottom=0;
                foreach(var (x,y) in coords) { min=Math.Min(min,x); max=Math.Max(max,x); bottom=Math.Max(bottom,y); }
                foreach(var (x,y) in coords)
                    Tile(dc,new Rect(cx+(x-(min+max)*.5)*13-6,cy+(y-bottom*.5)*13-6,12,12),Palette[kind+GridGame.White],2.8);
            }
            if(left>=85)
            {
                Preview(left*.5,Strings.T("Réserve","Hold"),blocks.Held);
                Preview(ActualWidth-left*.5,Strings.T("Suivante","Next"),blocks.Next);
                Text(blocks.CanHold?"C":"✓",new Point(left*.5,top+area.Height*.31+41),12,Palette[4]);
                Text(Strings.T("Lignes","Lines"),new Point(ActualWidth-left*.5,top+area.Height*.65),11,Palette[3]);
                Text(blocks.Lines.ToString(System.Globalization.CultureInfo.CurrentCulture),new Point(ActualWidth-left*.5,top+area.Height*.65+23),19,Palette[4]);
            }
        }
    }
}
