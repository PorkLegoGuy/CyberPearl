using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PearlLite
{
    // 以统一字宽、切角和连笔构成仪表数字，避免读数变化时横向抖动。
    internal static class Digits
    {
        static readonly Point[][] outlines={
            Path(3,0,14,0,16,2,16,16,14,18,2,18,0,16,0,2,2,0,4,0),
            Path(4,0,7,0,9,2,9,18),
            Path(0,0,14,0,16,2,16,7,14,9,2,9,0,11,0,18,16,18),
            Path(0,0,14,0,16,2,16,7,14,9,16,11,16,16,14,18,0,18),
            Path(0,0,0,9,2,11,16,11),
            Path(16,0,0,0,0,9,14,9,16,11,16,16,14,18,0,18),
            Path(15,0,2,0,0,2,0,16,2,18,14,18,16,16,16,11,14,9,0,9),
            Path(0,0,16,0,16,2,6,18),
            Path(3,0,14,0,16,2,16,7,14,9,16,11,16,16,14,18,2,18,0,16,0,11,2,9,0,7,0,2,2,0,4,0),
            Path(1,18,14,18,16,16,16,2,14,0,2,0,0,2,0,7,2,9,16,9)
        };
        static Point[] Path(params int[] xy){var pts=new Point[xy.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new Point(xy[i*2],xy[i*2+1]);return pts;}
        static int Width(char c){return c=='.'||c==':'?8:c==','?8:22;}
        public static void Print(Graphics g,string text,Font unit,Rectangle area,Color ink,int height,bool right) {
            if(string.IsNullOrEmpty(text))return;
            int n=0,w=0;
            while(n<text.Length && "0123456789.,:".IndexOf(text[n])>=0)w+=Width(text[n++]);
            if(n==0){Palette.Label(g,text,unit,ink,area,right?TextFormatFlags.Right:TextFormatFlags.Left);return;}
            string suffix=text.Substring(n).Trim();
            int extra=suffix.Length==0?0:TextRenderer.MeasureText(g,suffix,unit,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width+Ui.Px(7);
            float k=Math.Min(height/20f,Math.Max(1,area.Width-extra)/(float)w);
            float x=right?area.Right-extra-w*k:area.X,y=area.Top+area.Height*.5f-9*k;
            var state=g.Save();g.TranslateTransform(x+1.2f*k,y);g.ScaleTransform(k,k);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(ink,2.15f){LineJoin=LineJoin.Bevel})using(var brush=new SolidBrush(ink))
            for(int i=0;i<n;i++) {
                char c=text[i];
                if(c>='0' && c<='9'){
                    g.DrawLines(pen,outlines[c-'0']);
                    if(c=='1')g.DrawLine(pen,2,18,15,18);
                    if(c=='3'||c=='8')g.DrawLine(pen,c=='3'?4:2,9,14,9);
                    if(c=='4')g.DrawLine(pen,13,0,13,19);
                } else if(c==':') {g.FillRectangle(brush,0,4,2.7f,2.7f);g.FillRectangle(brush,0,12,2.7f,2.7f);}
                else {g.FillRectangle(brush,0,16,3,3);if(c==',')g.DrawLine(pen,2,18,0,21);}
                g.TranslateTransform(Width(c),0);
            }
            g.Restore(state);
            if(extra>0)Palette.Label(g,suffix,unit,ink,new Rectangle((int)(x+w*k)+Ui.Px(3),(int)(y+19*k)-unit.Height,extra,unit.Height));
        }
    }

    internal sealed class TimeMeter : Label
    {
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(Ui.Bar);
            Digits.Print(e.Graphics,Text,Font,new Rectangle(Ui.Px(20),0,Width-Ui.Px(20),Height),Ui.Accent,Ui.Px(14),false);
        }
    }

    internal static class Palette
    {
        public static Color Blue { get { return Ui.Accent; } }
        public static Color Gold { get { return Ui.Accent; } }
        public static Color Violet { get { return Ui.Accent; } }
        public static Color Accent(int i) { return Ui.Accent; }
        public static void Label(Graphics g,string text,Font font,Color color,Rectangle rect,TextFormatFlags align=TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g,text,font,rect,color,align|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
        }
        public static void Box(Graphics g,Rectangle rect,Color fill,Color edge,int radius)
        {
            if(rect.Width<3 || rect.Height<3)return;
            radius=1;
            using(var shape=Shapes.Round(rect,radius)) using(var brush=new SolidBrush(fill)) using(var pen=new Pen(edge)) {g.FillPath(brush,shape);g.DrawPath(pen,shape);}
        }
        public static void Panel(Graphics g,Control c)
        {
            g.Clear(MainWindow.Background); g.SmoothingMode=SmoothingMode.AntiAlias;
            Box(g,new Rectangle(0,0,c.Width-1,c.Height-1), MainWindow.Surface,MainWindow.Border,13);
        }
    }

    internal abstract class DrawingPanel : Control
    {
        protected static int D(int units) { return Ui.Px(units); }
        protected Font Face(string family, float size, FontStyle style=FontStyle.Regular)
        {
            return ((MainWindow)FindForm()).Typefaces.Get(family,size,style);
        }
    }

    internal sealed class BrandPanel : DrawingPanel
    {
        public BrandPanel() { DoubleBuffered=true; ResizeRedraw=true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode=SmoothingMode.AntiAlias;
            int d=D(28); PearlMark.Draw(g,D(12),(Height-d)/2,d,Ui.Accent);
            Palette.Label(g,"CyberPearl",Face(Ui.Latin,10.5f,FontStyle.Bold),Ui.Ink,new Rectangle(D(45),0,Width-D(45),Height));
        }
    }

    internal sealed class MetricCard : DrawingPanel
    {
        string number="—", note=""; readonly string title; readonly int icon; bool hot;
        public MetricCard(string text,bool main):this(text, main?0:1) { icon=-1; Cursor=Cursors.Default; }
        public MetricCard(string text,int kind)
        {
            Dock=DockStyle.Fill; Margin=new Padding(0,0,10,0); ResizeRedraw=DoubleBuffered=true; title=text; icon=kind;
            AccessibleName=text; BackColor=MainWindow.Background; Cursor=Cursors.Hand;
        }
        public void Set(string value,string detail){if(value==number&&note==detail)return; number=value;note=detail;AccessibleDescription=number+"  "+note;Invalidate();}
        protected override void OnMouseEnter(EventArgs e){if(icon>=0){hot=true;Invalidate();}base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<20||Height<20)return;
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(BackColor);
            int pad=Math.Max(10,Height/7); int body=Width-2*pad;
            Color color=Palette.Accent(icon==4?2:icon>=0?icon:title.StartsWith("24")?0:3);
            Font small=Face("Microsoft YaHei UI",8.2f);
            using(var path=Shapes.Round(new Rectangle(0,0,Width-1,Height-1),1))
            using(var shade=new LinearGradientBrush(ClientRectangle,MainWindow.Surface,Ui.Mix(MainWindow.Surface,color,hot?0.14:0.015),20f))
            using(var p=new Pen(hot?color:MainWindow.Border,hot?2:1)) {g.FillPath(shade,path);g.DrawPath(p,path);}
            int x=Width-pad-D(13),y=Height/5;var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(Ui.Scale,Ui.Scale);
            if(icon>=0) using(var p=new Pen(color,1.75f) {LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                if(icon==0)g.DrawLines(p,new[]{new Point(-10,0),new Point(-5,0),new Point(-2,-7),new Point(2,7),new Point(5,0),new Point(10,0)});
                if(icon==1)g.DrawPolygon(p,new[]{new Point(2,-9),new Point(-6,1),new Point(-1,1),new Point(-2,9),new Point(6,-1),new Point(1,-1)});
                if(icon==2){g.DrawArc(p,-4,1,8,8,-50,280);g.DrawLine(p,-2,2,-2,-6);g.DrawLine(p,2,2,2,-6);g.DrawArc(p,-2,-8,4,4,180,180);g.DrawLine(p,5,-5,8,-5);}
                if(icon==4){g.DrawRectangle(p,-9,-7,18,11);g.DrawLine(p,0,4,0,8);g.DrawLine(p,-5,8,5,8);}
                if(icon==3){g.DrawEllipse(p,-8,-8,16,16);g.DrawLines(p,new[]{new Point(-4,0),new Point(-1,3),new Point(4,-3)});}
            }
            g.Restore(state);
            Palette.Label(g,title,Font,MainWindow.Muted,new Rectangle(pad,Height/12,body,Height/4));
            var r=new Rectangle(pad,Height*28/100,body,Height*44/100);
            Digits.Print(g,number,Face(Ui.Latin,11,FontStyle.Bold),r,Ui.Accent,D(20),false);
            Palette.Label(g,note,small,MainWindow.Muted,new Rectangle(pad,Height*70/100,body,Height/4));
        }
    }

    internal sealed class ResourcePanel : DrawingPanel
    {
        public event Action<int> Picked;
        readonly string[] labels={"GPU 负载","整卡显存","温度 / 保护阈值"};
        readonly int[] targets={1,4,2};
        readonly double[] percent=new double[3]; readonly string[] values={"—","—","—"};
        int hover=-1;string clockState="限速状态不可用";
        public ResourcePanel() { ResizeRedraw=DoubleBuffered=true;AccessibleName="显卡资源"; }
        public void UpdateCards(Gpu[] cards,int limit)
        {
            double? load=cards.Select(c=>c.Utilization).Average(), temp=cards.Select(c=>c.Temperature).Max();
            double used=cards.Sum(c=>c.MemoryUsed??0),total=cards.Sum(c=>c.MemoryTotal??0);
            percent[0]=load??0; percent[1]=total==0?0:100*used/total; percent[2]=100*(temp??0)/limit;
            values[0]=load.HasValue?load.Value.ToString("0")+"%":"—";
            values[1]=total>0?(used/1024).ToString("0.00")+" / "+(total/1024).ToString("0.#")+" GB":"—";
            clockState=cards.Length==0?"等待驱动数据":string.Join(" / ",cards.Select(c=>Driver.ClockState(c.ClockReasons)).Distinct());
            values[2]=temp.HasValue?temp.Value.ToString("0")+" / "+limit+" °C":"—"; Invalidate();
        }
        int TopY {get{return Math.Min(D(46),Height/5);}}
        int RowH {get{return Math.Max(1,(Height-TopY-D(6))/4);}}
        protected override void OnMouseMove(MouseEventArgs e){int next=e.Y<TopY?-1:(e.Y-TopY)/RowH;if(next>=3)next=-1;if(hover!=next){hover=next;Cursor=next<0?Cursors.Default:Cursors.Hand;Invalidate();}base.OnMouseMove(e);}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseClick(MouseEventArgs e){if(hover>=0&&Picked!=null)Picked(targets[hover]);base.OnMouseClick(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;Palette.Panel(g,this);
            Palette.Label(g,"显卡资源",Face("Microsoft YaHei UI",9,FontStyle.Bold),Ui.Ink,new Rectangle(D(16),D(3),Width-D(30),TopY));
            for(int i=0;i<3;i++)
            {
                int y=TopY+i*RowH;var c=Palette.Accent(i==1?3:i);
                Palette.Label(g,labels[i],Font,hover==i?Ui.Ink:MainWindow.Muted,new Rectangle(D(16),y,Width-D(115),RowH/2));
                Palette.Label(g,values[i],Font,c,new Rectangle(Width-D(128),y,D(112),RowH/2),TextFormatFlags.Right);
                int segments=28;float step=(Width-D(32))/(float)segments;
                using(var muted=new SolidBrush(MainWindow.Border)) using(var bright=new SolidBrush(c))
                for(int j=0;j<segments;j++)
                {
                    var area=new RectangleF(D(16)+step*j,y+RowH*0.6f,step-D(2),Math.Max(D(4),Math.Min(D(10),RowH/6)));
                    g.FillRectangle(muted,area);area.Width*=(float)Math.Max(0,Math.Min(1,percent[i]*segments/100-j));if(area.Width>0)g.FillRectangle(bright,area);
                }
            }
            int footer=TopY+3*RowH;
            Palette.Label(g,"驱动状态",Font,MainWindow.Muted,new Rectangle(D(16),footer,Width-D(32),RowH/2));
            Palette.Label(g,clockState,Font,Ui.Ink,new Rectangle(D(16),footer+RowH/2,Width-D(32),RowH/2));
        }
    }

    internal sealed class PowerChart : DrawingPanel
    {
        static readonly string[] names={"功耗","负载","温度","算力","显存","能效"},units={" W","%"," °C"," TH/s"," GB"," GH/s/W"};
        static readonly int[] ranges={1,5,12};
        PowerPoint[] points=new PowerPoint[0]; int metric,range=2,hover=-1,mouse=-1;long pinned;
        public PowerPoint[] Points { set { if(value==null || value.Length==0 || (points.Length>0 && points[points.Length-1].Time==value[value.Length-1].Time))return;points=value;Invalidate(); } }
        public PowerChart(){DoubleBuffered=ResizeRedraw=true;AccessibleName="趋势图，点击指标切换，点击曲线锁定，按 Esc 解除";}
        public void ResetSeries() { points=new PowerPoint[0]; ReleasePoint(); }
        public void SelectMetric(int next){metric=next;ReleasePoint();}
        public void ReleasePoint(){pinned=0;mouse=-1;Invalidate();}
        Rectangle ButtonRect(int i){return i<6?new Rectangle(D(14+i*50),D(10),D(46),D(26)):new Rectangle(Width-D(145-(i-6)*43),D(10),D(42),D(26));}
        int Hit(Point p){for(int i=0;i<9;i++)if(ButtonRect(i).Contains(p))return i;return -1;}
        int ChartBottom{get{return Height-D(31);}}
        int ChartRight{get{return Width-D(metric==5?112:78);}}
        bool OnPlot(Point p){return p.Y>=D(48)&&p.Y<=ChartBottom&&p.X>=D(16)&&p.X<=ChartRight;}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int cell=Hit(e.Location),x=OnPlot(e.Location)?e.X:-1;
            if(cell!=hover || (pinned==0 && mouse!=x)){hover=cell;mouse=x;Invalidate();}
            Cursor=cell>=0?Cursors.Hand:x>=0?Cursors.Cross:Cursors.Default;base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){mouse=hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int hit=Hit(e.Location);
            if(hit>=0){if(hit<6) SelectMetric(hit);else {range=hit-6;ReleasePoint();}}
            else if(pinned!=0)ReleasePoint();
            else if(OnPlot(e.Location)&&points.Length>0){pinned=Timestamp(e.X);Invalidate();}
            base.OnMouseClick(e);
        }
        double? Value(PowerPoint p){switch(metric){case 0:return p.Power;case 1:return p.Load;case 2:return p.Temperature;case 3:return p.Rate;case 4:return p.Vram;default:return p.Rate>0&&p.Power>0?p.Rate*1000/p.Power:null;}}
        long Start {get{return Math.Max(points[0].Time,points[points.Length-1].Time-ranges[range]*60000L);}}
        long Span {get{return Math.Max(1000,points[points.Length-1].Time-Start);}}
        long Timestamp(int x){return Start+(long)((x-(double)D(16))*Span/Math.Max(1,ChartRight-D(16)));}
        static string TimeText(long t){return DateTimeOffset.FromUnixTimeMilliseconds(t).LocalDateTime.ToString("HH:mm:ss");}
        string Amount(double v){return v.ToString(metric==3 || metric==4?"0.00":metric==0||metric==5?"0.0":"0")+units[metric];}

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;Palette.Panel(g,this);var c=Palette.Accent(metric==0?1:metric==2?2:metric==4?3:0);
            Font bold=Face("Microsoft YaHei UI",9,FontStyle.Bold),small=Face("Segoe UI",8.5f);
            for(int i=0;i<9;i++)
            {
                bool active=i==metric||i==range+6;var r=ButtonRect(i);
                if(active||i==hover)Palette.Box(g,r,Color.FromArgb(active?35:17,c),Color.FromArgb(active?85:40,c),7);
                Palette.Label(g,i<6?names[i]:ranges[i-6]+"分",active?bold:Font,active?c:MainWindow.Muted,r,TextFormatFlags.HorizontalCenter);
            }
            int bottom=ChartBottom,top=D(55),right=ChartRight,left=D(16);
            if(bottom<=top+10||right<=left)return;
            if(points.Length>0&&pinned<Start)pinned=0;
            var valid=points.Where(p=>p.Time>=Start&&Value(p).HasValue).ToArray();
            if(valid.Length==0){Palette.Label(g,metric==3||metric==5?"等待算力与功耗数据…":"等待驱动数据…",Font,MainWindow.Muted,new Rectangle(left,top,right-left,bottom-top),TextFormatFlags.HorizontalCenter);return;}
            double high=valid.Max(p=>Value(p).Value),low=valid.Min(p=>Value(p).Value),avg=valid.Average(p=>Value(p).Value);
            double pad=Math.Max((high-low)*0.25,metric==4?0.125:metric==0?8:3);
            double max=high+pad,min=Math.Max(0,low-pad);
            if(metric==1)max=Math.Min(100,max);
            long start=Start,span=Span;int h=bottom-top;
            Func<PowerPoint,PointF> project=p=>new PointF(left+(float)((p.Time-start)*(right-left)/(double)span),bottom-(float)((Value(p).Value-min)*h/(max-min)));
            using(var grid=new Pen(MainWindow.Border){DashStyle=DashStyle.Dash})
            {
                for(int i=0;i<=3;i++)
                {
                    int y=top+h*i/3;g.DrawLine(grid,left,y,right,y);
                    Palette.Label(g,Amount(max-(max-min)*i/3),small,MainWindow.Muted,new Rectangle(right+D(7),y-D(10),Width-right-D(10),D(20)));
                }
            }
            using(var line=new Pen(c,2f*Ui.Scale){LineJoin=LineJoin.Round}) using(var glow=new Pen(Color.FromArgb(29,c),D(6)){LineJoin=LineJoin.Round})
            using(var gradient=new LinearGradientBrush(new Point(0,top),new Point(0,bottom),Color.FromArgb(84,c),Color.FromArgb(1,c)))
            using(var dot=new SolidBrush(c))
            {
                for(int first=0;first<valid.Length;)
                {
                    int end=first+1;
                    while(end<valid.Length && valid[end].Time-valid[end-1].Time<5800)end++;
                    var segment=new PointF[end-first];for(int j=first;j<end;j++)segment[j-first]=project(valid[j]);
                    var last=segment[segment.Length-1];
                    if(segment.Length>1)
                    {
                        using(var path=new GraphicsPath()){path.AddLines(segment);path.AddLine(last.X,bottom,segment[0].X,bottom);path.CloseFigure();g.FillPath(gradient,path);}
                        g.DrawLines(glow,segment);g.DrawLines(line,segment);
                    }
                    g.FillEllipse(dot,last.X-D(3),last.Y-D(3),D(6),D(6)); first=end;
                }
            }
            Palette.Label(g,TimeText(start),small,MainWindow.Muted,new Rectangle(left,bottom,D(85),D(30)));
            Palette.Label(g,"平均  "+Amount(avg)+"      峰值  "+Amount(high),Font,MainWindow.Muted,new Rectangle(left+D(80),bottom,right-left-D(160),D(30)),TextFormatFlags.HorizontalCenter);
            Palette.Label(g,TimeText(points[points.Length-1].Time),small,MainWindow.Muted,new Rectangle(right-D(75),bottom,D(75),D(30)),TextFormatFlags.Right);
            if(mouse<0 && pinned==0)return;
            long seek=pinned!=0?pinned:Timestamp(mouse);
            int nearest=0;for(int i=1;i<valid.Length;i++)if(Math.Abs(valid[i].Time-seek)<Math.Abs(valid[nearest].Time-seek))nearest=i;
            var sample=valid[nearest];var pos=project(sample);
            using(var guide=new Pen(Color.FromArgb(172,c)){DashStyle=DashStyle.Dash}) g.DrawLine(guide,pos.X,top,pos.X,bottom);
            using(var brush=new SolidBrush(Ui.Ink))g.FillEllipse(brush,pos.X-D(7)/2f,pos.Y-D(7)/2f,D(7),D(7));
            var box=new Rectangle((int)(pos.X+D(210)<right?pos.X+D(10):pos.X-D(206)),top+D(3),D(196),D(30));
            Palette.Box(g,box,MainWindow.Background,c,7);
            Palette.Label(g,(pinned>0?"已锁定  ":"")+TimeText(sample.Time)+"   "+Amount(Value(sample).Value),Font,c,box,TextFormatFlags.HorizontalCenter);
        }
    }
}
