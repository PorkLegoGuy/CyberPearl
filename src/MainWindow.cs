using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PearlLite
{
    internal sealed class UiSnapshot
    {
        public Config Configuration;
        public string Status, Message, Hashrate, SensorError, Fault, ReportStatus;
        public bool Running, Pending, ManagerActive, MinerFound;
        public int Accepted, Rejected, Uptime, OtherMiners;
        public double Energy, Cost, ManagerMemory, MinerMemory;
        public double? MinerVram, ExternalVram;
        public double ExternalMemory;
        public bool DirectDriver;
        public Gpu[] Gpus;
        public LogEntry[] Logs;
        public PowerPoint[] History, FleetHistory;
        public string ManagerFingerprint, Trusted, Offered;
        public NodeReport[] Nodes;
        public string[] Addresses;
        public EarningsView Earnings;
    }

    internal sealed partial class MainWindow : Form
    {
        internal static Color Background { get { return Ui.Resolve(Color.FromArgb(8, 14, 25)); } }
        internal static Color Surface { get { return Ui.Resolve(Color.FromArgb(15, 25, 42)); } }
        internal static Color Border { get { return Ui.Resolve(Color.FromArgb(36, 54, 78)); } }
        internal static Color Muted { get { return Ui.Resolve(Color.FromArgb(145, 168, 194)); } }
        internal static Color Mint { get { return Ui.Resolve(Color.FromArgb(65, 227, 218)); } }
        readonly App app;
        readonly PageDeck tabs = new PageDeck();
        readonly List<NavButton> navigation = new List<NavButton>();
        readonly Label pageTitle = new Label(), pageSubtitle = new Label(), networkStatus = new Label();
        readonly CaptionButton maximize = new CaptionButton(1);
        readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly Button start, stop, save;
        readonly Label status = new Label(), message = new Label(), notice = new Label(), memory = new Label(), session = new Label();
        readonly MetricCard hashCard, powerCard, tempCard, shareCard;
        readonly PowerChart chart = new PowerChart();
        readonly ResourcePanel resources = new ResourcePanel();
        readonly NativeGrid gpuGrid = new NativeGrid(), fleetGrid = new NativeGrid(), remoteGpuGrid = new NativeGrid();
        readonly TextBox logs = new TextBox();
        bool freezeLog;
        readonly TableLayoutPanel sections = new TableLayoutPanel { Dock=DockStyle.Right, Width=224, ColumnCount=2, RowCount=1, Padding=new Padding(0,4,8,4), Margin=Padding.Empty };
        readonly NavButton primarySection = new NavButton(0) { Name="PrimarySection", Dock=DockStyle.Fill, Margin=Padding.Empty };
        readonly NavButton secondarySection = new NavButton(1) { Name="SecondarySection", Dock=DockStyle.Fill, Margin=Padding.Empty };
        static readonly int[] shortcuts={0,2,5,1,4,3};
        static int Group(int index) { return index==4 ? 2 : index==3 ? 1 : index; }
        readonly TextBox wallet = new ThemeTextBox(), worker = new ThemeTextBox(), poolHost = new ThemeTextBox(), reportHost = new ThemeTextBox(), reportKey = new ThemeTextBox();
        readonly NumericUpDown poolPort = Number(1, 65535, 3360), price = Number(0, 100, 0), temperature = Number(60, 95, 83), vram = Number(0, 65536, 0), managerPort = Number(1024, 65535, 23472), reportPort = Number(1, 65535, 23472);
        readonly CheckBox autoRestart = new ThemeCheckBox(), autoStart = new ThemeCheckBox(), trayStart = new ThemeCheckBox(), hostManager = new ThemeCheckBox();
        readonly CheckBox autoDiscover = new ThemeCheckBox(), autoJoin = new ThemeCheckBox();
        readonly Label settingsResult = new Label();
        readonly TableLayoutPanel monitorLayout=new TableLayoutPanel();
        readonly GpuCockpit cockpit=new GpuCockpit();
        readonly Control trend;
        readonly TableLayoutPanel frame=new TableLayoutPanel();
        readonly Label ticker=new Label {Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter, AutoEllipsis=true};
        readonly Label timeLabel=new Label {Dock=DockStyle.Right,Width=158,TextAlign=ContentAlignment.MiddleRight};
        readonly FlowLayoutPanel viewTabs=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty };
        readonly Button sceneButton=ActionButton("显卡总览",false), trendButton=ActionButton("趋势分析",false);
        readonly List<Button> lenses=new List<Button>();
        readonly Transition transition=new Transition();
        bool showTrend;
        void ShowTrend(bool show) {
            if(show==showTrend)return;
            ChangePanel(delegate {
                showTrend=show; cockpit.Visible=!show; trend.Visible=show;
                if(show)trend.BringToFront();else cockpit.BringToFront();
                UpdateViewButtons();
                if(Visible)RefreshState();
            },show?1:-1);
        }
        internal bool MenuAnimations { get; set; }
        void ChangePanel(Action change,int direction) {
            bool animate=Visible && ready && WindowState!=FormWindowState.Minimized && MenuAnimations;
            transition.End();
            change();
            if(animate)transition.EnterPage(tabs,direction);
        }
        void UpdateViewButtons() {
            sceneButton.Text=cockpit.View<0 && !showTrend ? "复位视角" : "显卡总览";
            for(int i=0;i<lenses.Count;i++) {
                var b=(SoftButton)lenses[i];
                b.Highlight=i==(showTrend?4:cockpit.View); b.Invalidate();
            }
            if(monitorLayout.RowStyles.Count<4)return;
            monitorLayout.RowStyles[1].Height=showTrend?Ui.Px(32):0;
            monitorLayout.RowStyles[2].Height=showTrend?Ui.Px(80):0;
            monitorLayout.RowStyles[3].Height=showTrend?Ui.Px(27):0;
            memory.Visible=gpuGrid.Visible=notice.Parent.Visible=showTrend;
        }
        readonly Label uptimeLabel;
        Config draft;
        long lastLog;
        bool busy;

        public MainWindow(App controller, bool testing)
        {
            app = controller;
            MenuAnimations=SystemInformation.IsMenuAnimationEnabled;
            Text = "CyberPearl" + (testing ? " · 验证实例" : "");
            Name = "PearlNativeWindow";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1240, 820);
            FormBorderStyle = FormBorderStyle.None; Padding = new Padding(7);
            BackColor = Background; ForeColor = Color.FromArgb(228, 239, 253);
            Font = new Font(Ui.Chinese, 9F);
            ResizeRedraw = true;

            var titlebar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(11, 19, 33), Margin = Padding.Empty };
            var title = new BrandPanel { Dock=DockStyle.Left, Width=146 };
            networkStatus.Dock=DockStyle.Left; networkStatus.Width=198;networkStatus.AutoEllipsis=true; networkStatus.TextAlign=ContentAlignment.MiddleLeft;
            networkStatus.Font=new Font(Font.FontFamily,8.5F);networkStatus.ForeColor=Muted;
            var right=new Panel {Dock=DockStyle.Right,Width=303};
            ticker.Font=new Font(Ui.Chinese,9,FontStyle.Bold);ticker.ForeColor=Mint;timeLabel.ForeColor=Mint;timeLabel.Font=new Font(Ui.Latin,9,FontStyle.Bold);
            titlebar.Controls.Add(ticker);titlebar.Controls.Add(networkStatus);titlebar.Controls.Add(title);titlebar.Controls.Add(right);
            foreach(Control c in new Control[]{networkStatus,ticker,timeLabel}) { c.MouseDown+=DragWindow;c.DoubleClick+=delegate {ToggleMaximize();};}
            var windowActions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 138, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            var minimize = new CaptionButton(0) { Name = "MinimizeWindowButton", AccessibleName = "最小化" };
            maximize.Name = "MaximizeWindowButton"; maximize.AccessibleName = "最大化或还原";
            var close = new CaptionButton(2) { Name = "CloseWindowButton", AccessibleName = "收至托盘" };
            windowActions.Controls.AddRange(new Control[] { minimize, maximize, close });
            right.Controls.Add(timeLabel);right.Controls.Add(windowActions);
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; }; maximize.Click += delegate { ToggleMaximize(); }; close.Click += delegate { Hide(); };
            titlebar.MouseDown += DragWindow; title.MouseDown += DragWindow;
            titlebar.DoubleClick += delegate { ToggleMaximize(); }; title.DoubleClick += delegate { ToggleMaximize(); };

            var header = new Panel { Dock = DockStyle.Fill, Padding = new Padding(26, 8, 26, 5), Margin = Padding.Empty };
            pageTitle.Location = new Point(26, 3); pageTitle.Size = new Size(440, 27); pageTitle.TextAlign=ContentAlignment.MiddleLeft; pageTitle.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
            pageSubtitle.Location = new Point(27, 30); pageSubtitle.Size = new Size(582, 24); pageSubtitle.TextAlign=ContentAlignment.MiddleLeft; pageSubtitle.AutoEllipsis=true; pageSubtitle.ForeColor = Muted; pageSubtitle.Font = new Font(Font.FontFamily, 8.5F);
            status.AutoSize = false; status.Dock = DockStyle.Right; status.Width = 168; status.TextAlign = ContentAlignment.MiddleRight; status.ForeColor = Mint;
            sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            sections.Controls.Add(primarySection,0,0); sections.Controls.Add(secondarySection,1,0);
            primarySection.Click+=delegate {SelectPage(Group(tabs.SelectedIndex));};
            secondarySection.Click+=delegate {SelectPage(Group(tabs.SelectedIndex)==2?4:3);};
            header.Controls.Add(pageTitle); header.Controls.Add(pageSubtitle); header.Controls.Add(sections); header.Controls.Add(status);

            var footer=new Panel {Dock=DockStyle.Fill,Padding=new Padding(19,5,15,3),Margin=Padding.Empty};
            var actions=new FlowLayoutPanel {Dock=DockStyle.Right,Width=186,WrapContents=false,Margin=Padding.Empty};
            start=ActionButton("▷   启动",true);start.Name="StartMiningButton";start.AccessibleName="开始挖矿";
            stop=ActionButton("Ⅱ   暂停",false);stop.Name="StopMiningButton";stop.AccessibleName="停止挖矿";
            foreach(var b in new[]{start,stop,machineStart,machinePause}) { b.Size=new Size(87,34);b.Margin=new Padding(3,0,2,0);actions.Controls.Add(b); }
            var edge=new SoftButton {Text="退出",Name="ExitApplicationButton",Bare=true,Dock=DockStyle.Fill,Margin=Padding.Empty};
            message.Dock=DockStyle.Fill;message.TextAlign=ContentAlignment.MiddleLeft;message.AutoEllipsis=true;message.ForeColor=Muted;
            footer.Controls.Add(message);footer.Controls.Add(actions);
            start.Click += delegate { StartMining(); }; stop.Click += delegate { Execute(delegate { app.RequestStop(); }); };
            edge.Click += delegate { app.ConfirmExit(); };

            tabs.Dock = DockStyle.Fill; tabs.Name = "MainPages"; tabs.Margin = Padding.Empty;
            Panel overview = Page("运行监控"), settings = Page("设置"), fleet = Page("多机管理"), logPage = Page("运行日志");
            var financePages = BuildFinancePages();
            tabs.AddPages(new[] { overview, settings, fleet, logPage, financePages[0], financePages[1] });

            var stage = new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
            monitorLayout.Dock=DockStyle.Fill; monitorLayout.ColumnCount=1; monitorLayout.RowCount=4;
            monitorLayout.Padding=new Padding(26,4,26,0); monitorLayout.Margin=Padding.Empty;
            monitorLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            monitorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            monitorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,79));
            monitorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,27));
            monitorLayout.Controls.Add(stage,0,0);
            var overviewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin=Padding.Empty, BackColor = Background };
            overviewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));
            overviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            stage.Controls.Add(overviewLayout); stage.Controls.Add(cockpit); cockpit.BringToFront();
            trend=overviewLayout; trend.Visible=false;
            cockpit.Picked+=delegate(int metric) { if(metric<0) SelectPage(4); else { chart.SelectMetric(metric); ShowTrend(true); } };
            lenses.AddRange(new Button[]{sceneButton,ActionButton("散热",false),ActionButton("供电",false),ActionButton("显存",false),trendButton});
            for(int i=0;i<lenses.Count;i++) {
                int k=i;var lens=(SoftButton)lenses[i];lens.Bare=true;lens.Name="Camera"+i;
                lens.Size=new Size(94,35);lens.Margin=Padding.Empty;viewTabs.Controls.Add(lens);
                lens.Click+=delegate { ShowTrend(k==4);if(k!=4)cockpit.SetView(k); };
            }
            cockpit.Changed+=UpdateViewButtons;
            viewTabs.Resize+=delegate {viewTabs.Padding=new Padding(Math.Max(0,(viewTabs.Width-5*Ui.Px(94))/2),0,0,0);};
            footer.Controls.Add(viewTabs);viewTabs.BringToFront();
            var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            for (int i = 0; i < 4; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            hashCard = new MetricCard("实时算力", 0); powerCard = new MetricCard("显卡功耗", 1); tempCard = new MetricCard("最高温度", 2); shareCard = new MetricCard("接受份额", 3);
            hashCard.Click += delegate { chart.SelectMetric(3); }; powerCard.Click += delegate { chart.SelectMetric(0); };
            tempCard.Click += delegate { chart.SelectMetric(2); }; shareCard.Click += delegate { SelectPage(4); };
            metrics.Controls.Add(hashCard, 0, 0); metrics.Controls.Add(powerCard, 1, 0); metrics.Controls.Add(tempCard, 2, 0); metrics.Controls.Add(shareCard, 3, 0);
            overviewLayout.Controls.Add(metrics, 0, 0);
            notice.Dock = DockStyle.Fill; notice.ForeColor = Color.FromArgb(230, 190, 126); notice.TextAlign = ContentAlignment.MiddleLeft; notice.AutoEllipsis = true;
            var plots = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shareCard.Margin=Padding.Empty;
            plots.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); plots.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 239));
            chart.Dock = DockStyle.Fill; chart.Margin = new Padding(0, 0, 12, 0);
            resources.Dock = DockStyle.Fill; resources.Margin = Padding.Empty;
            resources.Picked += chart.SelectMetric;
            plots.Controls.Add(chart,0,0); plots.Controls.Add(resources,1,0); overviewLayout.Controls.Add(plots, 0, 1);
            session.Dock = DockStyle.Fill; session.ForeColor = Muted; session.TextAlign = ContentAlignment.MiddleLeft; var sessionBar=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
            session.Dock=DockStyle.Right; session.Width=392; session.TextAlign=ContentAlignment.MiddleRight;
            sessionBar.Controls.Add(notice); sessionBar.Controls.Add(session); monitorLayout.Controls.Add(sessionBar,0,1);
            SetupGrid(gpuGrid, new[] { "显卡", "总负载", "显存负载", "功耗", "温度", "风扇", "整卡显存", "核心频率" });
            gpuGrid.Margin = Padding.Empty; gpuGrid.RowTemplate.Height = 41; gpuGrid.ColumnHeadersHeight=34;
            gpuGrid.Columns[0].FillWeight = 195; gpuGrid.Columns[6].FillWeight = 175;
            monitorLayout.Controls.Add(gpuGrid, 0, 2);
            memory.Dock = DockStyle.Fill; memory.TextAlign = ContentAlignment.MiddleLeft; memory.ForeColor = Muted; monitorLayout.Controls.Add(memory, 0, 3);
            overview.Controls.Add(monitorLayout);

            var scroll = new ThemeScrollPanel { Name="SettingsScroll", Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24, 16, 24, 15), BackColor = Background };
            var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = Padding.Empty };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24)); form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
            int row = 0;
            AddSection(form,ref row,"显示与配色");
            var themeBar=new Panel {Dock=DockStyle.Fill, Margin=Padding.Empty}; AddAppearanceButtons(themeBar);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute,48));form.Controls.Add(themeBar,0,row++);form.SetColumnSpan(themeBar,4);
            AddSection(form, ref row, "收款与矿池");
            AddPair(form, ref row, "PEARL 收款钱包", wallet, "矿工名", worker);
            AddPair(form, ref row, "矿池服务器地址", poolHost, "矿池端口", poolPort);
            AddHint(form, ref row, "只填写公开收款地址；矿工名使用字母、数字、下划线或短横线。" );
            AddSection(form, ref row, "运行与资源");
            price.DecimalPlaces = 2; price.Increment = 0.05M;
            AddPair(form, ref row, "温度保护（°C）", temperature, "电价（元 / 度）", price);
            vram.Increment = 256;
            trayStart.Text = "下次启动直接进入托盘"; trayStart.Name = "TrayStartCheck";
            AddPair(form, ref row, "显存预算（MiB，0 为自动）", vram, "轻量启动", trayStart);
            autoRestart.Text = "意外退出后自动重启，最多 5 次"; autoStart.Text = "下次打开本程序时自动挖矿";
            AddChecks(form, ref row, autoRestart, autoStart);
            AddHint(form, ref row, "显存预算影响内核的自动计算尺寸；它不是整张显卡的用量上限。默认不修改超频、风扇和功率上限。" );
            AddSection(form, ref row, "局域网管理");
            hostManager.Text = "让这台电脑作为管理端";
            AddPair(form, ref row, "管理端开关", hostManager, "本机管理端监听端口", managerPort);
            AddPair(form, ref row, "手动上报地址（客户端）", reportHost, "管理端端口", reportPort);
            reportKey.UseSystemPasswordChar = true;
            AddPair(form, ref row, "手动上报密钥（客户端）", reportKey, "", new Label());
            autoDiscover.Text = "自动发现同网段主管理端"; autoDiscover.Name = "AutoDiscoverManagerCheck";
            autoJoin.Text = "允许同网段客户端自动接入"; autoJoin.Name = "AllowAutoJoinCheck";
            AddChecks(form, ref row, autoDiscover, autoJoin);
            AddHint(form, ref row, "自动接入时地址与密钥留空。手动连接请在主管理端的多机管理页复制上报密钥。" );
            AddHint(form, ref row, "接入后默认只监控。需要远程启停时，在客户端的多机管理页核对管理端识别码并授权。" );
            AddHint(form, ref row, "连接需要主管理端允许专用网络访问；自动发现使用 UDP 23473，状态上报使用你填写的管理端 TCP 端口。" );
            save = ActionButton("保存全部设置", true); save.Name = "SaveSettingsButton"; save.Width = 150;
            var savePanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 10) };
            settingsResult.AutoSize = true; settingsResult.ForeColor = Mint; settingsResult.Margin = new Padding(14, 14, 0, 0);
            savePanel.Controls.Add(save); savePanel.Controls.Add(settingsResult);
            form.Controls.Add(savePanel, 0, row); form.SetColumnSpan(savePanel, 4);
            scroll.Controls.Add(form); settings.Controls.Add(scroll);
            var settingsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = Padding.Empty };
            settingsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); settingsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 63));
            savePanel.AutoSize = false; savePanel.Padding = new Padding(26, 10, 0, 0); savePanel.Dock = DockStyle.Fill;
            settingsLayout.Controls.Add(scroll, 0, 0); settingsLayout.Controls.Add(savePanel, 0, 1); settings.Controls.Add(settingsLayout);
            save.Click += delegate { SaveSettings(); };
            wallet.Name = "WalletInput"; worker.Name = "WorkerInput"; poolHost.Name = "PoolHostInput"; poolPort.Name = "PoolPortInput"; reportHost.Name = "ManagerHostInput"; reportPort.Name = "ManagerPortInput";

            BuildFleetPage(fleet);
            hostManager.CheckedChanged += delegate { SyncRoles(); };

            logs.Dock = DockStyle.Fill; logs.Multiline = true; logs.ReadOnly = true; logs.WordWrap = false; logs.ScrollBars = ScrollBars.Both; logs.BackColor = Background; logs.ForeColor = Color.FromArgb(164, 206, 229); logs.BorderStyle = BorderStyle.None; logs.Font = new Font("Consolas", 9); logs.Name = "RuntimeLog";
            var logLayout = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18) }; var logActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44 };
            logs.HandleCreated+=delegate { ApplyLogTheme(); };
            var follow = ActionButton("暂停滚动", false); follow.Name="ToggleLogScroll";
            follow.Click+=delegate {
                freezeLog=!freezeLog; follow.Text=freezeLog?"继续滚动":"暂停滚动";
                if(!freezeLog){lastLog=-1;RefreshState();}
            };
            var copyLog = ActionButton("复制日志", false); copyLog.Click += delegate { if(logs.TextLength>0) Execute(delegate { Clipboard.SetText(logs.Text); }); };
            logActions.Controls.Add(follow); logActions.Controls.Add(copyLog);
            logLayout.Controls.Add(logs); logLayout.Controls.Add(logActions); logPage.Controls.Add(logLayout);

            frame.Dock=DockStyle.Fill;frame.ColumnCount=1;frame.RowCount=3;frame.Margin=Padding.Empty;
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute,60));frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));frame.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
            frame.Controls.Add(header,0,0);frame.Controls.Add(tabs,0,1);frame.Controls.Add(footer,0,2);
            var nav=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=6,RowCount=1,Margin=Padding.Empty,Padding=Padding.Empty};
            nav.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,179));
            var meter=new TimeMeter {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=Padding.Empty,Padding=new Padding(20,0,0,0),ForeColor=Mint,Name="Uptime"};
            nav.Controls.Add(meter);uptimeLabel=meter;
            string[] names={"运行监控","设置","多机管理","运行日志","收益统计","提醒记录"};
            foreach(int i in new[]{0,2,5,1}) {
                int pageIndex=i;
                nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
                var b=new NavButton(i){Font=new Font(Ui.Chinese,9.5f,FontStyle.Bold),Text=names[i],Name="NavigatePage"+i,Dock=DockStyle.Fill,Margin=Padding.Empty,Tag=i};
                b.Click+=delegate {SelectPage(pageIndex);};navigation.Add(b);nav.Controls.Add(b);
            }
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,179));nav.Controls.Add(edge);
            var deck=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty, Padding=new Padding(0,1,0,0) };
            deck.Paint+=delegate(object sender,PaintEventArgs e){using(var p=new Pen(Border))e.Graphics.DrawLine(p,0,0,deck.Width,0);};
            deck.Controls.Add(nav);
            var shell=new TableLayoutPanel {Dock=DockStyle.Fill, ColumnCount=1,RowCount=3,Margin=Padding.Empty,Padding=Padding.Empty};
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute,41));shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
            shell.Controls.Add(titlebar,0,0);shell.Controls.Add(frame,0,1);shell.Controls.Add(deck,0,2);Controls.Add(shell);
            Controls.Add(transition);transition.BringToFront();
            LoadSettings(app.ViewConfiguration());
            SelectPage(string.IsNullOrEmpty(draft.Wallet) ? 1 : 0);
            refresh.Tick += delegate { RefreshState(); };
            VisibleChanged += delegate { SyncRefresh(); }; Resize += delegate { SyncRefresh(); maximize.Restored = WindowState == FormWindowState.Maximized; maximize.Invalidate(); };
            Shown += delegate { SyncRefresh(); };
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D6) { SelectPage(shortcuts[e.KeyCode-Keys.D1]); e.SuppressKeyPress = true; }
                else if(e.KeyCode == Keys.Escape && tabs.SelectedIndex == 0) chart.ReleasePoint();
                else if(e.KeyCode == Keys.Escape && tabs.SelectedIndex == 2) fleetChart.ReleasePoint();
            };
            CaptureLayout(this);
            UpdateViewButtons();
        }

        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(e.CloseReason==CloseReason.UserClosing && !app.Exiting) {e.Cancel=true;Hide();}
            base.OnFormClosing(e);
        }
        void SyncRefresh()
        {
            bool active = Visible && WindowState != FormWindowState.Minimized;
            if(!active){cockpit.Rest();transition.End();}
            if (active == refresh.Enabled) return;
            refresh.Enabled = active; if (active) RefreshState();
        }
        void ApplyLogTheme() {
            NativeTheme.RefreshTree(this);
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
        void DragWindow(object sender, MouseEventArgs e) { if (e.Button != MouseButtons.Left || e.Clicks > 1) return; ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        void ToggleMaximize() { var screen = Screen.FromHandle(Handle); var work = screen.WorkingArea; work.Offset(-screen.Bounds.X, -screen.Bounds.Y); MaximizedBounds = work; WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
        protected override void WndProc(ref Message m)
        {
            if (HandleDisplayMessage(ref m)) return;
            base.WndProc(ref m);
            if (m.Msg != 0x84 || WindowState == FormWindowState.Maximized) return;
            long raw = m.LParam.ToInt64(); Point p = PointToClient(new Point((short)(raw & 0xffff), (short)((raw >> 16) & 0xffff)));
            int edge = Ui.Px(7); bool left = p.X < edge, right = p.X >= ClientSize.Width - edge, top = p.Y < edge, bottom = p.Y >= ClientSize.Height - edge;
            if (left || right || top || bottom) m.Result = (IntPtr)(top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : 11);
        }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var pen = new Pen(Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); }
        void SelectPage(int index)
        {
            int prior=tabs.SelectedIndex,group=Group(index),lastGroup=Group(prior);
            if(ready && prior==index){if(index==0){ShowTrend(false);cockpit.SetView(0);}else if(index==2&&fleetDetail)fleetSwitch.PerformClick();return;}
            ChangePanel(delegate {
            tabs.SelectedIndex=index;
            frame.RowStyles[0].Height=index==0?0:Ui.Px(60);
            viewTabs.Visible=index==0;
            message.Dock=index==0?DockStyle.Left:DockStyle.Fill;
            message.Width=Ui.Px(192);
            string[] titles = { "运行监控", "设置", "多机管理", "设置", "多机管理", "提醒记录" };
            string[] subtitles = { "", "钱包、矿池、设备与外观", "", "内核运行与连接记录", "收益预估与实收记录", "矿机上线与离线记录" };
            pageTitle.Text = titles[index]; pageSubtitle.Text = subtitles[index];
            sections.Visible=group==1||group==2;
            primarySection.Text=group==2?(fleetDetail?"逐卡详情":"设备概览"):"常规";
            secondarySection.Text=group==2?"收益统计":"运行日志";
            primarySection.Selected=index==group; secondarySection.Selected=index!=group;
            start.Visible=stop.Visible=group!=2;
            machineStart.Visible=machinePause.Visible=index==2;
            for (int i = 0; i < navigation.Count; i++) { navigation[i].Selected = group == (int)navigation[i].Tag; navigation[i].Invalidate(); }
            if (Visible) RefreshState();
            },group==lastGroup ? (index==group?-1:1) : navigation.FindIndex(n=>(int)n.Tag==group)>navigation.FindIndex(n=>(int)n.Tag==lastGroup)?1:-1);
        }

        static Panel Page(string name) { return new Panel { Name = name, BackColor = Background, ForeColor = Color.FromArgb(228, 239, 253), Padding = Padding.Empty, Margin = Padding.Empty }; }
        static NumericUpDown Number(decimal min, decimal max, decimal value) { return new ThemeNumber { Minimum = min, Maximum = max, Value = value, BorderStyle = BorderStyle.FixedSingle }; }
        internal static Button ActionButton(string text, bool primary)
        {
            var button = new SoftButton { Text = text, Size = new Size(108, 38), FlatStyle = FlatStyle.Flat, BackColor = primary ? Mint : Surface, ForeColor = primary ? Color.FromArgb(4, 33, 44) : Color.FromArgb(221, 237, 251), Margin = new Padding(0, 0, 8, 0), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            button.FlatAppearance.BorderColor = primary ? Mint : Border; return button;
        }
        static void AddSection(TableLayoutPanel form, ref int row, string title)
        {
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            var label = new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Mint, Font = new Font(Ui.Chinese, 10, FontStyle.Bold), Margin = Padding.Empty };
            form.Controls.Add(label, 0, row++); form.SetColumnSpan(label, 4);
        }
        static void AddPair(TableLayoutPanel form, ref int row, string firstLabel, Control first, string secondLabel, Control second)
        {
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            form.Controls.Add(new Label { Text = firstLabel, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted, Margin = new Padding(0, 0, 8, 0) }, 0, row);
            StyleInput(first); form.Controls.Add(first, 1, row);
            form.Controls.Add(new Label { Text = secondLabel, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted, Margin = new Padding(22, 0, 5, 0) }, 2, row);
            StyleInput(second); form.Controls.Add(second, 3, row++);
        }
        static void StyleInput(Control input)
        {
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right; input.Margin = new Padding(0, 6, 5, 6); input.BackColor = input is CheckBox || input is Label ? Background : Surface; input.ForeColor = Color.FromArgb(228, 239, 253);
            var text = input as TextBox; if (text != null) { text.BorderStyle = BorderStyle.FixedSingle; text.MaxLength = 260; }
        }
        static void AddHint(TableLayoutPanel form, ref int row, string text)
        {
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            var label = new Label { Text = text, Dock = DockStyle.Fill, ForeColor = Muted, Font = new Font(Ui.Chinese, 8), Margin = new Padding(0, 4, 0, 0) };
            form.Controls.Add(label, 0, row++); form.SetColumnSpan(label, 4);
        }
        static void AddChecks(TableLayoutPanel form, ref int row, CheckBox first, CheckBox second)
        {
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 35)); first.AutoSize = second.AutoSize = true; first.Anchor = second.Anchor = AnchorStyles.Left;
            form.Controls.Add(first, 0, row); form.SetColumnSpan(first, 2); form.Controls.Add(second, 2, row++); form.SetColumnSpan(second, 2);
        }
        static void SetupGrid(NativeGrid grid, string[] names)
        {
            grid.Dock = DockStyle.Fill; grid.ReadOnly = true; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.AutoGenerateColumns = false; grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false; grid.BackgroundColor = Surface; grid.BorderStyle = BorderStyle.None; grid.GridColor = Border; grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(21, 34, 54); grid.ColumnHeadersDefaultCellStyle.ForeColor = Muted; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(21, 34, 54); grid.ColumnHeadersHeight = 38;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 0, 0); grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(17, 29, 47);
            grid.DefaultCellStyle.BackColor = Surface; grid.DefaultCellStyle.ForeColor = Color.FromArgb(218, 233, 248); grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(26, 59, 78); grid.DefaultCellStyle.SelectionForeColor = Mint; grid.DefaultCellStyle.Padding = new Padding(6, 2, 2, 2); grid.RowTemplate.Height = 38;
            foreach (string name in names) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, SortMode = DataGridViewColumnSortMode.NotSortable, MinimumWidth = 65 });
        }
        void Execute(Action action)
        {
            if (busy) return; busy = true;
            try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "CyberPearl", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            finally { busy = false; RefreshState(); }
        }
        void StartMining()
        {
            if (string.IsNullOrWhiteSpace(app.ViewConfiguration().Wallet)) { SelectPage(1); wallet.Focus(); settingsResult.Text = "请先填写钱包并保存设置。"; return; }
            Execute(delegate { app.RequestStart(); });
        }
        void LoadSettings(Config c)
        {
            draft = c.Copy(); wallet.Text = c.Wallet; worker.Text = c.Worker; int colon = c.Pool.LastIndexOf(':'); poolHost.Text = c.Pool.Substring(0, colon); poolPort.Value = int.Parse(c.Pool.Substring(colon + 1)); price.Value = (decimal)c.ElectricityPrice; temperature.Value = c.TemperatureLimit; vram.Value = c.VramBudgetMiB;
            autoRestart.Checked = c.AutoRestart; autoStart.Checked = c.AutoStart; trayStart.Checked = c.TrayStart; hostManager.Checked = c.HostManager; managerPort.Value = c.ManagerPort; reportHost.Text = c.ReportHost; reportPort.Value = c.ReportPort; reportKey.Text = c.ReportKey;
            autoDiscover.Checked = c.AutoDiscoverManager; autoJoin.Checked = c.AllowAutoJoin;
            SyncRoles(); LoadFinanceSettings(c);
        }
        void SaveSettings()
        {
            Execute(delegate {
                Config c = app.ViewConfiguration(); c.Wallet = wallet.Text.Trim(); c.Worker = worker.Text.Trim(); c.Pool = poolHost.Text.Trim() + ":" + ((int)poolPort.Value).ToString(CultureInfo.InvariantCulture); c.ElectricityPrice = (double)price.Value; c.TemperatureLimit = (int)temperature.Value; c.VramBudgetMiB = (int)vram.Value; c.AutoRestart = autoRestart.Checked; c.AutoStart = autoStart.Checked; c.TrayStart = trayStart.Checked; c.HostManager = hostManager.Checked; c.ManagerPort = (int)managerPort.Value; c.ReportHost = reportHost.Text.Trim(); c.ReportPort = (int)reportPort.Value; c.ReportKey = reportKey.Text.Trim();
                c.AutoDiscoverManager = autoDiscover.Checked; c.AllowAutoJoin = autoJoin.Checked;
                app.SaveSettings(c); draft = c.Copy(); settingsResult.Text = "设置已保存。";
            });
        }
        internal static string Num(double? value, string unit, string format = "0") { return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) + unit : "—"; }
        static void GridRow(DataGridView grid, int index, object[] values)
        {
            if (grid.Rows.Count <= index) grid.Rows.Add();
            for (int i = 0; i < values.Length; i++) if (!object.Equals(grid.Rows[index].Cells[i].Value, values[i])) grid.Rows[index].Cells[i].Value = values[i];
        }
        void RefreshState()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            try
            {
                int current = tabs.SelectedIndex;
                var s = app.View(current==3 && freezeLog ? -1 : current);
                if(ready && (s.Configuration.Theme!=themeMode || s.Configuration.Accent!=Ui.Colors[Ui.Tone])) { ApplyTheme(s.Configuration.Theme); return; }
                if(current >= 4) RefreshFinance(s.Earnings);
                status.Text = s.OtherMiners > 0 && !s.Running ? "●  外部矿工运行中" : (s.Running ? "●  " : "○  ") + s.Status;
                status.ForeColor = s.OtherMiners > 0 ? Palette.Gold : Mint;
                message.Text = s.OtherMiners > 0 && !s.Running && string.IsNullOrEmpty(s.Fault) ? "已避免重复挖矿，停止外部矿工后可启动 CyberPearl。" : s.Message;
                start.Enabled = s.OtherMiners == 0 && !s.Running && !s.Pending && !busy; stop.Enabled = (s.Running || s.Pending) && !busy; save.Enabled = !s.Running && !s.Pending && !busy;
                networkStatus.Text = s.ManagerActive ? "●  主管理端   /   "+(s.Configuration.AllowAutoJoin ? "自动" : "手动") : s.ReportStatus.StartsWith("上报正常") ? "●   已连接主管理端" : "○   等待主管理端";
                timeLabel.Text=DateTime.Now.ToString("MM / dd      HH:mm")+"     ";
                ticker.Text=status.Text+"      /      "+(s.Running?s.Hashrate:s.Gpus.Length+" GPU");
                uptimeLabel.Text=((int)(s.Uptime/3600)).ToString("00")+TimeSpan.FromSeconds(s.Uptime).ToString(@"\:mm\:ss");
                if(current == 0)
                {
                double? watts = s.Gpus.Any(g => g.Power.HasValue) ? s.Gpus.Sum(g => g.Power) : null;
                double rate = ActivityStore.HashrateTHs(s.Hashrate);
                double? temp = s.Gpus.Select(g => g.Temperature).Max();
                long cutoff = FleetService.Now()-60000; int currentSession = s.History.Length==0 ? 0 : s.History[s.History.Length-1].Session;
                var rates = s.History.Where(p => p.Session==currentSession && p.Time > cutoff && p.Rate.HasValue).Select(p => p.Rate.Value).ToArray();
                hashCard.Set(s.Hashrate, rates.Length>0 && s.Running ? "近 1 分钟均值  " + rates.Average().ToString("0.00") + " TH/s" : "等待算力上报");
                powerCard.Set(Num(watts," W","0.0"), watts>0 && rate>0 ? "能效  " + (rate*1000/watts.Value).ToString("0.0")+" GH/s/W" : "整卡功耗  ·  驱动读数");
                tempCard.Set(Num(temp," °C"), "温度保护  " + s.Configuration.TemperatureLimit + " °C");
                long allShares=(long)s.Accepted+s.Rejected;
                shareCard.Set(s.Accepted.ToString(), "拒绝  " + s.Rejected + (allShares>0 ? "  ·  接受率  " + (100.0*s.Accepted/allShares).ToString("0.0")+"%" : "  ·  等待提交"));
                resources.UpdateCards(s.Gpus, s.Configuration.TemperatureLimit);
                var notes = new List<string>(); if (s.OtherMiners > 0) notes.Add("●  正在监测整卡负载。外部矿工的算力、份额与收益不计入统计。"); if (!s.MinerFound) notes.Add("内核文件缺失，请重启 CyberPearl 修复。"); if (!string.IsNullOrEmpty(s.SensorError)) notes.Add(s.SensorError); if (!string.IsNullOrEmpty(s.Fault)) notes.Add(s.Fault);
                notice.ForeColor = notes.Count > 0 ? Palette.Gold : Mint;
                notice.Text = notes.Count > 0 ? string.Join("  ", notes) : "";
                if(notes.Count==0) notice.Text=s.Running ? "●  "+s.Configuration.Worker+"     "+s.Configuration.Pool : "";
                pageSubtitle.Text=s.Gpus.Length==0 ? "等待显卡数据" : (s.Gpus.Length==1 ? s.Gpus[0].Name : s.Gpus.Length+" 张显卡")+"     /     "+s.Configuration.Worker;
                int gridHeight=showTrend?Ui.Px(s.Gpus.Length<2?77:s.Gpus.Length==2?119:139):0;
                if(monitorLayout.RowStyles[2].Height!=gridHeight) monitorLayout.RowStyles[2].Height=gridHeight;
                cockpit.UpdateData(s,watts,temp,rate,rates.Length==0?(double?)null:rates.Average());
                message.Text=!string.IsNullOrEmpty(s.Fault)?s.Fault:!s.MinerFound?"内核缺失，请重启修复":!string.IsNullOrEmpty(s.SensorError)?s.SensorError:
                    (s.Gpus.Length==1?s.Gpus[0].Name.Replace("NVIDIA GeForce ",""):s.Gpus.Length+" GPU")+"    /    "+s.Configuration.Worker;
                chart.Points = s.History;
                session.Text = "本次运行 " + TimeSpan.FromSeconds(s.Uptime).ToString(@"hh\:mm\:ss") + "     显卡用电约 " + s.Energy.ToString("0.0000") + " 度     电费约 ¥" + s.Cost.ToString("0.0000");
                int row = 0;
                foreach (var g in s.Gpus) { GridRow(gpuGrid, row++, new object[] { g.Name.Replace("NVIDIA GeForce ", ""), Num(g.Utilization, "%"), Num(g.MemoryUtilization, "%"), Num(g.Power, " W", "0.0"), Num(g.Temperature, " °C"), Num(g.Fan, "%"), g.MemoryUsed.HasValue && g.MemoryTotal.HasValue ? (g.MemoryUsed.Value / 1024).ToString("0.00") + " / " + (g.MemoryTotal.Value / 1024).ToString("0.0") + " GB" : "—", Num(g.CoreClock, " MHz") }); gpuGrid.Rows[row - 1].Cells[0].ToolTipText = g.Name + "；功率上限 " + Num(g.PowerLimit," W") + "；" + Driver.ClockState(g.ClockReasons); gpuGrid.Rows[row - 1].Cells[1].ToolTipText = Driver.ClockState(g.ClockReasons); }
                while (gpuGrid.Rows.Count > row) gpuGrid.Rows.RemoveAt(gpuGrid.Rows.Count - 1);
                gpuGrid.ClearSelection();
                bool external = !s.Running && s.OtherMiners > 0;
                memory.Text = "工作集    管理端 " + s.ManagerMemory.ToString("0.0") + " MiB     " + (external ? "外部矿工 " : "挖矿内核 ") + (external ? s.ExternalMemory : s.MinerMemory).ToString("0.0") + " MiB        矿工专用显存    " + Num(external ? s.ExternalVram : s.MinerVram, " MiB", "0.0");
                }
                if(current == 2) RefreshFleet(s);
                if (current == 3 && !freezeLog && s.Logs.Length > 0 && s.Logs[s.Logs.Length - 1].Id != lastLog)
                {
                    lastLog = s.Logs[s.Logs.Length - 1].Id;
                    logs.Text = string.Join(Environment.NewLine, s.Logs.Select(l => l.Time + " [" + l.Level + "] " + l.Text));
                    logs.SelectionStart = logs.TextLength; logs.ScrollToCaret();
                }
            }
            catch (ObjectDisposedException) { }
        }
    }

    internal sealed class PageDeck : Panel
    {
        readonly List<Panel> pages = new List<Panel>(); int selected;
        public int SelectedIndex { get { return selected; } set { selected = value; for (int i = 0; i < pages.Count; i++) pages[i].Visible = i == selected; if (value >= 0 && value < pages.Count) pages[value].BringToFront(); } }
        public void AddPages(IEnumerable<Panel> values) { foreach (var page in values) { page.Dock = DockStyle.Fill; pages.Add(page); Controls.Add(page); } SelectedIndex = 0; }
    }

    internal static class Shapes
    {
        public static GraphicsPath Round(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath(); int d = Math.Max(1, Math.Min(Ui.Px(radius) * 2, Math.Min(bounds.Width, bounds.Height)));
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90); path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90); path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90); path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
    }

    internal class SoftButton : Button
    {
        bool hover;
        public bool Bare,Highlight;
        public SoftButton(){DoubleBuffered=ResizeRedraw=true;FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;}
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            bool strong=Enabled&&(Highlight || BackColor==Ui.Accent || BackColor==Ui.Selection || hover || Focused && ShowFocusCues);
            var fg=Enabled?(strong?Ui.Accent:MainWindow.Muted):Ui.Mix(Ui.Bar,Ui.Accent,0.44);
            g.Clear(!Enabled||Bare?Ui.Bar:strong?Ui.Selection:MainWindow.Surface);
            using(var p=new Pen(strong?Ui.Accent:MainWindow.Border,Math.Max(1,Ui.Scale))) {
                if(!Bare)g.DrawLine(p,0,0,Width,0);
                if(strong && !Bare)g.DrawRectangle(p,0,0,Width-1,Height-1);
                if(strong && Bare) {
                    int x=Width/2;g.DrawLines(p,new[]{new Point(x-Ui.Px(6),Height-1),new Point(x,Height-Ui.Px(5)),new Point(x+Ui.Px(6),Height-1)});
                }
            }
            Palette.Label(g,Text,Font,fg,ClientRectangle,TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class NavButton : SoftButton
    {
        public bool Selected {get{return Highlight;}set{Highlight=value;Invalidate();}}
        public NavButton(int kind){Bare=true;DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e) {
            if(!Selected){base.OnPaint(e);return;}
            var g=e.Graphics;g.Clear(Ui.Bar);
            using(var p=new Pen(Ui.Accent,Ui.Px(2)))g.DrawLine(p,0,0,Width,0);
            using(var b=new LinearGradientBrush(ClientRectangle,Color.FromArgb(40,Ui.Accent),Color.FromArgb(0,Ui.Accent),90f))g.FillRectangle(b,ClientRectangle);
            Palette.Label(g,Text,Font,Ui.Accent,ClientRectangle,TextFormatFlags.HorizontalCenter);
        }
    }

    // 只在切页时绘制一次目标页，临时过渡层仅占内容区，导航和窗口操作始终可用。
    internal sealed class Transition : Control
    {
        readonly Timer tick=new Timer {Interval=15};
        readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
        Bitmap frame;
        int direction;
        public Transition(){
            Visible=false;TabStop=false;DoubleBuffered=true;Enabled=false;
            tick.Tick+=delegate {if(elapsed.ElapsedMilliseconds>=300)End();else Invalidate();};
        }
        internal void EnterPage(Control target,int sign){
            if(!target.Visible || target.Width<=1 || target.Height<=1)return;
            direction=sign;
            Bounds=new Rectangle(Parent.PointToClient(target.PointToScreen(Point.Empty)),target.Size);
            // 超大屏改用纯色遮罩，限制切换时的临时位图。
            if((long)Width*Height<=4000000){
                frame=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try{target.DrawToBitmap(frame,target.ClientRectangle);}
                catch(ArgumentException){End();return;}
                catch(InvalidOperationException){End();return;}
                catch(System.Runtime.InteropServices.ExternalException){End();return;}
            }
            elapsed.Restart();BringToFront();Visible=true;tick.Start();
        }
        internal void End(){tick.Stop();elapsed.Reset();Visible=false;if(Region!=null){var r=Region;Region=null;r.Dispose();}if(frame!=null){frame.Dispose();frame=null;}}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Ui.Bar);
            double t=Math.Min(1,elapsed.Elapsed.TotalMilliseconds/300);double left=Math.Pow(1-t,3);
            if(frame!=null){
                g.DrawImageUnscaled(frame,(int)(Ui.Px(43)*direction*left),0);
                using(var b=new SolidBrush(Color.FromArgb((int)(205*left),Ui.Bar)))g.FillRectangle(b,ClientRectangle);
            } else {
                int w=(int)(Width*left);
                using(var region=new Region(new Rectangle(direction>0?Width-w:0,0,w,Height))) {var old=Region;Region=region.Clone();if(old!=null)old.Dispose();}
            }
        }
        protected override void Dispose(bool disposing){if(disposing){End();tick.Dispose();}base.Dispose(disposing);}
    }

    internal sealed class CaptionButton : Button
    {
        readonly int kind; bool hover; public bool Restored;
        public CaptionButton(int glyph) { kind = glyph; Size = new Size(46, 41); Margin = Padding.Empty; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; TabStop = false; DoubleBuffered = true; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(hover ? (kind == 2 ? Ui.Selection : Ui.Hover) : Ui.Bar);
            float x = Width / 2F, y = Height / 2F, s = Math.Max(1, Height / 39F);
            using (var p = new Pen(hover ? Ui.Ink : MainWindow.Muted, s))
            {
                if (kind == 0) e.Graphics.DrawLine(p, x - 5 * s, y, x + 5 * s, y);
                else if (kind == 1) { if (Restored) e.Graphics.DrawRectangle(p, x - 3 * s, y - 6 * s, 9 * s, 9 * s); e.Graphics.DrawRectangle(p, x - 5 * s, y - 4 * s, 9 * s, 9 * s); }
                else { e.Graphics.DrawLine(p, x - 5 * s, y - 5 * s, x + 5 * s, y + 5 * s); e.Graphics.DrawLine(p, x + 5 * s, y - 5 * s, x - 5 * s, y + 5 * s); }
            }
        }
    }

    internal sealed class NativeGrid : DataGridView { public NativeGrid() { DoubleBuffered = true; } }

}
