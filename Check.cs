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
