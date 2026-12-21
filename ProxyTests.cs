using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Threading.Tasks;

namespace MuseDock
{
    public partial class App
    {
        static void TestTunnel(bool auth, bool reject, bool plain)
        {
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            string user = auth ? "demo-user" : "", pass = auth ? "demo-password" : "";
            var fake = Task.Run(() =>
            {
                using (var peer = server.AcceptTcpClient())
                {
                    peer.ReceiveTimeout = 6000;
                    var wire = peer.GetStream();
                    var r = new BinaryReader(wire);
                    byte method = (byte)(auth ? 2 : 0);
                    if (!r.ReadBytes(3).SequenceEqual(new byte[] { 5, 1, method }))
                        throw new Exception("method");
                    wire.Write(new byte[] { 5, method }, 0, 2);
                    if (auth)
                    {
                        if (r.ReadByte() != 1 || Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())) != user || Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())) != pass)
                            throw new Exception("auth");
                        wire.Write(new byte[] { 1, (byte)(reject ? 1 : 0) }, 0, 2);
                        if (reject)
                            return;
                    }

                    if (!r.ReadBytes(4).SequenceEqual(new byte[] { 5, 1, 0, 3 }) || Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte())) != "demo.invalid" || r.ReadByte() * 256 + r.ReadByte() != (plain ? 80 : 443))
                        throw new Exception("remote DNS");
                    wire.Write(new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0, 0 }, 0, 10);
                    if (plain)
                    {
                        var reader = new StreamReader(wire);
                        if (reader.ReadLine() != "GET /a HTTP/1.1")
                            throw new Exception("request");
                        string h;
                        while ((h = reader.ReadLine()) != "")
                            if (h == null || h.StartsWith("Proxy-"))
                                throw new Exception("header");
                    }
                    else if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "ping")
                        throw new Exception("tunnel");
                    wire.Write(Encoding.ASCII.GetBytes("pong"), 0, 4);
                }
            });
            try
            {
                using (var b = new Bridge(new Socks(Socks.Pack("127.0.0.1:" + port, user, pass))))
                using (var c = new TcpClient("127.0.0.1", new Uri(b.Url).Port))
                {
                    c.ReceiveTimeout = 9000;
                    var s = c.GetStream();
                    var req = Encoding.ASCII.GetBytes((plain ? "GET http://demo.invalid/a" : "CONNECT demo.invalid:443") + " HTTP/1.1\r\nHost: demo.invalid\r\nProxy-Connection: keep-alive\r\n\r\n" + (plain ? "" : "ping"));
                    s.Write(req, 0, req.Length);
                    string response = new StreamReader(s).ReadToEnd();
                    Assert(fake.Wait(8000), "SOCKS5 handshake and remote DNS");
                    Assert(reject ? response.Contains("502") : response.EndsWith("pong"), reject ? "authentication rejected without fallback" : plain ? "HTTP proxy forwarding" : auth ? "authenticated CONNECT" : "anonymous CONNECT");
                }
            }
            finally
            {
                server.Stop();
            }
        }

        static void ProxyTests(Store store)
        {
            string protectedRoute = Socks.Pack("example.com:1080", "sample-login", "sample-p@ss:测试");
            var a = store.C.Current;
            string before = a.Proxy;
            a.Proxy = protectedRoute;
            store.Save();
            store.Load();
            string data = File.ReadAllText(store.Index);
            Assert(!data.Contains("sample-login") && !data.Contains("sample-p@ss"), "no cleartext credentials");
            var endpoint = new Socks(store.C.Route(store.C.Current));
            Assert(endpoint.User == "sample-login" && endpoint.Password == "sample-p@ss:测试", "DPAPI roundtrip");
            Assert(store.C.Items.Skip(1).All(x => store.C.Route(x) != protectedRoute), "per-account route");
            Assert(!ShowRoute(protectedRoute).Contains("#"), "masked summary");
            bool blocked = false;
            try
            {
                new Socks(protectedRoute.Replace("example.com", "example.org"));
            }
            catch (IOException)
            {
                blocked = true;
            }

            Assert(blocked, "credentials bound to endpoint");
            store.C.Current.Proxy = before;
            store.Save();
            TestTunnel(true, false, false);
            TestTunnel(false, false, false);
            TestTunnel(true, true, false);
            TestTunnel(true, false, true);
        }
    }
}
