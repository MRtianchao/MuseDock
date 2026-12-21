using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;

namespace MuseDock
{
    public partial class App
    {
        static void Assert(bool val, string msg)
        {
            if (!val)
                throw new Exception(msg);
            Console.WriteLine("PASS " + msg);
        }

        void Draw(string name)
        {
            var panel = (Grid)win.Content;
            panel.Background = win.Background;
            panel.Measure(new Size(940, 670));
            panel.Arrange(new Rect(0, 0, 940, 670));
            panel.UpdateLayout();
            var img = new RenderTargetBitmap(940, 670, 96, 96, PixelFormats.Pbgra32);
            img.Render(panel);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var f = File.Create(name + ".png"))
                enc.Save(f);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length == 1 && args[0] == "--check-network")
                {
                    var info = ProxyRuntime.Inspect("socks5://127.0.0.1:7897");
                    Assert(info.Contains(" ms") && info.Contains("IP"), "SOCKS5 HTTPS exit lookup");
                    return 0;
                }

                if (args.Length == 1 && args[0] == "--idle-child")
                {
                    System.Threading.Thread.Sleep(1600);
                    return 0;
                }
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                var app = new Application();
                var baseDir = Path.Combine(Environment.CurrentDirectory, "sandbox-" + Guid.NewGuid().ToString("N"));
                var live = Path.Combine(baseDir, "LocalState");
                Directory.CreateDirectory(live);
                bool busy = false;
                var store = new Store(Path.Combine(baseDir, "dock"), live, () => busy);
                var c = store.C;
                Assert(c.Proxy == "system", "new installs use system networking");
                var first = c.Current;
                var second = new Account
                {
                    Name = "个人账号",
                    Note = "独立配置",
                    Proxy = "system"
                };
                c.Items.Add(second);
                c.Items.Add(new Account { Name = "测试环境", Proxy = "http://127.0.0.1:8888" });
                store.Save();
                Action<string> populate = name =>
                {
                    File.WriteAllText(Path.Combine(live, "state.txt"), name);
                    Directory.CreateDirectory(Path.Combine(live, "WebView2"));
                    File.WriteAllText(Path.Combine(live, "WebView2", "inner.txt"), name);
                };
                Func<string, bool> same = name => File.ReadAllText(Path.Combine(live, "state.txt")) == name && File.ReadAllText(Path.Combine(live, "WebView2", "inner.txt")) == name;
                populate("A");
                store.Switch(second.Id);
                Assert(!Directory.EnumerateFileSystemEntries(live).Any(), "fresh profile");
                populate("B");
                store.Switch(first.Id);
                Assert(same("A"), "A restored");
                store.Switch(second.Id);
                Assert(same("B"), "B isolated");
                store.Switch(first.Id);
                busy = true;
                try
                {
                    store.Switch(second.Id);
                }
                catch (IOException)
                {
                }

                busy = false;
                Assert(same("A") && store.C.Active == first.Id, "running app blocks move");
                for (int phase = 1; phase <= 4; phase++)
                {
                    int n = 0;
                    store.Step = () =>
                    {
                        if (++n == phase)
                            throw new IOException("simulated fault");
                    };
                    try
                    {
                        store.Switch(second.Id);
                    }
                    catch (IOException)
                    {
                    }

                    Assert(store.C.Active == first.Id && store.C.Pending == null && same("A"), "rollback " + phase);
                }

