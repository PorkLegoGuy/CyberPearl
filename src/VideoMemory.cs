using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PearlLite
{
    // 驱动在 Windows 桌面模式下经常不返回进程显存，改读系统的专用显存计数器。
    public sealed class VideoMemory : IDisposable
    {
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)] static extern uint PdhOpenQuery(string source, UIntPtr context, out IntPtr handle);
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, UIntPtr context, out IntPtr handle);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        IntPtr query, counter, buffer;
        uint capacity;
        bool unavailable;
        public double? ReadMiB(IEnumerable<int> ids)
        {
            lock(this)
            {
                if(unavailable) return null;
                try
                {
                    if(query==IntPtr.Zero && (PdhOpenQuery(null,UIntPtr.Zero,out query)!=0 || PdhAddEnglishCounter(query,@"\GPU Process Memory(*)\Dedicated Usage",UIntPtr.Zero,out counter)!=0)) { Dispose(); return null; }
                    if(PdhCollectQueryData(query)!=0) return null;
                    uint count, size=capacity;
                    uint result=PdhGetFormattedCounterArray(counter,0x400,ref size,out count,buffer);
                    if(result==0x800007d2 && size>0 && size<4194304)
                    {
                        capacity=size+1024;
                        if(buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                        buffer=IntPtr.Zero; buffer=Marshal.AllocHGlobal((int)capacity); size=capacity;
                        result=PdhGetFormattedCounterArray(counter,0x400,ref size,out count,buffer);
                    }
                    if(result!=0 || count>capacity/24) return null;
                    var targets=new HashSet<int>(ids); long sum=0; bool found=false;
                    // 仅构建 x64，单条记录由指针、状态和 64 位读数组成。
                    for(int i=0;i<count;i++)
                    {
                        IntPtr entry=IntPtr.Add(buffer,24*i);
                        if((uint)Marshal.ReadInt32(entry,8)>1) continue;
                        string name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry)); int id;
                        if(name==null || !name.StartsWith("pid_",StringComparison.OrdinalIgnoreCase)) continue;
                        int end=name.IndexOf('_',4);
                        if(end<=4 || !int.TryParse(name.Substring(4,end-4),out id) || !targets.Contains(id)) continue;
                        sum+=Marshal.ReadInt64(entry,16); found=true;
                    }
                    return found ? (double?)(sum/1048576.0) : null;
                }
                catch (DllNotFoundException) { unavailable=true; return null; }
                catch (EntryPointNotFoundException) { unavailable=true; return null; }
            }
        }
        public void Dispose() { lock(this) { unavailable=true; if(query!=IntPtr.Zero) PdhCloseQuery(query); query=IntPtr.Zero; if(buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer); buffer=IntPtr.Zero; } }
    }
}
