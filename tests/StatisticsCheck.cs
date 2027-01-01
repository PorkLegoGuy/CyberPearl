using System;
using System.Linq;
using System.IO;
using PearlLite;

internal class StatisticsCheck
{
    static int checks;
    static void Verify(bool ok,string message) { if(!ok) throw new Exception(message);checks++; }
    static bool Eq(double? a,double b){return a.HasValue && Math.Abs(a.Value-b)<0.000000001;}
    static NodeReport Node(long time,int accepted=4,string session="a",bool running=true)
    {
        return new NodeReport {Id="worker", Worker="测试机", Running=running, Hashrate="60.00 TH/s", Power=200, Accepted=accepted, Rejected=2, ReceivedAt=time, MinerSession=session};
    }
    static void Main(string[] args)
    {
        string folder=args[0];Directory.CreateDirectory(folder);
        var store=new ActivityStore(folder,"local");
        var config=new Config{CoinsPerTHDay=0.2,EstimatePoolFee=1,CoinPriceCny=2,ElectricityPrice=0.6};
        long t=new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds();
        var a=Node(t-5000);var b=Node(t+5000,7);
        Verify(Eq(ActivityStore.HashrateTHs("60000 GH/s"),60)&&Eq(ActivityStore.HashrateTHs("0.06 PH/s"),60)&&Eq(ActivityStore.HashrateTHs("—"),0),"算力单位");
        store.Sample(new[]{a},t-5000,config);store.Sample(new[]{b},t+5000,config);
        var v=store.View(new[]{b},t+5000,config);
        Verify(Eq(v.DailyCoins,11.88)&&Eq(v.DailyRevenue,23.76)&&Eq(v.DailyPowerCost,2.88)&&Eq(v.DailyNet,20.88),"费率、币价、电费及净收入");
        var summary=store.View(new[]{b,Node(t-30000),Node(t+5000,0,"c",false)},t+5000,config,true);
        Verify(Eq(summary.DailyNet,20.88)&&Eq(summary.CurrentTHs,60)&&summary.Days==null&&summary.Events==null&&summary.Receipts==null,"概览只汇总正在运行的在线矿机，不加载历史列表");
        Verify(v.Days.Length==2&&v.Days.All(d=>Eq(d.MiningSeconds,5)),"跨午夜分日");
        Verify(Eq(v.Days.Sum(d=>d.EstimatedCoins),11.88*10/86400)&&Eq(v.Days.Sum(d=>d.EnergyKwh),2000.0/3600000),"时长积分");
        Verify(v.Days.Sum(d=>d.Accepted)==3&&v.Days.Sum(d=>d.Rejected)==0,"只记新增份额");
        Verify(store.DrainNotifications().Single().Kind=="上线","首次上线提醒");
        var preview=config.Copy();preview.PreviewTHs=100;
        var trial=store.View(new[]{b},t+5000,preview);
        Verify(Eq(trial.DailyCoins,19.8)&&!trial.DailyNet.HasValue,"试算不套用实时功耗");
        store.Sample(new[]{Node(t+10000,8)},t+10000,preview);
        Verify(Eq(store.View(new[]{b},t+10000,preview).Days.Sum(d=>d.EstimatedCoins),11.88*15/86400),"试算不写入历史");
        Verify(!store.View(new[]{b},t+5000,new Config()).DailyCoins.HasValue,"未配置基准不估算");
        var blind=Node(t+10000);blind.Power=null;
        Verify(!store.View(new[]{blind},t+10000,config).DailyNet.HasValue,"缺功耗时不显示净收益");
        store.Sample(new[]{Node(t+26000,8)},t+26000,config);
        store.Sample(new[]{Node(t+27000,2,"b")},t+27000,config);
        store.Sample(new[]{Node(t+30000,2,"b",false)},t+30000,config);
        store.Sample(new[]{Node(t+34000,2,"b",false)},t+34000,config);
        v=store.View(new[]{Node(t+34000,2,"b",false)},t+34000,config);
        Verify(Eq(v.Days.Sum(d=>d.MiningSeconds),15)&&!v.DailyCoins.HasValue,"间断、换会话、外部矿工不计时");
        Verify(v.Days.Sum(d=>d.Accepted)==6,"重启后按新会话记份额");
        var empty=new NodeReport[0];store.Sample(empty,t+58999,config);
        Verify(store.DrainNotifications().Length==0,"离线阈值之前不提醒");
        store.Sample(empty,t+59000,config);store.Sample(empty,t+60000,config);
        Verify(store.DrainNotifications().Single().Kind=="离线","到达阈值只提醒一次");
        var live=Node(t+61000);store.Sample(new[]{live},t+61000,config);store.Sample(new[]{live},t+63000,config);
        Verify(store.DrainNotifications().Single().Kind=="上线","恢复只通知一次");
        store.Sample(new[]{Node(t+87000)},t+87000,config);
        Verify(string.Join(",",store.DrainNotifications().Select(i=>i.Kind))=="离线,上线","轮询间断后完整记录离线和恢复");
        string day=DateTime.Today.ToString("yyyy-MM-dd");store.SetReceipt(day,2);store.SetReceipt(day,3);
        bool caught=false;try{store.SetReceipt(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"),10);}catch(ArgumentException){caught=true;}
        Verify(caught,"拒绝未来实收");store.Flush();
        var again=new ActivityStore(folder,"local");again.Seed(new[]{live},t+61000);again.Sample(new[]{live},t+62000,config);
        var saved=again.View(empty,t+62000,config);
        Verify(Eq(saved.Receipts.Single().Coins,3)&&saved.Events.Length==5&&saved.Days.Length==2,"重启保留统计和覆盖后的实收");
        Verify(again.DrainNotifications().Length==0,"管理端重启不重复提醒");
        Console.WriteLine("收益和矿工事件检查通过，共 "+checks+" 项。");
    }
}
