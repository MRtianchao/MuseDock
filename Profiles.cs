using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Web.Script.Serialization;

namespace MuseDock
{
    public class Account
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "", Note = "", Proxy = "", Last = "";
        public bool Archived = false;
    }

    public class Transfer
    {
        public string From, To;
        public string[] Outgoing, Incoming;
        public bool Restoring;
    }

    public class Config
    {
        public List<Account> Items = new List<Account>();
        public string Active, Proxy = "system", LastLaunch = "", LastProxy = "";
        public Transfer Pending;
        public bool Quick = false;
        public bool ExitOnClose = false;
        [ScriptIgnore]
        public Account Current
        {
            get
            {
                return Items.Single(a => a.Id == Active);
            }
        }

        public string Route(Account a)
        {
            return a.Proxy == "" ? Proxy : a.Proxy;
        }
    }

    public class Store
    {
        public string Home, Live, Index;
        public Config C;
        public Func<bool> Busy;
        public Action Step = delegate
        {
        };
        static JavaScriptSerializer js = new JavaScriptSerializer();
        public Store(string home, string live, Func<bool> busy)
        {
            Home = home;
            Live = live;
            Busy = busy;
            Index = Path.Combine(Home, "accounts.json");
            if (!Directory.Exists(Home))
            {
                var id = WindowsIdentity.GetCurrent().User;
                var acl = new DirectorySecurity();
                acl.SetAccessRuleProtection(true, false);
                foreach (var sid in new[]
                {
                    id,
                    new SecurityIdentifier("S-1-5-18"),
                    new SecurityIdentifier("S-1-5-32-544")
                }

                )
                    acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.CreateDirectory(Home, acl);
            }

            Plain(Home);
            if (File.Exists(Index))
                Load();
            else
            {
                if (Directory.Exists(Path.Combine(home, "Profiles")) || File.Exists(Index + ".old"))
                    throw new IOException("缺少账号索引，已保留所有资料。请检查数据目录。");
                C = new Config();
                var first = new Account
                {
                    Name = "主账号",
                    Note = "原有 Muse 配置"
                };
                C.Items.Add(first);
                C.Active = first.Id;
                Save();
            }
        }

        static void Plain(string dir)
        {
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("不支持重定向的资料目录。");
        }

        static bool Valid(string s)
        {
            Guid g;
            return Guid.TryParseExact(s, "N", out g);
        }

        void Check()
        {
            if (C.Items.Count == 0 || C.Items.Any(a => !Valid(a.Id)) || C.Items.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != C.Items.Count || C.Current.Archived)
                throw new IOException("账号索引无效。");
            var t = C.Pending;
            if (t != null && (t.From != C.Active || !C.Items.Any(a => a.Id == t.To) || t.From == t.To || t.Incoming.Concat(t.Outgoing).Any(x => String.IsNullOrEmpty(x) || x == "." || x == ".." || x != Path.GetFileName(x) || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)))
                throw new IOException("切换记录无效。");
        }

        public void Load()
        {
            C = js.Deserialize<Config>(File.ReadAllText(Index));
            Check();
        }

        public void Save()
        {
            Check();
            string tmp = Index + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] b = Encoding.UTF8.GetBytes(js.Serialize(C));
                f.Write(b, 0, b.Length);
                f.Flush(true);
            }

            if (File.Exists(Index))
                File.Replace(tmp, Index, Index + ".old");
            else
                File.Move(tmp, Index);
        }

        public string Park(string id)
        {
            if (!Valid(id))
                throw new IOException("无效的账号编号。");
            string parent = Path.Combine(Home, "Profiles");
            Directory.CreateDirectory(parent);
            Plain(parent);
            string d = Path.Combine(parent, id);
            Directory.CreateDirectory(d);
            Plain(d);
            return d;
        }

        static string[] Names(string dir)
        {
            Plain(dir);
            return Directory.GetFileSystemEntries(dir).Select(p => Path.GetFileName(p)).ToArray();
        }

        void Idle()
        {
            if (Busy())
                throw new IOException("Muse 或其组件仍在运行，请完全退出后重试。");
        }

        void Move(string from, string to, string name)
        {
            string a = Path.Combine(from, name), b = Path.Combine(to, name);
            if (File.Exists(b) || Directory.Exists(b))
                throw new IOException("发现重复文件，已暂停切换，未覆盖任何文件。");
            Plain(a);
            if (Directory.Exists(a))
                Directory.Move(a, b);
            else
                File.Move(a, b);
            Step();
        }

        static void Verify(string d, string[] names)
        {
            if (!new HashSet<string>(Names(d), StringComparer.OrdinalIgnoreCase).SetEquals(names))
                throw new IOException("切换期间资料目录发生变化。");
        }

        void Undo(string src, string dst, string[] names)
        {
            foreach (var n in names)
            {
                string a = Path.Combine(src, n), b = Path.Combine(dst, n);
                if (File.Exists(a) || Directory.Exists(a))
                    Move(src, dst, n);
                else if (!File.Exists(b) && !Directory.Exists(b))
                    throw new IOException("恢复时发现资料缺失，已停止操作。");
            }
        }

        public void Recover()
        {
            Load();
            var t = C.Pending;
            if (t == null)
                return;
            Idle();
            Plain(Live);
            var src = Park(t.From);
            var dst = Park(t.To);
            if (t.Restoring)
            {
                Undo(Live, dst, t.Incoming);
                Verify(Live, new string[0]);
                Verify(dst, t.Incoming);
                t.Restoring = false;
                Save();
            }

            Undo(src, Live, t.Outgoing);
            Verify(Live, t.Outgoing);
            Verify(src, new string[0]);
            C.Pending = null;
            Save();
        }

        public void Switch(string id)
        {
            if (C.Pending != null)
                throw new IOException("请先恢复上次未完成的切换。");
            if (id == C.Active)
                return;
            if (!C.Items.Any(a => a.Id == id && !a.Archived))
                throw new IOException("目标账号不可用。");
            Idle();
            Plain(Live);
            var src = Park(C.Active);
            var dst = Park(id);
            Verify(src, new string[0]);
            var t = new Transfer
            {
                From = C.Active,
                To = id,
                Outgoing = Names(Live),
                Incoming = Names(dst)
            };
            C.Pending = t;
            Save();
            try
            {
                foreach (var n in t.Outgoing)
                    Move(Live, src, n);
                Verify(Live, new string[0]);
                Idle();
                t.Restoring = true;
                Save();
                foreach (var n in t.Incoming)
                    Move(dst, Live, n);
                Verify(Live, t.Incoming);
                Verify(dst, new string[0]);
                Idle();
                C.Active = id;
                C.Pending = null;
                C.LastLaunch = "";
                C.LastProxy = "";
                Save();
            }
            catch (Exception error)
            {
                try
                {
                    Recover();
                }
                catch (Exception recovery)
                {
                    Load();
                    throw new IOException("切换暂停。请勿启动 Muse，请先恢复资料。\n" + recovery.Message);
                }

                throw new IOException("切换未完成，已还原原账号。\n" + error.Message);
            }
        }
    }
}
