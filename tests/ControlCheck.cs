using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using PearlLite;

// 使用两个隔离管理实例和空载进程，测试真实的上报、签名及进程生命周期。
class ControlCheck
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Call(object o,string method,params object[] args) { return o.GetType().GetMethod(method,Flags).Invoke(o,args); }
    static object Get(object o,string field) { return o.GetType().GetField(field,Flags).GetValue(o); }
    static void Set(object o,string field,object value) { o.GetType().GetField(field,Flags).SetValue(o,value); }
    static void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("通过："+title);}
    static void Denied(Action action,string title) {
        try { action(); }catch(TargetInvocationException e){ if(e.InnerException is InvalidOperationException){Check(true,title);return;}throw; }
        throw new Exception("未阻止："+title);
    }
    static App Create(string path,Config cfg)
    {
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path,"config.json"),new JavaScriptSerializer().Serialize(cfg));
        var a=(App)Activator.CreateInstance(typeof(App),Flags,null,new object[]{path,true,true},null);
        Idle(a); return a;
    }
    static void Idle(App a) {
        for(int i=0;i<150 && (int)Get(a,"polling")!=0;i++)Thread.Sleep(50);
        if((int)Get(a,"polling")!=0)throw new Exception("采样超时");
    }
    static NodeReport Heartbeat(App c,FleetService f,string id)
    {
        Set(c,"lastReport",DateTime.MinValue); Call(c,"ReportToManager");
        if(!((string)Get(c,"reportStatus")).StartsWith("上报正常"))throw new Exception("上报失败");
        return f.ReadNodes().Single(n=>n.Id==id);
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length>1 && args[0]=="--disable-gpu-amd") { Thread.Sleep(20000);return 0; }
        App host=null,client=null;
        try {
            var port=new TcpListener(IPAddress.Loopback,0);port.Start();int tcp=((IPEndPoint)port.LocalEndpoint).Port;port.Stop();
            var h=new Config { HostManager=true, ManagerPort=tcp, Worker="manager", AllowAutoJoin=false };
            var c=new Config { ReportHost="127.0.0.1", ReportPort=tcp, Worker="remote", ReportKey=h.HostedKey, Wallet="prl1"+new string('q',38), AutoRestart=false };
            host=Create(Path.Combine(args[0],"host"),h);
            var fleet=(FleetService)Get(host,"fleet");
            client=Create(Path.Combine(args[0],"client"),c);
            string pin=(string)Get(client,"offered");
            Check(pin.Length==64,"收到管理端识别信息");
            var report=Heartbeat(client,fleet,c.NodeId);
            Denied(delegate{ Call(fleet,"Request",c.NodeId,report.ControlSession,true); },"未授权设备禁止操作");
            Call(client,"Pair",pin);Idle(client);
            var cfg=(Config)Get(client,"config");
            string simulated=Path.Combine(args[0],"空载进程");Directory.CreateDirectory(simulated);
            cfg.MinerPath=Path.Combine(simulated,"tominer.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location,cfg.MinerPath);
            File.Copy(typeof(App).Assembly.Location,Path.Combine(simulated,"CyberPearl.exe"));
            File.WriteAllText(Path.Combine(simulated,"tominer-cuda.prlkb"),"验证");
            // 模拟独立电脑的进程表，仅影响本测试内存，不操作真实矿工。
            var processType=typeof(App).Assembly.GetType("PearlLite.ProcessMeter");
            var names=(HashSet<string>)processType.GetField("miners",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            names.Clear();
            Set(client,"gpus",new List<Gpu>{new Gpu{Index=0,Name="验证卡",Temperature=50,Utilization=95,Power=200}});
            Set(client,"sensorError",""); Set(client,"otherMiners",0);
            report=Heartbeat(client,fleet,c.NodeId);
            Check(report.TrustedManager==pin && report.Ready,"客户端独立授权并上报就绪状态");
            Call(fleet,"Request",c.NodeId,report.ControlSession,true);
            Denied(delegate{Call(fleet,"Request",c.NodeId,report.ControlSession,true);},"等待回执时不能重复发送");
            Heartbeat(client,fleet,c.NodeId);report=Heartbeat(client,fleet,c.NodeId);
            Check(report.Running && report.LastResult=="已启动内核","经网络回执启动隔离空载进程");
            string first=report.LastTicket;
            Call(fleet,"Request",c.NodeId,report.ControlSession,false);
            Heartbeat(client,fleet,c.NodeId);report=Heartbeat(client,fleet,c.NodeId);
            Check(!report.Running && report.Status=="已暂停" && report.LastTicket!=first,"暂停后停止受管进程且客户端继续上报");
            Call(fleet,"Request",c.NodeId,report.ControlSession,true);
            Call(client,"Pair","");Idle(client);report=Heartbeat(client,fleet,c.NodeId);
            Check(!report.Running && report.TrustedManager=="","撤销授权时待处理的启动失效");
            Denied(delegate{ Call(fleet,"Request",c.NodeId,report.ControlSession,true); },"撤权后禁止再次操作");
            var a=new NodeReport {ReceivedAt=100000,Running=true,Hashrate="64 TH/s",Power=202};
            var b=new NodeReport {ReceivedAt=100000,Running=true,Hashrate="42000 GH/s",Power=130};
            var old=new NodeReport {ReceivedAt=75000,Running=true,Hashrate="80 TH/s",Power=200};
            var idle=new NodeReport {ReceivedAt=99000,Running=false,Hashrate="30 TH/s",Power=20};
            var total=NodeReport.Aggregate(new[]{a,b,old,idle},100000);
            Check(total.Rate==106 && total.Power==352,"混合单位总算力、待机功耗和离线排除");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally {foreach(var app in new[]{client,host})if(app!=null){app.ExitThread();app.Dispose();}}
    }
}
