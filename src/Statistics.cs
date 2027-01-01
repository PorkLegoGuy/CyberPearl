using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PearlLite
{
    public sealed class DailyRecord
    {
        public string Day, NodeId, Worker;
        public double MiningSeconds, EnergyKwh, HashThSeconds, EstimatedCoins, EstimatedRevenue, ElectricityCost, EstimateSeconds, MoneySeconds;
        public long Accepted, Rejected;
        public DailyRecord Copy() { return (DailyRecord)MemberwiseClone(); }
    }
    public sealed class ReceiptRecord { public string Day; public double Coins; }
    public sealed class WorkerEvent { public long Time; public string NodeId, Worker, Kind, Text; }
    public sealed class StatisticsData
    {
        public List<DailyRecord> Days = new List<DailyRecord>();
        public List<ReceiptRecord> Receipts = new List<ReceiptRecord>();
        public List<WorkerEvent> Events = new List<WorkerEvent>();
    }
    public sealed class EarningsView
    {
        public double CurrentTHs, CurrentWatts;
        public double? DailyCoins, DailyRevenue, DailyPowerCost, DailyNet;
        public DailyRecord[] Days;
        public ReceiptRecord[] Receipts;
        public WorkerEvent[] Events;
        public bool ManualPreview;
        public string Warning;
    }
    public sealed class ActivityStore
    {
        sealed class Seen
        {
            public NodeReport Report;
            public bool Online, Seeded;
        }
        readonly object gate = new object();
        readonly string file, localId;
        readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();
        readonly Queue<WorkerEvent> pending = new Queue<WorkerEvent>();
        StatisticsData data = new StatisticsData();
        DateTime saved = DateTime.MinValue;
        bool dirty;
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 67108864 }; }
        public ActivityStore(string folder, string localNodeId)
        {
            localId = localNodeId; file = Path.Combine(folder, "statistics.json");
            try
            {
                if (File.Exists(file))
                {
                    var loaded = Json().Deserialize<StatisticsData>(File.ReadAllText(file, Encoding.UTF8));
                    if (loaded == null || loaded.Days == null || loaded.Receipts == null || loaded.Events == null) throw new IOException("统计文件格式无效。");
                    data = loaded;
                }
            }
            catch { if (File.Exists(file)) File.Copy(file, file + ".invalid-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); }
        }
        public static double HashrateTHs(string text)
        {
            var m = Regex.Match(text ?? "", @"^\s*([0-9]+(?:\.[0-9]+)?)\s*([KMGTPE]?)H/s\s*$", RegexOptions.IgnoreCase);
            double value;
            if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) return 0;
            int index = " KMGTPE".IndexOf(m.Groups[2].Value.Length == 0 ? ' ' : char.ToUpperInvariant(m.Groups[2].Value[0]));
            double rate = value * Math.Pow(1000, index - 4);
            return double.IsNaN(rate) || double.IsInfinity(rate) || rate < 0 ? 0 : Math.Min(rate, 1e12);
        }
        public void ResetPeers() { lock (gate) { seen.Clear(); pending.Clear(); } }
        public void Seed(IEnumerable<NodeReport> nodes, long now)
        {
            lock (gate) foreach (var n in nodes) seen[n.Id] = new Seen { Report = n, Seeded = true, Online = now >= n.ReceivedAt && now - n.ReceivedAt < 25000 };
        }
        void Event(NodeReport n, string kind, long now)
        {
            var entry = new WorkerEvent { Time = now, NodeId = n.Id, Worker = n.Worker, Kind = kind, Text = n.Worker + (kind == "上线" ? " 已上线" : " 已离线，超过 25 秒未收到心跳") };
            data.Events.Add(entry); dirty = true;
            if (n.Id != localId) pending.Enqueue(entry);
            while (data.Events.Count > 300) data.Events.RemoveAt(0);
        }
        DailyRecord Day(string day, NodeReport n)
        {
            var record = data.Days.FirstOrDefault(d => d.Day == day && d.NodeId == n.Id);
            if (record == null) { record = new DailyRecord { Day = day, NodeId = n.Id, Worker = n.Worker }; data.Days.Add(record); }
            record.Worker = n.Worker; return record;
        }
        public void Sample(IEnumerable<NodeReport> reports, long now, Config config)
        {
            lock (gate)
            {
                foreach (var n in reports)
                {
                    if (n.ReceivedAt > now || now - n.ReceivedAt >= 25000) continue;
                    Seen previous;
                    if (!seen.TryGetValue(n.Id, out previous)) { seen[n.Id] = new Seen { Report = n, Online = true }; if (n.Id != localId) Event(n, "上线", n.ReceivedAt); continue; }
                    var old = previous.Report;
                    if (n.ReceivedAt <= old.ReceivedAt) continue;
                    if (previous.Online && n.ReceivedAt - old.ReceivedAt >= 25000)
                    {
                        previous.Online = false;
                        if (n.Id != localId) Event(old, "离线", old.ReceivedAt + 25000);
                    }
                    if (!previous.Online && n.Id != localId) Event(n, "上线", now);
                    if (previous.Online && !previous.Seeded && n.ReceivedAt > old.ReceivedAt)
                    {
                        var end = DateTimeOffset.FromUnixTimeMilliseconds(n.ReceivedAt).LocalDateTime;
                        bool sameSession = old.MinerSession == n.MinerSession;
                        if (!old.Running && !n.Running && old.Accepted == n.Accepted && old.Rejected == n.Rejected) { previous.Report = n; continue; }
                        var record = Day(end.ToString("yyyy-MM-dd"), n);
                        record.Accepted += sameSession && n.Accepted >= old.Accepted ? n.Accepted - old.Accepted : n.Accepted;
                        record.Rejected += sameSession && n.Rejected >= old.Rejected ? n.Rejected - old.Rejected : n.Rejected;
                        long milliseconds = n.ReceivedAt - old.ReceivedAt;
                        if (milliseconds <= 15000 && old.Running && n.Running && sameSession)
                        {
                            var cursor = DateTimeOffset.FromUnixTimeMilliseconds(old.ReceivedAt).LocalDateTime;
                            double seconds = milliseconds / 1000.0;
                            double rate = HashrateTHs(old.Hashrate);
                            while (cursor < end)
                            {
                                DateTime until = end < cursor.Date.AddDays(1) ? end : cursor.Date.AddDays(1);
                                double slice = Math.Min(seconds, (until - cursor).TotalSeconds);
                                var day = Day(cursor.ToString("yyyy-MM-dd"), n);
                                AddInterval(day, slice, rate, old.Power, config);
                                seconds -= slice; cursor = until; if (seconds <= 0) break;
                            }
                            // 夏令时回拨时使用真实间隔，避免负时长；不推算未知时间段。
                            if (end <= DateTimeOffset.FromUnixTimeMilliseconds(old.ReceivedAt).LocalDateTime) AddInterval(record, seconds, rate, old.Power, config);
                        }
                        dirty = true;
                    }
                    previous.Report = n; previous.Online = true; previous.Seeded = false;
                }
                foreach (var state in seen.Values) if (state.Online && now - state.Report.ReceivedAt >= 25000) { state.Online = false; if (state.Report.Id != localId) Event(state.Report, "离线", now); }
                string cutoff = DateTimeOffset.FromUnixTimeMilliseconds(now).LocalDateTime.Date.AddDays(-364).ToString("yyyy-MM-dd");
                if (data.Days.RemoveAll(d => string.CompareOrdinal(d.Day, cutoff) < 0) > 0) dirty = true;
                if (dirty && (DateTime.UtcNow - saved).TotalSeconds >= 30) Save();
            }
        }
        static void AddInterval(DailyRecord day, double seconds, double rate, double? watts, Config config)
        {
            day.MiningSeconds += seconds; day.HashThSeconds += rate * seconds;
            if (watts.HasValue) { double kwh = watts.Value * seconds / 3600000.0; day.EnergyKwh += kwh; day.ElectricityCost += kwh * config.ElectricityPrice; }
            if (config.CoinsPerTHDay > 0 && rate > 0)
            {
                double coins = rate * seconds / 86400 * config.CoinsPerTHDay * (1 - config.EstimatePoolFee / 100);
                day.EstimatedCoins += coins; day.EstimatedRevenue += coins * config.CoinPriceCny; day.EstimateSeconds += seconds; if (config.CoinPriceCny > 0) day.MoneySeconds += seconds;
            }
        }
        public WorkerEvent[] DrainNotifications() { lock (gate) { var all = pending.ToArray(); pending.Clear(); return all; } }
        public ReceiptRecord Receipt(string day) { lock(gate) { var item = data.Receipts.FirstOrDefault(r=>r.Day==day); return item==null ? null : new ReceiptRecord {Day=item.Day,Coins=item.Coins}; } }
        public WorkerEvent[] Events() { lock(gate) return data.Events.AsEnumerable().Reverse().ToArray(); }
        public EarningsView View(IEnumerable<NodeReport> reports, long now, Config config, bool summaryOnly = false)
        {
            lock (gate)
            {
                var active = reports.Where(n => n.Running && now >= n.ReceivedAt && now - n.ReceivedAt < 25000).ToArray();
                double rate = active.Sum(n => HashrateTHs(n.Hashrate));
                double watts = active.Sum(n => n.Power ?? 0);
                double? coins = config.CoinsPerTHDay > 0 && (config.PreviewTHs > 0 || rate > 0) ? (double?)((config.PreviewTHs > 0 ? config.PreviewTHs : rate) * config.CoinsPerTHDay * (1 - config.EstimatePoolFee / 100)) : null;
                double? revenue = coins.HasValue && config.CoinPriceCny > 0 ? coins * config.CoinPriceCny : null;
                double? cost = config.PreviewTHs > 0 || active.Any(n => !n.Power.HasValue) ? null : (double?)(watts * 24 / 1000 * config.ElectricityPrice);
                return new EarningsView { CurrentTHs = rate, CurrentWatts = watts, DailyCoins = coins, DailyRevenue = revenue, DailyPowerCost = cost, DailyNet = revenue.HasValue && cost.HasValue ? revenue - cost : null, ManualPreview = config.PreviewTHs > 0, Days = summaryOnly ? null : data.Days.OrderByDescending(d => d.Day).Select(d => d.Copy()).ToArray(), Receipts = summaryOnly ? null : data.Receipts.OrderByDescending(r => r.Day).Select(r => new ReceiptRecord { Day=r.Day, Coins=r.Coins }).ToArray(), Events = summaryOnly ? null : Events(), Warning = "按采样时的参数估算，关闭或失联期间不补算。实收需手动记录。" };
            }
        }
        public void SetReceipt(string date, double coins)
        {
            DateTime day;
            if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) || day.Date > DateTime.Today || day.Year < 2020 || double.IsNaN(coins) || double.IsInfinity(coins) || coins < 0 || coins > 1e9) throw new ArgumentException("请填写有效日期和非负实收金额，不能记录未来日期。");
            lock (gate) { var record = data.Receipts.FirstOrDefault(r => r.Day == date); if (record == null) { record = new ReceiptRecord { Day = date }; data.Receipts.Add(record); } record.Coins = coins; dirty = true; Save(); }
        }
        void Save()
        {
            string temp = file + ".tmp"; File.WriteAllText(temp, Json().Serialize(data), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
            dirty = false; saved = DateTime.UtcNow;
        }
        public void Flush() { lock (gate) if (dirty) Save(); }
    }
}
