using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace PearlLite
{
    internal sealed class GpuCockpit : DrawingPanel
    {
        readonly BoardModel board=new BoardModel();
        readonly Timer timer=new Timer { Interval=15 };
        readonly Stopwatch clock=new Stopwatch();
        static readonly double[,] poses={{-32,27,4},{0,1,0},{28,65,-6},{-163,19,-1}};
        static readonly string[] labels={"实时算力","显卡功耗","接受份额","平均负载","最高温度","显存占用"};
        static readonly int[] metrics={3,0,-1,1,2,4};
        static readonly int[] focus={0,2,0,0,1,3};
        readonly string[] values={"—","—","—","—","—","—"},details=new string[6];
        string efficiency="—",efficiencyDetail="等待算力与功耗数据";
        double yaw=-32,pitch=27,roll=4,fromYaw,fromPitch,fromRoll;
        int view,hot=-1;
        Bitmap scene;
        Color accent;
        bool light,boardCached;
        readonly Timer breeze=new Timer { Interval=50 };
        readonly Stopwatch spinClock=new Stopwatch();
        float speed,phase;
        bool running,free,pressed,dragging,ignoreClick;
        Point origin,lastPoint;
        readonly Stopwatch sample=new Stopwatch();
        double dragYaw,dragPitch,yawSpeed,pitchSpeed,coastTime,returnTime;
        bool CanDraw {
            get {var f=FindForm();return Visible && f!=null && f.WindowState!=FormWindowState.Minimized && !IsDisposed && !Disposing;}
        }
        // 设备运行动画与系统菜单特效无关。隐藏时结束自由旋转，保留已选预设和运行状态。
        void SyncMotion() {
            if(!CanDraw){Rest();return;}
            if((running||speed>0)&&!breeze.Enabled){spinClock.Restart();breeze.Start();}
        }
        void Spin() {
            if(!CanDraw){Rest();return;}
            float dt=Math.Min(.12f,(float)spinClock.Elapsed.TotalSeconds);spinClock.Restart();
            speed=Math.Max(0,Math.Min(1,speed+(running?1:-1)*dt*1.45f));
            if(speed==0&&!running){breeze.Stop();spinClock.Reset();}
            phase=(phase+dt*speed)%36f;
            if(!timer.Enabled)Invalidate(new Rectangle(Edge,0,Width-2*Edge,Height));
        }
        void Wind(Graphics g){
            if(speed==0)return;
            for(int i=0;i<6;i++) {
                float t=(phase*(i%2==0?1f:.75f)+i*.313f)%1;
                float len=Width*(.055f+.028f*(i%3));
                float x=Edge+len+(Width-2*Edge-len)*t,y=Height*(.23f+.088f*i);
                int alpha=(int)(110*speed*Math.Sin(Math.PI*t));
                Color c=Ui.Light?Color.Black:Color.White;
                using(var b=new LinearGradientBrush(new PointF(x-len,y),new PointF(x,y),Color.FromArgb(0,c),Color.FromArgb(alpha,c)))
                using(var p=new Pen(b,Ui.Scale*.85f))g.DrawLine(p,x-len,y,x,y);
            }
        }
        public event Action<int> Picked;
        public GpuCockpit() {
            Dock=DockStyle.Fill;Margin=Padding.Empty;DoubleBuffered=ResizeRedraw=true;Name="GpuCockpit";
            AccessibleName="显卡视图，左键拖动旋转，松手惯性回正，双击复位，左右方向键切换视角"; TabStop=true;
            breeze.Tick+=delegate{Spin();};
            timer.Tick+=delegate {Advance();Invalidate();};
        }
        public void UpdateData(UiSnapshot s,double? watts,double? temp,double rate,double? average) {
            running=s.Running;
            SyncMotion();
            var cards=s.Gpus;
            double? load=cards.Select(c=>c.Utilization).Average(),fan=cards.Select(c=>c.Fan).Max();
            bool vram=cards.Length>0 && cards.All(c=>c.MemoryTotal>0 && c.MemoryUsed.HasValue);
            values[0]=s.Running?s.Hashrate:"—";
            values[1]=MainWindow.Num(watts," W","0.0");values[2]=s.Accepted.ToString("N0");
            values[3]=MainWindow.Num(load,"%"); values[4]=MainWindow.Num(temp," °C");
            values[5]=vram?MainWindow.Num(cards.Sum(c=>c.MemoryUsed)/1024," GB","0.00"):"—";
            details[0]=s.Running && average.HasValue ? "近 1 分钟   "+MainWindow.Num(average," TH/s","0.00") : "等待算力上报";
            efficiency=s.Running && watts>0 && rate>0 ? MainWindow.Num(rate*1000/watts," GH/s/W","0.0") : "—";
            efficiencyDetail=efficiency=="—"?"等待算力与功耗数据":"算力 / 整卡功耗";
            details[1]="功率上限   "+(cards.Length>0&&cards.All(c=>c.PowerLimit.HasValue)?MainWindow.Num(cards.Sum(c=>c.PowerLimit)," W","0.#"):"—");
            long all=(long)s.Accepted+s.Rejected;
            details[2]="拒绝  "+s.Rejected+(all==0?"":"    /    "+(100d*s.Accepted/all).ToString("0.0")+"%");
            details[3]=string.Join(" / ",cards.Select(c=>Driver.ClockState(c.ClockReasons)).Distinct());
            details[4]="风扇   "+MainWindow.Num(fan,"%")+"    /    保护   "+s.Configuration.TemperatureLimit+" °C";
            details[5]="总容量   "+(vram?MainWindow.Num(cards.Sum(c=>c.MemoryTotal)/1024," GB","0.#"):"—");
            AccessibleDescription=string.Join("；",labels.Select((v,i)=>ReadoutName(i)+" "+ReadoutValue(i)));
            if(Visible){for(int i=0;i<6;i++)Invalidate(Readout(i));if(view!=0||hot>=0&&hot<4)Invalidate();}
        }
        void ClearScene() { if(scene!=null){scene.Dispose();scene=null;} boardCached=false; }
        void SnapToPreset(){
            timer.Stop();clock.Reset();
            bool reset=free;
            if(reset){view=0;free=false;}
            yaw=poses[view,0];pitch=poses[view,1];roll=poses[view,2];
            if(reset && !Disposing && Changed!=null)Changed();
        }
        public void Rest() {
            EndDrag();hot=-1;Cursor=Cursors.Default;
            SnapToPreset();ClearScene();breeze.Stop();spinClock.Reset();speed=0;
        }
        protected override void Dispose(bool disposing){if(disposing){Rest();timer.Dispose();breeze.Dispose();board.Dispose();}base.Dispose(disposing);}
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);SyncMotion();}
        protected override void OnSizeChanged(EventArgs e){ClearScene();base.OnSizeChanged(e);}
        static double Delta(double angle){return angle-360*Math.Floor((angle+180)/360);}
        void Advance() {
            // 以实际经过的时间积分，帧率低时不会拖长滑行。滑行末端速度和加速度都为零。
            double elapsed=clock.Elapsed.TotalSeconds;
            if(free && elapsed<coastTime){
                double left=1-elapsed/coastTime;
                double remaining=coastTime*left*left*left/3;
                yaw=fromYaw-yawSpeed*remaining;pitch=fromPitch-pitchSpeed*remaining;
                return;
            }
            double t=free?(elapsed-coastTime)/returnTime:elapsed/.44;
            if(t>=1){SnapToPreset();return;}
            t=free?t*t*t*(10+t*(6*t-15)):t*t*(3-2*t);
            yaw=fromYaw+t*Delta(poses[view,0]-fromYaw);pitch=fromPitch+t*Delta(poses[view,1]-fromPitch);roll=fromRoll+t*(poses[view,2]-fromRoll);
        }
        public void SetView(int next) {
            if(next==view&&!free)return;
            EndDrag();
            if(timer.Enabled)Advance();
            fromYaw=yaw;fromPitch=pitch;fromRoll=roll;free=false;view=next;if(boardCached)ClearScene();
            if(Changed!=null)Changed();
            if(CanDraw){clock.Restart();timer.Start();}else SnapToPreset();
            Invalidate();
        }
        protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||key==Keys.Home||base.IsInputKey(key);}
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Home){SetView(0);e.Handled=true;}
            if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){SetView((view+(e.KeyCode==Keys.Left?3:1))%4);e.Handled=true;}
            base.OnKeyDown(e);
        }
        public int View {get{return free?-1:view;}}
        public event Action Changed;
        int Edge {get{return Math.Min(Width/6,D(196));}}
        Rectangle Stage {get{return ClientRectangle;}}
        Rectangle Readout(int i){
            int h=Math.Min(Height/4,D(132));
            return new Rectangle(i<3?D(26):Width-Edge,Height/2+h*(i%3)-h*3/2,Edge-D(26),h);
        }
        Camera Lens {get{return new Camera(Model(Width,Height),yaw,pitch,roll);}}
        // 正面只保留两处扇心读数与顶部供电，背板只显示显存，避免穿透到另一面的重复入口。
        bool TargetVisible(int i){
            Camera c=Lens;
            return i==2?c.Top:i==3?c.BackFacing>.10:c.ShowRotors&&c.BackFacing<-.10;
        }
        Point Target(int i) {
            Camera c=Lens;
            return Point.Round(i==0?c.P(190,0,-55):i==1?c.P(-190,0,-55):i==2?c.P(110,-158,18):c.P(-150,0,55));
        }
        string ReadoutName(int i){return i==5&&Lens.Front?"能效":labels[i];}
        string ReadoutValue(int i){return i==5&&Lens.Front?efficiency:values[i];}
        string ReadoutDetail(int i){return i==5&&Lens.Front?efficiencyDetail:details[i]??"";}
        int ReadoutMetric(int i){return i==5&&Lens.Front?5:metrics[i];}
        int TargetItem(int i){return i==0?3:i==1?4:i==2?1:5;}
        static Rectangle Model(int w,int h){return new Rectangle((int)(w*.182),(int)(h*.113),(int)(w*.636),(int)(h*.739));}
        int Hit(Point p){
            int closest=-1,limit=D(15),best=int.MaxValue;
            for(int i=0;i<4;i++){
                if(!TargetVisible(i))continue;
                var a=Target(i);int dx=Math.Abs(p.X-a.X),dy=Math.Abs(p.Y-a.Y);
                if(dx<=limit&&dy<=limit&&dx*dx+dy*dy<best){closest=i;best=dx*dx+dy*dy;}
            }
            if(closest>=0)return closest;
            for(int i=0;i<6;i++)if(Readout(i).Contains(p))return i+4;
            return Model(Width,Height).Contains(p)?10:-1;
        }
        void Hover(int next){
            if(hot==next)return;
            hot=next;Cursor=next==10?Cursors.SizeAll:next<0?Cursors.Default:Cursors.Hand;Invalidate();
        }
        void EndDrag(){
            if(!pressed)return;
            pressed=false;dragging=false;sample.Reset();
            if(Capture)Capture=false;
            hot=-1;Cursor=Cursors.Default;Invalidate();
        }
        void ReleaseDrag(){
            bool rotate=dragging;
            // 停住再松手，丢掉之前的甩动速度。
            double decay=Math.Max(0,1-sample.Elapsed.TotalSeconds/.12);
            EndDrag();
            if(!rotate)return;
            view=0;
            if(!CanDraw){SnapToPreset();return;}
            double velocity=Math.Sqrt(yawSpeed*yawSpeed+pitchSpeed*pitchSpeed);
            double gain=decay*Math.Min(1,480/Math.Max(velocity,1));
            yawSpeed*=gain;pitchSpeed*=gain;
            coastTime=Math.Min(.48,velocity*gain*.0016);
            fromYaw=yaw+yawSpeed*coastTime/3;fromPitch=pitch+pitchSpeed*coastTime/3;fromRoll=roll;
            double dx=Delta(poses[0,0]-fromYaw),dy=Delta(poses[0,1]-fromPitch);
            returnTime=.48+Math.Min(.65,Math.Sqrt(dx*dx+dy*dy)/250);
            clock.Restart();timer.Start();
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            ignoreClick=e.Clicks>1;
            int k=Hit(e.Location);
            if(k!=10 && (k<0 || k>=4))return;
            if(e.Clicks==2){SetView(0);return;}
            origin=lastPoint=e.Location;pressed=true;
            yawSpeed=pitchSpeed=0;sample.Restart();
            if(CanDraw && FindForm().TopLevel){Focus();Capture=true;}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(!pressed){Hover(Hit(e.Location));return;}
            int dx=e.X-origin.X,dy=e.Y-origin.Y;
            if(!dragging){
                if(Math.Abs(dx)<D(4)&&Math.Abs(dy)<D(4))return;
                if(timer.Enabled)Advance();
                timer.Stop();clock.Reset();if(boardCached)ClearScene();
                dragging=true;ignoreClick=true;free=true;dragYaw=yaw;dragPitch=pitch;
                hot=-1;Cursor=Cursors.SizeAll;
                if(Changed!=null)Changed();
            }
            var model=Model(Width,Height);
            double sx=-360d/Math.Max(1,model.Width),sy=180d/Math.Max(1,model.Height);
            yaw=Delta(dragYaw+dx*sx);pitch=Delta(dragPitch+dy*sy);
            // 用鼠标位移估速，绕过 ±180° 时不会突然反转。按时间滤波，消除采样抖动。
            double dt=Math.Max(.001,sample.Elapsed.TotalSeconds),blend=1-Math.Exp(-dt/.046);
            yawSpeed+=blend*((e.X-lastPoint.X)*sx/dt-yawSpeed);
            pitchSpeed+=blend*((e.Y-lastPoint.Y)*sy/dt-pitchSpeed);
            lastPoint=e.Location;sample.Restart();
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left && pressed){ReleaseDrag();Hover(Hit(e.Location));}
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(pressed&&!Capture)ReleaseDrag();
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseLeave(EventArgs e){if(!pressed)Hover(-1);base.OnMouseLeave(e);}
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(e.Button!=MouseButtons.Left||ignoreClick||e.Clicks>1)return;
            int k=Hit(e.Location);if(k<0)return;
            if(k==0){if(Picked!=null)Picked(1);}
            else if(k<4)SetView(k);else if(k<10&&Picked!=null)Picked(ReadoutMetric(k-4));
        }
        void OrbitHint(Graphics g){
            if(!dragging && (hot!=10||timer.Enabled))return;
            string text=dragging?"水平   "+yaw.ToString("0")+"°       俯仰   "+pitch.ToString("0")+"°":"拖动旋转    ·    松手回正";
            Palette.Label(g,text,Face(Ui.Chinese,8.5f),MainWindow.Muted,new Rectangle(Edge,Height-D(38),Width-2*Edge,D(26)),TextFormatFlags.HorizontalCenter);
        }
        static void Glow(Graphics g,RectangleF area,Color color){
            using(var shape=new GraphicsPath()){
                shape.AddEllipse(area);
                using(var b=new PathGradientBrush(shape){CenterColor=color,SurroundColors=new[]{Color.FromArgb(0,color)}})g.FillPath(b,shape);
            }
        }
        void Backdrop(Graphics g,int w,int h) {
            g.Clear(MainWindow.Background);g.SmoothingMode=SmoothingMode.AntiAlias;
            Glow(g,new RectangleF(w*.105f,0,w*.79f,h*.89f),Color.FromArgb(Ui.Light?38:67,Ui.Light?Color.Black:Color.FromArgb(150,150,150)));
            Glow(g,new RectangleF(w*.18f,h*.03f,w*.64f,h*.56f),Color.FromArgb(Ui.Light?18:55,Color.White));
            using(var dots=new SolidBrush(Color.Gray)) {
                for(int row=0;row<27;row++) {
                    float z=1f/(36-row), y=h*(0.32f+6.7f*z), gap=w*0.353f*z;
                    float d=Math.Max(1,Ui.Scale*(0.61f+row*0.035f));
                    dots.Color=Color.FromArgb(18+row*3,Ui.Light?Color.Black:Color.White);
                    for(int j=0;j*gap<w*0.5f;j++) {g.FillRectangle(dots,w/2+j*gap,y,d,d);if(j!=0)g.FillRectangle(dots,w/2-j*gap,y,d,d);}
                }
            }
            Glow(g,new RectangleF(w*.15f,h*.65f,w*.70f,h*.28f),Color.FromArgb(Ui.Light?18:24,Ui.Light?Color.Black:Color.White));
            Glow(g,new RectangleF(w*.23f,h*.675f,w*.54f,h*.19f),Color.FromArgb(228,Color.Black));
        }
        void PaintData(Graphics g,int i) {
            var r=Readout(i);bool right=i>=3,hover=hot==i+4;
            int cy=r.Top+r.Height/2,step=Math.Min(D(26),r.Height/3);
            var align=right?TextFormatFlags.Right:TextFormatFlags.Left;
            bool active=hover||i==0||View!=0 && focus[i]==View;
            Color tint=active?Ui.Accent:Ui.Mix(Ui.Bar,Ui.Accent,0.9);
            if(hover) {
                using(var fill=new SolidBrush(Color.FromArgb(24,Ui.Accent)))g.FillRectangle(fill,r);
                using(var p=new Pen(Ui.Accent))g.DrawLine(p,r.Left,r.Top,r.Right,r.Top);
            }
            Rectangle text=new Rectangle(r.X+D(6),cy-step-D(10),r.Width-D(12),D(20));
            Palette.Label(g,ReadoutName(i),Font,MainWindow.Muted,text,align);
            text.Y=cy-D(19);text.Height=D(38);Digits.Print(g,ReadoutValue(i),Face(Ui.Latin,10,FontStyle.Bold),text,tint,D(r.Height<D(90)?16:20),right);
            text.Y=cy+step-D(9);text.Height=D(19);
            if(hover||active)Palette.Label(g,hover?(i==2?"查看收益  ›":"查看趋势  ›"):ReadoutDetail(i),Face("Microsoft YaHei UI",8),MainWindow.Muted,text,align);
        }
        void Hotspots(Graphics g){
            for(int i=0;i<4;i++) {
                if(!TargetVisible(i))continue;
                var p=Target(i);int d=D(hot==i?11:9);
                var diamond=new[]{new Point(p.X-d,p.Y),new Point(p.X,p.Y-d),new Point(p.X+d,p.Y),new Point(p.X,p.Y+d)};
                using(var fill=new SolidBrush(Color.FromArgb(208,Ui.Bar)))g.FillPolygon(fill,diamond);
                using(var edge=new Pen(Color.FromArgb((i>0&&i==View&&!free)||i==hot?245:145,Ui.Accent),Ui.Scale))g.DrawPolygon(edge,diamond);
                d=D(3);using(var ink=new SolidBrush(Ui.Accent))g.FillPolygon(ink,new[]{new Point(p.X-d,p.Y),new Point(p.X,p.Y-d),new Point(p.X+d,p.Y),new Point(p.X,p.Y+d)});
            }
            int selected=hot;
            if(timer.Enabled||selected<0||selected>3||!TargetVisible(selected))return;
            var anchor=Target(selected);
            int item=TargetItem(selected);
            string text=labels[item]+"   "+values[item];
            int width=TextRenderer.MeasureText(text,Font).Width+D(24),x=anchor.X>Width*0.60?anchor.X-width-D(16):anchor.X+D(16);
            x=Math.Max(D(8),Math.Min(Width-width-D(8),x));
            int y=anchor.Y-D(14);
            var b=new Rectangle(x,y,width,D(27));
            using(var bg=new SolidBrush(Ui.Mix(Ui.Bar,Ui.Accent,0.21)))g.FillRectangle(bg,b);
            using(var pen=new Pen(Ui.Accent,Ui.Scale))g.DrawLine(pen,x,y,x+width,y);
            Palette.Label(g,text,Font,Ui.Accent,b,TextFormatFlags.HorizontalCenter);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.Clear(MainWindow.Background);g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=Stage;if(r.Width<10 || r.Height<10)return;
            if(accent!=Ui.Accent||light!=Ui.Light){ClearScene();accent=Ui.Accent;light=Ui.Light;}
            // 转动时复用光晕与点阵，松手后将静态外壳合入同一张缓存图。
            bool moving=timer.Enabled||dragging;
            if(scene==null){
                double scale=Math.Min(1,Math.Min(1850d/r.Width,980d/r.Height));
                scene=new Bitmap(Math.Max(1,(int)(r.Width*scale)),Math.Max(1,(int)(r.Height*scale)),PixelFormat.Format32bppPArgb);
                using(var canvas=Graphics.FromImage(scene))Backdrop(canvas,scene.Width,scene.Height);
            }
            if(!moving&&!boardCached){
                using(var canvas=Graphics.FromImage(scene))board.Draw(canvas,new Camera(Model(scene.Width,scene.Height),yaw,pitch,roll),false);
                boardCached=true;
            }
            if(scene.Size==r.Size)g.DrawImageUnscaled(scene,r.Location);else g.DrawImage(scene,r);
            if(moving)board.Draw(g,Lens,true);
            if(e.ClipRectangle.IntersectsWith(Model(Width,Height))) {board.Fans(g,Lens,phase*110);Wind(g);}
            for(int i=0;i<6;i++)if(e.ClipRectangle.IntersectsWith(Readout(i)))PaintData(g,i);
            Hotspots(g);OrbitHint(g);
        }
    }
}
