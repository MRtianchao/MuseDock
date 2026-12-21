using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;

using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.Reflection;

namespace MuseDock
{
    public partial class App
    {
        Window win;
        Store s;
        bool working, archives;
        Process observed;

        T Get<T>(string name)
            where T : FrameworkElement
        {
            return (T)win.FindName(name);
        }

        static Brush ColorOf(string color)
        {
            return (Brush)new BrushConverter().ConvertFromString(color);
        }

        static TextBlock Text(string t, double size, string color, bool bold = false)
        {
            return new TextBlock
            {
                Text = t,
                FontSize = size,
                Foreground = ColorOf(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        static Thickness Gap(double top)
        {
            return new Thickness(0, top, 0, 0);
        }

        Button Btn(string label, Action run, bool primary = false)
        {
            var b = new Button
            {
                Content = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (primary)
                b.Style = (Style)win.FindResource("primary");
            b.Click += (o, e) => Guard(run);
            return b;
        }

        void Guard(Action fn)
        {
            try
            {
                fn();
            }
            catch (Exception ex)
            {
                Error(ex);
            }
        }

        void Error(Exception ex)
        {
            if (!win.IsVisible && handle != IntPtr.Zero && !quitting) RestoreWindow();
            MessageBox.Show(win, ex.Message, "Muse Dock", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void Info(string text)
        {
            Get<TextBlock>("Status").Text = text;
            Get<TextBlock>("Status").ToolTip = text;
        }

        void On(string name, Action fn)
        {
            Get<Button>(name).Click += (o, e) => Guard(fn);
        }

        void Hide()
        {
            Get<Grid>("Shade").Visibility = Visibility.Collapsed;
            Get<StackPanel>("Form").Children.Clear();
            Get<Grid>("Body").IsEnabled = true;
        }

        StackPanel Form(string title)
        {
            var f = Get<StackPanel>("Form");
            f.Children.Clear();
            f.Children.Add(Text(title, 21, "#172848", true));
            Get<Grid>("Body").IsEnabled = false;
            Get<Grid>("Shade").Visibility = Visibility.Visible;
            return f;
        }

        void Description(Panel f, string content)
        {
            var note = Text(content, 13, "#657893");
            note.Margin = Gap(9);
            note.TextWrapping = TextWrapping.Wrap;
            note.LineHeight = 21;
            f.Children.Add(note);
        }

        TextBox Field(Panel f, string label, string value, int max)
        {
            var cap = Text(label, 13, "#2B405E", true);
            cap.Margin = Gap(14);
            f.Children.Add(cap);
            var input = new TextBox
            {
                Text = value,
                MaxLength = max,
                Margin = Gap(5)
            };
            f.Children.Add(input);
            return input;
        }

        StackPanel Actions(Panel f)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = Gap(21)
            };
            f.Children.Add(row);
            return row;
        }

        void Put(Panel parent, Button b)
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            parent.Children.Add(b);
        }

        void Save()
        {
            try
            {
                s.Save();
            }
            catch
            {
                s.Load();
                Refresh();
                throw;
            }

            Hide();
            Refresh();
            Info("已保存。已运行的 Muse 需要重启才能应用新代理。");
        }

        void Settings()
        {
            var f = Form("代理与设置");
            var proxy = ProxyOptions(f, s.C.Proxy, true);
            var tray = new CheckBox
            {
                Content = "点击 × 隐藏到系统托盘（取消勾选则直接退出）",
                IsChecked = !s.C.ExitOnClose, Margin = Gap(16)
            };
            f.Children.Add(tray);
            Description(f,"双击托盘图标恢复窗口，右键切换账号或退出。退出会停止 S5 转发。");
            var quick = new CheckBox
            {
                Content = "切换和重启时不再询问",
                IsChecked = s.C.Quick,
                Margin = Gap(16)
            };
            f.Children.Add(quick);
            Description(f, "切换时会退出 Muse，包括留在托盘的进程。请先保存工作并等待任务结束。");
            var dir = Btn("打开本地资料目录", () => Process.Start("explorer.exe", s.Home));
            dir.Margin = Gap(16);
            dir.HorizontalAlignment = HorizontalAlignment.Left;
            f.Children.Add(dir);
            Description(f, "账号数据仅保存在本机，请勿分享资料目录。当前使用的资料保留在 Muse 官方目录。");
            var actions = Actions(f);
            Put(actions, Btn("取消", Hide));
            Put(actions, Btn("保存设置", () =>
            {
                s.C.Proxy = proxy();
                s.C.ExitOnClose = tray.IsChecked != true;
                s.C.Quick = quick.IsChecked == true;
                Save();
            }, true));
        }

        void Edit(Account a)
        {
            bool add = a == null;
            if (add)
                a = new Account();
            var f = Form(add ? "添加账号" : "编辑账号");
            if (add)
                Description(f, "新账号会使用独立的空白配置。首次切换后，请在 Muse 中完成登录。");
            var name = Field(f, "账号别名", a.Name, 32);
            var note = Field(f, "备注（选填）", a.Note, 70);
            var proxy = ProxyOptions(f, a.Proxy, false);
            Action<bool> submit = start =>
            {
                string title = name.Text.Trim();
                if (title.Length == 0)
                    throw new IOException("请填写账号别名。");
                if (s.C.Items.Any(x => x != a && String.Equals(x.Name, title, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("已有同名账号，请使用其他别名。");
                a.Proxy = proxy();
                a.Name = title;
                a.Note = note.Text.Trim();
                if (add)
                {
                    s.C.Items.Add(a);
                    archives = false;
                    Get<TextBox>("Search").Clear();
                }

                Save();
                if (add)
                    Info("已添加「" + title + "」，首次启动后请在 Muse 中登录。");
                if (start)
                    Run(a, false);
            };
            var buttons = Actions(f);
            if (!add && a.Id != s.C.Active)
                Put(buttons, Btn("归档", () =>
                {
                    a.Archived = true;
                    Save();
                    Info("已归档，账号资料仍保留在本机。");
                }));
            Put(buttons, Btn("取消", Hide));
            Put(buttons, Btn(add ? "仅添加" : "保存", () => submit(false), !add));
            if (add)
                Put(buttons, Btn("添加并切换", () => submit(true), true));
            name.Focus();
            name.SelectAll();
        }

        void InspectAccount(Account account)
        {
            string route = s.C.Route(account);
            var panel = Form("检测出口 · " + account.Name);
            Description(panel, "使用已保存的配置  " + ShowRoute(route));
            Description(panel, "点击检测将通过此配置请求 api.country.is。结果仅代表该请求，不会切换账号。");
            var message = Text("等待检测", 14, "#155AF0", true);
            message.TextWrapping = TextWrapping.Wrap;
            message.Margin = Gap(16);
            panel.Children.Add(message);
            var actions = Actions(panel);
            Put(actions, Btn("关闭", Hide));
            var begin = Btn("开始检测", delegate
            {
            }, true);
            Put(actions, begin);
            begin.Click += async (o, e) =>
            {
                begin.IsEnabled = false;
                message.Text = "正在检测出口…";
                try
                {
                    message.Text = await Task.Run(() => ProxyRuntime.Inspect(route));
                }
                catch (Exception err)
                {
                    message.Text = err.Message;
                }
                finally
                {
                    begin.IsEnabled = true;
                }
            };
        }

        void Render()
        {
            var list = Get<StackPanel>("Rows");
            list.Children.Clear();
            string q = Get<TextBox>("Search").Text.Trim();
            Get<TextBlock>("Hint").Visibility = q == "" ? Visibility.Visible : Visibility.Collapsed;
            var visible = s.C.Items.Where(a => a.Archived == archives).OrderByDescending(a => a.Id == s.C.Active).ToArray();
            Get<TextBlock>("Count").Text = (archives ? "已归档" : "本地账号") + "  " + visible.Length;
            Get<Button>("Archives").Content = archives ? "返回列表" : "已归档  " + s.C.Items.Count(x => x.Archived);
            foreach (var a in visible)
            {
                if ((a.Name + " " + a.Note).IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                bool current = a.Id == s.C.Active;
                var card = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = Brushes.White,
                    BorderBrush = ColorOf(current ? "#9DBCFF" : "#E0E6EF"),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 0, 10),
                    Padding = new Thickness(17, 14, 15, 14)
                };
                var row = new DockPanel();
                card.Child = row;
                list.Children.Add(card);
                var initial = Text(System.Globalization.StringInfo.GetNextTextElement(a.Name), 17, "#215BE0", true);
                initial.HorizontalAlignment = HorizontalAlignment.Center;
                var icon = new Border
                {
                    Width = 44,
                    Height = 44,
                    CornerRadius = new CornerRadius(22),
                    Background = ColorOf("#EAF1FF"),
                    Child = initial,
                    Margin = new Thickness(0, 0, 14, 0)
                };
                row.Children.Add(icon);
                var action = new StackPanel
                {
                    Orientation = Orientation.Horizontal
                };
                DockPanel.SetDock(action, Dock.Right);
                row.Children.Add(action);
                if (archives)
                    Put(action, Btn("恢复到列表", () =>
                    {
                        a.Archived = false;
                        Save();
                        Info("账号已恢复。");
                    }));
                else
                {
                    var probe = Btn("检测出口", () => InspectAccount(a));
                    probe.Padding = new Thickness(10, 8, 10, 8);
                    Put(action, probe);
                    Put(action, Btn("编辑", () => Edit(a)));
                    if (current)
                    {
                        var badge = Text("当前使用", 13, "#165BD3", true);
                        badge.HorizontalAlignment = HorizontalAlignment.Center;
                        action.Children.Add(new Border { Child = badge, Width = 104, Background = ColorOf("#EAF2FF"), Margin = new Thickness(8, 0, 0, 0), Height = 36, CornerRadius = new CornerRadius(8) });
                    }
                    else
                    {
                        var b = Btn("切换并启动", () => Run(a, false), true);
                        b.Width = 104;
                        Put(action, b);
                    }
                }

                var route = new StackPanel
                {
                    Width = 160,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 10, 0)
                };
                DockPanel.SetDock(route, Dock.Right);
                row.Children.Add(route);
                route.Children.Add(Text(ShowRoute(s.C.Route(a)), 13, "#334D73", true));
                var usage = Text(a.Proxy == "" ? "默认网络设置" : "独立网络设置", 12, "#72839D");
                usage.Margin = Gap(4);
                route.Children.Add(usage);
                var info = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center
                };
                info.Children.Add(Text(a.Name, 15, "#172848", true));
                string sub = a.Note.Length > 0 ? a.Note : (a.Last == "" ? "尚未通过本工具启动" : "上次启动  " + a.Last);
                var txt = Text(sub, 12, "#6A7B94");
                txt.Margin = Gap(4);
                txt.ToolTip = sub;
                info.Children.Add(txt);
                row.Children.Add(info);
            }

            if (list.Children.Count == 0)
            {
                var blank = Text(q != "" ? "没有匹配的账号" : "暂无归档账号", 15, "#7D8EA7");
                blank.Margin = Gap(36);
                blank.HorizontalAlignment = HorizontalAlignment.Center;
                list.Children.Add(blank);
            }
        }

        void ReleaseObserver()
        {
            if (observed == null) return;
            observed.Exited -= OnMuseExit;
            observed.Dispose();
            observed = null;
        }

        void OnMuseExit(object sender, EventArgs args)
        {
            win.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!Object.ReferenceEquals(sender, observed)) return;
                ReleaseObserver();
                if (!working) Guard(Update);
            }));
        }

#if TEST
        Func<Process> testProcess = () => null;
#endif
        Process Observe()
        {
            if (observed != null && !observed.HasExited) return observed;
            ReleaseObserver();
#if TEST
            observed = testProcess();
#else
            observed = Host.Running();
#endif
            if (observed != null)
            {
                observed.Exited += OnMuseExit;
                try { observed.EnableRaisingEvents = true; }
                catch (InvalidOperationException) { ReleaseObserver(); }
            }
            return observed;
        }

