using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PearlLite
{
    internal sealed class MachinePanel : DrawingPanel
    {
        public NodeReport Target;
        public string Access="", Feedback="";
        public MachinePanel() { DoubleBuffered=ResizeRedraw=true; AccessibleName="已选矿机详情"; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;Palette.Panel(g,this);var n=Target;
            if(Height<D(65))return;
            int pad=D(15),h=(Height-D(12))/6;
            bool online=n!=null && n.Online(FleetService.Now());
            var strong=Face("Microsoft YaHei UI",9,FontStyle.Bold);
            var small=Face("Microsoft YaHei UI",8.5f);
            Palette.Label(g,n==null ? "等待矿机接入" : n.Worker,strong,Ui.Ink,new Rectangle(pad,D(6),Width-2*pad-D(103),h));
            Palette.Label(g,Access,small,online ? MainWindow.Mint : Ui.Alert,new Rectangle(Width-pad-D(105),D(6),D(105),h),TextFormatFlags.Right);
            if(n==null)return;
            var up=TimeSpan.FromSeconds(n.Uptime);
            string time=((long)up.TotalHours).ToString("00")+up.ToString(@"\:mm\:ss");
            string[] lines={n.Name+"  /  "+n.Ip,
                string.IsNullOrEmpty(n.Pool)?"矿池  —":n.Pool,
                online ? "运行  "+time+"   ·   "+MainWindow.Num(n.Energy," 度","0.000")+"   ¥"+MainWindow.Num(n.Cost,"","0.00") : "最后上报  "+DateTimeOffset.FromUnixTimeMilliseconds(n.ReceivedAt).LocalDateTime.ToString("MM-dd HH:mm:ss"),
                online ? "内核  "+MainWindow.Num(n.MinerMemory," MiB")+"   ·   专用显存  "+MainWindow.Num(n.MinerVram," MiB") : "",
                Feedback};
            for(int i=0;i<lines.Length;i++)Palette.Label(g,lines[i],small,i==4 ? (online && n.Fault.Length==0?Palette.Blue:Ui.Alert):MainWindow.Muted,new Rectangle(pad,D(6)+(i+1)*h,Width-2*pad,h));
        }
    }

    internal sealed partial class MainWindow
    {
        readonly MetricCard totalHash=new MetricCard("总算力",0), totalPower=new MetricCard("总功耗",1),
            totalOnline=new MetricCard("在线矿机",4), totalShares=new MetricCard("接受份额",3);
        readonly PowerChart fleetChart=new PowerChart { Dock=DockStyle.Fill, Margin=new Padding(0,0,12,0), Name="FleetChart" };
        readonly MachinePanel machine=new MachinePanel { Dock=DockStyle.Fill, Margin=Padding.Empty };
        readonly Button machineStart=ActionButton("启动所选",true), machinePause=ActionButton("暂停所选",false),
            expandFleet=ActionButton("展开列表",false),
            authorize=ActionButton("授权启停",false), connect=ActionButton("复制上报密钥",false),
            moreGpu=ActionButton("更多指标",false);
        readonly Label selectedTitle=new Label { Dock=DockStyle.Fill, ForeColor=Muted, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true };
        readonly Label cardTitle=new Label { Dock=DockStyle.Fill, ForeColor=Muted, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true };
        readonly FleetTrack track=new FleetTrack();
        readonly Button fleetSwitch=ActionButton("逐卡详情   ›",false);
        UiSnapshot fleetView;
        bool renderingFleet, extraGpu, expanded, fleetDetail;
        string selectedId="", hint="";
        DateTime hintUntil;

        void SyncRoles()
        {
            reportHost.Enabled=reportPort.Enabled=reportKey.Enabled=autoDiscover.Enabled=!hostManager.Checked;
            autoJoin.Enabled=managerPort.Enabled=hostManager.Checked;
        }
        void BuildFleetPage(Panel page)
        {
            var body=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=6, Padding=new Padding(26,4,26,1), Margin=Padding.Empty };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,104));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,46));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,29));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,25));
            var metrics=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=4, RowCount=1, Margin=new Padding(0,0,0,9) };
            for(int i=0;i<4;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            metrics.Controls.Add(totalHash,0,0);metrics.Controls.Add(totalPower,1,0);metrics.Controls.Add(totalOnline,2,0);metrics.Controls.Add(totalShares,3,0);
            totalShares.Margin=Padding.Empty;
            totalHash.Click+=delegate { fleetChart.SelectMetric(3); };
            totalPower.Click+=delegate { fleetChart.SelectMetric(0); };
            totalOnline.Click+=delegate { fleetGrid.Focus(); };
            totalShares.Click+=delegate { SelectPage(4); };
            fleetChart.SelectMetric(3);
            var plots=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, RowCount=1, Margin=Padding.Empty };
            plots.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); plots.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,315));
            plots.Controls.Add(fleetChart,0,0); plots.Controls.Add(machine,1,0);
            expandFleet.Name="ExpandFleet";
            expandFleet.Click+=delegate {
                expanded=!expanded; plots.Visible=!expanded;
                body.RowStyles[1].Height=expanded?0:46;
                body.RowStyles[3].Height=expanded?61:29;
                body.RowStyles[5].Height=expanded?39:25;
                expandFleet.Text=expanded?"显示曲线":"展开列表";
            };
            var row=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
            var actions=new FlowLayoutPanel { Dock=DockStyle.Right, Width=120, Padding=new Padding(0,7,0,0), WrapContents=false };
            machineStart.Enabled=machinePause.Enabled=false;
            machineStart.Name="FleetStart";machinePause.Name="FleetPause";authorize.Name="AuthorizeManager";connect.Name="FleetConnection";
            foreach(var b in new[]{expandFleet,authorize,connect}) { b.Height=34; actions.Controls.Add(b); }
            connect.Width=119;connect.Margin=Padding.Empty;
            row.Controls.Add(selectedTitle);row.Controls.Add(actions);
            machineStart.Click+=delegate { Operate(true); };machinePause.Click+=delegate { Operate(false); };
            connect.Click+=delegate { Execute(delegate {
                if(!fleetView.ManagerActive) { app.RequestDiscovery(); return; }
                Clipboard.SetText(fleetView.Configuration.HostedKey);
                hint="已复制手动上报密钥";hintUntil=DateTime.UtcNow.AddSeconds(5);
            }); };
            authorize.Click+=delegate { Execute(PairMachine); };
            SetupGrid(fleetGrid,new[]{"矿工名","工况","算力","负载","功耗","温度","接受 / 拒绝","上报时间"});
            fleetGrid.RowTemplate.Height=34; fleetGrid.ColumnHeadersHeight=32;
            fleetGrid.Name="FleetGrid";fleetGrid.Margin=Padding.Empty;
            fleetGrid.Columns[0].FillWeight=148;fleetGrid.Columns[1].FillWeight=135;fleetGrid.Columns[2].FillWeight=134;
            fleetGrid.Columns[6].FillWeight=116;fleetGrid.Columns[7].FillWeight=115;
            fleetGrid.SelectionChanged+=delegate {
                if(renderingFleet || fleetView==null || fleetGrid.SelectedRows.Count==0)return;
                selectedId=fleetGrid.SelectedRows[0].Tag as string ?? "";
                hintUntil=DateTime.MinValue;RenderSelected();
            };
            var gpuHeader=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty, Padding=new Padding(0,4,0,4) };
            moreGpu.Dock=DockStyle.Right; moreGpu.Width=99; moreGpu.Name="MoreGpuDetails";
            moreGpu.Click+=delegate { extraGpu=!extraGpu;RenderSelected(); };
            gpuHeader.Controls.Add(cardTitle);gpuHeader.Controls.Add(moreGpu);
            SetupGrid(remoteGpuGrid,mainColumns);remoteGpuGrid.Name="FleetGpuGrid";remoteGpuGrid.Margin=Padding.Empty;
            remoteGpuGrid.RowTemplate.Height=34; remoteGpuGrid.ColumnHeadersHeight=32;
            remoteGpuGrid.Columns[0].FillWeight=215;remoteGpuGrid.Columns[1].FillWeight=130;remoteGpuGrid.Columns[2].FillWeight=126;remoteGpuGrid.Columns[6].FillWeight=170;
            body.Controls.Add(metrics,0,0);body.Controls.Add(plots,0,1);body.Controls.Add(row,0,2);body.Controls.Add(fleetGrid,0,3);body.Controls.Add(gpuHeader,0,4);body.Controls.Add(remoteGpuGrid,0,5);
            var wrapper=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,Padding=Padding.Empty};
            wrapper.RowStyles.Add(new RowStyle(SizeType.Percent,100));wrapper.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
            var panels=new Panel {Dock=DockStyle.Fill, Margin=Padding.Empty};
            var lower=new Panel {Dock=DockStyle.Fill, Margin=Padding.Empty,Padding=new Padding(22,5,22,3)};
            var rail=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(13,0,13,0)};
            rail.Controls.Add(track);panels.Controls.Add(rail);panels.Controls.Add(body);
            body.Visible=false;
            var tools=new FlowLayoutPanel{Dock=DockStyle.Right,WrapContents=false,Width=375};
            var modeInfo=new Label {Dock=DockStyle.Fill,ForeColor=Muted,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
            selectedTitle.TextChanged+=delegate {modeInfo.Text=selectedTitle.Text;};
            tools.Controls.AddRange(new Control[]{authorize,connect,fleetSwitch});
            fleetSwitch.Height=34;fleetSwitch.Width=121;
            lower.Controls.Add(modeInfo);lower.Controls.Add(tools);
            wrapper.Controls.Add(panels,0,0);wrapper.Controls.Add(lower,0,1);page.Controls.Add(wrapper);
            track.ShowEarnings+=delegate {SelectPage(4);};
            track.SelectNode+=delegate(string id) {
                if(fleetView==null)return;
                var r=fleetGrid.Rows.Cast<DataGridViewRow>().FirstOrDefault(v=>v.Tag as string==id);
                if(r==null)return;
                selectedId=id;fleetGrid.CurrentCell=r.Cells[0];r.Selected=true;hintUntil=DateTime.MinValue;RenderSelected();
            };
            Action toggle=delegate {
                fleetDetail=!fleetDetail;
                ChangePanel(delegate {
                    primarySection.Text=fleetDetail?"逐卡详情":"设备概览";
                    rail.Visible=!fleetDetail;body.Visible=fleetDetail;fleetSwitch.Text=fleetDetail?"‹   返回仪表":"逐卡详情   ›";
                    if(fleetDetail)body.BringToFront();else rail.BringToFront();
                    RefreshState();
                },fleetDetail?1:-1);
            };
            fleetSwitch.Click+=delegate {toggle();};track.Drill+=toggle;
        }

        void PairMachine()
        {
            if(fleetView.Trusted.Length>0) { app.Pair(""); return; }
            string pin=fleetView.Offered;
            if(pin.Length==0)return;
            string question="请核对主管理端「多机管理」顶部的识别码：\n\n"+ManagerIdentity.Code(pin)+"\n\n一致时才允许它启动或暂停本机的 CyberPearl。仅使用本机保存的设置，可随时撤销。";
            if(MessageBox.Show(this,question,"授权管理端",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)app.Pair(pin);
        }
        void Operate(bool run)
        {
            var n=machine.Target;
            if(n==null || n.Id!=selectedId)return;
            Execute(delegate { app.ControlMiner(n,run); });
        }
        void RefreshFleet(UiSnapshot s)
        {
            long now=FleetService.Now();
            var nodes=s.Nodes; var online=nodes.Where(n=>n.Online(now)).ToArray();
            var active=online.Where(n=>n.Running).ToArray();
            var totals=NodeReport.Aggregate(online,now);
            if(fleetView==null || s.ManagerActive!=fleetView.ManagerActive)fleetChart.ResetSeries();
            fleetView=s;
            string address=s.Addresses.FirstOrDefault() ?? ("端口 "+s.Configuration.ManagerPort);
            pageSubtitle.Text=s.ManagerActive ? "主管理端    "+address+"     ·     识别码    "+ManagerIdentity.Code(s.ManagerFingerprint) : s.ReportStatus;
            if(s.ManagerActive && s.ReportStatus.Contains("占用"))pageSubtitle.Text=s.ReportStatus;
            status.Text=s.ManagerActive ? "●  主管理端在线" : s.ReportStatus.StartsWith("上报正常") ? "●  已连接主管理端" : "○  客户端";
            status.ForeColor=s.ManagerActive || s.ReportStatus.StartsWith("上报正常") ? Mint : Muted;
            ticker.Text="在线   "+online.Length+" / "+nodes.Length+"      ·      总算力   "+Num(totals.Rate," TH/s","0.00")+"      ·      挖矿中   "+active.Length;
            totalHash.Set(Num(totals.Rate," TH/s","0.00"),"挖矿中  "+active.Length+" 台    ·    显卡  "+online.Sum(n=>n.GpuCount)+" 张");
            totalPower.Set(Num(totals.Power," W","0.0"),"平均负载  "+Num(totals.Load,"%")+"    ·    最高  "+Num(totals.Temperature," °C"));
            totalOnline.Set(online.Length+" / "+nodes.Length,"离线  "+(nodes.Length-online.Length)+" 台    ·    待机  "+online.Count(n=>!n.Running && n.OtherMiners==0 && !n.Restarting)+" 台");
            long accepted=online.Sum(n=>(long)n.Accepted),rejected=online.Sum(n=>(long)n.Rejected);
            totalShares.Set(accepted.ToString(),"拒绝  "+rejected+(accepted+rejected==0?"":"    ·    接受率  "+(100.0*accepted/(accepted+rejected)).ToString("0.0")+"%"));
            fleetChart.Points=s.FleetHistory;
            renderingFleet=true;
            try {
                int row=0,selected=-1;
                foreach(var n in nodes) {
                    bool live=n.Online(now);
                    GridRow(fleetGrid,row,new object[]{n.Worker+(n.Id==s.Configuration.NodeId ? "  ·  本机" : ""),live?n.Status:"离线",
                        live && n.Running?n.Hashrate:"—",live?Num(n.Load(),"%"):"—",live?Num(n.Power," W","0.0"):"—",live?Num(n.Temperature," °C"):"—",
                        n.Accepted+" / "+n.Rejected,DateTimeOffset.FromUnixTimeMilliseconds(n.ReceivedAt).LocalDateTime.ToString("HH:mm:ss")});
                    var r=fleetGrid.Rows[row];r.Tag=n.Id;
                    r.DefaultCellStyle.ForeColor=live ? ForeColor : Muted;
                    r.Cells[0].ToolTipText=n.Name+"  /  "+n.Ip;
                    r.Cells[1].Style.ForeColor=!live || n.Fault.Length>0?Ui.Alert:n.Running?Mint:Palette.Gold;
                    r.Cells[1].ToolTipText=live ? (n.Fault.Length>0?n.Fault:n.Message) : "未收到心跳";
                    r.Cells[2].Style.ForeColor=live?Palette.Blue:Muted;
                    if(n.Id==selectedId)selected=row;
                    row++;
                }
                while(fleetGrid.Rows.Count>row)fleetGrid.Rows.RemoveAt(fleetGrid.Rows.Count-1);
                if(selected<0 && row>0) { selected=Array.FindIndex(nodes,n=>n.Id!=s.Configuration.NodeId && n.Online(now)); if(selected<0)selected=0; selectedId=nodes[selected].Id; }
                if(selected>=0 && !fleetGrid.Rows[selected].Selected) {
                    fleetGrid.CurrentCell=fleetGrid.Rows[selected].Cells[0];fleetGrid.Rows[selected].Selected=true;
                }
            } finally { renderingFleet=false; }
            RenderSelected();
        }
        static readonly string[] mainColumns={"显卡","工况","算力","负载","功耗","温度","整卡显存","风扇"};
        static readonly string[] extraColumns={"显卡","核心频率","显存负载","功率上限","接受","拒绝","显存总量","卡号"};
        void RenderSelected()
        {
            var s=fleetView;if(s==null)return;
            var n=s.Nodes.FirstOrDefault(item=>item.Id==selectedId);
            bool local=n!=null && n.Id==s.Configuration.NodeId;
            bool online=n!=null && n.Online(FleetService.Now());
            bool authorized=local || (s.ManagerActive && n!=null && n.TrustedManager==s.ManagerFingerprint && ManagerIdentity.ValidId(n.ControlSession));
            bool pending=false;
            string result=n==null || local?"":app.OperationText(n.Id,out pending);
            machine.Target=n;
            machine.Access=!online ? "离线" : local ? "本机" : authorized ? "已授权" : "仅监控";
            machine.Feedback=!online ? "实时数据已暂停" : result.Length>0 ? result : n.Fault.Length>0 ? n.Fault :
                !authorized ? "在该机的多机管理页授权启停" : !n.Running && !n.Ready && n.OtherMiners==0 ? "请检查本机钱包或显卡状态" :
                "管理端  "+Num(n.ManagerMemory," MiB")+"   ·   温度保护  "+(n.TemperatureLimit==0?"—":n.TemperatureLimit+" °C");
            machine.Invalidate();
            authorize.Visible=!s.ManagerActive;
            machineStart.Enabled=online && authorized && !pending && n.Ready && n.OtherMiners==0 && !n.Running && !n.Restarting;
            machinePause.Enabled=online && authorized && !pending && (n.Running || n.Restarting);
            connect.Text=s.ManagerActive?"复制上报密钥":"重新发现";
            authorize.Text=s.Trusted.Length>0?"撤销授权":"授权启停";
            authorize.Enabled=s.Trusted.Length>0 || s.Offered.Length>0;
            authorize.Parent.Width=Ui.Px(s.ManagerActive ? 248 : 365);
            track.Sync(s,n,machine.Access);
            selectedTitle.Text=s.ManagerActive ? (hintUntil>DateTime.UtcNow ? hint : n==null ? "等待矿机接入" : "矿机列表     /     "+n.Name+"     ·     "+n.Ip+(n.Fault.Length==0?"":"   ·   "+n.Fault)) :
                s.Trusted.Length>0 ? (s.Offered==s.Trusted ? "已授权   " : "授权目标未连接   ")+ManagerIdentity.Code(s.Trusted) :
                s.Offered.Length==0 ? "仅监控   ·   等待可授权的主管理端" : "仅监控   ·   管理端识别码    "+ManagerIdentity.Code(s.Offered);
            message.Text=n==null ? "" : "已选  "+n.Worker+"   ·   "+machine.Access+"   /   "+(online ? n.Status : "离线")+
                (result.Length>0?"   ·   "+result:!authorized && online ? "   ·   需在该机授权启停" : "");
            if(!s.ManagerActive && s.Trusted.Length>0 && s.Offered.Length>0 && s.Offered!=s.Trusted) message.Text="管理端识别码不符，仅允许监控。";
            var cards=n==null?new Gpu[0]:n.Gpus;
            cardTitle.Text=n==null ? "显卡详情" : n.Worker+"    /    "+cards.Length+" 张显卡    ·    "+(online ? n.Status : "离线")+"    ·    "+(online?Num(n.Power," W","0.0"):"—")+"    ·    "+(online && n.Running?n.Hashrate:"—");
            moreGpu.Text=extraGpu?"实时指标":"更多指标";
            var columns=extraGpu?extraColumns:mainColumns;
            for(int i=0;i<columns.Length;i++)if(remoteGpuGrid.Columns[i].HeaderText!=columns[i])remoteGpuGrid.Columns[i].HeaderText=columns[i];
            int row=0;
            foreach(var g in cards) {
                string name="#"+g.Index+"  "+g.Name.Replace("NVIDIA GeForce ","");
                var values=!online ? new object[]{name,"—","—","—","—","—","—","—"} : extraGpu ?
                    new object[]{name,Num(g.CoreClock," MHz"),Num(g.MemoryUtilization,"%"),Num(g.PowerLimit," W"),g.Accepted,g.Rejected,Num(g.MemoryTotal/1024," GB","0.0"),g.Index} :
                    new object[]{name,n.OtherMiners>0&&!n.Running ? "外部矿工" : g.MiningStatus,n.Running?g.Hashrate:"—",Num(g.Utilization,"%"),Num(g.Power," W","0.0"),Num(g.Temperature," °C"),
                        g.MemoryUsed.HasValue && g.MemoryTotal.HasValue ? Num(g.MemoryUsed/1024,"","0.00")+" / "+Num(g.MemoryTotal/1024," GB","0.#"):"—",Num(g.Fan,"%")};
                GridRow(remoteGpuGrid,row,values);
                var r=remoteGpuGrid.Rows[row++];r.Cells[0].ToolTipText="GPU "+g.Index+"  "+g.Name;
                r.Cells[2].Style.ForeColor=online ? Mint : Muted;
                r.Cells[1].ToolTipText=online ? machine.Feedback : "离线";
            }
            while(remoteGpuGrid.Rows.Count>row)remoteGpuGrid.Rows.RemoveAt(remoteGpuGrid.Rows.Count-1);
            remoteGpuGrid.ClearSelection();
        }
    }
}
