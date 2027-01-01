using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PearlLite
{
    internal sealed class FleetTrack : DrawingPanel
    {
        NodeReport[] nodes=new NodeReport[0],live=new NodeReport[0];
        NodeReport selected;
        PowerPoint total;
        EarningsView estimate;
        bool hasBaseline;
        PowerPoint[] series=new PowerPoint[0];
        int metric=3,card,offset,hover=-1,probe=-1;
        string access="";
        public event Action<string> SelectNode;
        public event Action Drill,ShowEarnings;
        public FleetTrack(){DoubleBuffered=ResizeRedraw=true; Dock=DockStyle.Fill;Margin=Padding.Empty;TabStop=true;Name="FleetTrack";AccessibleName="多机实时仪表，左右键选择矿工，回车查看逐卡详情";}
        public void Sync(UiSnapshot s,NodeReport n,string permission){
            long now=FleetService.Now();nodes=s.Nodes;live=nodes.Where(v=>v.Online(now)).ToArray();
            if(n==null||selected==null||selected.Id!=n.Id){card=0;offset=Math.Max(0,Array.IndexOf(nodes,n)/Rows*Rows);}
            estimate=s.Earnings;hasBaseline=s.Configuration.CoinsPerTHDay>0;
            selected=n;access=permission;series=s.FleetHistory;total=NodeReport.Aggregate(live,now);
            offset=Math.Min(offset,Math.Max(0,(nodes.Length-1)/Rows*Rows));
            if(n==null||card>=n.Gpus.Length)card=0;
            Invalidate();
        }
        int Rows {get{return Math.Max(1,Math.Min(6,(Height*3/7-D(48))/Math.Max(1,D(32))));}}
        Rectangle Box(int x,int y,int w,int h) {
            int pad=D(5);
            return Rectangle.FromLTRB(Width*x/5+pad,Height*y/7+pad,Width*(x+w)/5-pad,Height*(y+h)/7-pad);
        }
        Rectangle Area(int k){
            if(k<4)return Box(0,k,1,1);
            if(k==4)return Box(1,0,1,1);
            if(k==5)return Box(1,1,1,3);
            if(k<8)return Box(k-6,4,1,3);
            if(k==8)return Box(2,0,2,4);
            if(k==9)return Box(2,4,2,3);
            if(k==10)return Box(4,0,1,3);
            return Box(4,k-8,1,1);
        }
        Rectangle LineRect(int i){var r=Area(9);int height=(r.Height-D(35))/Rows;return new Rectangle(r.X+D(7),r.Y+D(33)+height*i,r.Width-D(14),height);}
        int Hit(Point p){
            for(int i=0;i<Rows && offset+i<nodes.Length;i++)if(LineRect(i).Contains(p))return 20+i;
            for(int i=0;i<=14;i++)if(Area(i).Contains(p))return i;
            return -1;
        }
        static readonly int[] metrics={1,4,2,0,3,-1,-1,-1,3,-1,-1,-1,-1,-1,-1};
        void Page(int delta){offset=Math.Min(Math.Max(0,(nodes.Length-1)/Rows*Rows),Math.Max(0,offset+delta*Rows));Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){Page(e.Delta>0?-1:1);base.OnMouseWheel(e);}
        protected override void OnMouseMove(MouseEventArgs e){
            int k=Hit(e.Location),x=k==8?e.X:-1;
            if(k!=hover||probe!=x){hover=k;probe=x;Cursor=k>=0?Cursors.Hand:Cursors.Default;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){hover=probe=-1;Invalidate();base.OnMouseLeave(e);}
        protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||key==Keys.Enter||base.IsInputKey(key);}
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Enter)Drill();
            if(nodes.Length>0&&(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right))SelectNode(nodes[(Array.IndexOf(nodes,selected)+nodes.Length+(e.KeyCode==Keys.Left?-1:1))%nodes.Length].Id);
            base.OnKeyDown(e);
        }
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(e.Button!=MouseButtons.Left)return;int k=Hit(e.Location);if(k<0)return;
            if(k>=20){SelectNode(nodes[offset+k-20].Id);return;}
            if(k==9){Page(e.X<Area(9).Left+Area(9).Width/2?-1:1);return;}
            if(k==5){ShowEarnings();return;}
            if(k==8){Drill();return;}
            if(k==6||k==7){if(selected!=null&&selected.Online(FleetService.Now())&&selected.Gpus.Length>1){card=(card+selected.Gpus.Length+(k==6?-1:1))%selected.Gpus.Length;Invalidate();}else Drill();return;}
            if(metrics[k]>=0){metric=metrics[k];Invalidate();return;}
            Drill();
        }
        void TextAt(Graphics g,Rectangle r,string value,bool right=false,bool bright=false,float size=9){
            if(r.Width<1||r.Height<1)return;
            Palette.Label(g,value??"—",Face(Ui.Chinese,size,bright?FontStyle.Bold:FontStyle.Regular),bright?Ui.Accent:MainWindow.Muted,r,right?TextFormatFlags.Right:TextFormatFlags.Left);
        }
        void Pair(Graphics g,Rectangle r,string a,string b){
            int w=Math.Min(r.Width/2,TextRenderer.MeasureText(a,Font).Width+D(9));
            TextAt(g,new Rectangle(r.X+D(11),r.Y,w,r.Height),a);
            TextAt(g,new Rectangle(r.X+w+D(8),r.Y,r.Width-w-D(19),r.Height),b,true,true);
        }
        static Rectangle Slice(Rectangle r,int i,int n){return new Rectangle(r.X,r.Top+i*r.Height/n,r.Width,r.Height/n);}
        void Bar(Graphics g,int k,string a,string b,double? amount){
            var r=Area(k);Pair(g,new Rectangle(r.X,r.Y,r.Width,r.Height*3/5),a,b);
            int x=r.Left+D(12),y=r.Bottom-D(16),w=r.Width-D(24);
            using(var p=new Pen(MainWindow.Border,Ui.Scale)){
                g.DrawLine(p,x,y,x+w,y);for(int j=0;j<5;j++)g.DrawLine(p,x+w*j/4,y,x+w*j/4,y-D(7));
            }
            if(amount>0)using(var brush=new LinearGradientBrush(new Point(x,y),new Point(x+w,y),Ui.Selection,Ui.Accent))g.FillRectangle(brush,x,y-D(7),(float)Math.Min(w,amount.Value*w/100),D(7));
        }
        void Heading(Graphics g,int k,string title,string action){
            var r=Area(k);var h=Slice(r,0,5);
            Pair(g,h,title,action);
            using(var p=new Pen(MainWindow.Border,Ui.Scale))g.DrawLine(p,h.Left+D(11),h.Bottom,h.Right-D(11),h.Bottom);
        }
        static string Yuan(double? amount) {return amount.HasValue?"¥ "+MainWindow.Num(amount,"","0.0000"):"—";}
        void Forecast(Graphics g){
            var r=Area(5);var e=estimate;if(e==null)return;
            Heading(g,5,e.ManualPreview?"手动试算":"全机预估","24 小时   ›");
            if(!e.DailyCoins.HasValue){
                Pair(g,Slice(r,1,5),"挖矿中",live.Count(n=>n.Running)+" 台");
                Pair(g,Slice(r,2,5),"用电",e.DailyPowerCost.HasValue && e.CurrentWatts>0?MainWindow.Num(e.CurrentWatts*24/1000," 度","0.00"):"—");
                Pair(g,Slice(r,3,5),"电费",e.CurrentWatts>0?Yuan(e.DailyPowerCost):"—");
                TextAt(g,Rectangle.Inflate(Slice(r,4,5),-D(11),0),hasBaseline?"等待算力   ›":"填写收益参数   ›",false,true);
                return;
            }
            Pair(g,Slice(r,1,5),"产出",MainWindow.Num(e.DailyCoins," PRL","0.000000"));
            Pair(g,Slice(r,2,5),"毛收入",Yuan(e.DailyRevenue));
            Pair(g,Slice(r,3,5),"电费",Yuan(e.DailyPowerCost));
            Pair(g,Slice(r,4,5),"净收益",Yuan(e.DailyNet));
        }
        void DeviceLine(Graphics g,int k,int row,string title,string value,double? ratio){
            var r=Slice(Area(k),row,5);
            Pair(g,new Rectangle(r.Left,r.Top,r.Width,r.Height-D(3)),title,value);
            if(!ratio.HasValue)return;
            int x=r.X+D(11),y=r.Bottom-D(4),w=r.Width-D(22);
            using(var p=new Pen(MainWindow.Border,Ui.Scale))g.DrawLine(p,x,y,x+w,y);
            using(var p=new Pen(Ui.Accent,Ui.Scale))g.DrawLine(p,x,y,x+(float)(w*Math.Max(0,Math.Min(ratio.Value,1))),y);
        }
        void Device(Graphics g,NodeReport node,Gpu gpu){
            bool several=gpu!=null&&node.Gpus.Length>1;
            string index=gpu==null?"":"#"+gpu.Index;
            Heading(g,6,"显卡资源",several?"‹   "+index:index+"   ›");
            Heading(g,7,"散热与供电",index+"   ›");
            if(gpu==null){
                for(int k=6;k<=7;k++)TextAt(g,Rectangle.Inflate(Area(k),-D(11),0),node==null?"等待矿机接入":node.Online(FleetService.Now())?"等待显卡数据":"矿机离线");
                return;
            }
            DeviceLine(g,6,1,"负载",MainWindow.Num(gpu.Utilization,"%"),gpu.Utilization/100);
            DeviceLine(g,6,2,"核心频率",MainWindow.Num(gpu.CoreClock," MHz"),null);
            string memory=MainWindow.Num(gpu.MemoryUsed/1024,"","0.00")+" / "+MainWindow.Num(gpu.MemoryTotal/1024," GB","0.#");
            DeviceLine(g,6,3,"显存",gpu.MemoryUsed.HasValue && gpu.MemoryTotal.HasValue?memory:"—",gpu.MemoryTotal>0?gpu.MemoryUsed/gpu.MemoryTotal:null);
            DeviceLine(g,6,4,"显存负载",MainWindow.Num(gpu.MemoryUtilization,"%"),gpu.MemoryUtilization/100);
            string limit=node.TemperatureLimit>0?" / "+node.TemperatureLimit:"";
            DeviceLine(g,7,1,"温度 / 保护",gpu.Temperature.HasValue?MainWindow.Num(gpu.Temperature,limit+" °C"):"—",node.TemperatureLimit>0?gpu.Temperature/node.TemperatureLimit:null);
            DeviceLine(g,7,2,"风扇转速",MainWindow.Num(gpu.Fan,"%"),gpu.Fan/100);
            DeviceLine(g,7,3,"功耗 / 上限",MainWindow.Num(gpu.Power,"","0.0")+" / "+MainWindow.Num(gpu.PowerLimit," W","0.#"),gpu.PowerLimit>0?gpu.Power/gpu.PowerLimit:null);
            DeviceLine(g,7,4,"驱动",Driver.ClockState(gpu.ClockReasons),null);
        }
        double? Reading(PowerPoint p){return metric==3?p.Rate:metric==0?p.Power:metric==1?p.Load:metric==2?p.Temperature:p.Vram;}
        string ReadingText(double? v){return MainWindow.Num(v,new[]{" W","%"," °C"," TH/s"," GB"}[metric],metric==3||metric==4?"0.00":metric==0?"0.0":"0");}
        void Plot(Graphics g){
            Rectangle r=Area(8);int pad=D(14);
            Pair(g,new Rectangle(r.X,r.Top,r.Width,D(33)),new[]{"总功耗","平均负载","最高温度","总算力","显存用量"}[metric],ReadingText(Reading(total)));
            Rectangle plot=Rectangle.FromLTRB(r.X+pad,r.Y+D(47),r.Right-pad,r.Bottom-D(35));
            if(plot.Height<10)return;
            using(var dot=new SolidBrush(MainWindow.Border))for(int j=0;j<15;j++)for(int i=0;i<29;i++)g.FillEllipse(dot,plot.X+i*plot.Width/28,plot.Y+j*plot.Height/14,1.6f*Ui.Scale,1.6f*Ui.Scale);
            var samples=series.Where(p=>Reading(p).HasValue).ToArray();
            if(samples.Length==0){TextAt(g,plot,"等待在线矿机");return;}
            double hi=samples.Max(p=>Reading(p).Value),lo=samples.Min(p=>Reading(p).Value);
            double margin=Math.Max(.5,(hi-lo)*.12);hi+=margin;lo=Math.Max(0,lo-margin);
            long first=series[0].Time,span=Math.Max(3000,series.Last().Time-first);PointF mark=PointF.Empty;
            PowerPoint prior=null,nearest=null;float distance=float.MaxValue;
            using(var p=new Pen(Ui.Accent,Ui.Scale*1.9f))using(var aura=new Pen(Color.FromArgb(28,Ui.Accent),Ui.Scale*6)){
                PointF prev=PointF.Empty;
                foreach(var item in samples){
                    var pt=new PointF(plot.X+plot.Width*(float)(item.Time-first)/span,plot.Bottom-(float)((Reading(item).Value-lo)*plot.Height/(hi-lo)));
                    if(prior!=null&&item.Time-prior.Time<11000){g.DrawLine(aura,prev,pt);g.DrawLine(p,prev,pt);}
                    float d=Math.Abs(pt.X-(probe<0?plot.Right:probe));if(d<distance){mark=pt;distance=d;nearest=item;}
                    prior=item;prev=pt;
                }
            }
            int a=D(5);using(var b=new SolidBrush(Ui.Accent))g.FillPolygon(b,new[]{new PointF(mark.X,mark.Y-a),new PointF(mark.X+a,mark.Y+a),new PointF(mark.X-a,mark.Y+a)});
            Pair(g,new Rectangle(r.X,r.Bottom-D(31),r.Width,D(30)),DateTimeOffset.FromUnixTimeMilliseconds(nearest.Time).LocalDateTime.ToString("HH:mm:ss"),ReadingText(Reading(nearest))+"    ›");
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Ui.Bar);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(total==null||Width<D(360)||Height<D(250))return;
            for(int i=0;i<=14;i++){
                var r=Area(i);
                using(var b=new SolidBrush(hover==i?Ui.Hover:MainWindow.Surface))g.FillRectangle(b,r);
                using(var p=new Pen(hover==i||i<5&&metrics[i]==metric?Ui.Accent:MainWindow.Border,Ui.Scale))g.DrawLine(p,r.Left,r.Top,r.Right,r.Top);
            }
            var cards=live.SelectMany(n=>n.Gpus).ToArray();double capacity=cards.Sum(c=>c.MemoryTotal??0)/1024,limit=cards.Sum(c=>c.PowerLimit??0);
            Bar(g,0,"平均负载",MainWindow.Num(total.Load,"%"),total.Load);
            Bar(g,1,"显存合计",MainWindow.Num(total.Vram," GB","0.0"),capacity>0?total.Vram*100/capacity:null);
            Bar(g,2,"最高温度",MainWindow.Num(total.Temperature," °C"),total.Temperature);
            Bar(g,3,"总功耗",MainWindow.Num(total.Power," W","0.0"),limit>0?total.Power*100/limit:null);
            var rateBox=Area(4);TextAt(g,new Rectangle(rateBox.X+D(11),rateBox.Y,rateBox.Width-D(22),rateBox.Height*2/5),"总算力");
            Digits.Print(g,MainWindow.Num(total.Rate," TH/s","0.00"),Face(Ui.Latin,9),new Rectangle(rateBox.X+D(11),rateBox.Y+rateBox.Height*2/5,rateBox.Width-D(22),rateBox.Height/2),Ui.Accent,D(17),false);
            Forecast(g);
            long now=FleetService.Now();var v=selected;bool on=v!=null&&v.Online(now);var gpu=on&&v.Gpus.Length>card?v.Gpus[card]:null;
            Device(g,v,gpu);
            Plot(g);
            var list=Area(9);Pair(g,new Rectangle(list.X,list.Y,list.Width,D(32)),"‹   矿机选择",(offset/Rows+1)+" / "+Math.Max(1,(nodes.Length+Rows-1)/Rows)+"   ›");
            for(int i=0;i<Rows && i+offset<nodes.Length;i++) {
                var row=LineRect(i);var node=nodes[i+offset];bool active=v!=null&&v.Id==node.Id;
                if(active||hover==i+20)using(var b=new SolidBrush(active?Ui.Selection:Ui.Hover))g.FillRectangle(b,row);
                if(active)using(var b=new SolidBrush(Ui.Accent))g.FillRectangle(b,row.X,row.Y,D(2),row.Height);
                bool online=node.Online(now);
                TextAt(g,new Rectangle(row.X+D(10),row.Y,row.Width*4/10-D(14),row.Height),node.Worker,false,active);
                TextAt(g,new Rectangle(row.X+row.Width*4/10,row.Y,row.Width/4,row.Height),online?node.Status:"离线");
                TextAt(g,new Rectangle(row.X+row.Width*65/100,row.Y,row.Width*35/100-D(8),row.Height),online&&node.Running?node.Hashrate:"—",true,true);
            }
            var info=Area(10);
            if(v==null){TextAt(g,Rectangle.Inflate(info,-D(10),0),"等待矿机接入");return;}
            TextAt(g,Rectangle.Inflate(Slice(info,0,7),-D(10),0),v.Worker+"    ›",false,true,10);
            Pair(g,Slice(info,1,7),"控制",access);
            Pair(g,Slice(info,2,7),"显卡",gpu==null?"—":gpu.Name.Replace("NVIDIA GeForce ",""));
            Pair(g,Slice(info,3,7),"运行时长",on&&v.Running?(v.Uptime/3600).ToString("00")+TimeSpan.FromSeconds(v.Uptime).ToString(@"\:mm\:ss"):"—");
            Pair(g,Slice(info,4,7),"接受 / 拒绝",on?v.Accepted+" / "+v.Rejected:"—");
            Pair(g,Slice(info,5,7),"功耗",on?MainWindow.Num(v.Power," W","0.0"):"—");
            Pair(g,Slice(info,6,7),"上报",DateTimeOffset.FromUnixTimeMilliseconds(v.ReceivedAt).LocalDateTime.ToString("HH:mm:ss"));
            Pair(g,Area(11),"算力",on&&v.Running?v.Hashrate:"—");
            Pair(g,Area(12),"能效",on&&v.Power>0&&v.Rate()>0?MainWindow.Num(1000*v.Rate()/v.Power," GH/s/W","0.0"):"—");
            Pair(g,Area(13),"本次用电",on&&v.Running?MainWindow.Num(v.Energy," 度","0.0000"):"—");
            Pair(g,Area(14),"查看逐卡详情",v.Gpus.Length+" 张   ›");
        }
    }
}
