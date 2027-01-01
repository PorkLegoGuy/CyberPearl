using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PearlLite
{
    // 优先从系统驱动取样，避免每三秒创建一次命令行进程。
    internal sealed class Driver : IDisposable
    {
        const string Lib="nvml.dll";
        [StructLayout(LayoutKind.Sequential)] struct Rates { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] struct Usage { public ulong Total, Free, Used; }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlInit_v2();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlShutdown();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint size);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint mw);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint mw);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetTemperature(IntPtr device, int kind, out uint temp);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Rates rates);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Usage memory);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint speed);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetClockInfo(IntPtr device, int kind, out uint mhz);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetCurrentClocksEventReasons(IntPtr device, out ulong reasons);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport(Lib)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);
        bool ready, disposed, oldReasons, noReasons;
        ulong? ReadReasons(IntPtr device) {
            if(noReasons)return null;
            ulong bits;
            if(!oldReasons)try {
                if(nvmlDeviceGetCurrentClocksEventReasons(device,out bits)==0)return bits;
            }catch(EntryPointNotFoundException){oldReasons=true;}
            try {return nvmlDeviceGetCurrentClocksThrottleReasons(device,out bits)==0?(ulong?)bits:null;}
            catch(EntryPointNotFoundException){noReasons=true;return null;}
        }
        internal static string ClockState(ulong? value) {
            if(!value.HasValue)return "限速状态不可用";
            ulong bits=value.Value;
            var reasons=new List<string>();
            if((bits&4)!=0)reasons.Add("功耗限制");
            if((bits&0x60)!=0)reasons.Add("温度限制");
            if((bits&0x80)!=0)reasons.Add("外部供电限制");
            if((bits&8)!=0 && (bits&0xe0)==0)reasons.Add("硬件减速");
            if((bits&0x10)!=0)reasons.Add("同步频率限制");
            if((bits&0x100)!=0)reasons.Add("显示时钟限制");
            if((bits&~0x1ffUL)!=0)reasons.Add("其他驱动限制");
            return reasons.Count==0?"未触发限速":string.Join(" / ",reasons);
        }
        DateTime nextAttempt;
        public bool TryRead(List<Gpu> result)
        {
            lock(this)
            {
                if(disposed || DateTime.UtcNow<nextAttempt) return false;
                try
                {
                    if(!ready && !(ready=nvmlInit_v2()==0)) return false;
                    uint count;
                    if(nvmlDeviceGetCount_v2(out count)!=0 || count==0 || count>64) return false;
                    for(uint i=0;i<count;i++)
                    {
                        IntPtr device; var name=new StringBuilder(128);
                        if(nvmlDeviceGetHandleByIndex_v2(i,out device)!=0 || nvmlDeviceGetName(device,name,128)!=0) return false;
                        var card=new Gpu { Index=(int)i, Name=name.ToString() };
                        uint value; Rates rates; Usage mem;
                        if(nvmlDeviceGetTemperature(device,0,out value)!=0 || value>150) return false;
                        card.Temperature=value;
                        if(nvmlDeviceGetPowerUsage(device,out value)==0) card.Power=value/1000.0;
                        if(nvmlDeviceGetEnforcedPowerLimit(device,out value)==0) card.PowerLimit=value/1000.0;
                        if(nvmlDeviceGetUtilizationRates(device,out rates)==0) { card.Utilization=rates.Gpu; card.MemoryUtilization=rates.Memory; }
                        if(nvmlDeviceGetMemoryInfo(device,out mem)==0) { card.MemoryTotal=mem.Total/1048576.0; card.MemoryUsed=mem.Used/1048576.0; }
                        if(nvmlDeviceGetFanSpeed(device,out value)==0 && value<=100) card.Fan=value;
                        if(nvmlDeviceGetClockInfo(device,0,out value)==0) card.CoreClock=value;
                        card.ClockReasons=ReadReasons(device);
                        result.Add(card);
                    }
                    return true;
                }
                catch (DllNotFoundException) { nextAttempt=DateTime.UtcNow.AddMinutes(5); }
                catch (EntryPointNotFoundException) { nextAttempt=DateTime.UtcNow.AddMinutes(5); }
                catch (BadImageFormatException) { nextAttempt=DateTime.UtcNow.AddMinutes(5); }
                return false;
            }
        }
        public void Dispose() { lock(this) { disposed=true; if(ready) nvmlShutdown(); ready=false; } }
    }
}
