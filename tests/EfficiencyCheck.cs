using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using PearlLite;

// 只验证采样解释和已有数据的能效换算，不修改驱动，也不启动矿工。
class EfficiencyCheck
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static Exception messageError;
    static object Call(object target,string name,params object[] args){return target.GetType().GetMethod(name,Flags).Invoke(target,args);}
    static void Pump(){Application.DoEvents();if(messageError!=null)throw new Exception("消息绘制异常",messageError);}
    [STAThread] static int Main(string[] args){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e){messageError=e.Exception;};
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Directory.CreateDirectory(args[0]);
        var assembly=typeof(Gpu).Assembly;
        var driver=assembly.GetType("PearlLite.Driver").GetMethod("ClockState",Flags);
        Func<ulong?,string> reason=delegate(ulong? bits){return (string)driver.Invoke(null,new object[]{bits});};
        Check(reason(null)=="限速状态不可用","未知读数被当成正常");
        Check(reason(0)=="未触发限速" && reason(3)=="未触发限速","空闲或应用时钟被误报");
        Check(reason(4)=="功耗限制","功耗原因不正确");
        Check(reason(8)=="硬件减速","通用硬件减速被误判为温控");
        Check(reason(0x60)=="温度限制","软硬件温控未合并");
        Check(reason(0x84).Contains("功耗限制") && reason(0x84).Contains("外部供电限制"),"多种原因丢失");
        Check(reason(0x200).Contains("其他驱动限制"),"未知原因被当成正常");
        var app=(App)Activator.CreateInstance(typeof(App),Flags,null,new object[]{Path.Combine(args[0],"隔离数据"),true,true},null);
        try {
        // 经过应用自己的上报克隆和序列化路径，限制原因与缺失状态必须逐卡保留。
        var cardsField=typeof(App).GetField("gpus",Flags);
        var stateGate=typeof(App).GetField("gate",Flags).GetValue(app);
        lock(stateGate){
            var original=cardsField.GetValue(app);
            try{
                cardsField.SetValue(app,new List<Gpu>{new Gpu{Index=0,Name="测试显卡一",ClockReasons=4},new Gpu{Index=1,Name="测试显卡二",ClockReasons=null}});
                var report=(NodeReport)Call(app,"CreateReport");
                Check(report.Gpus.Length==2&&report.Gpus[0].ClockReasons==4&&!report.Gpus[1].ClockReasons.HasValue,"上报克隆丢失逐卡驱动限制原因或误填缺失状态");
                var json=typeof(App).GetField("Json",Flags).GetValue(null);
                string text=(string)json.GetType().GetMethod("Serialize",new[]{typeof(object)}).Invoke(json,new object[]{report});
                var copy=(NodeReport)json.GetType().GetMethod("Deserialize",new[]{typeof(string),typeof(Type)}).Invoke(json,new object[]{text,typeof(NodeReport)});
                Check(copy.Gpus.Length==2&&copy.Gpus[0].ClockReasons==4&&!copy.Gpus[1].ClockReasons.HasValue,"上报序列化往返丢失驱动限制原因或缺失状态");
            }finally{cardsField.SetValue(app,original);}
        }
        using(var window=(Form)Activator.CreateInstance(assembly.GetType("PearlLite.MainWindow"),app,true))
        using(var host=new Panel()){
            window.GetType().GetProperty("MenuAnimations",Flags).SetValue(window,false,null);
            window.TopLevel=false;host.Controls.Add(window);window.Visible=true;
            ((Timer)window.GetType().GetField("refresh",Flags).GetValue(window)).Stop();
            Call(window,"ApplyDisplay",96,new Rectangle(0,0,1240,850),Rectangle.Empty);
            Call(window,"SelectPage",0);Call(window,"ShowTrend",true);
            Call(window,"ApplyTheme","dark");window.PerformLayout();Pump();
            var chart=(Control)window.GetType().GetField("chart",Flags).GetValue(window);
            chart.Dock=DockStyle.None;chart.Size=new Size(680,320);
            var button=(Rectangle)Call(chart,"ButtonRect",5);
            Call(chart,"OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,button.Left+button.Width/2,button.Top+button.Height/2,0));
            Check((int)chart.GetType().GetField("metric",Flags).GetValue(chart)==5,"能效按钮未切换到能效指标");
            var read=chart.GetType().GetMethod("Value",Flags);
            Func<PowerPoint,double?> value=delegate(PowerPoint point){return (double?)read.Invoke(chart,new object[]{point});};
            Check(Math.Abs(value(new PowerPoint {Rate=60,Power=200}).Value-300)<1e-8,"能效单位换算不正确");
            Check(!value(new PowerPoint {Rate=0,Power=200}).HasValue,"停机仍产生有效能效");
            Check(!value(new PowerPoint {Rate=60,Power=0}).HasValue,"零功耗仍产生有效能效");
            Check(!value(new PowerPoint {Rate=null,Power=200}).HasValue,"缺失算力仍产生有效能效");
            Check(!value(new PowerPoint {Rate=60,Power=null}).HasValue,"缺失功耗仍产生有效能效");
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var points=new[]{new PowerPoint {Time=now-6000,Rate=60,Power=205},new PowerPoint {Time=now-3000,Rate=61,Power=206},new PowerPoint {Time=now,Rate=60.8,Power=205.5}};
            chart.GetType().GetProperty("Points",Flags).SetValue(chart,points,null);
            using(var raster=new Bitmap(chart.Width,chart.Height))
            using(var graphics=Graphics.FromImage(raster)){
                // 直接调用绘制，确保异常不能被 DrawToBitmap 的消息分发吞掉。
                Call(chart,"OnPaint",new PaintEventArgs(graphics,chart.ClientRectangle));Pump();
                int trace=0;
                for(int y=55;y<chart.Height-31;y++)for(int x=16;x<chart.Width-78;x++)
                    if(raster.GetPixel(x,y).R>128)trace++;
                Check(trace>300,"能效曲线未实际绘制，截图为空或只有面板背景");
                raster.Save(Path.Combine(args[0],"能效趋势.png"));
            }
            window.Visible=false;host.Controls.Remove(window);
        }
        } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally {app.ExitThread();app.Dispose();}
        Console.WriteLine("驱动原因、未知回退、复合限制、逐卡上报与序列化、能效单位、零与缺失读数及图表绘制通过。");return 0;
    }
}
