using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PearlLite
{
    public sealed class ManagerOffer
    {
        public string Protocol, Nonce, ManagerId, Name, ReportKey;
        public int Port;
        [ScriptIgnore] public string Host;
    }

    internal sealed class LanDiscovery : IDisposable
    {
        const string ProtocolName = "pearl-fleet-discover-v1";
        readonly UdpClient socket;
        readonly ManagerOffer offer;
        volatile bool disposed;
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 4096 }; }

        public LanDiscovery(int discoveryPort, int httpPort, string id, string reportKey)
        {
            offer = new ManagerOffer { Protocol = ProtocolName, ManagerId = id, Name = Environment.MachineName, Port = httpPort, ReportKey = reportKey };
            socket = new UdpClient(AddressFamily.InterNetwork);
            try { socket.ExclusiveAddressUse = true; socket.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort)); }
            catch { socket.Close(); throw; }
            ThreadPool.QueueUserWorkItem(delegate { Listen(); });
        }

        internal static IEnumerable<UnicastIPAddressInformation> LocalAddresses()
        {
            try { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.IPv4Mask != null && !a.IPv4Mask.Equals(IPAddress.Any)).ToArray(); }
            catch { return new UnicastIPAddressInformation[0]; }
        }

        internal static bool IsLocal(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
            if (IPAddress.IsLoopback(ip)) return true;
            var bytes = ip.GetAddressBytes();
            return LocalAddresses().Any(a => { var local = a.Address.GetAddressBytes(); var mask = a.IPv4Mask.GetAddressBytes(); return Enumerable.Range(0, 4).All(i => (local[i] & mask[i]) == (bytes[i] & mask[i])); });
        }

        void Listen()
        {
            DateTime interval = DateTime.UtcNow; int replies = 0;
            while (!disposed)
            {
                try
                {
                    IPEndPoint peer = new IPEndPoint(IPAddress.Any, 0);
                    byte[] bytes = socket.Receive(ref peer);
                    if (bytes.Length > 512 || !IsLocal(peer.Address)) continue;
                    if ((DateTime.UtcNow - interval).TotalSeconds >= 1) { interval = DateTime.UtcNow; replies = 0; }
                    if (++replies > 24) continue;
                    var request = Json().Deserialize<ManagerOffer>(Encoding.UTF8.GetString(bytes)); Guid nonce;
                    if (request == null || request.Protocol != ProtocolName || !Guid.TryParseExact(request.Nonce, "N", out nonce)) continue;
                    offer.Nonce = request.Nonce;
                    byte[] response = Encoding.UTF8.GetBytes(Json().Serialize(offer));
                    socket.Send(response, response.Length, peer);
                }
                catch { if (disposed) return; }
            }
        }

        public static ManagerOffer[] Find(int discoveryPort)
        {
            string nonce = Guid.NewGuid().ToString("N");
            byte[] request = Encoding.UTF8.GetBytes(Json().Serialize(new ManagerOffer { Protocol = ProtocolName, Nonce = nonce }));
            var found = new Dictionary<string, ManagerOffer>();
            using (var client = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                client.EnableBroadcast = true; client.Client.ReceiveTimeout = 180;
                var addresses = new HashSet<string> { "255.255.255.255", "127.0.0.1" };
                foreach (var a in LocalAddresses())
                {
                    byte[] ip = a.Address.GetAddressBytes(), mask = a.IPv4Mask.GetAddressBytes();
                    addresses.Add(new IPAddress(Enumerable.Range(0, 4).Select(i => (byte)(ip[i] | ~mask[i])).ToArray()).ToString());
                }
                foreach (string ip in addresses) try { client.Send(request, request.Length, new IPEndPoint(IPAddress.Parse(ip), discoveryPort)); } catch { }
                DateTime until = DateTime.UtcNow.AddMilliseconds(1200);
                int received = 0;
                while (DateTime.UtcNow < until && received < 64)
                {
                    try
                    {
                        IPEndPoint peer = new IPEndPoint(IPAddress.Any, 0); byte[] bytes = client.Receive(ref peer); received++;
                        if (peer.Port != discoveryPort || bytes.Length > 2048 || !IsLocal(peer.Address)) continue;
                        var result = Json().Deserialize<ManagerOffer>(Encoding.UTF8.GetString(bytes)); Guid id;
                        if (result == null || result.Protocol != ProtocolName || result.Nonce != nonce || !Guid.TryParseExact(result.ManagerId, "N", out id) || result.Port < 1024 || result.Port > 65535 || result.ReportKey == null || result.ReportKey.Length != 32 || !Guid.TryParseExact(result.ReportKey, "N", out id) || string.IsNullOrWhiteSpace(result.Name) || result.Name.Length > 80 || result.Name.Any(char.IsControl)) continue;
                        result.Host = peer.Address.ToString();
                        ManagerOffer previous;
                        if (!found.TryGetValue(result.ManagerId, out previous) || IPAddress.IsLoopback(IPAddress.Parse(previous.Host))) found[result.ManagerId] = result;
                    }
                    catch (SocketException) { }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                }
            }
            return found.Values.OrderBy(o => o.Name).ToArray();
        }

        public void Dispose() { disposed = true; socket.Close(); }
    }
}
