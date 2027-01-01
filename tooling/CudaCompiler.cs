using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Linq;

// 构建时直接编译原始 CUDA 源码，仅替换 3060 Ti 的紧凑计算路径。
internal static class CudaCompiler
{
    const string Lib = "nvrtc64_130_0.dll";
    [DllImport(Lib)] static extern int nvrtcCreateProgram(out IntPtr p, string src, string name, int count, string[] headers, string[] filenames);
    [DllImport(Lib)] static extern int nvrtcCompileProgram(IntPtr p, int count, string[] options);
    [DllImport(Lib)] static extern int nvrtcGetProgramLogSize(IntPtr p, out UIntPtr size);
    [DllImport(Lib)] static extern int nvrtcGetProgramLog(IntPtr p, StringBuilder log);
    [DllImport(Lib)] static extern int nvrtcGetCUBINSize(IntPtr p, out UIntPtr size);
    [DllImport(Lib)] static extern int nvrtcGetCUBIN(IntPtr p, [Out] byte[] buffer);
    [DllImport(Lib)] static extern int nvrtcDestroyProgram(ref IntPtr p);
    static void Check(int code) { if (code != 0) throw new Exception("编译错误 " + code); }
    static int Main(string[] args)
    {
        string output = args[Array.IndexOf(args,"-o") + 1];
        if (Path.GetFileName(output) != "cuda-sm86-compact128-v1.cubin")
        {
            string assembler = Path.Combine(Environment.GetEnvironmentVariable("CUDA_PATH"),"bin","ptxas.exe");
            using (var p = Process.Start(new ProcessStartInfo(assembler,string.Join(" ",args.Select(a=>"\""+a+"\""))) {UseShellExecute=false,CreateNoWindow=true})) { p.WaitForExit(); return p.ExitCode; }
        }
        string root = Environment.GetEnvironmentVariable("PEARL_CUDA_DIR");
        string[] filenames={"stdint.h","cuda_runtime.h","common/blake3_device.cuh","common/mma_helpers.cuh","common/pearl_math.cuh","compact128/compact128_common.cuh"};
        string[] headers=filenames.Select(n=>n=="stdint.h" ? "#pragma once\ntypedef signed char int8_t; typedef unsigned char uint8_t; typedef signed short int16_t; typedef unsigned short uint16_t; typedef int int32_t; typedef unsigned int uint32_t; typedef long long int64_t; typedef unsigned long long uint64_t; typedef unsigned long long uintptr_t;\n" : n=="cuda_runtime.h" ? "\n" : File.ReadAllText(Path.Combine(root,n))).ToArray();
        string file="compact128/compact128_kernels.cu";
        IntPtr program;
        Check(nvrtcCreateProgram(out program,File.ReadAllText(Path.Combine(root,file)),file,headers.Length,headers,filenames));
        try {
            string[] options={"--gpu-architecture=sm_86","--std=c++17","--device-as-default-execution-space"};
            int code=nvrtcCompileProgram(program,options.Length,options);
            UIntPtr size; Check(nvrtcGetProgramLogSize(program,out size));
            if (size.ToUInt64()>1) { var log=new StringBuilder((int)size.ToUInt64()); Check(nvrtcGetProgramLog(program,log)); Console.Error.WriteLine(log); }
            Check(code); Check(nvrtcGetCUBINSize(program,out size)); byte[] binary=new byte[(int)size.ToUInt64()];
            Check(nvrtcGetCUBIN(program,binary)); File.WriteAllBytes(output,binary);
        } finally { nvrtcDestroyProgram(ref program); }
        return 0;
    }
}
