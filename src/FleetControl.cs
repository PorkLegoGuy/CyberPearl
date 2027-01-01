using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace PearlLite
{
    // 只有管理端本机的原生窗口能申请操作。客户端只接收本次上报对应的签名回执。
    internal sealed class FleetReply
    {
        public bool ok = true;
        public string Identity = "", Action = "", Ticket = "", Signature = "";
        internal byte[] Payload(NodeReport n)
        {
            return Encoding.ASCII.GetBytes(string.Join("|", "pearl-control-v1", n.Id, n.ControlSession, n.Challenge, Ticket, Action));
        }
    }

    internal sealed class ManagerIdentity : IDisposable
    {
        readonly RSACryptoServiceProvider key;
        internal readonly string Public, Fingerprint;
        internal ManagerIdentity(string id,bool test)
        {
            var options = new CspParameters(24);
            if(test)options.Flags=CspProviderFlags.CreateEphemeralKey;
            else { options.KeyContainerName="PearlLite.Manager."+id; options.Flags=CspProviderFlags.UseNonExportableKey; }
            key=new RSACryptoServiceProvider(2048,options);
            Public=Convert.ToBase64String(key.ExportParameters(false).Modulus);
            Fingerprint=Identify(Public);
        }
        internal static string Identify(string value)
        {
            if(string.IsNullOrEmpty(value) || value.Length!=344)return "";
            byte[] data=Convert.FromBase64String(value);
            if(data.Length!=256 || data[0]<128 || (data[255]&1)==0)return "";
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
        }
        internal static string Code(string fingerprint)
        {
            if(string.IsNullOrEmpty(fingerprint) || fingerprint.Length!=64)return "";
            return string.Join("-",Enumerable.Range(0,4).Select(i=>fingerprint.Substring(i*4,4)));
        }
        internal void Sign(FleetReply reply,NodeReport n)
        {
            reply.Signature=Convert.ToBase64String(key.SignData(reply.Payload(n),"SHA256"));
        }
        internal static bool Confirm(FleetReply reply,NodeReport n,string pin)
        {
            if(string.IsNullOrEmpty(pin) || n.TrustedManager!=pin || Identify(reply.Identity)!=pin ||
               (reply.Action!="start" && reply.Action!="pause") || !ValidId(reply.Ticket) ||
               !ValidId(n.ControlSession) || !ValidId(n.Challenge) || !ValidId(n.Id) || string.IsNullOrEmpty(reply.Signature))return false;
            using(var verifier=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})) {
                verifier.ImportParameters(new RSAParameters { Modulus=Convert.FromBase64String(reply.Identity),Exponent=new byte[]{1,0,1} });
                return verifier.VerifyData(reply.Payload(n),"SHA256",Convert.FromBase64String(reply.Signature));
            }
        }
        internal static bool ValidId(string id) { Guid value; return Guid.TryParseExact(id,"N",out value); }
        public void Dispose() { key.Dispose(); }
    }

    public sealed partial class FleetService
    {
        sealed class Operation
        {
            public string Action, Session, Ticket, Result;
            public long Queued;
        }
        readonly Dictionary<string,Operation> operations = new Dictionary<string,Operation>();
        readonly ManagerIdentity identity;
        readonly string localId;
        internal string Fingerprint { get { return identity.Fingerprint; } }
        internal const int Lifetime = 18000;
        static bool Waiting(Operation op,long now) { return op.Result==null && now>=op.Queued && now-op.Queued<Lifetime; }
        internal string OperationText(string id,out bool pending)
        {
            lock(gate) {
                pending=false; Operation op;
                if(!operations.TryGetValue(id,out op) || Now()-op.Queued>45000)return "";
                pending=Waiting(op,Now());
                return pending ? (op.Action=="start" ? "等待启动回执…" : "等待暂停回执…") : op.Result ?? "未收到回执，请核对工况";
            }
        }
        internal void Request(string id,string session,bool start)
        {
            lock(gate) {
                NodeReport n; Operation old;
                if(disposed || id==localId || !nodes.TryGetValue(id,out n) || !n.Online(Now()))throw new InvalidOperationException("矿机已离线。");
                if(n.TrustedManager!=Fingerprint || !ManagerIdentity.ValidId(session) || n.ControlSession!=session)throw new InvalidOperationException("授权或工况已变化，请重新选择矿机。");
                if(operations.TryGetValue(id,out old) && Waiting(old,Now()))throw new InvalidOperationException("上一项操作仍在等待回执。");
                if(start && (n.Running || n.Restarting || n.OtherMiners>0 || !n.Ready))throw new InvalidOperationException("矿机暂时不能启动，请检查配置、显卡和运行状态。");
                if(!start && !n.Running && !n.Restarting)throw new InvalidOperationException("矿机当前未挖矿。");
                operations[id]=new Operation{Action=start?"start":"pause",Ticket=Guid.NewGuid().ToString("N"),Session=session,Queued=Now()};
            }
        }
        internal FleetReply Receive(NodeReport n,string ip)
        {
            lock(gate) {
                if(disposed || n==null || n.Id==localId)throw new InvalidOperationException("矿机标识冲突。");
                n.Wallet="";
                Update(n,ip);
                var reply=new FleetReply { Identity=identity.Public };
                Operation op;
                if(!operations.TryGetValue(n.Id,out op) || !Waiting(op,Now()))return reply;
                if(n.LastTicket==op.Ticket) { op.Result=n.LastResult; return reply; }
                if(n.ControlSession!=op.Session || n.TrustedManager!=Fingerprint) { op.Result="状态已变更，操作取消"; return reply; }
                reply.Action=op.Action;reply.Ticket=op.Ticket;identity.Sign(reply,n);
                return reply;
            }
        }
    }

    public partial class App
    {
        string paired="", offered="", controlSession=Guid.NewGuid().ToString("N"), lastTicket="", lastResult="";
        long lastContact;
        string TrustFile { get { return Path.Combine(folder,"trusted-manager.txt"); } }
        void LoadTrust()
        {
            try { if(File.Exists(TrustFile)) { var saved=File.ReadAllText(TrustFile).Trim(); if(saved.Length==64 && saved.All(Uri.IsHexDigit))paired=saved; } }
            catch(IOException) { Log("系统","未能读取授权信息，当前仅监控。"); }
            catch(UnauthorizedAccessException) { Log("系统","授权信息不可用，当前仅监控。"); }
        }
        void ChangeSession() { controlSession=Guid.NewGuid().ToString("N"); lastReport=DateTime.MinValue; }
        internal void Pair(string fingerprint)
        {
            lock(gate) {
                if(fingerprint.Length==0)File.Delete(TrustFile);
                else {
                    if(fleet!=null || fingerprint!=offered || FleetService.Now()-lastContact>=15000)throw new InvalidOperationException("管理端已变化，请重新核对识别码。");
                    File.WriteAllText(TrustFile,fingerprint,Encoding.ASCII);
                }
                paired=fingerprint; ChangeSession(); lastTicket=lastResult="";
                Log("系统",paired=="" ? "已撤销远程启停授权。" : "已授权管理端 "+ManagerIdentity.Code(paired)+" 启停本机的 CyberPearl。");
            }
            QueuePoll();
        }
        internal string OperationText(string id,out bool pending)
        {
            lock(gate) { pending=false; return fleet==null ? "" : fleet.OperationText(id,out pending); }
        }
        internal void ControlMiner(NodeReport target,bool start)
        {
            lock(gate) {
                if(target.Id==config.NodeId) {
                    if(target.ControlSession!=controlSession)throw new InvalidOperationException("本机状态已变化，请稍后重试。");
                    if(start)StartMining(false);else PauseHere();
                } else {
                    if(fleet==null)throw new InvalidOperationException("当前不是主管理端。");
                    fleet.Request(target.Id,target.ControlSession,start);
                    Log("多机",target.Worker+" · 已请求"+(start?"启动":"暂停"));
                }
            }
            QueuePoll();
        }
        void PauseHere()
        {
            pendingAutoStart=false; StopMining("已暂停挖矿。"); status="已暂停";
        }
        // 只允许使用本机已保存的配置。会话在本机操作、配置修改和撤权时立即失效。
        void AcceptReply(NodeReport n,FleetReply reply)
        {
            lock(gate) {
                if(exited || fleet!=null || config.HostManager || n.ControlSession!=controlSession || n.Id!=config.NodeId)return;
                offered=ManagerIdentity.Identify(reply.Identity); lastContact=FleetService.Now();
                if(string.IsNullOrEmpty(reply.Action) || reply.Ticket==lastTicket || !ManagerIdentity.Confirm(reply,n,paired))return;
                lastTicket=reply.Ticket;
                try {
                    if(reply.Action=="start") {
                        if(miner!=null || restarting || !n.Ready || !string.IsNullOrEmpty(sensorError) || !string.IsNullOrEmpty(fault))throw new InvalidOperationException("请在矿机检查本机配置、温度和驱动。");
                        StartMining(false); lastResult="已启动内核";
                    } else {
                        if(miner==null && !restarting)throw new InvalidOperationException("已在本机停止。");
                        PauseHere(); lastResult="已暂停";
                    }
                } catch(Exception ex) { lastResult="操作未完成"; Log("多机",ex.Message); }
                ChangeSession();
                Log("多机","管理端 "+ManagerIdentity.Code(paired)+" · "+lastResult);
                if(!testing)try { string notice=lastResult;dispatcher.BeginInvoke((Action)delegate { if(!exited)tray.ShowBalloonTip(4000,"CyberPearl · 远程操作",notice,ToolTipIcon.Info); }); } catch(InvalidOperationException) { }
            }
        }
        static FleetReply ReadReply(HttpWebResponse response)
        {
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>4096)throw new IOException("管理端响应异常。");
            byte[] data=new byte[4097]; int size=0;
            using(var input=response.GetResponseStream()) {
                int bytes; while((bytes=input.Read(data,size,data.Length-size))>0) { size+=bytes; if(size>4096)throw new IOException("响应过长。"); }
            }
            var reply=new JavaScriptSerializer{MaxJsonLength=4096}.Deserialize<FleetReply>(Encoding.UTF8.GetString(data,0,size));
            if(reply==null || !reply.ok)throw new IOException("管理端未接受上报。");
            return reply;
        }
    }
}
