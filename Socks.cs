using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace MuseDock
{
    // Only the encrypted suffix is serialized. Never pass it to Muse or to a command line.
    public class Socks
    {
        public string Endpoint, User = "", Password = "";
        static readonly Encoding Utf = Encoding.UTF8;
        public static bool Is(string route)
        {
            return route != null && route.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase);
        }

        public static string Address(string route)
        {
            return route.Split('#')[0];
        }

        public static string EndpointFor(string raw)
        {
            raw = raw.Trim();
            if (Is(raw))
                raw = raw.Substring(9);
            Uri u;
            if (!Regex.IsMatch(raw, @"^[a-zA-Z0-9.-]+:[0-9]{1,5}$") || !Uri.TryCreate("socks5://" + raw, UriKind.Absolute, out u) || u.Port < 1 || u.Port > 65535)
                throw new ArgumentException("请填写 SOCKS5 主机和端口，例如 proxy.example.com:1080。");
            return "socks5://" + u.Host + ":" + u.Port;
        }

        public static string Pack(string raw, string user, string password)
        {
            var ep = EndpointFor(raw);
            if (user == "" && password == "")
                return ep;
            if (user == "" || password == "" || Utf.GetByteCount(user) > 255 || Utf.GetByteCount(password) > 255)
                throw new ArgumentException("用户名和密码请同时填写或同时留空，每项最多 255 个 UTF-8 字节。");
            var payload = Utf.GetBytes(new JavaScriptSerializer().Serialize(new[] { user, password }));
            try
            {
                return ep + "#" + Convert.ToBase64String(ProtectedData.Protect(payload, Utf.GetBytes(ep), DataProtectionScope.CurrentUser));
            }
            finally
            {
                Array.Clear(payload, 0, payload.Length);
            }
        }

        public Socks(string route)
        {
            Endpoint = EndpointFor(Address(route));
            if (route.Contains("#"))
            {
                try
                {
                    var plain = ProtectedData.Unprotect(Convert.FromBase64String(route.Split('#')[1]), Utf.GetBytes(Endpoint), DataProtectionScope.CurrentUser);
                    try
                    {
                        var pair = new JavaScriptSerializer().Deserialize<string[]>(Utf.GetString(plain));
                        User = pair[0];
                        Password = pair[1];
                    }
                    finally
                    {
                        Array.Clear(plain, 0, plain.Length);
                    }
                }
                catch
                {
                    throw new IOException("无法解密此代理的凭据，请在当前 Windows 用户下重新填写。");
                }
            }
        }

        static byte[] Read(Stream stream, int count)
        {
            var data = new byte[count];
            for (int pos = 0; pos < count;)
            {
                int n = stream.Read(data, pos, count - pos);
                if (n == 0)
                    throw new IOException("代理提前断开连接。");
                pos += n;
            }

            return data;
        }

        static void Send(Stream s, params byte[] b)
        {
            s.Write(b, 0, b.Length);
        }

        public TcpClient Connect(string host, int port)
        {
            var client = new TcpClient();
            try
            {
                var ep = new Uri(Endpoint);
                if (!client.ConnectAsync(ep.Host, ep.Port).Wait(5000))
                    throw new IOException("SOCKS5 连接超时。");
                client.NoDelay = true;
                client.ReceiveTimeout = 7000;
                client.SendTimeout = 7000;
                var s = client.GetStream();
                byte method = (byte)(User == "" ? 0 : 2);
                Send(s, 5, 1, method);
                var hello = Read(s, 2);
                if (hello[0] != 5 || hello[1] != method)
                    throw new IOException("SOCKS5 协商失败，请检查端口和认证方式。");
                if (method == 2)
                {
                    var user = Utf.GetBytes(User);
                    var pass = Utf.GetBytes(Password);
                    try
                    {
                        Send(s, 1, (byte)user.Length);
                        Send(s, user);
                        Send(s, (byte)pass.Length);
                        Send(s, pass);
                    }
                    finally
                    {
                        Array.Clear(pass, 0, pass.Length);
                        Array.Clear(user, 0, user.Length);
                    }

                    var auth = Read(s, 2);
                    if (auth[0] != 1 || auth[1] != 0)
                        throw new IOException("SOCKS5 认证失败，请检查用户名和密码。");
                }

                if (host == null)
                    return client;
                IPAddress ip;
                byte[] addr;
                byte kind;
                if (IPAddress.TryParse(host, out ip))
                {
                    addr = ip.GetAddressBytes();
                    kind = (byte)(addr.Length == 4 ? 1 : 4);
                }
                else
                {
                    var dns = Encoding.ASCII.GetBytes(new IdnMapping().GetAscii(host));
                    if (dns.Length > 255 || dns.Length == 0)
                        throw new IOException("目标域名无效。");
                    kind = 3;
                    addr = new[]
                    {
                        (byte)dns.Length
                    }.Concat(dns).ToArray();
                }

                Send(s, 5, 1, 0, kind);
                Send(s, addr);
                Send(s, (byte)(port >> 8), (byte)port);
                var reply = Read(s, 4);
                if (reply[0] != 5 || reply[1] != 0 || reply[2] != 0)
                    throw new IOException("SOCKS5 无法连接目标，响应码 " + reply[1] + "。");
                int size = reply[3] == 1 ? 4 : reply[3] == 4 ? 16 : reply[3] == 3 ? Read(s, 1)[0] : 0;
                if (size == 0)
                    throw new IOException("SOCKS5 返回地址无效。");
                Read(s, size + 2);
                client.ReceiveTimeout = client.SendTimeout = 0;
                return client;
            }
            catch (AggregateException)
            {
                client.Close();
                throw new IOException("无法连接 SOCKS5 主机，请检查地址和端口。");
            }
            catch
            {
                client.Close();
                throw;
            }
        }
    }

    public sealed class Bridge : IDisposable
    {
        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        readonly Socks server;
        readonly SemaphoreSlim slots = new SemaphoreSlim(100);
        public readonly string Url;
        public volatile string Failure;
        public Bridge(Socks upstream)
        {
            server = upstream;
            listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            Accept();
        }

        async void Accept()
        {
            try
            {
                while (true)
                {
                    var local = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    if (!slots.Wait(0))
                    {
                        local.Close();
                        continue;
                    }

                    Serve(local);
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        async void Serve(TcpClient local)
        {
            try
            {
                await Task.Run(() => Forward(local)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Failure = ex is IOException && ex.Message.StartsWith("SOCKS5") ? ex.Message : "本地转发失败，请检查 SOCKS5 代理。";
                try
                {
                    var b = Encoding.ASCII.GetBytes("HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
                    local.GetStream().Write(b, 0, b.Length);
                }
                catch
                {
                }
            }
            finally
            {
                local.Close();
                slots.Release();
            }
        }

        async Task Forward(TcpClient local)
        {
            local.ReceiveTimeout = 10000;
            local.NoDelay = true;
            var stream = local.GetStream();
            var buf = new byte[4096];
            int len = 0, stop = -1;
            while (stop < 0 && len < 32768)
            {
                if (len == buf.Length) Array.Resize(ref buf, buf.Length * 2);
                int n = stream.Read(buf, len, buf.Length - len);
                if (n == 0)
                    return;
                int start = Math.Max(0, len - 3);
                len += n;
                for (int j = start; j <= len - 4; j++)
                    if (buf[j] == 13 && buf[j + 1] == 10 && buf[j + 2] == 13 && buf[j + 3] == 10)
                    {
                        stop = j + 4;
                        break;
                    }
            }

            if (stop < 0)
                return;
            var lines = Encoding.GetEncoding(28591).GetString(buf, 0, stop - 4).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var parts = lines[0].Split(' ');
            if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1."))
                return;
            bool tunnel = parts[0] == "CONNECT";
            Uri dest;
            if (!Uri.TryCreate(tunnel ? "https://" + parts[1] : parts[1], UriKind.Absolute, out dest) || dest.UserInfo != "" || dest.Port < 1 || (!tunnel && dest.Scheme != "http"))
                return;
            local.ReceiveTimeout = 0;
            using (var upstream = server.Connect(dest.DnsSafeHost, dest.Port))
            {
                var remote = upstream.GetStream();
                if (tunnel)
                {
                    var ok = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                    stream.Write(ok, 0, ok.Length);
                }
                else
                {
                    var h = new StringBuilder(parts[0] + " " + dest.PathAndQuery + " " + parts[2] + "\r\n");
                    foreach (string l in lines.Skip(1))
                        if (!Regex.IsMatch(l, @"^(Proxy-[^:]+|Connection|Keep-Alive)\s*:", RegexOptions.IgnoreCase))
                            h.Append(l + "\r\n");
                    byte[] hdr = Encoding.GetEncoding(28591).GetBytes(h + "Connection: close\r\n\r\n");
                    remote.Write(hdr, 0, hdr.Length);
                }

                if (len > stop)
                    remote.Write(buf, stop, len - stop);
                buf = null;
                var send = stream.CopyToAsync(remote, 16384);
                var receive = remote.CopyToAsync(stream, 16384);
                var done = await Task.WhenAny(send, receive).ConfigureAwait(false);
                if (done == send && !send.IsFaulted)
                {
                    try
                    {
                        upstream.Client.Shutdown(SocketShutdown.Send);
                    }
                    catch
                    {
                    }

                    await Task.WhenAny(receive, Task.Delay(30000)).ConfigureAwait(false);
                }
            }
        }

        public void Dispose()
        {
            listener.Stop();
        }
    }
}