        void Update()
        {
            if (working)
                return;
            ProxyRuntime.Cleanup();

            var p = Observe();
            bool live = p != null;
            Get<TextBlock>("RunStatus").Text = live ? "Muse 运行中" : "Muse 未启动";
            Get<System.Windows.Shapes.Ellipse>("Led").Fill = ColorOf(live ? "#61E5B3" : "#9AABCE");
            Get<Button>("Launch").Content = live ? "打开 Muse" : "启动 Muse";
            Get<Button>("Restart").IsEnabled = live;
            string route = s.C.Route(s.C.Current), extra = "";
            if (live)
            {
                string key = Host.Stamp(p);
                if (key == s.C.LastLaunch)
                    extra = route == s.C.LastProxy ? (Socks.Is(route) ? (ProxyRuntime.Active ? "  ·  S5 转发中" : "  ·  转发已停止，请重启") : "  ·  已按此配置启动") : "  ·  重启后生效";
                else
                    extra = "  ·  从外部启动";
            }

            Get<TextBlock>("Route").Text = "启动代理    " + ShowRoute(route) + extra;
        }

        void Refresh()
        {
            Get<TextBlock>("Current").Text = s.C.Current.Name;
            if (!rowsReleased || win.IsVisible) { rowsReleased=false; Render(); }
            Update();
            if (s.C.Pending != null)
                Recovery();
        }

