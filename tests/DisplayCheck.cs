using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using PearlLite;

// 只在隔离目录构造程序自己的控件，验证布局，不切换桌面设置也不启动挖矿。
class DisplayCheck
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Call(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name,Private|BindingFlags.Public).Invoke(target,args);
    }
    static Control Part(Form f,string name) { return (Control)f.GetType().GetField(name,Private).GetValue(f); }
    static void Check(bool ok,string text) { if(!ok)throw new Exception(text); }
    static void Layout(Form f,int dpi,Rectangle screen)
    {
        Call(f,"ApplyDisplay",dpi,screen,new Rectangle(screen.Left+100,screen.Top+100,1200,800));
        f.PerformLayout();
        Call(f,"ShowTrend",false);
        var scene=Part(f,"cockpit");
        for(int i=0;i<4;i++) {
            Call(scene,"SetView",i);
            int visible=0;
            for(int n=0;n<4;n++) {
                Point target=(Point)Call(scene,"Target",n);
                bool shown=(bool)Call(scene,"TargetVisible",n),expected=i==3?n>=2:n<3;
                Check(shown==expected,"显卡正背面热点集合错误："+i+" / "+n);
                if(shown){
                    visible++;
                    Check(scene.ClientRectangle.Contains(target) && (int)Call(scene,"Hit",target)==n,"显卡视角热点偏移："+i+" / "+n+" "+target+" "+scene.ClientSize);
                }else Check((int)Call(scene,"Hit",target)!=n,"隐藏热点仍可命中："+i+" / "+n);
            }
            Check(visible==(i==3?2:3),"正背面热点数量不正确："+i+" / "+visible);
        }
        Call(f,"ShowTrend",true);
        var chart=Part(f,"chart"); var grid=(DataGridView)Part(f,"gpuGrid");
        var close=f.Controls.Find("CloseWindowButton",true)[0];
        var exit=f.Controls.Find("ExitApplicationButton",true)[0];
        var light=f.Controls.Find("Theme_light",true)[0];
        var nav=f.Controls.Find("NavigatePage1",true)[0];
        Check(screen.Contains(f.Bounds),"窗口超出可用区域："+f.Bounds);
        foreach(var c in new[]{close,exit,light,nav}) Check(c.Right<=c.Parent.ClientSize.Width+2 && c.Bottom<=c.Parent.ClientSize.Height+2,"按钮越界："+c.Name+"  "+c.Bounds+"  "+c.Parent.ClientSize);
        Check(grid.RowTemplate.Height>grid.Font.Height+4 && grid.ColumnHeadersHeight>grid.Font.Height+4,"表格行高不足");
        Check(Math.Abs(grid.Font.Size-12*light.Width/54f)<0.5,"字号与按钮缩放不一致");
        Rectangle previous=Rectangle.Empty;
        for(int i=0;i<9;i++) {
            var r=(Rectangle)Call(chart,"ButtonRect",i);
            Check(r.Left>=previous.Right && chart.ClientRectangle.Contains(r),"图表切换按钮重叠或超出范围："+r+"  "+chart.ClientSize);
            Check((int)Call(chart,"Hit",new Point(r.Left+r.Width/2,r.Top+r.Height/2))==i,"点击区域不匹配");
            previous=r;
        }
        Console.WriteLine("{0} DPI：{1}×{2}，字号 {3:0.#} 像素，表格行高 {4}",dpi,f.Width,f.Height,f.Font.Size,grid.RowTemplate.Height);
    }
    static void Render(Control control,string path)
    {
        using(var b=new Bitmap(control.Width,control.Height))
        using(var g=Graphics.FromImage(b)) {
            Call(control,"OnPaint",new PaintEventArgs(g,control.ClientRectangle));
            b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Sections(Form f, App app, string output)
    {
        var sections=Part(f,"sections"); var status=Part(f,"status");var subtitle=Part(f,"pageSubtitle");
        var tabs=Part(f,"tabs");var secondary=Part(f,"secondarySection");var primary=Part(f,"primarySection");
        foreach(int group in new[]{1,2}) {
            Call(f,"SelectPage",group);sections.Parent.PerformLayout();
            Check(subtitle.Right<=sections.Left && sections.Right<=status.Left,"二级导航与标题栏重叠："+subtitle.Bounds+sections.Bounds+status.Bounds);
            Call(secondary,"OnClick",EventArgs.Empty);
            var nav=f.Controls.Find("NavigatePage"+group,true)[0];
            Check((bool)nav.GetType().GetProperty("Selected").GetValue(nav,null),"进入子页丢失导航选中状态");
            Check((int)tabs.GetType().GetProperty("SelectedIndex").GetValue(tabs,null)==(group==1?3:4),"子页面跳转错误");
            Call(primary,"OnClick",EventArgs.Empty);
            Check((int)tabs.GetType().GetProperty("SelectedIndex").GetValue(tabs,null)==group,"无法返回主选项");
        }
        var log=Part(f,"logs");var handle=log.Handle;
        Call(f,"ApplyTheme","light");Call(f,"ApplyTheme","dark");
        Check(handle==log.Handle,"切换主题时日志控件被重建");
        if(output==null)return;
        Call(f,"SelectPage",3);
        log.Text=String.Join(Environment.NewLine,Array.ConvertAll(new int[120],delegate(int i){return "00:01:00   [系统]   原生滚动条样例"+new string(' ',145)+"行尾";}));
        using(var raster=new Bitmap(log.Width,log.Height)) {
            log.DrawToBitmap(raster,new Rectangle(Point.Empty,log.Size));
            raster.Save(System.IO.Path.Combine(output,"日志控件.png"));
        }
        Call(f,"SelectPage",2);
        object s=Call(app,"View",2);var type=s.GetType();
        long now=FleetService.Now();var track=Part(f,"track");
        var cards=new[]{new Gpu {Name="RTX 3060 Ti",Power=205.4,PowerLimit=240,Temperature=61,Fan=70,MemoryUsed=4235,MemoryTotal=8192,Utilization=99,MemoryUtilization=7,CoreClock=1965},new Gpu {Index=1,Name="测试显卡"}};
        var n=new NodeReport {Id="1",Worker="测试机",Name="测试机",Gpus=cards,ReceivedAt=now,Running=true,Power=205.4,Temperature=61,TemperatureLimit=83,Accepted=112,Uptime=3608,Hashrate="63.50 TH/s",Status="挖矿中",Energy=0.209};
        type.GetField("Gpus").SetValue(s,cards);type.GetField("Nodes").SetValue(s,new[]{n});
        type.GetField("Earnings").SetValue(s,new EarningsView {DailyCoins=0.125,DailyRevenue=5.05,DailyPowerCost=2.91,DailyNet=2.14});
        type.GetField("FleetHistory").SetValue(s,new[]{new PowerPoint {Time=now-6000,Rate=63},new PowerPoint {Time=now-3000,Rate=63.7},new PowerPoint {Time=now,Rate=63.5}});
        Call(track,"Sync",s,n,"本机");
        var brand=f.Controls.Find("CloseWindowButton",true)[0].Parent.Parent.Parent;
        foreach(Control c in brand.Controls)if(c.GetType().Name=="BrandPanel") Render(c,System.IO.Path.Combine(output,"品牌.png"));
        track.Dock=DockStyle.None;track.Size=new Size(1030,416);
        Render(track,System.IO.Path.Combine(output,"多机控件.png"));
        foreach(int k in new[]{7,6,5}) {
            var a=(Rectangle)Call(track,"Area",k);
            Call(track,"OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,a.Left+a.Width/2,a.Top+a.Height/2,0));
            if(k==5)Check((int)tabs.GetType().GetProperty("SelectedIndex").GetValue(tabs,null)==4,"收益入口未打开统计");
            else Check((int)track.GetType().GetField("card",Private).GetValue(track)==(k==7?1:0),"逐卡切换错误");
        }
        Call(f,"SelectPage",0);var scene=Part(f,"cockpit");scene.Dock=DockStyle.None;scene.Size=new Size(1100,490);
        Call(scene,"UpdateData",s,205.4,61d,63.5,63d);
        Call(scene,"SetView",0);
        foreach(int i in new[]{0,3}){
            Call(scene,"SetView",i);
            Check((string)Call(scene,"ReadoutName",5)==(i==0?"能效":"显存占用"),"正背面第六读数名称未切换");
            Check((int)Call(scene,"ReadoutMetric",5)==(i==0?5:4),"正背面第六读数趋势映射不正确");
            Render(scene,System.IO.Path.Combine(output,"显卡视角"+i+".png"));
        }
        Console.WriteLine("两级导航、日志主题、逐卡切换、收益入口与离屏绘制通过。");
    }
    static MouseEventArgs Left(Point p,int clicks=1){return new MouseEventArgs(MouseButtons.Left,clicks,p.X,p.Y,0);}
    static object Field(object control,string name){return control.GetType().GetField(name,Private).GetValue(control);}
    static void Await(Func<bool> condition,string error) {
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while(!condition()&&elapsed.ElapsedMilliseconds<2500){Application.DoEvents();System.Threading.Thread.Sleep(8);}
        Check(condition(),error);
    }
    static void Pump(int milliseconds){
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while(elapsed.ElapsedMilliseconds<milliseconds){Application.DoEvents();System.Threading.Thread.Sleep(4);}
    }
    static double Angle(double value){return value-360*Math.Floor((value+180)/360);}
    static void AtOverview(Control scene,string reason){
        Check(!(bool)Field(scene,"free") && (int)Field(scene,"view")==0 &&
            (double)Field(scene,"yaw")==-32 && (double)Field(scene,"pitch")==27 && (double)Field(scene,"roll")==4,reason);
    }
    static Bitmap Draw(Control control) {
        var b=new Bitmap(control.Width,control.Height);
        using(var g=Graphics.FromImage(b))Call(control,"OnPaint",new PaintEventArgs(g,control.ClientRectangle));
        return b;
    }
    static int Different(Bitmap a,Bitmap b,Rectangle box){
        int n=0;
        for(int y=box.Top;y<box.Bottom;y++)for(int x=box.Left;x<box.Right;x++)
            if(a.GetPixel(x,y)!=b.GetPixel(x,y))n++;
        return n;
    }
    static void Orbit(Form f,string output){
        Call(f,"SelectPage",0);Call(f,"ShowTrend",false);
        var scene=Part(f,"cockpit");Call(scene,"SetView",0);
        var p=new Point(scene.Width/2,scene.Height/2);
        var target=(Point)Call(scene,"Target",0);
        var lens=scene.GetType().GetProperty("Lens",Private).GetValue(scene,null);
        Check(target==Point.Round((PointF)Call(lens,"P",190d,0d,-55d)),"负载热点未位于右风扇中心");
        Check((Point)Call(scene,"Target",1)==Point.Round((PointF)Call(lens,"P",-190d,0d,-55d)),"温度热点未位于左风扇中心");
        Call(scene,"OnMouseDown",Left(target));
        Call(scene,"OnMouseMove",Left(new Point(target.X+1,target.Y+1)));
        Call(scene,"OnMouseClick",Left(target));Call(scene,"OnMouseUp",Left(target));
        Check(!(bool)Field(scene,"free"),"轻点误判为旋转");
        Check((bool)Field(f,"showTrend")&&(int)Field(Part(f,"chart"),"metric")==1,"负载热点未打开负载趋势");
        Call(f,"ShowTrend",false);
        var diamond=(Point)Call(scene,"Target",1);
        Call(scene,"OnMouseDown",Left(diamond));Call(scene,"OnMouseClick",Left(diamond));Call(scene,"OnMouseUp",Left(diamond));
        Check((int)Field(scene,"view")==1,"单击红点不能切换视角");
        Call(scene,"SetView",0);
        Call(scene,"OnMouseDown",Left(p));
        var readout=(Rectangle)Call(scene,"Readout",0);
        var release=new Point(readout.Left+readout.Width/2,readout.Top+readout.Height/2);
        Call(scene,"OnMouseMove",Left(release));Call(scene,"OnMouseClick",Left(release));
        Check((bool)Field(scene,"free")&&!(bool)Field(f,"showTrend"),"拖动过程中误触读数");
        double yaw=(double)Field(scene,"yaw"), pitch=(double)Field(scene,"pitch");
        Check(Math.Abs(yaw+32)>1&&Math.Abs(pitch-27)>1,"拖动未改变两轴视角");
        Call(scene,"OnMouseUp",Left(release));
        Check(!(bool)Field(f,"showTrend"),"松手结束拖动误触读数");
        Call(scene,"Rest");
        AtOverview(scene,"隐藏场景没有结束自由旋转并复位");
        Call(scene,"OnMouseDown",Left(p,2));Call(scene,"OnMouseUp",Left(p,2));
        Check((Point)Call(scene,"Target",0)==target,"双击没有返回总览");
        Call(scene,"OnMouseDown",Left(p));
        int w=(int)(scene.Width*.636),h=(int)(scene.Height*.739);
        foreach(int a in new[]{-180,-90,-45,0,90,135,180,270,360}) {
            var now=new Point(p.X-(int)Math.Round((a+32)*w/360d),p.Y+(int)Math.Round((a-27)*h/180d));
            Call(scene,"OnMouseMove",Left(now));
            using(var frame=Draw(scene))if(a==-45)frame.Save(System.IO.Path.Combine(output,"自由旋转.png"));
        }
        Call(scene,"OnMouseCaptureChanged",EventArgs.Empty);
        Check(!(bool)Field(scene,"dragging"),"失去鼠标捕获后仍在拖动");
        Call(scene,"OnKeyDown",new KeyEventArgs(Keys.Home));
        Check((Point)Call(scene,"Target",0)==target,"快捷键未复位");
        foreach(int preset in new[]{0,3}){
            Call(scene,"SetView",preset);
            var metricReadout=(Rectangle)Call(scene,"Readout",5);
            var point=new Point(metricReadout.Left+metricReadout.Width/2,metricReadout.Top+metricReadout.Height/2);
            Call(scene,"OnMouseDown",Left(point));Call(scene,"OnMouseUp",Left(point));Call(scene,"OnMouseClick",Left(point));
            Check((bool)Field(f,"showTrend")&&(int)Field(Part(f,"chart"),"metric")== (preset==0?5:4),"正背面侧读数打开的趋势与标签不一致");
            Call(f,"ShowTrend",false);
        }
        Call(scene,"SetView",0);
        Console.WriteLine("正背面热点精简、扇心定位、隐藏命中、负载与能效趋势、双轴旋转、临界角绘制、捕获中断和隐藏复位通过。");
    }
    static void Inertia(Control scene,string output){
        var camera=(Timer)Field(scene,"timer");
        Call(scene,"SetView",0);Await(delegate{return !camera.Enabled;},"惯性测试无法回到总览");
        var p=new Point(scene.Width/2,scene.Height/2);
        Action flick=delegate {
            Call(scene,"OnMouseDown",Left(p));Pump(18);
            Call(scene,"OnMouseMove",Left(new Point(p.X+28,p.Y+5)));Pump(18);
            Call(scene,"OnMouseMove",Left(new Point(p.X+72,p.Y+15)));
            Call(scene,"OnMouseUp",Left(new Point(p.X+72,p.Y+15)));
        };
        flick();
        Check(camera.Enabled && (bool)Field(scene,"free") && (double)Field(scene,"coastTime")>.1,"快速松手没有启动惯性滑行");
        double yaw=(double)Field(scene,"yaw"),pitch=(double)Field(scene,"pitch");
        Pump(36);
        Check(Angle((double)Field(scene,"yaw")-yaw)<-.3 && Angle((double)Field(scene,"pitch")-pitch)>.05,"松手后没有沿原来的双轴方向继续转动");
        using(var raster=Draw(scene))raster.Save(System.IO.Path.Combine(output,"惯性滑行.png"));
        Await(delegate{return !camera.Enabled;},"惯性结束后计时器没有停止");
        AtOverview(scene,"惯性结束后未精准回到默认视角");

        Call(scene,"OnMouseDown",Left(p));Pump(55);
        Call(scene,"OnMouseMove",Left(new Point(p.X-32,p.Y+9)));Pump(160);
        Call(scene,"OnMouseUp",Left(new Point(p.X-32,p.Y+9)));
        Check((double)Field(scene,"coastTime")==0,"按住停稳后松手仍使用过期甩动速度");
        Await(delegate{return !camera.Enabled;},"停稳松手后不能回正");AtOverview(scene,"停稳松手的终点不准确");

        flick();Pump(20);
        Call(scene,"OnMouseDown",Left(p));
        Call(scene,"OnMouseMove",Left(new Point(p.X-25,p.Y-12)));
        Check(!camera.Enabled && (bool)Field(scene,"dragging"),"回正中重新拖动没有接管相机");
        Call(scene,"OnMouseUp",Left(new Point(p.X-25,p.Y-12)));
        Call(scene,"OnMouseDown",Left(p,2));Call(scene,"OnMouseUp",Left(p,2));
        Await(delegate{return !camera.Enabled;},"双击不能打断回正");AtOverview(scene,"双击打断后的终点错误");

        flick();Pump(20);Call(scene,"OnKeyDown",new KeyEventArgs(Keys.Home));
        Await(delegate{return !camera.Enabled;},"Home 不能打断惯性");AtOverview(scene,"Home 复位后的终点错误");
        flick();scene.Visible=false;
        Check(!camera.Enabled && !(bool)Field(scene,"pressed"),"隐藏后仍运行惯性相机或占用拖动状态");
        AtOverview(scene,"惯性过程中隐藏没有回到总览");scene.Visible=true;
        Console.WriteLine("快速双轴滑行、停稳松手、自动回正、重新拖动接管、双击及 Home 打断、隐藏停止通过。");
    }
    static void Motion(Form f,App app,string output){
        // 窗体只作无桌面父窗口的子控件，使用真实消息循环与计时器，禁用实例的菜单动画。
        f.GetType().GetProperty("MenuAnimations",Private).SetValue(f,false,null);
        using(var host=new Panel()) {
            f.TopLevel=false;host.Controls.Add(f);f.Visible=true;
            Call(f,"SelectPage",0);Call(f,"ShowTrend",false);
            Application.DoEvents();
            ((Timer)Field(f,"refresh")).Stop();
            var scene=Part(f,"cockpit");var wind=(Timer)Field(scene,"breeze");var camera=(Timer)Field(scene,"timer");
            Check(scene.Visible && !f.TopLevel,"离屏显示场景初始化失败");
            object s=Call(app,"View",0);var type=s.GetType();
            type.GetField("Running").SetValue(s,true);
            type.GetField("Hashrate").SetValue(s,"64.25 TH/s");
            Action update=delegate {Call(scene,"UpdateData",s,205.4,61d,64.25,64.25);};
            update();
            Await(delegate{return wind.Enabled&&(float)Field(scene,"speed")>.8f;},"禁用菜单特效后风扇未启动");
            using(var first=Draw(scene)){
                first.Save(System.IO.Path.Combine(output,"气流.png"));
                float phase=(float)Field(scene,"phase");
                Await(delegate{return (float)Field(scene,"phase")-phase>.09f;},"设备动画未推进");
                using(var second=Draw(scene)) {
                    var model=new Rectangle(scene.Width/3,scene.Height/3,scene.Width/3,scene.Height/3);
                    Check(Different(first,second,model)>800,"两帧之间扇叶没有实际移动");
                }
            }
            Inertia(scene,output);
            Call(scene,"SetView",3);
            Await(delegate{return !camera.Enabled;},"不能切换到背面");
            double backYaw=(double)Field(scene,"yaw");Pump(1550);
            Check((int)Field(scene,"view")==3 && (double)Field(scene,"yaw")==backYaw && !camera.Enabled,"点击固定预设后不应自动回正");
            using(var first=Draw(scene)) {
                float phase=(float)Field(scene,"phase");
                Await(delegate{return (float)Field(scene,"phase")-phase>.06f;},"切换视角打断了气流");
                using(var second=Draw(scene))Check(Different(first,second,new Rectangle(scene.Width/6,0,scene.Width*2/3,scene.Height))>60,"背面气流定格");
            }
            Call(scene,"SetView",0);
            scene.Visible=false;
            Check(!wind.Enabled&&!camera.Enabled&&Field(scene,"scene")==null,"隐藏后仍然绘制");
            update();Check(!wind.Enabled,"隐藏期间重新启动计时器");
            scene.Visible=true;
            Await(delegate{return wind.Enabled&&(float)Field(scene,"speed")>.1f;},"重新显示后动画没有恢复");
            type.GetField("Running").SetValue(s,false);update();
            Await(delegate{return !wind.Enabled;},"暂停挖矿后没有停转");
            Check((float)Field(scene,"speed")==0,"停转后气流未清零");
            f.Visible=false;host.Controls.Remove(f);
            Console.WriteLine("关闭菜单动画时，双帧风扇及气流变化、视角切换、隐藏挂起、显示恢复和暂停停转通过。");
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        var app=(App)Activator.CreateInstance(typeof(App),Private,null,new object[]{args[0],true,true},null);
        try {
            var type=typeof(App).Assembly.GetType("PearlLite.MainWindow");
            using(var f=(Form)Activator.CreateInstance(type,app,true)) {
                var handle=f.Handle;
                Call(f,"SelectPage",0);
                var screen=new Rectangle(0,0,3840,2050);
                var draft=Part(f,"worker"); draft.Text="draft-test";
                var defaultColor=f.BackColor;
                foreach(var dpi in new[]{96,120,144,168,192,240,144,96}) {
                    Layout(f,dpi,screen);
                    Call(f,"ApplyTheme","light");
                    Check(f.BackColor.GetBrightness()>0.85 && draft.ForeColor.R>140 && draft.ForeColor.G<70,"浅色对比度异常");
                    Call(f,"ApplyTheme","dark");
                    Check(f.BackColor==defaultColor && draft.ForeColor.R>220 && draft.ForeColor.G<90,"无法还原深色");
                }
                Check(f.Size==new Size(1240,820),"跨屏往返尺寸漂移");
                Layout(f,144,new Rectangle(-1920,0,1920,1020));
                Layout(f,120,new Rectangle(0,0,1366,720));
                Layout(f,96,new Rectangle(0,0,1280,672));
                Sections(f,app,null);
                Call(f,"SelectPage",0);
                Layout(f,144,screen);
                Check(f.Size==new Size(1860,1230),"从小屏返回后窗口尺寸丢失");
                Call(f,"ApplyTheme","system");
                Check(draft.Text=="draft-test","缩放或切换主题丢失未保存内容");
                Call(f,"ApplyDisplay",96,new Rectangle(0,0,1070,690),Rectangle.Empty);
                Sections(f,app,args[0]);
                Orbit(f,args[0]);
                Motion(f,app,args[0]);
                Console.WriteLine("主题往返、未保存编辑、任务栏边界和图表点击区域通过。");
            }
            return 0;
        } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        finally { app.ExitThread();app.Dispose(); }
    }
}
