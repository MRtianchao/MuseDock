using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Management;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Reflection;
using System.Collections.Generic;

namespace MuseDock
{
    public static class Host
    {
        public const string Family = "Facebook.Muse_8xx8rvfyw5nnt";
        public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Home = Path.Combine(Local, "MuseDock"), Live = Path.Combine(Local, "Packages", Family, "LocalState");
        public static string Version = "";
        public static string Resource(string name)
        {
            using (var sr = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
                return sr.ReadToEnd();
        }

        public static string Normalize(string value)
        {
            if (value == "system")
                return value;
            string raw = (value ?? "").Trim();
            if (!raw.Contains("://"))
                raw = "http://" + raw;
            Uri u;
            if (!Regex.IsMatch(raw, @"^http://[a-zA-Z0-9.\-]+(?::[0-9]{1,5})?/?$", RegexOptions.IgnoreCase) || !Uri.TryCreate(raw, UriKind.Absolute, out u) || u.Port < 1 || u.Port > 65535 || u.HostNameType == UriHostNameType.Unknown)
                throw new ArgumentException("请输入 HTTP 代理地址，例如 127.0.0.1:7897。请勿包含账号、密码或路径。");
            return "http://" + u.Host + ":" + u.Port;
        }

        public static long Probe(string proxy)
        {
            if (proxy == "system")
                return -1;
            var u = new Uri(Normalize(proxy));
            var sw = Stopwatch.StartNew();
            try
            {
                using (var c = new TcpClient())
                {
                    var op = c.BeginConnect(u.Host, u.Port, null, null);
                    using (var h = op.AsyncWaitHandle)
                    {
                        if (!h.WaitOne(2500))
                            throw new TimeoutException();
                        c.EndConnect(op);
                    }
                }
            }
            catch
            {
                throw new IOException("代理端口无法连接，请检查 " + u.Host + ":" + u.Port + " 是否可用。");
            }

            return sw.ElapsedMilliseconds;
        }

        // WTS lists names and PIDs without building a full process/thread snapshot.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Entry
        {
            public int Session, Pid;
            public IntPtr Name, Sid;
        }

        [System.Runtime.InteropServices.DllImport("wtsapi32.dll", EntryPoint="WTSEnumerateProcessesW")]
        static extern bool Enumerate(IntPtr server, int reserved, int version, out IntPtr entries, out int count);
        [System.Runtime.InteropServices.DllImport("wtsapi32.dll")]
        static extern void WTSFreeMemory(IntPtr entries);

        static int CurrentSession()
        {
            using (var self = Process.GetCurrentProcess()) return self.SessionId;
        }
        static readonly int Session = CurrentSession();

        public static Process Running()
        {
            IntPtr entries;
            int count;
            if (Enumerate(IntPtr.Zero, 0, 1, out entries, out count))
            {
                try
                {
                    int size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(Entry));
                    for (int i=0; i<count; ++i)
                    {
                        var item=(Entry)System.Runtime.InteropServices.Marshal.PtrToStructure(IntPtr.Add(entries,i*size), typeof(Entry));
                        if (item.Session!=Session || item.Name==IntPtr.Zero ||
                            !String.Equals(System.Runtime.InteropServices.Marshal.PtrToStringUni(item.Name),"Muse.Root.exe",StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            var p=Process.GetProcessById(item.Pid);
                            if (!p.HasExited && String.Equals(p.ProcessName,"Muse.Root",StringComparison.OrdinalIgnoreCase)) return p;
                            p.Dispose();
                        }
                        catch(ArgumentException){}
                        catch(InvalidOperationException){}
                    }
                    return null;
                }
                finally { WTSFreeMemory(entries); }
            }
            Process result=null;
            foreach (var p in Process.GetProcessesByName("Muse.Root"))
            {
                try { if(result==null && p.SessionId==Session && !p.HasExited) result=p; }
                catch(InvalidOperationException){}
                if(p!=result) p.Dispose();
            }
            return result;
        }

        public static bool IsRunning()
        {
            using(var p=Running()) return p!=null;
        }
        public static bool Busy()
        {
            if (IsRunning())
                return true;
            using (var query = new ManagementObjectSearcher("SELECT Name, CommandLine,SessionId FROM Win32_Process WHERE Name='msedgewebview2.exe' OR Name='Muse.FileWorker.exe' OR Name='Muse.ChromeHost.exe'"))
            using (var all = query.Get())
            {
                foreach (ManagementObject o in all)
                {
                    if (Convert.ToInt32(o["SessionId"]) != Session)
                        continue;
                    string cmd = Convert.ToString(o["CommandLine"]);
                    if (Convert.ToString(o["Name"]).StartsWith("Muse.") || cmd.IndexOf(Family, StringComparison.OrdinalIgnoreCase) >= 0 || cmd.IndexOf("--webview-exe-name=Muse.Root.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }

            return false;
        }

        public static void Stop()
        {
            var p = Running();
            if (p != null)
            {
                if (p.MainModule.FileName.IndexOf(@"\WindowsApps\Facebook.Muse_", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new IOException("无法核对 Muse 进程位置。");
                try
                {
                    p.CloseMainWindow();
                    if (!p.WaitForExit(2400) && !p.HasExited)
                    {
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                }
                catch (InvalidOperationException)
                {
                    if (!p.HasExited)
                        throw;
                }
            }

            for (int i = 0; i < 25; i++)
            {
                Thread.Sleep(350);
                if (!Busy())
                    return;
                if (i == 3 && !IsRunning())
                {
                    foreach (var helper in Process.GetProcessesByName("Muse.ChromeHost"))
                    {
                        try
                        {
                            if (helper.SessionId == Session && helper.MainModule.FileName.IndexOf(@"\WindowsApps\Facebook.Muse_", StringComparison.OrdinalIgnoreCase) >= 0)
                                helper.Kill();
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    }
                }
            }

            throw new IOException("仍有 Muse 组件占用资料。请关闭相关窗口后重试，未切换账号。");
        }

        static string Shell(string mode, string proxy)
        {
            string data = Convert.ToBase64String(Encoding.Unicode.GetBytes(Resource("Launch.ps1")));
            var si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + data);
            si.CreateNoWindow = true;
            si.UseShellExecute = false;
            si.RedirectStandardOutput = true;
            si.RedirectStandardError = true;
            si.EnvironmentVariables["MUSED_MODE"] = mode;
            si.EnvironmentVariables["MUSED_PROXY"] = proxy == "system" ? "" : Normalize(proxy);
            si.EnvironmentVariables["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules") + ";" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsPowerShell\Modules");
            using (var p = Process.Start(si))
            {
                p.BeginErrorReadLine();
                if (!p.WaitForExit(25000))
                    throw new IOException("Windows 应用服务响应超时，请确认 Muse 状态。");
                if (p.ExitCode != 0)
                    throw new IOException("无法调用 Windows 商店版 Muse，请检查安装状态和 Windows PowerShell。");
                return p.StandardOutput.ReadToEnd().Trim();
            }
        }

        public static string Stamp(Process p)
        {
            return p.Id + " " + p.StartTime.Ticks;
        }

        public static void Preflight(string proxy)
        {
            if (Socks.Is(proxy))
            {
                using (var connection = new Socks(proxy).Connect(null, 0))
                {
                }
            }
            else
                Probe(proxy);
            Version = Shell("check", "system");
            if (!Directory.Exists(Live))
                throw new IOException("找不到 Muse 的本地目录，请从开始菜单启动一次 Muse。");
        }

        public static void Focus()
        {
            Process.Start("explorer.exe", @"shell:AppsFolder\" + Family + "!App");
        }

        public static void Launch(Store s, string route)
        {
            if (s.C.Pending != null)
                throw new IOException("资料切换尚未完成。");
            try
            {
                Shell("start", ProxyRuntime.Start(route));
            }
            catch
            {
                ProxyRuntime.Reset();
                throw;
            }

            for (int i = 0; i < 80; i++)
            {
                Thread.Sleep(300);
                var p = Running();
                if (p == null)
                    continue;
                if (p.MainWindowHandle == IntPtr.Zero || !p.Responding)
                {
                    p.Dispose();
                    continue;
                }
                ProxyRuntime.Attach(p);
                s.C.LastLaunch = Stamp(p);
                if (!ProxyRuntime.Active) p.Dispose();
                s.C.LastProxy = route;
                s.C.Current.Last = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                s.Save();
                return;
            }

            var pending = Running();
            if (pending == null)
                ProxyRuntime.Reset();
            else
                ProxyRuntime.Attach(pending);
            throw new IOException("未检测到 Muse 主窗口。当前配置已保留，可重试启动或切回原账号。");
        }

        public static void Run(Store s, string target, bool restart, Action<string> report)
        {
            if (s.C.Pending != null)
                throw new IOException("请先恢复中断的切换。");
            if (target == s.C.Active && IsRunning() && !restart)
            {
                Focus();
                report("已唤起 Muse。修改代理后需重启生效。");
                return;
            }

            var a = s.C.Items.Single(x => x.Id == target && !x.Archived);
            string proxy = s.C.Route(a);
            if (!Socks.Is(proxy))
                proxy = Normalize(proxy);
            report("检查安装和代理…");
            Preflight(proxy);
            report("正在退出 Muse 并等待资料释放…");
            Stop();
            ProxyRuntime.Reset();
            if (target != s.C.Active)
            {
                report("正在切换本地资料…");
                s.Switch(target);
            }

            report("正在启动 Muse…");
            Launch(s, proxy);
            report("已启动「" + a.Name + "」。若出现登录页，请在 Muse 中登录。");
        }
    }
}
