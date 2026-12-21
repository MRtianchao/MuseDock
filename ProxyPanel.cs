using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MuseDock
{
    public partial class App
    {
        static string ShowRoute(string p)
        {
            if (p == "system")
                return "跟随系统";
            if (Socks.Is(p))
                return "S5 · " + Socks.Address(p).Substring(9);
            return p.Replace("http://", "");
        }

        Func<string> ProxyOptions(Panel f, string current, bool global)
        {
            var label = Text(global ? "默认代理" : "此账号的代理", 13, "#2B405E", true);
            label.Margin = Gap(12);
            f.Children.Add(label);
            string[] names =
            {
                "默认",
                "系统",
                "HTTP",
                "SOCKS5"
            };
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = Gap(10)
            };
            f.Children.Add(row);
            var modes = new RadioButton[4];
            int selected = current == "" ? 0 : current == "system" ? 1 : Socks.Is(current) ? 3 : 2;
            for (int i = global ? 1 : 0; i < 4; i++)
            {
                modes[i] = new RadioButton
                {
                    Content = names[i],
                    Margin = new Thickness(0, 0, 18, 0),
                    IsChecked = i == selected,
                    Tag = i
                };
                row.Children.Add(modes[i]);
            }

            var fields = new StackPanel();
            f.Children.Add(fields);
            string http = selected == 2 ? current : "http://127.0.0.1:7897";
            string socks = selected == 3 ? Socks.Address(current).Substring(9) : "";
            Socks old = null;
            if (selected == 3)
                try
                {
                    old = new Socks(current);
                }
                catch
                {
                }

            var address = Field(fields, "代理地址（主机:端口）", selected == 3 ? socks : http, 255);
            var auth = new StackPanel();
            fields.Children.Add(auth);
            var user = Field(auth, "SOCKS5 用户名（无认证可留空）", old == null ? "" : old.User, 255);
            var caption = Text("密码（使用 Windows 当前用户加密保存）", 13, "#2B405E", true);
            caption.Margin = Gap(12);
            auth.Children.Add(caption);
            var password = new PasswordBox
            {
                Padding = new Thickness(10, 7, 10, 7),
                Margin = Gap(5),
                MaxLength = 255,
                BorderBrush = ColorOf("#CBD6E6"),
                Password = old == null ? "" : old.Password
            };
            auth.Children.Add(password);
            var actions = new DockPanel
            {
                Margin = Gap(12)
            };
            f.Children.Add(actions);
            var test = Btn("检测出口", delegate
            {
            });
            DockPanel.SetDock(test, Dock.Right);
            actions.Children.Add(test);
            var status = Text("", 12, "#365377");
            status.TextWrapping = TextWrapping.Wrap;
            status.Margin = new Thickness(0, 0, 6, 0);
            actions.Children.Add(status);
            Description(f, "检测将访问 api.country.is，显示出口 IP、国家或地区及 HTTPS 请求耗时。");
            Func<string> result = () =>
            {
                if (selected == 0)
                    return "";
                if (selected == 1)
                    return "system";
                if (selected == 2)
                    return Host.Normalize(address.Text);
                if (Socks.Is(current) && old == null && current.Contains("#") && user.Text == "" && password.Password == "")
                    throw new InvalidOperationException("原凭据无法解密，请重新输入或改用其他代理。");
                if (old != null && address.Text == socks && user.Text == old.User && password.Password == old.Password)
                    return current;
                return Socks.Pack(address.Text, user.Text, password.Password);
            };
            int version = 0;
            Action update = () =>
            {
                version++;
                fields.Visibility = selected >= 2 ? Visibility.Visible : Visibility.Collapsed;
                auth.Visibility = selected == 3 ? Visibility.Visible : Visibility.Collapsed;
                status.Text = selected == 0 ? "跟随默认 · " + ShowRoute(s.C.Proxy) : selected == 1 ? "跟随 Windows 系统设置" : selected == 3 ? "S5 认证在传输中不加密，请使用可信代理。" : "HTTP 代理不支持账号密码。";
            };
            foreach (RadioButton rb in row.Children)
                rb.Checked += (o, e) =>
                {
                    if (selected == 3)
                        socks = address.Text;
                    if (selected == 2)
                        http = address.Text;
                    selected = (int)((RadioButton)o).Tag;
                    address.Text = selected == 3 ? socks : http;
                    update();
                };
            address.TextChanged += (o, e) =>
            {
                if (selected == 3 && address.Text != socks)
                {
                    password.Clear();
                    user.Clear();
                }

                update();
            };
            user.TextChanged += (o, e) => update();
            password.PasswordChanged += (o, e) => update();
            test.Click += async (o, e) =>
            {
                int request = ++version;
                try
                {
                    string route = result();
                    if (route == "")
                        route = s.C.Proxy;
                    test.IsEnabled = false;
                    status.Text = "检测中…";
                    string info = await Task.Run(() => ProxyRuntime.Inspect(route));
                    if (version == request)
                        status.Text = info;
                }
                catch (Exception err)
                {
                    if (version == request)
                        status.Text = err.Message;
                }
                finally
                {
                    test.IsEnabled = true;
                }
            };
            update();
            return result;
        }
    }
}
