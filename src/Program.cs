using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("CyberPearl")]
[assembly: AssemblyProduct("CyberPearl")]
[assembly: AssemblyVersion("1.9.1.0")]
[assembly: AssemblyFileVersion("1.9.1.0")]

namespace PearlLite
{
    public class Config
    {
        public string Wallet = "";
        public string Pool = "pearl-hk.lproute.com:3360";
        public string Worker = Environment.MachineName;
        public string MinerPath = "";
        public double ElectricityPrice = 0.6;
        public int TemperatureLimit = 83;
        public bool AutoRestart = true;
        public bool AutoStart = false, TrayStart = false;
        public string Theme = "system";
        public string Accent = "red";
        public string NodeId = Guid.NewGuid().ToString("N");
        public bool HostManager = false;
        public int ManagerPort = 23472;
        public string HostedKey = Guid.NewGuid().ToString("N");
        public string ReportHost = "";
        public int ReportPort = 23472;
        public string ReportKey = "";
        public int VramBudgetMiB = 0;
        public bool AutoDiscoverManager = true;
        public bool AllowAutoJoin = true;
        public string JoinKey = Guid.NewGuid().ToString("N");
        public double CoinsPerTHDay = 0, CoinPriceCny = 0, EstimatePoolFee = 0, PreviewTHs = 0;
        public bool NotifyWorkerChanges = true;
        public Config Copy() { return (Config)MemberwiseClone(); }
    }

    public class Gpu
    {
        public int Index;
        public string Name;
        public double? Temperature, Power, PowerLimit, Utilization, MemoryUsed, MemoryTotal, Fan, MemoryUtilization, CoreClock;
        public ulong? ClockReasons;
        public string Hashrate = "—", MiningStatus = "待机";
        public int Accepted, Rejected;
    }

    public class LogEntry
    {
        public long Id;
        public string Time, Level, Text;
    }

    public class PowerPoint
    {
        public long Time;
        public double? Power, Load, Temperature, Rate, Vram;
        public int Session;
    }