        void Recovery()
        {
            var f = Form("上次切换未完成");
            Description(f, "为保护原有数据，已暂停启动。请先退出 Muse，再恢复切换前的本地资料。");
            var buttons = Actions(f);
            Put(buttons, Btn("退出工具", RequestExit));
            Put(buttons, Btn("恢复资料", () =>
            {
                s.Recover();
                Hide();
                Refresh();
                Info("资料已恢复。");
            }, true));
        }

#if TEST
        Action<Account> testRun;
#endif
        void Run(Account a, bool restart)
        {
            if (working)
                return;
#if TEST
            if(testRun!=null){testRun(a);return;}
#endif
            bool close = Host.IsRunning() && (restart || s.C.Active != a.Id);
            if (close && !s.C.Quick)
            {
                if (!win.IsVisible || win.WindowState == WindowState.Minimized) RestoreWindow();
                var f = Form(restart ? "重启 Muse" : "切换到「" + a.Name + "」");
                Description(f, "工具会关闭 Muse 并结束残留的托盘进程，浏览器连接也可能中断。请先保存工作，等待任务结束。");
                var quick = new CheckBox
                {
                    Content = "以后直接切换或重启，不再询问",
                    Margin = Gap(16)
                };
                f.Children.Add(quick);
                var actions = Actions(f);
                Put(actions, Btn("取消", Hide));
                Put(actions, Btn(restart ? "确认重启" : "确认切换", () =>
                {
                    s.C.Quick = quick.IsChecked == true;
                    Save();
                    Execute(a, restart);
                }, true));
                return;
            }

            Execute(a, restart);
        }