                store.Step = delegate
                {
                };
                string other = store.Park(second.Id);
                string prev = store.Park(first.Id);
                var t = new Transfer
                {
                    From = first.Id,
                    To = second.Id,
                    Outgoing = new[]
                    {
                        "state.txt",
                        "WebView2"
                    },
                    Incoming = new[]
                    {
                        "state.txt",
                        "WebView2"
                    }
                };
                store.C.Pending = t;
                store.Save();
                File.Move(Path.Combine(live, "state.txt"), Path.Combine(prev, "state.txt"));
                var r = new Store(store.Home, live, () => false);
                r.Recover();
                Assert(same("A") && r.C.Pending == null, "recovery after abrupt shutdown");
                r.Switch(second.Id);
                Assert(same("B"), "target retained");
                r.Switch(first.Id);
                var j = new Transfer
                {
                    From = first.Id,
                    To = second.Id,
                    Outgoing = new[]
                    {
                        "state.txt",
                        "WebView2"
                    },
                    Incoming = new[]
                    {
                        "state.txt",
                        "WebView2"
                    },
                    Restoring = true
                };
                r.C.Pending = j;
                r.Save();
                File.Move(Path.Combine(live, "state.txt"), Path.Combine(prev, "state.txt"));
                Directory.Move(Path.Combine(live, "WebView2"), Path.Combine(prev, "WebView2"));
                Directory.Move(Path.Combine(other, "WebView2"), Path.Combine(live, "WebView2"));
                r = new Store(store.Home, live, () => false);
                r.Recover();
                Assert(same("A") && r.C.Pending == null, "crash during restore");
                string dir = Path.Combine(live, "auth", "muse.auth.tokens");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "dummy"), "mock");
                r.Switch(second.Id);
                Assert(Directory.Exists(Path.Combine(prev, "auth", "muse.auth.tokens")) && !Directory.Exists(dir), "directory parked");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "dummy"), "mock-B");
                r.Switch(first.Id);
                Assert(File.ReadAllText(Path.Combine(dir, "dummy")) == "mock" && File.ReadAllText(Path.Combine(other, "auth", "muse.auth.tokens", "dummy")) == "mock-B", "nested profile isolation");
                Assert(Host.Normalize("127.0.0.1:7897") == "http://127.0.0.1:7897", "proxy default");
                foreach (var v in new[]
                {
                    "http://a:b@localhost:8",
                    "https://bad",
                    "evil'cmd",
                    "http://bad:0",
                    "127.0.0.1:99999",
                    "x/path"
                }

                )
                {
                    bool caught = false;
                    try
                    {
                        Host.Normalize(v);
                    }
                    catch
                    {
                        caught = true;
                    }

                    Assert(caught, "invalid address rejected");
                }

                ProxyTests(r);
                var gui = new App();
                gui.Build(r);
                gui.Draw("dashboard");
                gui.Settings();
                gui.Draw("settings");
                gui.Hide();
                gui.Edit(new Account { Name = "测试账号", Proxy = "socks5://proxy.example.com:1080" });
                gui.Draw("edit");
                gui.Hide();
                gui.Get<TextBox>("Search").Text = "个人";
                Assert(gui.Get<StackPanel>("Rows").Children.Count == 1, "search");
                Assert(!r.C.ExitOnClose,"default X hides to tray for existing configurations");
                var opts=gui.TrayAccounts();
                Assert(opts.Count==3,"tray lists accounts independently of search");
                opts[2].Archived=true;
                Assert(gui.TrayAccounts().Count==2,"archive filtered from tray");
                opts[2].Archived=false;
                Account chosen=null;
                gui.testRun=a=>chosen=a;
                gui.TrayAction(LaunchCommand,opts);
                Assert(chosen==r.C.Current,"tray launches current account");
                gui.TrayAction(FirstProfile+1,opts);
                Assert(chosen==opts[1],"switch routes selected account");
                gui.working=true;
                gui.TrayAction(LaunchCommand,opts);
                Assert(chosen==opts[1],"tray blocks concurrent actions");
                gui.working=false;
                r.C.ExitOnClose=true;r.Save();r.Load();
                Assert(r.C.ExitOnClose,"exit preference persisted");
                r.C.ExitOnClose=false;r.Save();
                if(args.Contains("--tray"))
                {
                    gui.win.ShowActivated=false;
                    gui.win.Show();
                    Assert(gui.trayReady && gui.Notify(1),"Explorer accepted native icon");
                    var menu=gui.CreateTrayMenu(gui.TrayAccounts());
                    Assert(menu!=IntPtr.Zero && DestroyMenu(menu),"native menu created and released");
                    gui.win.Close();
                    gui.win.Dispatcher.Invoke(new Action(()=>{}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert(!gui.win.IsVisible && gui.trayReady,"X hides window and retains tray");
                    bool handled=false;
                    gui.TrayHook(gui.handle,TrayMessage,new IntPtr(1),new IntPtr(0x203),ref handled);
                    gui.win.Dispatcher.Invoke(new Action(()=>{}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert(gui.win.IsVisible && handled,"double click restores window");
                    gui.win.Close();
                    gui.win.Dispatcher.Invoke(new Action(()=>{}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }
                var start = new System.Diagnostics.ProcessStartInfo(typeof(App).Assembly.Location, "--idle-child")
                { UseShellExecute=false, CreateNoWindow=true };
                using (var child = System.Diagnostics.Process.Start(start))
                {
                    int scans = 0;
                    gui.testProcess = () => { scans++; return child.HasExited ? null : System.Diagnostics.Process.GetProcessById(child.Id); };
                    ProxyRuntime.Start("socks5://127.0.0.1:1080");
                    ProxyRuntime.Attach(System.Diagnostics.Process.GetProcessById(child.Id));
                    gui.Update();
                    gui.Update();
                    Assert(scans == 1 && gui.observed != null, "process watcher reuses existing subscription");
                    Assert(ProxyRuntime.Active, "SOCKS relay stays active while owner runs");
                    var frame = new System.Windows.Threading.DispatcherFrame();
                    var timeout = new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(6)};
                    timeout.Tick += (o,e) => frame.Continue=false;
                    timeout.Start();
                    gui.observed.Exited += (o,e)=>gui.win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));

                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    timeout.Stop();
                    Assert(!ProxyRuntime.Active && gui.observed==null && !gui.quitting, "exit event releases relay without closing dock");
                }
                if(args.Contains("--tray"))Assert(gui.trayReady && !gui.win.IsVisible,"tray remains after relay stops");
                gui.TrayAction(QuitCommand,gui.TrayAccounts());
                Assert(gui.quitting && !gui.trayReady,"explicit exit releases tray icon");
                Console.WriteLine("ALL TESTS PASSED");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}
