using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PearlLite
{
    internal sealed partial class MainWindow
    {
        readonly NumericUpDown estimateRate = Number(0, 1000000000, 0), coinPrice = Number(0, 1000000000, 0), estimateFee = Number(0, 100, 0), previewRate = Number(0, 1000000000, 0);
        readonly CheckBox notifyChanges = new ThemeCheckBox();
        readonly NativeGrid dailyGrid = new NativeGrid(), eventGrid = new NativeGrid();
        readonly MetricCard dailyCoinsCard = new MetricCard("24 小时预估 · PRL", true), dailyMoneyCard = new MetricCard("24 小时预估 · 元", false), netCard = new MetricCard("预估扣电费后 · 元", false), actualCard = new MetricCard("累计实收 · 手填 PRL", false);
        readonly Label savedInfo = new Label();
        WorkerEvent lastEvent;
        readonly Label estimateInfo = new Label(), totalsInfo = new Label(), eventInfo = new Label();
        readonly ThemeDatePicker receiptDate = new ThemeDatePicker();
        readonly NumericUpDown receiptCoins = Number(0, 1000000000, 0);
        readonly Button toggleNotify = ActionButton("关闭托盘提醒", false);

        Panel[] BuildFinancePages()
        {
            Panel earningsPage = Page("收益统计"), eventsPage = Page("提醒记录");
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(26, 8, 18, 0) };
            foreach (float height in new[] { 112F, 98F, 50F, 44F, 49F, 35F }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            for (int i = 0; i < 4; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            metrics.Controls.Add(dailyCoinsCard, 0, 0); metrics.Controls.Add(dailyMoneyCard, 1, 0); metrics.Controls.Add(netCard, 2, 0); metrics.Controls.Add(actualCard, 3, 0);
            var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(0, 4, 10, 0) };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            estimateRate.DecimalPlaces = 8; estimateRate.Increment = 0.0001M; coinPrice.DecimalPlaces = 4; estimateFee.DecimalPlaces = 2; previewRate.DecimalPlaces = 2;
            estimateRate.Name = "CoinsPerTHDayInput"; coinPrice.Name = "CoinPriceInput"; estimateFee.Name = "PoolFeeInput"; previewRate.Name = "PreviewHashrateInput";
            int row = 0;
            AddPair(form, ref row, "每 TH/s 每日 PRL（扣费前）", estimateRate, "PRL 参考价（元）", coinPrice);
            AddPair(form, ref row, "矿池费率（%）", estimateFee, "试算 TH/s（0 用实时）", previewRate);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 3, 0, 0), WrapContents = false };
            var saveIncome = ActionButton("保存收益参数", true); saveIncome.Width = 135; saveIncome.Name = "SaveEarningsButton";
            notifyChanges.Text = "矿工上下线托盘提醒"; notifyChanges.AutoSize = true; notifyChanges.Margin = new Padding(10, 10, 0, 0); notifyChanges.Name = "NotifyWorkerChangesCheck";
            var openData = ActionButton("本机数据", false); openData.Margin = new Padding(14, 0, 8, 0); openData.Click += delegate { Execute(delegate { app.OpenDataFolder(); }); };
            var export = ActionButton("导出 CSV", false); export.Click += delegate { Execute(ExportStatistics); };
            actions.Controls.Add(saveIncome); actions.Controls.Add(notifyChanges); actions.Controls.Add(openData); actions.Controls.Add(export);
            savedInfo.AutoSize=true; savedInfo.ForeColor=Mint; savedInfo.Margin=new Padding(5,10,0,0); actions.Controls.Add(savedInfo);
            saveIncome.Click += delegate { Execute(delegate { app.SaveEstimate((double)estimateRate.Value, (double)coinPrice.Value, (double)estimateFee.Value, (double)previewRate.Value, notifyChanges.Checked); savedInfo.Text="已保存参数  " + DateTime.Now.ToString("HH:mm:ss"); }); };
            estimateInfo.Dock = DockStyle.Fill; estimateInfo.ForeColor = Muted; estimateInfo.AutoEllipsis = true; estimateInfo.Font = new Font(Font.FontFamily, 8);
            totalsInfo.Dock = DockStyle.Fill; totalsInfo.ForeColor = Mint; totalsInfo.TextAlign = ContentAlignment.MiddleLeft; totalsInfo.AutoEllipsis = true;
            var receipts = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 4, 0, 0) };
            receiptDate.Width = 120; receiptDate.BackColor = Surface; receiptDate.ForeColor = Mint; receiptDate.MaxDate = DateTime.Today;
            receiptCoins.DecimalPlaces = 8; receiptCoins.BackColor = Surface; receiptCoins.ForeColor = ForeColor; receiptCoins.Width = 145; receiptCoins.Name = "ActualReceiptCoinsInput";
            var record = ActionButton("保存当日实收合计", false); record.Width = 155; record.Name = "SaveReceiptButton";
            receipts.Controls.Add(new Label { Text = "实收 PRL · 手填", AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 7, 10, 0) }); receipts.Controls.Add(receiptDate); receipts.Controls.Add(receiptCoins); receipts.Controls.Add(record);
            receiptDate.ValueChanged += delegate { LoadReceipt(); };
            record.Click += delegate { Execute(delegate { app.SaveReceipt(receiptDate.Value.ToString("yyyy-MM-dd"), (double)receiptCoins.Value); savedInfo.Text="已保存实收  " + DateTime.Now.ToString("HH:mm:ss"); }); };
            SetupGrid(dailyGrid, new[] { "日期 / 矿工", "挖矿小时", "接受 / 拒绝", "显卡用电", "预估 PRL", "预估毛收入 ¥", "电费 ¥" }); dailyGrid.Columns[0].FillWeight = 235; dailyGrid.Name = "DailyEarningsGrid";
            layout.Controls.Add(metrics, 0, 0); layout.Controls.Add(form, 0, 1); layout.Controls.Add(actions, 0, 2); layout.Controls.Add(estimateInfo, 0, 3); layout.Controls.Add(receipts, 0, 4); layout.Controls.Add(totalsInfo, 0, 5); layout.Controls.Add(dailyGrid, 0, 6); earningsPage.Controls.Add(layout);

            var eventsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(26, 8, 26, 8) };
            eventsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 53)); eventsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 49)); eventsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            eventInfo.Dock = DockStyle.Fill; eventInfo.ForeColor = Muted;
            var eventActions = new FlowLayoutPanel { Dock = DockStyle.Fill };
            toggleNotify.Width = 145; toggleNotify.Name = "ToggleWorkerNotificationsButton";
            toggleNotify.Click += delegate { Execute(delegate { var c = app.ViewConfiguration(); app.SaveEstimate(c.CoinsPerTHDay, c.CoinPriceCny, c.EstimatePoolFee, c.PreviewTHs, !c.NotifyWorkerChanges); notifyChanges.Checked = !c.NotifyWorkerChanges; }); };
            eventActions.Controls.Add(toggleNotify);
            SetupGrid(eventGrid, new[] { "时间", "矿工", "事件", "说明" }); eventGrid.Columns[0].FillWeight = 180; eventGrid.Columns[3].FillWeight = 350; eventGrid.Name = "WorkerEventsGrid";
            eventsLayout.Controls.Add(eventInfo, 0, 0); eventsLayout.Controls.Add(eventActions, 0, 1); eventsLayout.Controls.Add(eventGrid, 0, 2); eventsPage.Controls.Add(eventsLayout);
            return new[] { earningsPage, eventsPage };
        }
        void LoadReceipt()
        {
            var r = app.GetReceipt(receiptDate.Value.ToString("yyyy-MM-dd"));
            receiptCoins.Value = r == null ? 0 : (decimal)Math.Min(1000000000, r.Coins);
        }
        void LoadFinanceSettings(Config c)
        {
            LoadReceipt();
            estimateRate.Value = (decimal)c.CoinsPerTHDay; coinPrice.Value = (decimal)c.CoinPriceCny; estimateFee.Value = (decimal)c.EstimatePoolFee; previewRate.Value = (decimal)c.PreviewTHs; notifyChanges.Checked = c.NotifyWorkerChanges;
        }
        static string Money(double? value, string format = "0.0000") { return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "—"; }
        void RefreshFinance(EarningsView e)
        {
            if (e == null) return;
            if (tabs.SelectedIndex == 4)
            {
            if (receiptDate.MaxDate < DateTime.Today) receiptDate.MaxDate = DateTime.Today;
            dailyCoinsCard.Set(Money(e.DailyCoins, "0.000000"), e.ManualPreview ? "手填算力试算 · 不计入历史" : "实时合计  " + e.CurrentTHs.ToString("0.00") + " TH/s");
            dailyMoneyCard.Set(Money(e.DailyRevenue), "币价为手填参考值");
            netCard.Set(Money(e.DailyNet), e.ManualPreview ? "试算缺少对应功耗，不估净值" : e.DailyPowerCost.HasValue && e.CurrentWatts>0 ? "预计电费  ¥" + Money(e.DailyPowerCost,"0.00") + " / 天" : "等待显卡功耗数据");
            actualCard.Set(e.Receipts.Length == 0 ? "未记录" : e.Receipts.Sum(r => r.Coins).ToString("0.000000"), "手动记录，未连接矿池账户");
            estimateInfo.Text = (e.DailyCoins.HasValue ? "7 天 " + Money(e.DailyCoins * 7, "0.000000") + " PRL   /   30 天 " + Money(e.DailyCoins * 30, "0.000000") + " PRL   ·   " : "填写收益基准，使用实时算力或输入试算算力。" + Environment.NewLine) + e.Warning;
            var today = e.Days.Where(d => d.Day == DateTime.Today.ToString("yyyy-MM-dd")).ToArray();
            totalsInfo.Text = "今日挖矿 " + (today.Sum(d => d.MiningSeconds) / 3600).ToString("0.00") + " 机时   ·   用电 " + today.Sum(d => d.EnergyKwh).ToString("0.000") + " kWh   ·   累计预估 " + (e.Days.Any(d=>d.EstimateSeconds>0) ? e.Days.Sum(d => d.EstimatedCoins).ToString("0.000000") + " PRL" : "—");
            int row = 0;
            foreach (var d in e.Days.Take(800)) GridRow(dailyGrid, row++, new object[] { d.Day + " / " + d.Worker, (d.MiningSeconds / 3600).ToString("0.00"), d.Accepted + " / " + d.Rejected, d.EnergyKwh.ToString("0.000") + " kWh", d.EstimateSeconds > 0 ? d.EstimatedCoins.ToString("0.00000000") : "未估算", d.MoneySeconds > 0 ? d.EstimatedRevenue.ToString("0.0000") : "—", d.ElectricityCost.ToString("0.0000") });
            foreach (var r in e.Receipts.Take(400)) GridRow(dailyGrid, row++, new object[] { r.Day + " / 实收手填", "—", "—", "—", "实收 " + r.Coins.ToString("0.00000000"), "—", "—" });
            while (dailyGrid.Rows.Count > row) dailyGrid.Rows.RemoveAt(dailyGrid.Rows.Count - 1);
            dailyGrid.ClearSelection();
            return;
            }
            var newest=e.Events.FirstOrDefault();
            if(newest != lastEvent || eventGrid.Rows.Count != e.Events.Length)
            {
            lastEvent = newest;
            int eventRow = 0;
            foreach (var item in e.Events) { GridRow(eventGrid, eventRow++, new object[] { DateTimeOffset.FromUnixTimeMilliseconds(item.Time).LocalDateTime.ToString("MM-dd HH:mm:ss"), item.Worker, item.Kind, item.Text }); eventGrid.Rows[eventRow - 1].Cells[2].Style.ForeColor = item.Kind == "离线" ? Ui.Alert : Mint; }
            while (eventGrid.Rows.Count > eventRow) eventGrid.Rows.RemoveAt(eventGrid.Rows.Count - 1);
            eventGrid.ClearSelection();
            }
            var config = app.ViewConfiguration();
            toggleNotify.Text = config.NotifyWorkerChanges ? "关闭托盘提醒" : "开启托盘提醒";
            eventInfo.Text = (config.NotifyWorkerChanges ? "托盘提醒已开启" : "托盘提醒已关闭，仍记录事件") + "  ·  超过 25 秒未收到心跳判定离线，恢复后提醒一次。" + Environment.NewLine + "保留最近 300 条；主管理端退出或 Windows 禁用通知时，无法显示系统提醒。";
        }
        static string Csv(string value)
        {
            value = value ?? ""; if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        void ExportStatistics()
        {
            using (var dialog = new SaveFileDialog { Title = "导出收益统计", Filter = "统计表 (*.csv)|*.csv", FileName = "CyberPearl-收益统计-" + DateTime.Today.ToString("yyyyMMdd") + ".csv" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var e = app.View(4).Earnings; var lines = new StringBuilder("日期,矿工,挖矿小时,接受份额,拒绝份额,显卡用电kWh,预估PRL,预估毛收入元,电费元,实收PRL手填\r\n");
                foreach (var d in e.Days) lines.AppendLine(string.Join(",", new[] { Csv(d.Day), Csv(d.Worker), (d.MiningSeconds / 3600).ToString("R", CultureInfo.InvariantCulture), d.Accepted.ToString(), d.Rejected.ToString(), d.EnergyKwh.ToString("R", CultureInfo.InvariantCulture), d.EstimateSeconds > 0 ? d.EstimatedCoins.ToString("R", CultureInfo.InvariantCulture) : "", d.MoneySeconds > 0 ? d.EstimatedRevenue.ToString("R", CultureInfo.InvariantCulture) : "", d.ElectricityCost.ToString("R", CultureInfo.InvariantCulture), "" }));
                foreach (var r in e.Receipts) lines.AppendLine(Csv(r.Day) + ",实收手填,,,,,,,," + r.Coins.ToString("R", CultureInfo.InvariantCulture));
                File.WriteAllText(dialog.FileName, lines.ToString(), new UTF8Encoding(true));
            }
        }
    }
}
