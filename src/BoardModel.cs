using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PearlLite
{
    // 一套仿射相机同时投影外壳、镂空扇叶和交互位置。
    internal struct Camera
    {
        readonly double xx,xy,yx,yy,zx,zy,ox,oy;
        public readonly bool Front,Right,Top,ShowRotors;
        public readonly double BackFacing;
        public Camera(Rectangle r,double yaw,double pitch,double roll) {
            double u=Math.PI/180,sy=Math.Sin(yaw*u),cy=Math.Cos(yaw*u),sp=Math.Sin(pitch*u),cp=Math.Cos(pitch*u),sr=Math.Sin(roll*u),cr=Math.Cos(roll*u);
            // 允许相机越过顶面与底面；侧向投影接近一条线时跳过扇叶，避免奇异变换。
            BackFacing=-cy*cp;
            Right=sy*cp>0;Front=cy*cp>=0;Top=sp>=0;ShowRotors=cy*cp>.012;
            ox=r.Left+r.Width*.5;oy=r.Top+r.Height*.5;
            double a=cy*cr-sy*sp*sr,b=cy*sr+sy*sp*cr,c=-cp*sr,d=cp*cr,e=sy*cr+cy*sp*sr,f=sy*sr-cy*sp*cr;
            double k=Math.Min(r.Width/Math.Max(605,Math.Abs(a)*760+Math.Abs(c)*316+Math.Abs(e)*110),r.Height/Math.Max(300,Math.Abs(b)*760+Math.Abs(d)*316+Math.Abs(f)*110));
            xx=k*a;xy=k*b;yx=k*c;yy=k*d;zx=k*e;zy=k*f;
        }
        public PointF P(double x,double y,double z) {return new PointF((float)(ox+x*xx+y*yx+z*zx),(float)(oy+x*xy+y*yy+z*zy));}
        public Matrix BackMark() {
            // 从背面看横轴反向，字样贴在背板左半部，避开中间支架和右侧热点。
            var p=P(327,-22,55);return new Matrix((float)-xx,(float)-xy,(float)yx,(float)yy,p.X,p.Y);
        }
        public Matrix Rotor(int center) {
            var p=P(center,0,-54);return new Matrix((float)xx,(float)xy,(float)yx,(float)yy,p.X,p.Y);
        }
    }
    internal sealed class BoardModel : IDisposable
    {
        readonly GraphicsPath blade=new GraphicsPath(), inner=new GraphicsPath(), mark=new GraphicsPath();
        public BoardModel() {
            blade.AddBezier(-9,-31,-52,-57,-58,-102,-31,-126);blade.AddBezier(-31,-126,-11,-131,9,-131,29,-126);
            blade.AddBezier(29,-126,-14,-96,-12,-63,10,-30);blade.CloseFigure();
            inner.AddBezier(-3,-32,-35,-66,-37,-102,-4,-129);
            // 与灯带共用光色的单线字形，不依赖机器上安装的字体。
            Stroke(0,36, 0,0, 26,0, 32,6, 32,14, 26,20, 1,20);
            Stroke(81,0, 52,0, 52,36, 81,36);Stroke(52,18, 76,18);
            Stroke(99,36, 115,0, 120,0, 136,36);Stroke(105,24, 130,24);
            Stroke(155,36, 155,0, 181,0, 187,6, 187,14, 181,20, 156,20);Stroke(171,20, 188,36);
            Stroke(208,0, 208,36, 238,36);
        }
        void Stroke(params int[] points){
            mark.StartFigure();
            for(int i=2;i<points.Length;i+=2)mark.AddLine(points[i-2],points[i-1],points[i],points[i+1]);
        }
        public void Dispose(){blade.Dispose();inner.Dispose();mark.Dispose();}
        static Color Wire(int a){return Color.FromArgb(a,Ui.Light?Color.Black:Color.White);}
        static Color Gold(int a){return Color.FromArgb(a,Ui.Light?Ui.Hex(0x815523):Ui.Hex(0xffd18a));}
        static void Ring(Graphics g,Pen p,int r){g.DrawEllipse(p,-r,-r,r*2,r*2);}
        static void Shell(Graphics g,PointF a,PointF b,PointF c,PointF d,int cols,int rows,bool moving) {
            var pts=new[]{a,b,c,d};
            using(var fill=new SolidBrush(Color.FromArgb(142,Ui.Bar)))g.FillPolygon(fill,pts);
            using(var mesh=new Pen(Wire(32),0.75f)) {
                for(int i=1;i<cols;i+=moving?2:1){float t=(float)i/cols;g.DrawLine(mesh,a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,d.X+(c.X-d.X)*t,d.Y+(c.Y-d.Y)*t);}
                for(int i=1;i<rows;i+=moving?2:1){float t=(float)i/rows;g.DrawLine(mesh,a.X+(d.X-a.X)*t,a.Y+(d.Y-a.Y)*t,b.X+(c.X-b.X)*t,b.Y+(c.Y-b.Y)*t);}
            }
            using(var rim=new Pen(Wire(121),1.15f))g.DrawPolygon(rim,pts);
        }
        static void Lip(Graphics g,PointF a,PointF b,float weight) {
            for(int i=4;i>=1;i--)using(var p=new Pen(Wire(i==1?178:13),weight*i*i){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,a,b);
        }
        public void Draw(Graphics g,Camera c,bool moving){
            var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
            float side=c.Right?380:-380,z=c.Front?-55:55,deck=c.Top?-158:158;
            Shell(g,c.P(side,-158,-55),c.P(side,-158,55),c.P(side,158,55),c.P(side,158,-55),8,19,moving);
            Shell(g,c.P(-380,deck,-55),c.P(380,deck,-55),c.P(380,deck,55),c.P(-380,deck,55),58,6,moving);
            Shell(g,c.P(-380,-158,z),c.P(380,-158,z),c.P(380,158,z),c.P(-380,158,z),38,16,moving);
            using(var p=new Pen(Wire(90),1)) {
                for(int i=0;i<4;i++) {
                    int y=-134+i*72;
                    g.DrawPolygon(p,new[]{c.P(side,y,-29),c.P(side,y,-3),c.P(side,y+51,-3),c.P(side,y+51,-29)});
                }
                for(int j=-1;j<=1;j+=2) {
                    g.DrawLines(p,new[]{c.P(-332,j*155,z),c.P(-64,j*155,z),c.P(64,-j*155,z),c.P(332,-j*155,z)});
                    g.DrawLines(p,new[]{c.P(-70,j*157,z),c.P(-7,0,z),c.P(-70,-j*157,z)});
                    g.DrawLines(p,new[]{c.P(70,j*157,z),c.P(7,0,z),c.P(70,-j*157,z)});
                }
                if(c.Top){
                    g.DrawPolygon(p,new[]{c.P(64,-158,-12),c.P(153,-158,-12),c.P(153,-158,49),c.P(64,-158,49)});
                    for(int j=70;j<150;j+=11)g.DrawLine(p,c.P(j,-158,-12),c.P(j,-158,49));
                }
            }
            Lip(g,c.P(-380,deck,-z),c.P(380,deck,-z),Ui.Scale*1.3f);
            Lip(g,c.P(-380,deck,z),c.P(380,deck,z),Ui.Scale*.85f);
            Lip(g,c.P(side,-158,z),c.P(side,158,z),Ui.Scale*.8f);
            if(c.ShowRotors) {
                foreach(int center in new[]{-190,190})using(var m=c.Rotor(center)) {
                    var save=g.Save();g.MultiplyTransform(m);
                    using(var p=new Pen(Wire(89),1)){Ring(g,p,146);Ring(g,p,138);}
                    using(var p=new Pen(Gold(100),1.5f)){Ring(g,p,132);Ring(g,p,32);Ring(g,p,23);}
                    using(var p=new Pen(Gold(44),1.1f))for(int i=0;i<54;i++){g.DrawLine(p,0,134,0,140);g.RotateTransform(360f/54);}
                    using(var p=new Pen(Gold(150),2))g.DrawArc(p,-135,-135,270,270,204,74);
                    g.Restore(save);
                }
            }
            if(c.BackFacing>.055){
                var save=g.Save();
                using(var m=c.BackMark())g.MultiplyTransform(m);
                float opacity=(float)Math.Min(1,(c.BackFacing-.055)*3);
                for(int i=4;i>=1;i--)using(var p=new Pen(Color.FromArgb((int)(opacity*(i==1?255:32)),Lamp),i==1?3.4f:i*i*1.28f){LineJoin=LineJoin.Round})g.DrawPath(p,mark);
                using(var p=new Pen(Color.FromArgb((int)(opacity*230),Highlight),1.05f))g.DrawPath(p,mark);
                g.Restore(save);
            }
            if(c.Top)Strip(g,new[]{c.P(-373,-158,7),c.P(-214,-158,7),c.P(-177,-158,-24),c.P(372,-158,-24)},Ui.Scale*1.5f);
            g.Restore(state);
        }
        static Color Lamp {get{return Ui.Tone==0&&!Ui.Light?Ui.Hex(0xff101a):Ui.Accent;}}
        static Color Highlight {get{return Ui.Mix(Lamp,Color.White,Ui.Light?.26:.64);}}
        static void Strip(Graphics g,PointF[] path,float w) {
            for(int i=5;i>=1;i--)using(var p=new Pen(Color.FromArgb(i==1?255:21,Lamp),w*i*i){LineJoin=LineJoin.Round})g.DrawLines(p,path);
            using(var p=new Pen(Highlight,w*.44f))g.DrawLines(p,path);
        }
        public void Fans(Graphics g,Camera camera,float degrees) {
            if(!camera.ShowRotors)return;
            using(var rim=new Pen(Gold(155),1.05f))using(var rib=new Pen(Gold(77),.75f))
            using(var fill=new LinearGradientBrush(new Point(-49,-112),new Point(8,-54),Gold(102),Gold(8)))
            foreach(int center in new[]{-190,190})using(var m=camera.Rotor(center)) {
                var save=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;g.MultiplyTransform(m);
                g.RotateTransform(degrees);
                for(int i=0;i<11;i++){
                    g.FillPath(fill,blade);g.DrawPath(rim,blade);g.DrawPath(rib,inner);g.RotateTransform(360f/11);
                }
                g.Restore(save);
            }
        }
    }
}
