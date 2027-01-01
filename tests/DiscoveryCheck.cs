using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class DiscoveryCheck
{
    static Type type;
    static Array Find(int port) { return (Array)type.GetMethod("Find", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { port }); }
    static int FreePort() { using (var socket = new UdpClient(0)) return ((IPEndPoint)socket.Client.LocalEndPoint).Port; }
    static string Field(object value, string field) { return Convert.ToString(value.GetType().GetField(field).GetValue(value)); }

    static void CheckMock(bool valid)
    {
        using (var server = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
        {
            int port = ((IPEndPoint)server.Client.LocalEndPoint).Port;
            server.Client.ReceiveTimeout = 160; bool stop = false;
            string first = Guid.NewGuid().ToString("N"), second = Guid.NewGuid().ToString("N");
            var thread = new Thread(delegate()
            {
                var json = new JavaScriptSerializer();
                while (!Volatile.Read(ref stop))
                {
                    try
                    {
                        IPEndPoint peer = new IPEndPoint(IPAddress.Any, 0);
                        var request = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(server.Receive(ref peer)));
                        foreach (string id in new[] { first, second })
                        {
                            byte[] body = Encoding.UTF8.GetBytes(json.Serialize(new { Protocol = "pearl-fleet-discover-v1", Nonce = valid ? (string)request["Nonce"] : Guid.NewGuid().ToString("N"), ManagerId = id, Name = "发现验收管理端", ReportKey = Guid.NewGuid().ToString("N"), Port = 24582 }));
                            server.Send(body, body.Length, peer);
                        }
                    }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { return; }
                }
            }) { IsBackground = true };
            thread.Start();
            try
            {
                Array offers = Find(port);
                if (offers.Length != (valid ? 2 : 0)) throw new Exception(valid ? "多个管理端没有正确保留。" : "接受了不匹配的发现请求随机值。");
            }
            finally { Volatile.Write(ref stop, true); server.Close(); thread.Join(2000); }
        }
    }

    static int Main(string[] args)
    {
        type = Assembly.LoadFrom(args[0]).GetType("PearlLite.LanDiscovery", true);
        int port = FreePort(); string id = Guid.NewGuid().ToString("N"), key = Guid.NewGuid().ToString("N");
        using (var responder = (IDisposable)Activator.CreateInstance(type, new object[] { port, 24582, id, key }))
        {
            Array offers = Find(port);
            if (offers.Length != 1 || Field(offers.GetValue(0), "ManagerId") != id || Field(offers.GetValue(0), "ReportKey") != key) throw new Exception("发现主管理端失败，或多网卡响应未去重。");
        }
        CheckMock(true); CheckMock(false);
        bool remote = (bool)type.GetMethod("IsLocal", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { IPAddress.Parse("203.0.113.99") });
        if (remote) throw new Exception("把非本地网段地址当成局域网。");
        Console.WriteLine("局域网发现、多网卡去重、多管理端识别、随机值匹配及网段限制检查通过。");
        return 0;
    }
}
