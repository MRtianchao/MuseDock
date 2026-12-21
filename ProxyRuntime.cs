using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace MuseDock
{
    public static class ProxyRuntime
    {
        static Bridge current;
        static Process owner;
        public static bool Active
        {
            get
            {
                return current != null;
            }
        }

        public static void Reset()
        {
            if (current != null)
                current.Dispose();
            current = null;
            if (owner != null) owner.Dispose();
            owner = null;
        }

        public static void Cleanup()
        {
            if (owner != null && owner.HasExited)
                Reset();
        }

        public static string Start(string route)
        {
            Reset();
            if (!Socks.Is(route))
                return route;
            current = new Bridge(new Socks(route));
            return current.Url;
        }

        public static void Attach(Process p)
        {
            if (current != null)
                owner = p;
        }

        public static string Inspect(string route)
        {
            using (var bridge = Socks.Is(route) ? new Bridge(new Socks(route)) : null)
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var request = (HttpWebRequest)WebRequest.Create("https://api.country.is/");
                request.Proxy = route == "system" ? WebRequest.GetSystemWebProxy() : new WebProxy(bridge == null ? Host.Normalize(route) : bridge.Url, false);
                request.Timeout = 15000;
                request.ReadWriteTimeout = 10000;
                request.AllowAutoRedirect = false;
                request.KeepAlive = false;
                request.ConnectionGroupName = Guid.NewGuid().ToString("N");
                request.UserAgent = "MuseDock/1.1";
                request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                var timer = Stopwatch.StartNew();
                try
                {
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var reader = new StreamReader(response.GetResponseStream()))
                    {
                        char[] buf = new char[4096];
                        int n = reader.ReadBlock(buf, 0, buf.Length);
                        timer.Stop();
                        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(new string (buf, 0, n));
                        IPAddress ip;
                        if (!IPAddress.TryParse(Convert.ToString(data["ip"]), out ip))
                            throw new IOException();
                        string code = Convert.ToString(data["country"]);
                        string country = "未知地区";
                        try
                        {
                            if (code.Length == 2)
                                country = new RegionInfo(code).DisplayName + " (" + code + ")";
                        }
                        catch
                        {
                        }

                        return "出口 IP  " + ip + "\n国家 / 地区  " + country + "    ·    " + timer.ElapsedMilliseconds + " ms";
                    }
                }
                catch (Exception)
                {
                    throw new IOException(bridge != null && bridge.Failure != null ? bridge.Failure : "出口检测失败，请检查代理配置和 api.country.is 的可达性。");
                }
            }
        }
    }
}
