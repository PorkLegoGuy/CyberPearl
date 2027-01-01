using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PearlLite
{
    internal static class EmbeddedEngine
    {
        static string Hash(Stream stream) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        public static string Ensure(string dataFolder)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var payload = assembly.GetManifestResourceStream("runtime.zip"))
            {
                if (payload == null) throw new IOException("程序内置资源缺失，请重新下载完整单文件版本。");
                string tag = Hash(payload).Substring(0, 24);
                string destination = Path.Combine(dataFolder, "runtime", tag);
                using (var mutex = new Mutex(false, "Local\\PearlLite_Extract_" + tag))
                {
                    bool held = false;
                    try
                    {
                        try { held = mutex.WaitOne(15000); } catch (AbandonedMutexException) { held = true; }
                        if (!held) throw new IOException("另一个实例正在释放资源，请稍后重试。");
                        Directory.CreateDirectory(destination);
                        payload.Position = 0;
                        using (var archive = new ZipArchive(payload, ZipArchiveMode.Read, true))
                        foreach (var entry in archive.Entries)
                        {
                            if (entry.FullName.EndsWith("/")) continue;
                            string path = Path.GetFullPath(Path.Combine(destination, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                            if (!path.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("内置资源路径无效。");
                            string expected; using (var content = entry.Open()) expected = Hash(content);
                            bool valid = false;
                            if (File.Exists(path)) using (var existing = File.OpenRead(path)) valid = Hash(existing) == expected;
                            if (valid) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(path));
                            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
                            try
                            {
                                using (var content = entry.Open()) using (var output = File.Create(temp)) content.CopyTo(output);
                                using (var check = File.OpenRead(temp)) if (Hash(check) != expected) throw new IOException("内置资源释放校验失败。");
                                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                            }
                            finally { if (File.Exists(temp)) File.Delete(temp); }
                        }
                    }
                    finally { if (held) mutex.ReleaseMutex(); }
                }
                string miner = Path.Combine(destination, "engine", "tominer.exe");
                if (!File.Exists(miner) || !File.Exists(Path.Combine(destination, "engine", "tominer-cuda.prlkb"))) throw new IOException("内置计算内核不完整。");
                return miner;
            }
        }
    }
}
