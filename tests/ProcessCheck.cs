using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
class ProcessCheck
{
    static int Main(string[] args)
    {
        var assembly = Assembly.LoadFrom(args[0]);
        var type = assembly.GetType("PearlLite.Native", true);
        var create = type.GetMethod("CreateKillJob", BindingFlags.Static | BindingFlags.Public);
        var assign = type.GetMethod("AssignProcessToJobObject", BindingFlags.Static | BindingFlags.Public);
        var close = type.GetMethod("CloseHandle", BindingFlags.Static | BindingFlags.Public);
        var list = type.GetMethod("JobProcessIds", BindingFlags.Static | BindingFlags.Public);
        IntPtr job = (IntPtr)create.Invoke(null, null);
        if (job == IntPtr.Zero) throw new Exception("创建进程保护容器失败。");
        using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Start-Sleep -Milliseconds 700; Start-Process -FilePath powershell.exe -ArgumentList '-NoProfile -Command Start-Sleep -Seconds 40' -WindowStyle Hidden -Wait\"") { UseShellExecute = false, CreateNoWindow = true }))
        {
            int[] ids = new int[0];
            try
            {
                if (!(bool)assign.Invoke(null, new object[] { job, p.Handle })) { p.Kill(); throw new Exception("受管进程归属检查失败。"); }
                for (int i = 0; i < 40; i++)
                {
                    ids = (int[])list.Invoke(null, new object[] { job });
                    if (ids.Length >= 2) break;
                    Thread.Sleep(150);
                }
                if (ids.Length != 2 || Array.IndexOf(ids, p.Id) < 0) throw new Exception("未能同时识别受管父进程与子进程。");
            }
            finally { close.Invoke(null, new object[] { job }); }
            if (!p.WaitForExit(4000)) { p.Kill(); throw new Exception("退出后仍遗留受管进程。"); }
            foreach (int id in ids) { try { using (var child = Process.GetProcessById(id)) if (!child.WaitForExit(4000)) throw new Exception("退出后仍遗留受管子进程。"); } catch (ArgumentException) { } }
        }
        var quote = assembly.GetType("PearlLite.App", true).GetMethod("Quote", BindingFlags.Static | BindingFlags.NonPublic);
        string source = @"C:\中文 空格\";
        string quoted = (string)quote.Invoke(null, new object[] { source });
        if (quoted != "\"" + source + "\\\"") throw new Exception("含空格及尾部反斜杠的路径转义失败。");
        Console.WriteLine("父子进程归属、退出清理及中文路径检查通过。");
        return 0;
    }
}
