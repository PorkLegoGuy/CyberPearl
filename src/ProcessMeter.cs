using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PearlLite
{
    // 只需要可执行文件名、进程号和工作集，避免为每个系统进程构建托管线程列表。
    internal static class ProcessMeter
    {
        static readonly HashSet<string> miners = new HashSet<string>(new[] { "SRBMiner-MULTI.exe", "pf-miner.exe", "tominer.exe", "lolMiner.exe", "rigel.exe", "t-rex.exe", "bzminer.exe", "gminer.exe" }, StringComparer.OrdinalIgnoreCase);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Entry
        {
            public uint Size, Usage, Id;
            public UIntPtr Heap;
            public uint Module, Threads, Parent;
            public int Priority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string File;
        }
        [StructLayout(LayoutKind.Sequential)] struct Memory
        {
            public uint Size, Faults;
            public UIntPtr Peak, Working, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile;
        }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32First(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool Process32Next(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr handle, out Memory info, uint size);
        public static double WorkingMiB(int pid)
        {
            IntPtr handle = pid==0 ? GetCurrentProcess() : OpenProcess(0x1000,false,pid);
            if(handle==IntPtr.Zero) return 0;
            try { Memory info; return K32GetProcessMemoryInfo(handle,out info,(uint)Marshal.SizeOf(typeof(Memory))) ? info.Working.ToUInt64()/1048576.0 : 0; }
            finally { if(pid!=0) Native.CloseHandle(handle); }
        }
        public static int Others(HashSet<int> owned, List<int> ids = null)
        {
            int count=0; IntPtr snapshot=CreateToolhelp32Snapshot(2,0);
            if(snapshot!=new IntPtr(-1))
            {
                try
                {
                    var entry=new Entry { Size=(uint)Marshal.SizeOf(typeof(Entry)) };
                    if(Process32First(snapshot,ref entry))
                    {
                        do { if(miners.Contains(entry.File)&&!owned.Contains((int)entry.Id)) { count++; if(ids!=null) ids.Add((int)entry.Id); } } while(Process32Next(snapshot,ref entry));
                        return count;
                    }
                }
                finally { Native.CloseHandle(snapshot); }
            }
            foreach(var p in Process.GetProcesses()) using(p) { try { if(miners.Contains(p.ProcessName+".exe")&&!owned.Contains(p.Id)) { count++; if(ids!=null) ids.Add(p.Id); } } catch(InvalidOperationException) {} }
            return count;
        }
    }
}