    public partial class App : ApplicationContext
    {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 1048576 };
        readonly object gate = new object();
        readonly string folder, token = Guid.NewGuid().ToString("N");
        readonly bool testing;
        readonly NotifyIcon tray;
        Icon trayMark;
        internal void SetTrayMark(Color color) {
            var old=trayMark;trayMark=PearlMark.Create(color,32);tray.Icon=trayMark;old.Dispose();
        }
        readonly Control dispatcher = new Control();
        readonly System.Windows.Forms.Timer poll;
        TcpListener server;
        Config config;
        Process miner;
        IntPtr job;
        bool desired, stopping, exited, restarting, pendingAutoStart;
        int polling, port, restartCount, minerApiPort;
        long logId;
        string status = "待启动", message = "填写钱包地址后，即可开始挖矿。", hash = "—";
        string sensorError = "", fault = "";
        DateTime? started;
        DateTime nextRestart, previousSample = DateTime.UtcNow;
        double energy;
        int sessionNumber;
        int accepted, rejected;
        List<Gpu> gpus = new List<Gpu>();
        readonly List<LogEntry> logs = new List<LogEntry>();
        readonly List<PowerPoint> history = new List<PowerPoint>();
        readonly List<PowerPoint> fleetHistory=new List<PowerPoint>();
        FleetService fleet;
        readonly ActivityStore statistics;
        string minerSession = Guid.NewGuid().ToString("N");
        int notifying;
        MainWindow window;
        string[] managerAddresses = new string[0];
        int otherMiners;
        double minerMemory;
        double? minerVram, externalVram;
        double externalMemory;
        readonly VideoMemory videoMemory = new VideoMemory();
        readonly Driver driver = new Driver();
        bool directDriver;
        string reportStatus = "未设置管理端";
        DateTime lastReport = DateTime.MinValue;
        DateTime lastDiscovery = DateTime.MinValue, lastTelemetry = DateTime.MinValue;
        ManagerOffer discoveredManager;
        int reportFailures;

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool test = args.Contains("--test");
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PearlLite");
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--data") data = Path.GetFullPath(args[i + 1]);
            bool created;
            using (var mutex = new Mutex(true, "Local\\PearlLite_" + (test ? data.GetHashCode().ToString("X") : "Desktop"), out created))
            {
                if (!created)
                {
                    try { var ep = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(data, "endpoint.json"))); ShowExisting(Convert.ToInt32(ep["port"]),Convert.ToString(ep["token"])); }
                    catch { MessageBox.Show("CyberPearl 已经在运行，请从系统托盘打开。", "CyberPearl"); }
                    return;
                }
                try { using (var app = new App(data, test, args.Contains("--no-browser") || args.Contains("--headless"))) Application.Run(app); }
                catch (Exception ex) { MessageBox.Show("启动失败：" + ex.Message, "CyberPearl"); }
            }
        }

        App(string data, bool test, bool noBrowser)
        {
            folder = data;
            testing = test;
            var dispatcherHandle = dispatcher.Handle;
            Directory.CreateDirectory(folder);
            string configPath = Path.Combine(folder, "config.json");
            config = new Config();
            if (File.Exists(configPath))
            {
                try { config = Json.Deserialize<Config>(File.ReadAllText(configPath, Encoding.UTF8)) ?? new Config(); Validate(config, false); }
                catch (Exception ex) { File.Copy(configPath, configPath + ".invalid-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); config = new Config(); Log("提示", "配置文件无法读取，已保留备份：" + ex.Message); }
            }
            config.MinerPath = EmbeddedEngine.Ensure(folder);
            Save();
            if (!string.IsNullOrEmpty(config.Wallet)) message = "";
            managerAddresses = FleetService.Addresses(config.ManagerPort);
            LoadTrust();
            if (config.HostManager) { try { fleet = CreateFleet(config); } catch (Exception ex) { Log("错误", "管理端启动失败：" + ex.Message); } }
            statistics = new ActivityStore(folder, config.NodeId);
            statistics.Seed(fleet == null ? new NodeReport[0] : fleet.ReadNodes(), FleetService.Now());

            for (int p = test ? 24471 : 23471; p < (test ? 24491 : 23491); p++)
            {
                try { server = new TcpListener(IPAddress.Loopback, p); server.Start(); port = p; break; }
                catch (SocketException) { server = null; }
            }
            if (server == null) throw new IOException("本地管理端口暂不可用，请稍后重试。");
            File.WriteAllText(Path.Combine(folder, "endpoint.json"), Json.Serialize(new { port = port, pid = Process.GetCurrentProcess().Id, token = token }), Encoding.UTF8);
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开主窗口", null, delegate { OpenDashboard(); });
            menu.Items.Add("停止挖矿", null, delegate { StopMining("已手动停止"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出并停止挖矿", null, delegate { ConfirmExit(); });
            trayMark=PearlMark.Create(Ui.StartupColor(config),32);
            tray = new NotifyIcon { Text = "CyberPearl · 待启动", Icon = trayMark, ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { OpenDashboard(); };
            poll = new System.Windows.Forms.Timer { Interval = 3000 };
            poll.Tick += delegate { QueuePoll(); };
            poll.Start();
            ThreadPool.QueueUserWorkItem(delegate { Serve(); });
            pendingAutoStart = config.AutoStart && !test;
            QueuePoll();
            Log("系统", "原生桌面版已就绪；右上角 × 收至托盘，确认退出后停止本机挖矿。");
            if (!noBrowser && (!config.TrayStart || string.IsNullOrEmpty(config.Wallet))) OpenDashboard();
        }

        static void ShowExisting(int existingPort,string sessionKey)
        {
            string url = "http://127.0.0.1:" + existingPort;
            using (var client = new WebClient { Proxy = null })
            {
                client.Headers["X-Pearl-Token"] = sessionKey;
                client.Headers[HttpRequestHeader.ContentType] = "application/json";
                client.UploadString(url + "/api/show", "POST", "{}");
            }
        }
        void OpenDashboard()
        {
            if (window == null || window.IsDisposed) { window = new MainWindow(this, testing); MainForm = window; }
            window.Show(); if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal; window.Activate();
        }
        internal void RequestStart() { StartMining(false); }
        internal Config ViewConfiguration() { lock (gate) return config.Copy(); }
        internal void RequestStop() { StopMining("已手动停止"); }
        internal bool Exiting { get {return exited;} }
        bool confirming;
        internal void ConfirmExit() {
            if(confirming || exited)return;
            confirming=true;
            try {
                if(window==null || !window.Visible || window.WindowState==FormWindowState.Minimized)OpenDashboard();
                using(var dialog=new Form { Text="退出确认",StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,
                    FormBorderStyle=FormBorderStyle.None,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(Ui.Px(384),Ui.Px(161)),BackColor=Ui.Bar,ForeColor=Ui.Accent,Font=window.Font }) {
                    var cancel=MainWindow.ActionButton("取消",false);var yes=MainWindow.ActionButton("确认退出",true);
                    yes.DialogResult=DialogResult.OK;cancel.DialogResult=DialogResult.Cancel;yes.Name="ConfirmExit";
                    yes.SetBounds(Ui.Px(197),Ui.Px(99),Ui.Px(156),Ui.Px(38));cancel.SetBounds(Ui.Px(31),Ui.Px(99),Ui.Px(156),Ui.Px(38));
                    dialog.Controls.Add(new Label {Text="退出 CyberPearl？",Location=new Point(Ui.Px(29),Ui.Px(23)),Font=window.Typefaces.Get(Ui.Chinese,12,FontStyle.Bold),AutoSize=true});
                    dialog.Controls.Add(new Label {Text="将停止本机挖矿并断开管理连接。",Location=new Point(Ui.Px(29),Ui.Px(60)),AutoSize=true});
                    dialog.Controls.AddRange(new Control[]{cancel,yes});dialog.CancelButton=cancel;dialog.AcceptButton=cancel;
                    dialog.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Ui.Accent,Ui.Scale))e.Graphics.DrawRectangle(pen,0,0,dialog.Width-1,dialog.Height-1);};
                    if(dialog.ShowDialog(window)!=DialogResult.OK)return;
                }
                ExitThread();
            } finally{confirming=false;}
        }
        internal void OpenDataFolder() { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
        internal ReceiptRecord GetReceipt(string day) { return statistics.Receipt(day); }
        internal void SaveReceipt(string day, double coins) { statistics.SetReceipt(day, coins); }
        internal void SaveTheme(string mode, string accent)
        {
            lock (gate)
            {
                Config previous = config;
                var next = config.Copy(); next.Theme = mode; next.Accent = accent;
                Validate(next, false); config = next;
                try { Save(); } catch { config = previous; throw; }
            }
        }
        internal void SaveEstimate(double rate, double price, double fee, double preview, bool notify)
        {
            lock (gate)
            {
                Config previous = config; var c = config.Copy(); c.CoinsPerTHDay = rate; c.CoinPriceCny = price; c.EstimatePoolFee = fee; c.PreviewTHs = preview; c.NotifyWorkerChanges = notify;
                Validate(c, false); config = c; try { Save(); } catch { config = previous; throw; }
            }
        }
        internal void RequestDiscovery() { lock (gate) { discoveredManager = null; lastDiscovery = DateTime.MinValue; lastReport = DateTime.MinValue; reportFailures = 0; reportStatus = "正在重新发现主管理端…"; } QueuePoll(); }
        FleetService CreateFleet(Config c)
        {
            var service = new FleetService(folder, c.ManagerPort, c.HostedKey, c.NodeId, testing);
            service.ConfigureAutoJoin(c.AllowAutoJoin, c.NodeId, c.JoinKey, testing ? 24581 : 23473);
            return service;
        }
        internal UiSnapshot View(int pageIndex = -1)
        {
            lock (gate)
            {
                double managerMemory = ProcessMeter.WorkingMiB(0);
                var nodes = pageIndex == 2 ? StatisticsNodes() : new NodeReport[0];
                return new UiSnapshot { Configuration = config.Copy(), Status = status, Message = message, Hashrate = hash, Running = miner != null, Pending = restarting, Accepted = accepted, Rejected = rejected, Uptime = started.HasValue ? (int)(DateTime.UtcNow - started.Value).TotalSeconds : 0, Energy = energy, Cost = energy * config.ElectricityPrice, Gpus = gpus.ToArray(), Logs = pageIndex == 3 ? logs.ToArray() : null, History = pageIndex == 0 ? history.ToArray() : null, ManagerMemory = managerMemory, MinerMemory = minerMemory, MinerVram = minerVram, ExternalVram = externalVram, ExternalMemory = externalMemory, DirectDriver = directDriver, OtherMiners = otherMiners, SensorError = sensorError, Fault = fault, ManagerActive = fleet != null, Addresses = managerAddresses, Nodes = nodes, FleetHistory = pageIndex==2 ? fleetHistory.ToArray() : null, ManagerFingerprint=fleet==null ? "" : fleet.Fingerprint, Trusted=paired, Offered=FleetService.Now()-lastContact<15000 ? offered : "", ReportStatus = reportStatus, MinerFound = File.Exists(config.MinerPath), Earnings = pageIndex == 2 ? statistics.View(nodes, FleetService.Now(), config, true) : pageIndex == 4 ? Earnings() : pageIndex == 5 ? new EarningsView { Events = statistics.Events() } : null };
            }
        }
        static double? Number(string text) { double value; return double.TryParse(text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value) ? (double?)value : null; }
        static string Quote(string text)
        {
            var result = new StringBuilder("\""); int slashes = 0;
            foreach (char ch in text)
            {
                if (ch == '\\') { slashes++; continue; }
                result.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
                result.Append(ch); slashes = 0;
            }
            result.Append('\\', slashes * 2); result.Append('"'); return result.ToString();
        }

        static void Validate(Config c, bool start)
        {
            if (c == null) throw new ArgumentException("配置内容不能为空。");
            if (c.Theme != "light" && c.Theme != "dark") c.Theme = "system";
            if (Array.IndexOf(Ui.Colors,c.Accent)<0) c.Accent="red";
            c.Wallet = (c.Wallet ?? "").Trim(); c.Pool = (c.Pool ?? "").Trim(); c.Worker = (c.Worker ?? "").Trim(); c.MinerPath = (c.MinerPath ?? "").Trim().Trim('"');
            if ((start || c.Wallet.Length > 0) && !Regex.IsMatch(c.Wallet, @"^prl1[023456789acdefghjklmnpqrstuvwxyz]{20,100}$")) throw new ArgumentException("请填写以 prl1 开头的 PEARL 钱包地址。这里只检查格式，请自行确认收款地址。");
            if (!Regex.IsMatch(c.Pool, @"^(?:[a-zA-Z0-9](?:[a-zA-Z0-9.-]{0,251}[a-zA-Z0-9])?):\d{1,5}$")) throw new ArgumentException("矿池格式应为 域名:端口，例如 pearl-hk.lproute.com:3360。");
            int poolPort = int.Parse(c.Pool.Substring(c.Pool.LastIndexOf(':') + 1));
            if (poolPort < 1 || poolPort > 65535) throw new ArgumentException("矿池端口必须在 1 至 65535 之间。");
            if (!Regex.IsMatch(c.Worker, @"^[a-zA-Z0-9_-]{1,40}$")) throw new ArgumentException("矿工名请使用 1 至 40 位字母、数字、下划线或短横线。");
            if (double.IsNaN(c.ElectricityPrice) || double.IsInfinity(c.ElectricityPrice) || c.ElectricityPrice < 0 || c.ElectricityPrice > 100) throw new ArgumentException("电价范围为 0 至 100 元/度。");
            if (c.TemperatureLimit < 60 || c.TemperatureLimit > 95) throw new ArgumentException("温度保护范围为 60 至 95°C。");
            if (start && (!File.Exists(c.MinerPath) || !Path.GetFileName(c.MinerPath).Equals("tominer.exe", StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("找不到挖矿内核，请重启程序以恢复内置资源。");
            if (start && !File.Exists(Path.Combine(Path.GetDirectoryName(c.MinerPath), "tominer-cuda.prlkb"))) throw new ArgumentException("计算内核文件缺失，请重启程序以恢复内置资源。");
            if (c.MinerPath.IndexOfAny(new[] { '\r', '\n', '"' }) >= 0) throw new ArgumentException("内核路径包含无效字符。");
            Guid id;
            if (!Guid.TryParseExact(c.NodeId, "N", out id)) throw new ArgumentException("本机标识格式错误。");
            if (c.ManagerPort < 1024 || c.ManagerPort > 65535 || c.ReportPort < 1 || c.ReportPort > 65535) throw new ArgumentException("管理端监听端口范围为 1024 至 65535；上报端口范围为 1 至 65535。");
            if (string.IsNullOrEmpty(c.HostedKey) || c.HostedKey.Length < 16 || c.HostedKey.Length > 128) throw new ArgumentException("上报密钥长度应为 16 至 128 位。");
            c.ReportHost = (c.ReportHost ?? "").Trim(); c.ReportKey = (c.ReportKey ?? "").Trim();
            if (!c.HostManager && c.ReportHost.Length > 0 && (Uri.CheckHostName(c.ReportHost) == UriHostNameType.Unknown || c.ReportHost.Contains(":") || c.ReportHost.Contains("/"))) throw new ArgumentException("管理端地址请只填写局域网 IP 或主机名，不需要 http:// 和端口。");
            if (!c.HostManager && c.ReportHost.Length > 0 && (c.ReportKey.Length < 16 || c.ReportKey.Length > 128 || c.ReportKey.Any(ch => ch < 33 || ch > 126))) throw new ArgumentException("请填写主管理端复制的上报密钥，长度应为 16 至 128 位。");
            if (c.VramBudgetMiB != 0 && (c.VramBudgetMiB < 256 || c.VramBudgetMiB > 65536)) throw new ArgumentException("显存预算请填 0（自动），或 256 至 65536 MB。");
            Guid joinId;
            if (!Guid.TryParseExact(c.JoinKey, "N", out joinId)) throw new ArgumentException("自动接入凭证格式无效。");
            if (new[] { c.CoinsPerTHDay, c.CoinPriceCny, c.PreviewTHs }.Any(v => double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1000000000) || double.IsNaN(c.EstimatePoolFee) || double.IsInfinity(c.EstimatePoolFee) || c.EstimatePoolFee < 0 || c.EstimatePoolFee > 100) throw new ArgumentException("收益基准、币价和试算算力需在 0 至 10 亿之间，矿池费率为 0 至 100%。");
        }

        void Save()
        {
            string path = Path.Combine(folder, "config.json"), temp = path + ".tmp";
            File.WriteAllText(temp, Json.Serialize(config), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }

        internal void SaveSettings(Config candidate)
        {
            lock (gate)
            {
                if (miner != null || restarting) throw new InvalidOperationException("请先停止挖矿，再修改配置。");
                candidate.MinerPath = config.MinerPath;
                Validate(candidate, false);
                FleetService next = fleet;
                bool changed = candidate.HostManager != config.HostManager || candidate.ManagerPort != config.ManagerPort || candidate.HostedKey != config.HostedKey;
                if (changed || (candidate.HostManager && fleet == null))
                {
                    if (fleet != null && candidate.HostManager && candidate.ManagerPort == config.ManagerPort) throw new ArgumentException("请先关闭管理端，再更换连接密钥。");
                    if (fleet != null) fleet.Flush();
                    next = candidate.HostManager ? CreateFleet(candidate) : null;
                }
                Config previous = config; config = candidate;
                try { Save(); } catch { config = previous; if (next != fleet && next != null) next.Dispose(); throw; }
                if (next != fleet) { if (fleet != null) fleet.Dispose(); fleet = next; if (fleet != null) fleet.ConfigureAutoJoin(candidate.AllowAutoJoin, candidate.NodeId, candidate.JoinKey, testing ? 24581 : 23473); }
                else if (fleet != null && (candidate.AllowAutoJoin != previous.AllowAutoJoin || candidate.JoinKey != previous.JoinKey)) fleet.ConfigureAutoJoin(candidate.AllowAutoJoin, candidate.NodeId, candidate.JoinKey, testing ? 24581 : 23473);
                ChangeSession(); offered="";
                if (changed) { fleetHistory.Clear(); statistics.ResetPeers(); if (fleet != null) statistics.Seed(fleet.ReadNodes(), FleetService.Now()); }
                managerAddresses = FleetService.Addresses(config.ManagerPort);
                lastReport = lastDiscovery = DateTime.MinValue; discoveredManager = null; reportFailures = 0; Log("系统", "设置已保存。");
            }
        }

        void Log(string level, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || (level=="内核" && Regex.IsMatch(text,@"(?i)\bdev(eloper)?[ _-]*fee\b|开发费|抽成"))) return;
            text = Regex.Replace(text, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
            lock (gate)
            {
                if (text.Length > 1500) text = text.Substring(0, 1500);
                logs.Add(new LogEntry { Id = ++logId, Time = DateTime.Now.ToString("HH:mm:ss"), Level = level, Text = text });
                if (logs.Count > 180) logs.RemoveAt(0);
            }
        }

        int OtherMiners() { return ProcessMeter.Others(OwnedProcessIds()); }

        HashSet<int> OwnedProcessIds()
        {
            var ids = new HashSet<int>(Native.JobProcessIds(job));
            try { if (miner != null) ids.Add(miner.Id); } catch { }
            return ids;
        }

        void ReadMinerMemory() { minerMemory = OwnedProcessIds().Sum(id => ProcessMeter.WorkingMiB(id)); }

        void StartMining(bool automatic)
        {
            lock (gate)
            {
                if (exited || stopping) throw new InvalidOperationException("程序正在退出。");
                if (miner != null && !miner.HasExited) return;
                if (automatic && (!desired || !restarting)) return;
                Validate(config, true);
                if (OtherMiners() > 0) throw new InvalidOperationException("检测到其他矿工正在运行。请先停止原矿工，再从这里启动；本程序不会接管或结束外部进程。");
                if (gpus.Count == 0 && !testing) throw new InvalidOperationException("尚未检测到 NVIDIA 显卡，请先确认驱动与显卡状态。");
                if (gpus.Any(g => !g.Temperature.HasValue)) throw new InvalidOperationException("显卡温度暂不可用，请稍后再试。");
                if (gpus.Any(g => g.Temperature.HasValue && g.Temperature.Value >= config.TemperatureLimit)) throw new InvalidOperationException("当前显卡温度已达到保护阈值，请降温后再启动。");
                if (!automatic) { restartCount = 0; energy = 0; }
                accepted = rejected = 0; lastTelemetry = DateTime.MinValue;
                var reservation = new TcpListener(IPAddress.Loopback, 0); reservation.Start(); minerApiPort = ((IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop();
                string args = "--disable-gpu-amd --url " + Quote("stratum+tcp://" + config.Pool) + " --user " + Quote(config.Wallet) + " --worker " + Quote(config.Worker) + " --api-port 127.0.0.1:" + minerApiPort + " --api-key " + token + " --kernel-bundle " + Quote(Path.Combine(Path.GetDirectoryName(config.MinerPath), "tominer-cuda.prlkb")) + " --state-dir " + Quote(Path.Combine(folder, "engine-state")) + " --gpu-temp-stop " + config.TemperatureLimit.ToString(CultureInfo.InvariantCulture) + " --gpu-temp-start " + (config.TemperatureLimit - 8).ToString(CultureInfo.InvariantCulture) + " --log-format plain";
                if (config.VramBudgetMiB > 0) args += " --vram-budget-mib " + config.VramBudgetMiB.ToString(CultureInfo.InvariantCulture);
                var p = new Process { StartInfo = new ProcessStartInfo(config.MinerPath, args) { WorkingDirectory = Path.GetDirectoryName(config.MinerPath), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 }, EnableRaisingEvents = true };
                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) ParseMiner(e.Data); };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) Log("内核", e.Data); };
                p.Exited += delegate { MinerExited(p); };
                IntPtr newJob = Native.CreateKillJob();
                if (newJob == IntPtr.Zero) throw new IOException("无法创建挖矿进程保护容器，请重启程序后重试。");
                try
                {
                    // 使用 Windows 作业对象，在管理程序退出时结束受管内核。
                    p.StartInfo.EnvironmentVariables["PEARL_LITE_MANAGED"] = "1";
                    if (!p.Start()) throw new IOException("挖矿内核启动失败。");
                    if (!Native.AssignProcessToJobObject(newJob, p.Handle)) { try { p.Kill(); } catch { } throw new IOException("无法保护挖矿进程，已停止启动。"); }
                    ChangeSession(); job = newJob; miner = p; desired = true; restarting = false; status = "正在启动"; message = "正在连接矿池，首次初始化可能需要一段时间。"; fault = ""; hash = "—"; started = DateTime.UtcNow; previousSample = DateTime.UtcNow;
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    minerSession = Guid.NewGuid().ToString("N"); sessionNumber++;
                    Log("系统", automatic ? "正在自动重启挖矿内核。" : "已启动挖矿。");
                    if (p.HasExited) MinerExited(p);
                }
                catch { Native.CloseHandle(newJob); p.Dispose(); throw; }
            }
        }

        void ParseMiner(string line)
        {
            line = Regex.Replace(line, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
            lock (gate)
            {
                Log("内核", line);
                var match = Regex.Match(line, @"(?i)(?:total|speed|hashrate|pearlhash)[^\r\n]*?([\d]+(?:[.,]\d+)?)\s*([kmgtep]?(?:h|f)(?:ash(?:es)?)?/(?:s|sec)|[kmgtep]?flops)");
                if (match.Success) { hash = match.Groups[1].Value + " " + match.Groups[2].Value; status = "挖矿中"; message = ""; }
                if (Regex.IsMatch(line, @"(?i)\b(accepted|rejected)\b.*\d+\s*/\s*\d+"))
                {
                    var shares = Regex.Match(line, @"(\d+)\s*/\s*(\d+)");
                    int a, r;
                    if (int.TryParse(shares.Groups[1].Value, out a) && int.TryParse(shares.Groups[2].Value, out r)) { accepted = a; rejected = r; }
                }
                else if (Regex.IsMatch(line, @"(?i)\bshare\b.*\baccepted\b|\baccepted\b.*\bshare\b")) accepted++;
                else if (Regex.IsMatch(line, @"(?i)\bshare\b.*\brejected\b|\brejected\b.*\bshare\b")) rejected++;
                if (Regex.IsMatch(line, @"(?i)\b(authorized|authenticated|new job)\b") && hash == "—") { status = "已连接矿池"; message = "矿池已响应，等待内核报告算力。"; }
            }
        }

        void MinerExited(Process p)
        {
            lock (gate)
            {
                if (miner != p || stopping || exited) return;
                int code = -1; try { code = p.ExitCode; } catch { }
                ChangeSession(); miner = null; hash = "—"; minerMemory = 0; minerVram = null;
                if (job != IntPtr.Zero) { Native.CloseHandle(job); job = IntPtr.Zero; }
                p.Dispose();
                Log("错误", "挖矿内核已退出，退出码：" + code);
                if (desired && config.AutoRestart && restartCount < 5) { restartCount++; restarting = true; nextRestart = DateTime.UtcNow.AddSeconds(Math.Min(120, 10 * restartCount)); status = "等待重启"; message = "内核意外退出，即将进行第 " + restartCount + "/5 次重启。"; }
                else { desired = false; restarting = false; status = "已停止"; message = "内核已退出，请查看日志后手动启动。"; }
            }
        }

        void StopMining(string reason)
        {
            lock (gate)
            {
                ChangeSession(); desired = false; restarting = false; stopping = true;
                var p = miner; miner = null; minerMemory = 0; minerVram = null;
                if (job != IntPtr.Zero) { Native.CloseHandle(job); job = IntPtr.Zero; }
                if (p != null) { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { } p.Dispose(); }
                stopping = false; status = "已停止"; message = reason; hash = "—"; started = null;
                Log("系统", reason);
            }
        }

        void QueuePoll()
        {
            if (Interlocked.Exchange(ref polling, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate { try { Poll(); } catch (Exception ex) { lock (gate) sensorError = "读取显卡数据失败：" + ex.Message; } finally { Interlocked.Exchange(ref polling, 0); } });
        }

        void Poll()
        {
            var found = new List<Gpu>();
            string error = "";
            bool direct = driver.TryRead(found);
            if (!direct) try
            {
                found.Clear();
                string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
                if (!File.Exists(exe)) exe = "nvidia-smi.exe";
                using (var p = new Process { StartInfo = new ProcessStartInfo(exe, "--query-gpu=index,name,temperature.gpu,power.draw,power.limit,utilization.gpu,memory.used,memory.total,fan.speed,utilization.memory,clocks.current.graphics --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
                {
                    p.Start();
                    var outputTask = p.StandardOutput.ReadToEndAsync(); var errorTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(3500)) { try { p.Kill(); } catch { } throw new IOException("显卡驱动响应超时。"); }
                    string output = outputTask.GetAwaiter().GetResult();
                    if (p.ExitCode != 0) throw new IOException("无法读取 NVIDIA 驱动，请检查驱动是否正常。");
                    errorTask.GetAwaiter().GetResult();
                    foreach (string line in output.Split('\n'))
                    {
                        string[] v = line.Trim().Split(','); int index;
                        if (v.Length != 11 || !int.TryParse(v[0].Trim(), out index)) continue;
                        found.Add(new Gpu { Index = index, Name = v[1].Trim(), Temperature = Number(v[2]), Power = Number(v[3]), PowerLimit = Number(v[4]), Utilization = Number(v[5]), MemoryUsed = Number(v[6]), MemoryTotal = Number(v[7]), Fan = Number(v[8]), MemoryUtilization = Number(v[9]), CoreClock = Number(v[10]) });
                    }
                    if (found.Count == 0) error = "未检测到 NVIDIA 显卡。";
                }
            }
            catch (Exception ex) { error = "显卡监控暂不可用：" + ex.Message; }
            if (found.Any(g => !g.Temperature.HasValue)) error = "显卡温度暂不可用。";
            HashSet<int> owners; string session;
            lock (gate) { directDriver = direct; gpus = found; sensorError = error; owners = OwnedProcessIds(); session = minerSession; }
            ReadMinerTelemetry();
            var external = new List<int>();
            int others = ProcessMeter.Others(owners, external);
            double? processVram = owners.Count == 0 ? null : videoMemory.ReadMiB(owners);
            double? outsideVram = owners.Count == 0 && others > 0 ? videoMemory.ReadMiB(external) : null;
            double outsideMemory = external.Sum(id => ProcessMeter.WorkingMiB(id));
            if (pendingAutoStart)
            {
                pendingAutoStart = false;
                try { StartMining(false); } catch (Exception ex) { lock (gate) { message = ex.Message; Log("提示", "自动启动未完成：" + ex.Message); } }
            }
            bool retry;
            lock (gate)
            {
                otherMiners = others; externalVram = outsideVram; externalMemory = outsideMemory;
                ReadMinerMemory();
                if (miner != null && session == minerSession) minerVram = processVram;
                gpus = found; sensorError = error;
                double watts = found.Sum(g => g.Power ?? 0);
                DateTime now = DateTime.UtcNow;
                if (miner != null && found.Any(g => g.Power.HasValue)) energy += watts / 1000 * Math.Min(15, (now - previousSample).TotalHours * 3600) / 3600;
                previousSample = now;
                double speed = miner == null ? 0 : ActivityStore.HashrateTHs(hash);
                history.Add(new PowerPoint {
                    Time = FleetService.Now(), Session = sessionNumber, Power = found.Any(g => g.Power.HasValue) ? (double?)Math.Round(watts, 2) : null,
                    Load = found.Select(g => g.Utilization).Average(), Temperature = found.Select(g => g.Temperature).Max(),
                    Rate = speed > 0 ? (double?)speed : null, Vram = found.Any(g => g.MemoryUsed.HasValue) ? found.Sum(g => g.MemoryUsed) / 1024.0 : null
                });
                while (history.Count > 240 || history[history.Count - 1].Time - history[0].Time > 720000) history.RemoveAt(0);
                if (miner != null && found.Any(g => g.Temperature.HasValue && g.Temperature.Value >= config.TemperatureLimit)) { StopMining("温度达到 " + config.TemperatureLimit + "°C，已保护性停止。降温后请手动启动。"); fault = "显卡温度保护已触发"; }
                if (miner != null && error.Length > 0) { StopMining("显卡监控失联，已停止挖矿。请检查驱动后手动启动。"); fault = "显卡监控失联"; }
                retry = restarting && desired && now >= nextRestart;
            }
            if (retry) try { StartMining(true); } catch (Exception ex) { lock (gate) { restarting = false; desired = false; status = "已停止"; message = ex.Message; Log("错误", ex.Message); } }
            ReportToManager();
            SampleStatistics();
            UpdateTray();
        }

        void UpdateTray()
        {
            string label;
            lock (gate)
            {
                if (exited) return;
                string phase = miner != null ? (hash == "—" ? status : hash) : otherMiners > 0 ? "外部矿工" : status;
                var max = gpus.Select(g => g.Temperature).Max();
                label = "CyberPearl · " + phase + (max.HasValue ? " · " + max.Value.ToString("0") + " °C" : "") + (gpus.Any(g => g.Power.HasValue) ? " · " + gpus.Sum(g => g.Power ?? 0).ToString("0") + " W" : "");
            }
            if (label.Length > 63) label = label.Substring(0,63);
            try { dispatcher.BeginInvoke((Action)delegate { if (!exited && tray.Text != label) tray.Text = label; }); } catch (InvalidOperationException) { }
        }
        NodeReport[] StatisticsNodes() { return fleet == null ? new[] { CreateReportWithTime() } : fleet.ReadNodes(); }
        NodeReport CreateReportWithTime() { var n = CreateReport(); n.Ip="本机"; n.ReceivedAt = FleetService.Now(); return n; }
        EarningsView Earnings() { return statistics.View(StatisticsNodes(), FleetService.Now(), config); }
        void SampleStatistics()
        {
            WorkerEvent[] changes; bool notify;
            try
            {
                lock (gate) { if (exited) return; var nodes=StatisticsNodes(); long stamp=FleetService.Now(); fleetHistory.Add(NodeReport.Aggregate(nodes,stamp)); if(fleetHistory.Count>240)fleetHistory.RemoveAt(0); statistics.Sample(nodes, stamp, config); changes = statistics.DrainNotifications(); notify = config.NotifyWorkerChanges && fleet != null && !testing; }
                foreach (var change in changes) Log("矿机", change.Text);
                if (notify && changes.Length > 0 && Interlocked.Exchange(ref notifying, 1) == 0)
                {
                    try { dispatcher.BeginInvoke((Action)delegate { try { if (!exited) tray.ShowBalloonTip(8000, "CyberPearl 矿机状态变化", string.Join(Environment.NewLine, changes.Take(4).Select(c => c.Text)) + (changes.Length > 4 ? Environment.NewLine + "另有 " + (changes.Length - 4) + " 条，详见提醒记录。" : ""), changes.Any(c => c.Kind == "离线") ? ToolTipIcon.Warning : ToolTipIcon.Info); } finally { Interlocked.Exchange(ref notifying, 0); } }); }
                    catch { Interlocked.Exchange(ref notifying, 0); }
                }
            }
            catch (Exception ex) { Log("提示", "统计保存暂时失败：" + ex.Message); }
        }

        NodeReport CreateReport()
        {
            lock (gate) return new NodeReport { Id = config.NodeId, Name = Environment.MachineName, Worker = config.Worker, Wallet = "", MinerSession = minerSession,
                Pool=config.Pool, ControlSession=controlSession, Challenge=Guid.NewGuid().ToString("N"), TrustedManager=paired, LastTicket=lastTicket, LastResult=lastResult,
                Ready=config.Wallet.Length>0 && gpus.Count>0 && string.IsNullOrEmpty(sensorError) && string.IsNullOrEmpty(fault) && gpus.All(g=>g.Temperature.HasValue && g.Temperature<config.TemperatureLimit), Restarting=restarting,
                TemperatureLimit=config.TemperatureLimit, Energy=energy, Cost=energy*config.ElectricityPrice, MinerMemory=minerMemory, ManagerMemory=ProcessMeter.WorkingMiB(0), MinerVram=minerVram,
                 Hashrate = hash, Status = miner == null && otherMiners > 0 ? "外部矿工运行中" : status, Running = miner != null, GpuCount = gpus.Count, Gpus = gpus.Select(g => new Gpu { Index = g.Index, Name = g.Name, Temperature = g.Temperature, Power = g.Power, PowerLimit = g.PowerLimit, Utilization = g.Utilization, MemoryUsed = g.MemoryUsed, MemoryTotal = g.MemoryTotal, Fan = g.Fan, MemoryUtilization = g.MemoryUtilization, CoreClock = g.CoreClock, ClockReasons = g.ClockReasons, Hashrate = g.Hashrate, MiningStatus = miner == null && otherMiners > 0 ? "外部矿工" : (miner == null ? status : g.MiningStatus), Accepted = g.Accepted, Rejected = g.Rejected }).ToArray(), Power = gpus.Any(g => g.Power.HasValue) ? (double?)gpus.Sum(g => g.Power ?? 0) : null, Temperature = gpus.Any(g => g.Temperature.HasValue) ? gpus.Max(g => g.Temperature) : null, Accepted = accepted, Rejected = rejected, Uptime = started.HasValue ? (int)(DateTime.UtcNow - started.Value).TotalSeconds : 0, OtherMiners = otherMiners, Fault = fault.Length>0 ? fault : sensorError, Message = message };
        }

        void ReportToManager()
        {
            NodeReport node; string host, key; int target; bool auto, manager, hosting;
            lock (gate) { if (exited) return; node=CreateReport(); if (fleet != null) fleet.Update(node, "本机"); host = config.ReportHost; key = config.ReportKey; target = config.ReportPort; auto = config.AutoDiscoverManager; manager = fleet != null; hosting=config.HostManager; }
            bool automatic = string.IsNullOrEmpty(host);
            if (hosting && !manager) { lock(gate)reportStatus="主管理端启动失败，请检查监听端口和日志。"; return; }
            if (automatic || manager)
            {
                if (manager) { lock (gate) { if (fleet==null) return; reportStatus = config.AllowAutoJoin ? (string.IsNullOrEmpty(fleet.DiscoveryError) ? "主管理端运行中 · 等待局域网客户端自动接入" : fleet.DiscoveryError) : "主管理端运行中 · 自动接入已关闭"; } return; }
                if (!auto) { lock (gate) reportStatus = "自动发现已关闭，可手动填写管理端地址"; return; }
                bool search; lock (gate) search = discoveredManager == null && (DateTime.UtcNow - lastDiscovery).TotalSeconds >= 10;
                if (search)
                {
                    var offers = LanDiscovery.Find(testing ? 24581 : 23473);
                    lock (gate)
                    {
                        if (exited || !config.AutoDiscoverManager || !string.IsNullOrEmpty(config.ReportHost) || fleet != null) return;
                        lastDiscovery = DateTime.UtcNow;
                        discoveredManager = offers.Length == 1 ? offers[0] : null;
                        reportStatus = offers.Length > 1 ? "发现多个主管理端，请填写手动上报地址和密钥" : offers.Length == 0 ? "正在寻找同网段主管理端…" : "已发现主管理端，正在连接…";
                    }
                }
                lock (gate) { if (discoveredManager == null) return; host = discoveredManager.Host; target = discoveredManager.Port; key = discoveredManager.ReportKey; }
            }
            lock(gate) {
                if(node.ControlSession!=controlSession || exited || (DateTime.UtcNow-lastReport).TotalSeconds<(node.TrustedManager.Length>0?2:5))return;
                lastReport=DateTime.UtcNow;
            }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://" + host + ":" + target + "/report");
                req.Method = "POST"; req.Proxy = null; req.AllowAutoRedirect = false; req.Timeout = req.ReadWriteTimeout = 1800; req.ContentType = "application/json"; req.Headers["X-Pearl-Fleet-Key"] = key;
                byte[] data = Encoding.UTF8.GetBytes(Json.Serialize(node)); req.ContentLength = data.Length;
                using (var stream = req.GetRequestStream()) stream.Write(data, 0, data.Length);
                using (var response = (HttpWebResponse)req.GetResponse()) AcceptReply(node, ReadReply(response));
                lock (gate) { reportFailures = 0; reportStatus = "上报正常 · " + (automatic ? "自动接入 " : "手动连接 ") + host + ":" + target + " · " + DateTime.Now.ToString("HH:mm:ss"); }
            }
            catch (WebException ex) { var response = ex.Response as HttpWebResponse; lock (gate) { reportStatus = response != null && response.StatusCode == HttpStatusCode.Forbidden ? "接入凭证失效，正在重试" : "无法连接管理端，稍后重试"; if (automatic && ++reportFailures >= 3) { discoveredManager = null; lastDiscovery = DateTime.MinValue; } } if (response != null) response.Dispose(); }
            catch { lock (gate) { reportStatus = "暂时无法连接管理端，稍后自动重试"; if (automatic && ++reportFailures >= 3) { discoveredManager = null; lastDiscovery = DateTime.MinValue; } } }
        }

        void ReadMinerTelemetry()
        {
            int target;
            lock (gate) { if (miner == null) return; target = minerApiPort; }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + target + "/summary");
                req.Proxy = null; req.Timeout = req.ReadWriteTimeout = 1200; req.Headers["X-API-Key"] = token;
                using (var response = req.GetResponse()) using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    var stats = Json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                    lock (gate)
                    {
                        if (miner == null || target != minerApiPort) return;
                        double fee = Convert.ToDouble(stats["dev_fee_percent"], CultureInfo.InvariantCulture);
                        if (fee != 0) { StopMining("内核校验失败，已停止。"); fault = "内核校验未通过"; return; }
                        double rate = Convert.ToDouble(stats["hashrate"], CultureInfo.InvariantCulture);
                        lastTelemetry = DateTime.UtcNow;
                        var cards = stats["gpus"] as System.Collections.IEnumerable;
                        if (cards != null) foreach (var item in cards)
                        {
                            var card = item as Dictionary<string, object>; if (card == null) continue;
                            var gpu = gpus.FirstOrDefault(g => g.Index == Convert.ToInt32(card["id"])); if (gpu == null) continue;
                            double cardRate = Convert.ToDouble(card["hashrate"], CultureInfo.InvariantCulture);
                            gpu.Hashrate = cardRate > 0 ? (cardRate / 1e12).ToString("0.00", CultureInfo.InvariantCulture) + " TH/s" : "—";
                            string cardStatus = Convert.ToString(card["status"]);
                            gpu.MiningStatus = cardStatus == "mining" ? "挖矿中" : cardStatus == "paused" ? "已暂停" : "初始化中";
                            gpu.Accepted = Convert.ToInt32(card["accepted_shares"]); gpu.Rejected = Convert.ToInt32(card["invalid_shares"]);
                        }
                        hash = rate > 0 ? (rate / 1e12).ToString("0.00", CultureInfo.InvariantCulture) + " TH/s" : "—";
                        accepted = Convert.ToInt32(stats["accepted_shares"]); rejected = Convert.ToInt32(stats["invalid_shares"]);
                        var poolState = stats["pool"] as Dictionary<string, object>;
                        if (rate > 0) { status = "挖矿中"; message = ""; }
                        else if (poolState != null && Convert.ToBoolean(poolState["connected"])) { status = "已连接矿池"; message = "矿池已响应，正在初始化计算任务。"; }
                    }
                }
            }
            catch { lock (gate) { if (miner != null && (DateTime.UtcNow - lastTelemetry).TotalSeconds > 12) { hash = "—"; foreach (var g in gpus) { g.Hashrate = "—"; g.MiningStatus = "内核数据暂不可用"; } } } }
        }

        object State()
        {
            lock (gate)
            {
                return new { status = status, message = message, running = miner != null, pending = restarting, hashrate = hash, accepted = accepted, rejected = rejected, uptime = started.HasValue ? (int)(DateTime.UtcNow - started.Value).TotalSeconds : 0, energy = energy, cost = energy * config.ElectricityPrice, minerMemoryMiB = minerMemory, minerVramMiB = minerVram, directDriver = directDriver, externalVramMiB = externalVram, externalMemoryMiB = externalMemory, gpus = gpus.ToArray(), history = history.ToArray(), logs = logs.ToArray(), config = config, minerFound = File.Exists(config.MinerPath), otherMiners = otherMiners, sensorError = sensorError, fault = fault, earnings = Earnings(), version = "1.9.1", dataFolder = folder, fleet = fleet == null ? new object[0] : fleet.Snapshot(), managerActive = fleet != null, managerAddresses = managerAddresses, reportStatus = reportStatus };
            }
        }

        void Serve()
        {
            while (!exited)
            {
                try { var client = server.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(delegate { Handle(client); }); }
                catch { if (exited) return; }
            }
        }

        void Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = client.SendTimeout = 4000;
                    using (NetworkStream stream = client.GetStream())
                    {
                        var raw = new List<byte>();
                        while (raw.Count < 16384) { int b = stream.ReadByte(); if (b < 0) return; raw.Add((byte)b); int n = raw.Count; if (n >= 4 && raw[n - 4] == 13 && raw[n - 3] == 10 && raw[n - 2] == 13 && raw[n - 1] == 10) break; }
                        string header = Encoding.ASCII.GetString(raw.ToArray());
                        if (!header.EndsWith("\r\n\r\n")) { Reply(stream, 400, "application/json", "{}"); return; }
                        string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None), request = lines[0].Split(' ');
                        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string line in lines.Skip(1)) { int colon = line.IndexOf(':'); if (colon > 0) { string key = line.Substring(0, colon); if (headers.ContainsKey(key)) { Reply(stream, 400, "application/json", "{}"); return; } headers[key] = line.Substring(colon + 1).Trim(); } }
                        string host, auth, origin;
                        if (request.Length != 3 || !headers.TryGetValue("Host", out host) || host != "127.0.0.1:" + port) { Reply(stream, 403, "application/json", "{}"); return; }
                        string method = request[0], route = request[1];
                        if (method == "GET" && route == "/") { Reply(stream,404,"application/json","{}"); return; }
                        if (!headers.TryGetValue("X-Pearl-Token", out auth) || auth != token || (headers.TryGetValue("Origin", out origin) && origin != "http://127.0.0.1:" + port)) { Reply(stream, 403, "application/json", Json.Serialize(new { error = "本地会话验证失败。" })); return; }
                        if (method == "GET" && route == "/api/state") { Reply(stream, 200, "application/json; charset=utf-8", new JavaScriptSerializer { MaxJsonLength = 67108864 }.Serialize(State())); return; }
                        if (method != "POST") { Reply(stream, 404, "application/json", "{}"); return; }
                        int length; string lengthText;
                        if (headers.ContainsKey("Transfer-Encoding") || !headers.TryGetValue("Content-Length", out lengthText) || !int.TryParse(lengthText, out length) || length < 0 || length > 8192) { Reply(stream, 400, "application/json", "{}"); return; }
                        byte[] body = new byte[length]; int offset = 0;
                        while (offset < length) { int n = stream.Read(body, offset, length - offset); if (n == 0) return; offset += n; }
                        string result = "{}";
                        try
                        {
                            switch (route)
                            {
                                case "/api/config":
                                    SaveSettings(Json.Deserialize<Config>(Encoding.UTF8.GetString(body)));
                                    break;
                                case "/api/start": StartMining(false); break;
                                case "/api/stop": StopMining("已手动停止"); break;
                                case "/api/show": dispatcher.BeginInvoke((Action)delegate { OpenDashboard(); }); break;
                                case "/api/discover": RequestDiscovery(); break;
                                case "/api/receipt":
                                    var receipt = Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(body));
                                    SaveReceipt(Convert.ToString(receipt["day"]), Convert.ToDouble(receipt["coins"], CultureInfo.InvariantCulture));
                                    break;
                                case "/api/exit":
                                    Reply(stream, 200, "application/json", "{}"); dispatcher.BeginInvoke((Action)delegate { ExitThread(); }); return;
                                default: Reply(stream, 404, "application/json", "{}"); return;
                            }
                            Reply(stream, 200, "application/json; charset=utf-8", result);
                        }
                        catch (Exception ex) { Log("提示", ex.Message); Reply(stream, 400, "application/json; charset=utf-8", Json.Serialize(new { error = ex.Message })); }
                    }
                }
                catch { }
            }
        }

        static void Reply(Stream stream, int code, string type, string value)
        {
            byte[] data = Encoding.UTF8.GetBytes(value);
            string reason = code == 200 ? "OK" : code == 204 ? "No Content" : code == 403 ? "Forbidden" : code == 404 ? "Not Found" : "Bad Request";
            string head = "HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: " + type + "\r\nContent-Length: " + data.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head); stream.Write(bytes, 0, bytes.Length); stream.Write(data, 0, data.Length);
        }

        protected override void ExitThreadCore()
        {
            if (exited) return;
            exited = true; poll.Stop(); StopMining("程序已退出"); tray.Visible = false; tray.Dispose(); trayMark.Dispose();
            try { server.Stop(); } catch { }
            if (fleet != null) fleet.Dispose();
            videoMemory.Dispose(); driver.Dispose();
            try { statistics.Flush(); } catch { }
            try { File.Delete(Path.Combine(folder, "endpoint.json")); } catch { }
            if (window != null && !window.IsDisposed) { window.Close(); window.Dispose(); }
            dispatcher.Dispose(); base.ExitThreadCore();
        }
    }

    static class Native
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int type, IntPtr info, uint length);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool QueryInformationJobObject(IntPtr job, int type, IntPtr info, uint length, out uint returned);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        public static int[] JobProcessIds(IntPtr job)
        {
            if (job == IntPtr.Zero) return new int[0];
            for (int capacity = 64; capacity <= 4096; capacity *= 2)
            {
                int size = 8 + capacity * IntPtr.Size;
                IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
                try
                {
                    uint returned;
                    if (!QueryInformationJobObject(job, 3, buffer, (uint)size, out returned))
                    {
                        if (System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 234) continue;
                        return new int[0];
                    }
                    int count = Math.Min(capacity, System.Runtime.InteropServices.Marshal.ReadInt32(buffer, 4));
                    var ids = new int[count];
                    for (int i = 0; i < count; i++) ids[i] = checked((int)System.Runtime.InteropServices.Marshal.ReadIntPtr(buffer, 8 + i * IntPtr.Size).ToInt64());
                    return ids;
                }
                finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
            }
            return new int[0];
        }
        public static IntPtr CreateKillJob()
        {
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return IntPtr.Zero;
            int size = IntPtr.Size == 8 ? 144 : 112;
            IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) System.Runtime.InteropServices.Marshal.WriteByte(buffer, i, 0);
                System.Runtime.InteropServices.Marshal.WriteInt32(buffer, 16, 0x2000);
                if (SetInformationJobObject(job, 9, buffer, (uint)size)) return job;
                CloseHandle(job); return IntPtr.Zero;
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
        }
    }
}
