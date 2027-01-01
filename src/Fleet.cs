using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PearlLite
{
    public class NodeReport
    {
        public string Id, Name, Worker, Wallet, Hashrate, Status, Ip;
        public bool Running;
        public int GpuCount, Accepted, Rejected, Uptime, OtherMiners;
        public double? Power, Temperature;
        public string Fault = "", Message = "";
        public string MinerSession = "";
        public Gpu[] Gpus = new Gpu[0];
        public long ReceivedAt;
        public string Pool="", ControlSession="", TrustedManager="", Challenge="", LastTicket="", LastResult="";
        public bool Ready, Restarting;
        public double? MinerMemory, MinerVram, ManagerMemory, Energy, Cost;
        public int TemperatureLimit;
        public bool Online(long now) { return now>=ReceivedAt && now-ReceivedAt<25000; }
        public double? Load() { return Gpus.Select(g=>g.Utilization).Average(); }
        public double Rate() { return Running ? ActivityStore.HashrateTHs(Hashrate) : 0; }
        public static PowerPoint Aggregate(IEnumerable<NodeReport> reports,long time)
        {
            var online=reports.Where(n=>n.Online(time)).ToArray();
            var cards=online.SelectMany(n=>n.Gpus).ToArray();
            return new PowerPoint { Time=time, Rate=online.Length>0 ? (double?)online.Sum(n=>n.Rate()) : null,
                Load=cards.Select(g=>g.Utilization).Average(),Temperature=online.Select(n=>n.Temperature).Max(),
                Power=online.Any(n=>n.Power.HasValue)?online.Sum(n=>n.Power):null,
                Vram=cards.Any(g=>g.MemoryUsed.HasValue)?cards.Sum(g=>g.MemoryUsed)/1024:null };
        }
    }

    public sealed partial class FleetService : IDisposable
    {
        readonly object gate = new object();
        readonly string key, file;
        readonly TcpListener listener;
        LanDiscovery discovery;
        string reportKey = "";
        volatile bool allowAutoJoin;
        public string DiscoveryError { get; private set; }
        readonly Dictionary<string, NodeReport> nodes = new Dictionary<string, NodeReport>();
        volatile bool disposed;
        int clients;
        DateTime lastSave = DateTime.MinValue;
        public readonly int Port;
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = 67108864 }; }
        public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        public FleetService(string folder, int port, string secret, string id, bool test)
        {
            Port = port; key = secret; localId=id; identity=new ManagerIdentity(id,test); file = Path.Combine(folder, "fleet.json");
            try { if (File.Exists(file)) foreach (var node in Serializer().Deserialize<NodeReport[]>(File.ReadAllText(file, Encoding.UTF8)).Take(256)) { Validate(node); nodes[node.Id] = node; } } catch { }
            listener = new TcpListener(IPAddress.Any, port);
            listener.Server.ExclusiveAddressUse = true;
            try { listener.Start(); } catch { identity.Dispose(); listener.Stop(); throw; }
            ThreadPool.QueueUserWorkItem(delegate { Serve(); });
        }

        public static void Validate(NodeReport n)
        {
            Guid parsed;
            if (n == null || n.Id == null || !Guid.TryParseExact(n.Id, "N", out parsed)) throw new ArgumentException("矿机标识无效。");
            foreach (var value in new[] { n.Name, n.Worker, n.Wallet, n.Hashrate, n.Status }) if (value == null || value.Length > 160 || value.Any(c => char.IsControl(c))) throw new ArgumentException("矿机上报内容格式无效。");
            if (n.GpuCount < 0 || n.GpuCount > 64 || n.Accepted < 0 || (n.Power.HasValue && (double.IsNaN(n.Power.Value) || double.IsInfinity(n.Power.Value) || n.Power < 0 || n.Power > 100000)) || (n.Temperature.HasValue && (double.IsNaN(n.Temperature.Value) || double.IsInfinity(n.Temperature.Value) || n.Temperature < -100 || n.Temperature > 200))) throw new ArgumentException("矿机读数超出有效范围。");
            if (n.Rejected < 0 || n.Uptime < 0 || n.OtherMiners < 0 || n.OtherMiners > 256 || n.Fault == null || n.Message == null || n.Fault.Length > 500 || n.Message.Length > 500 || n.Fault.Any(char.IsControl) || n.Message.Any(char.IsControl)) throw new ArgumentException("矿机工况格式无效。");
            if (n.MinerSession == null || n.MinerSession.Length > 64 || n.MinerSession.Any(char.IsControl)) throw new ArgumentException("矿工运行标识无效。");
            if(new[]{n.Pool,n.LastResult}.Any(t=>t==null || t.Length>270 || t.Any(char.IsControl)) ||
                new[]{n.ControlSession,n.Challenge,n.LastTicket}.Any(t=>t!="" && !ManagerIdentity.ValidId(t)) ||
                n.TrustedManager==null || (n.TrustedManager!="" && (n.TrustedManager.Length!=64 || !n.TrustedManager.All(Uri.IsHexDigit))) ||
                new[]{n.MinerMemory,n.MinerVram,n.ManagerMemory,n.Energy,n.Cost}.Any(v=>v.HasValue && (v<0 || v>1e12 || double.IsNaN(v.Value))) ||
                n.TemperatureLimit<0 || n.TemperatureLimit>100)throw new ArgumentException("矿机详细信息无效。");
            if (n.Gpus == null) n.Gpus = new Gpu[0];
            if (n.Gpus.Length > 64 || n.Gpus.Select(g => g == null ? -1 : g.Index).Distinct().Count() != n.Gpus.Length) throw new ArgumentException("显卡列表格式无效。");
            foreach (var g in n.Gpus)
            {
                if (g == null || g.Index < 0 || g.Index > 255 || string.IsNullOrEmpty(g.Name) || g.Name.Length > 160 || g.Name.Any(char.IsControl) || g.Hashrate == null || g.Hashrate.Length > 80 || g.Hashrate.Any(char.IsControl) || g.MiningStatus == null || g.MiningStatus.Length > 160 || g.MiningStatus.Any(char.IsControl) || g.Accepted < 0 || g.Rejected < 0) throw new ArgumentException("显卡信息格式无效。");
                var numbers = new[] { g.Temperature, g.Power, g.PowerLimit, g.Utilization, g.MemoryUsed, g.MemoryTotal, g.Fan, g.MemoryUtilization, g.CoreClock };
                if (numbers.Any(v => v.HasValue && (double.IsNaN(v.Value) || double.IsInfinity(v.Value) || v.Value < -100 || v.Value > 1000000)) || g.Utilization > 100 || g.MemoryUtilization > 100 || g.Fan > 100 || g.Temperature > 200 || g.Utilization < 0 || g.MemoryUtilization < 0 || g.Fan < 0 || g.Power < 0 || g.MemoryUsed < 0 || g.MemoryTotal < 0) throw new ArgumentException("显卡读数超出有效范围。");
            }
        }

        public void Update(NodeReport report, string ip)
        {
            Validate(report);
            lock (gate)
            {
                if (!nodes.ContainsKey(report.Id) && nodes.Count >= 256) throw new InvalidOperationException("管理端最多保存 256 台矿机。");
                report.Ip = ip; report.ReceivedAt = Now(); nodes[report.Id] = report;
                if ((DateTime.UtcNow - lastSave).TotalSeconds >= 30) Save();
            }
        }

        public object[] Snapshot()
        {
            lock (gate)
            {
                long now = Now();
                return nodes.Values.OrderBy(n => n.Worker).Select(n => (object)new { id = n.Id, name = n.Name, worker = n.Worker, hashrate = n.Hashrate, status = n.Status, ip = n.Ip, running = n.Running, gpuCount = n.GpuCount, accepted = n.Accepted, rejected = n.Rejected, uptime = n.Uptime, otherMiners = n.OtherMiners, fault = n.Fault, message = n.Message, gpus = n.Gpus, power = n.Power, temperature = n.Temperature, lastSeen = n.ReceivedAt, online = n.Online(now), ready=n.Ready, controlled=n.TrustedManager==Fingerprint, energy=n.Energy, minerVram=n.MinerVram, pool=n.Pool, result=n.LastResult }).ToArray();
            }
        }

        public NodeReport[] ReadNodes() { lock (gate) return nodes.Values.OrderBy(n => n.Worker).ToArray(); }

        void Save()
        {
            string temp = file + ".tmp";
            File.WriteAllText(temp, Serializer().Serialize(nodes.Values.ToArray()), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
            lastSave = DateTime.UtcNow;
        }

        public void Flush() { lock (gate) Save(); }

        public void ConfigureAutoJoin(bool enabled, string id, string joinKey, int discoveryPort)
        {
            lock (gate)
            {
                if (discovery != null) { discovery.Dispose(); discovery = null; }
                allowAutoJoin = enabled; reportKey = joinKey; DiscoveryError = "";
                if (enabled) try { discovery = new LanDiscovery(discoveryPort, Port, id, joinKey); } catch { DiscoveryError = "自动发现端口被占用，可手动填写管理地址。"; }
            }
        }

        public static string[] Addresses(int port)
        {
            try { return Dns.GetHostAddresses(Dns.GetHostName()).Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip) && !ip.ToString().StartsWith("169.254.")).Select(ip => ip + ":" + port).Distinct().Take(8).ToArray(); }
            catch { return new string[0]; }
        }

        void Serve()
        {
            while (!disposed)
            {
                try
                {
                    var client = listener.AcceptTcpClient();
                    if (Interlocked.Increment(ref clients) > 32) { Interlocked.Decrement(ref clients); client.Close(); continue; }
                    ThreadPool.QueueUserWorkItem(delegate { try { Handle(client); } finally { Interlocked.Decrement(ref clients); } });
                }
                catch { if (disposed) return; }
            }
        }

        static bool Authenticate(string candidate, string expected)
        {
            if (candidate == null || candidate.Length != expected.Length || expected.Length == 0) return false;
            int difference = 0; for (int i = 0; i < expected.Length; i++) difference |= candidate[i] ^ expected[i]; return difference == 0;
        }

        void Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = client.SendTimeout = 3500;
                    using (var stream = client.GetStream())
                    {
                        var raw = new List<byte>();
                        while (raw.Count < 8192) { int b = stream.ReadByte(); if (b < 0) return; raw.Add((byte)b); int n = raw.Count; if (n >= 4 && raw[n - 4] == 13 && raw[n - 3] == 10 && raw[n - 2] == 13 && raw[n - 1] == 10) break; }
                        string header = Encoding.ASCII.GetString(raw.ToArray());
                        if (!header.EndsWith("\r\n\r\n")) { Reply(stream, 400, "{}"); return; }
                        string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None), request = lines[0].Split(' ');
                        if (request.Length != 3) { Reply(stream, 400, "{}"); return; }
                        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string line in lines.Skip(1)) { int colon = line.IndexOf(':'); if (colon > 0) { string name = line.Substring(0, colon); if (headers.ContainsKey(name)) { Reply(stream, 400, "{}"); return; } headers[name] = line.Substring(colon + 1).Trim(); } }
                        string route = request[1], method = request[0], secret;
                        if(method!="POST" || route!="/report") { Reply(stream,404,"{}");return; }
                        byte[] body = null;
                        if (method == "POST" && route == "/report")
                        {
                            int size; string text;
                            if (headers.ContainsKey("Transfer-Encoding") || !headers.TryGetValue("Content-Length", out text) || !int.TryParse(text, out size) || size < 1 || size > 131072) { Reply(stream, 400, "{}"); return; }
                            body = new byte[size]; int offset = 0;
                            while (offset < size) { int n = stream.Read(body, offset, size - offset); if (n == 0) return; offset += n; }
                        }
                        bool reportOnly = method == "POST" && route == "/report" && allowAutoJoin && LanDiscovery.IsLocal(((IPEndPoint)client.Client.RemoteEndPoint).Address);
                        if (!headers.TryGetValue("X-Pearl-Fleet-Key", out secret) || !(Authenticate(secret, key) || (reportOnly && Authenticate(secret, reportKey)))) { Reply(stream, 403, Serializer().Serialize(new { error = "管理密钥不正确。" })); return; }
                        try {
                            var incoming=new JavaScriptSerializer { MaxJsonLength=131072 }.Deserialize<NodeReport>(Encoding.UTF8.GetString(body));
                            var result=Receive(incoming,((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString());
                            Reply(stream,200,Serializer().Serialize(result));
                        } catch { Reply(stream,400,"{}"); }
                    }
                }
                catch { }
            }
        }

        static void Reply(Stream stream, int status, string body)
        {
            byte[] data = Encoding.UTF8.GetBytes(body);
            string header = "HTTP/1.1 " + status + (status == 200 ? " OK" : status == 403 ? " Forbidden" : status == 404 ? " Not Found" : " Bad Request") + "\r\nContent-Type: " + "application/json" + "; charset=utf-8\r\nContent-Length: " + data.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n\r\n";
            byte[] head = Encoding.ASCII.GetBytes(header); stream.Write(head, 0, head.Length); stream.Write(data, 0, data.Length);
        }

        public void Dispose()
        {
            disposed = true; listener.Stop(); lock (gate) { identity.Dispose(); operations.Clear(); if (discovery != null) discovery.Dispose(); try { Save(); } catch { } }
        }
    }
}
