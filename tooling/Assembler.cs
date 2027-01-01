using System;
using System.Diagnostics;
using System.Linq;
class Assembler
{
    static int Main(string[] args)
    {
        // Rust 附带的导入库工具需要 GNU 汇编器，这里使用现有 Clang 的兼容模式。
        string arguments = "--target=x86_64-w64-windows-gnu -c -x assembler " + string.Join(" ", args.Where(a => a != "--64" && a != "-f").Select(a => "\"" + a + "\""));
        string compiler = Environment.GetEnvironmentVariable("PEARL_ASSEMBLER_COMPILER");
        if (string.IsNullOrEmpty(compiler)) throw new Exception("未设置 PEARL_ASSEMBLER_COMPILER。");
        using (var p = Process.Start(new ProcessStartInfo(compiler, arguments) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; }
    }
}