        async void Execute(Account a, bool restart)
        {
            working = true;
            Get<Grid>("Body").IsEnabled = false;
            try
            {
                await Task.Run(() => Host.Run(s, a.Id, restart, msg => win.Dispatcher.Invoke(new Action(() => Info(msg)))));
            }
            catch (Exception ex)
            {
                Info("操作未完成，请检查当前账号和提示。");
                Error(ex);
                try
                {
                    s.Load();
                }
                catch
                {
                }
            }
            finally
            {
                working = false;
                Get<Grid>("Body").IsEnabled = true;
                Guard(Refresh);
            }
        }

        void Build(Store store)
        {
            s = store;
            win = (Window)XamlReader.Parse(Host.Resource("Main.xaml"));
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Muse.ico"))
            {
                var ico = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(frame => frame.PixelWidth).First();
                win.Icon = ico;
                Get<Image>("Logo").Source = ico;
            }

            On("Add", () => Edit(null));
            On("Settings", Settings);
            On("Launch", () => Run(s.C.Current, false));
            On("Restart", () => Run(s.C.Current, true));
            On("Archives", () =>
            {
                archives = !archives;
                Get<TextBox>("Search").Clear();
                Render();
            });
            Get<TextBox>("Search").TextChanged += (o, e) => Render();
            win.PreviewKeyDown += (o, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape && s.C.Pending == null && !working)
                    Hide();
            };
            win.SourceInitialized += (o,e) => InstallTray();
            win.Closing += HandleClosing;
            win.Activated += (o,e) => { if (!working) Guard(Update); };
            win.Closed += (o,e) => { DisposeTray(); ReleaseObserver(); ProxyRuntime.Reset(); };
            Info("点击 × 隐藏到托盘，双击托盘图标恢复，右键切号或退出。");
            Refresh();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr h, int c);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr h);
#if !TEST
        [STAThread]
        public static void Main()
        {
            bool own;
            using (var mutex = new Mutex(true, @"Local\MuseDock.1", out own))
            {
                if (!own)
                {
                    try
                    {
                        using (var signal = EventWaitHandle.OpenExisting(WakeName)) signal.Set();
                        return;
                    }
                    catch (WaitHandleCannotBeOpenedException) {}
                    foreach (var proc in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))
                    {
                        if (proc.MainWindowHandle != IntPtr.Zero)
                        {
                            ShowWindowAsync(proc.MainWindowHandle, 9);
                            SetForegroundWindow(proc.MainWindowHandle);
                            break;
                        }
                    }

                    return;
                }

                try
                {
                    // This static control panel does not need a resident D3D device.
                    RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                    var app = new Application();
                    var gui = new App();
                    gui.Build(new Store(Host.Home, Host.Live, Host.Busy));
                    app.SessionEnding += (o,e) => gui.shellEnding = true;
                    app.Run(gui.win);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Muse Dock", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
#endif
    }
}
