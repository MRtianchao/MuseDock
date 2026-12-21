using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace MuseDock
{
    public partial class App
    {
        const string WakeName = @"Local\MuseDock.Show.1";
        const int TrayMessage = 0x8000 + 72;
        const int RestoreCommand = 1, LaunchCommand = 2, SettingsCommand = 3, QuitCommand = 4, FirstProfile = 100;
        bool quitting, trayReady, shellEnding=false, rowsReleased;
        IntPtr handle, smallIcon;
        int taskbarMessage;
        HwndSource source;
        RegisteredWaitHandle waiter=null;
        EventWaitHandle wake=null;

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct TrayData
        {
            public int Size;
            public IntPtr Window;
            public int Id, Flags, Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Tip;
            public int State, Mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=256)] public string Info;
            public int Timeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string Title;
            public int InfoFlags;
            public Guid Guid;
            public IntPtr Balloon;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Position { public int X,Y; }

        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern bool Shell_NotifyIcon(int method, ref TrayData data);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern bool AppendMenu(IntPtr menu, uint flags, IntPtr id, string label);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Position point);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr args);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int msg, IntPtr w, IntPtr l);

        bool Notify(int method)
        {
            var data=new TrayData {Size=Marshal.SizeOf(typeof(TrayData)), Window=handle,
                Id=1,Flags=7, Callback=TrayMessage,Icon=smallIcon,Tip="Muse Dock  ·  双击打开，右键管理账号"};
            return Shell_NotifyIcon(method,ref data);
        }

        void InstallTray()
        {
            handle=new WindowInteropHelper(win).Handle;
            source=HwndSource.FromHwnd(handle);
            taskbarMessage=RegisterWindowMessage("TaskbarCreated");
            source.AddHook(TrayHook);
            ExtractIconEx(typeof(App).Assembly.Location,0,IntPtr.Zero,out smallIcon,1);
            trayReady=smallIcon!=IntPtr.Zero && Notify(0);
            if(!trayReady) Info("系统托盘不可用，关闭时将保留在任务栏。");
#if !TEST
            wake=new EventWaitHandle(false,EventResetMode.AutoReset,WakeName);
            waiter=ThreadPool.RegisterWaitForSingleObject(wake,(o,t)=>{
                if(!win.Dispatcher.HasShutdownStarted)
                    win.Dispatcher.BeginInvoke(new Action(RestoreWindow));
            },null,Timeout.Infinite,false);
#endif
        }

        void DisposeTray()
        {
            if(waiter!=null)waiter.Unregister(null);
            if(wake!=null)wake.Dispose();
            if(trayReady)Notify(2);
            trayReady=false;
            if(source!=null && !source.IsDisposed)source.RemoveHook(TrayHook);
            if(smallIcon!=IntPtr.Zero)DestroyIcon(smallIcon);
            smallIcon=IntPtr.Zero;
        }

        IntPtr TrayHook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg==taskbarMessage && msg!=0)
            {
                trayReady=smallIcon!=IntPtr.Zero && (Notify(0)||Notify(1));
                if(!trayReady && !win.IsVisible)win.Dispatcher.BeginInvoke(new Action(RestoreWindow));
            }
            else if(msg==TrayMessage && w.ToInt64()==1)
            {
                handled=true;
                int action=(int)l.ToInt64();
                if(action==0x203)win.Dispatcher.BeginInvoke(new Action(RestoreWindow));
                if(action==0x205 || action==0x7B)win.Dispatcher.BeginInvoke(new Action(()=>Guard(Popup)));
            }
            return IntPtr.Zero;
        }

        void RestoreWindow()
        {
            if(quitting || shellEnding)return;
            if(rowsReleased && !working){rowsReleased=false;Render();}
            if(!win.IsVisible)win.Show();
            if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;
            win.Activate();
            SetForegroundWindow(handle);
            if(!working)Guard(Update);
        }

        void ToTray()
        {
            if(quitting || shellEnding)return;
            trayReady=smallIcon!=IntPtr.Zero && (Notify(1)||Notify(0));
            if(trayReady)
            {
                win.Hide();
                // Drop the visual tree of account cards, but preserve search and unsaved form fields.
                if (!working)
                {
                    Get<StackPanel>("Rows").Children.Clear();
                    rowsReleased=true;
                }
            }
            else win.WindowState=WindowState.Minimized;
        }

        bool ModalOpen {get{return Get<Grid>("Shade").Visibility==Visibility.Visible;}}
        List<Account> TrayAccounts()
        {
            return s.C.Items.Where(a=>!a.Archived).ToList();
        }

        static void Item(IntPtr menu, int id, string label, bool disabled=false, bool marked=false)
        {
            AppendMenu(menu,(disabled?1u:0u)|(marked?8u:0u),new IntPtr(id),label.Replace("&","&&"));
        }

        IntPtr CreateTrayMenu(List<Account> accounts)
        {
            var menu=CreatePopupMenu();
            bool blocked=working || s.C.Pending!=null || ModalOpen;
            Item(menu,RestoreCommand,"打开 Muse Dock");
            Item(menu,LaunchCommand,"启动 / 唤起 Muse",blocked);
            IntPtr profiles=CreatePopupMenu();
            for(int i=0;i<accounts.Count;i++)
            {
                bool active=accounts[i].Id==s.C.Active;
                Item(profiles,FirstProfile+i,accounts[i].Name,active,active);
            }
            AppendMenu(menu,0x10u|(blocked||accounts.Count<2?1u:0u),profiles,"切换账号");
            Item(menu,SettingsCommand,"代理与设置",blocked);
            AppendMenu(menu,0x800,IntPtr.Zero,null);
            Item(menu,QuitCommand,"退出 Muse Dock",working);
            return menu;
        }

        void Popup()
        {
            if(quitting || shellEnding)return;
            var accounts=working?new List<Account>():TrayAccounts();
            var menu=CreateTrayMenu(accounts);
            int selected;
            try
            {
                Position point;
                if(!GetCursorPos(out point))return;
                SetForegroundWindow(handle);
                selected=TrackPopupMenuEx(menu,0x102,point.X,point.Y,handle,IntPtr.Zero);
                PostMessage(handle,0,IntPtr.Zero,IntPtr.Zero);
            }
            finally {DestroyMenu(menu);}
            if(selected!=0)TrayAction(selected,accounts);
        }

        void TrayAction(int selected,List<Account> accounts)
        {
            if(selected==RestoreCommand){RestoreWindow();return;}
            if(working)return;
            if(selected==QuitCommand){RequestExit();return;}
            if(s.C.Pending!=null || ModalOpen){RestoreWindow();return;}
            if(selected==SettingsCommand){RestoreWindow();Settings();return;}
            if(selected==LaunchCommand){Run(s.C.Current,false);return;}
            int i=selected-FirstProfile;
            if(i>=0 && i<accounts.Count && !accounts[i].Archived && accounts[i].Id!=s.C.Active)
                Run(accounts[i],false);
        }

        bool ConfirmExit()
        {
            if(!ProxyRuntime.Active)return true;
            return MessageBox.Show("Muse 正在使用 SOCKS5 转发。退出 Muse Dock 将断开代理连接，Muse 本身会继续运行。确定退出吗？",
                "退出 Muse Dock",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        void RequestExit()
        {
            if(working || !ConfirmExit())return;
            quitting=true;
            win.Close();
        }
        void HandleClosing(object sender,System.ComponentModel.CancelEventArgs e)
        {
            if(quitting || shellEnding)return;
            if(working || !s.C.ExitOnClose)
            {
                e.Cancel=true;
                win.Dispatcher.BeginInvoke(new Action(ToTray));
                return;
            }
            if(!ConfirmExit())e.Cancel=true;
            else quitting=true;
        }
    }
}
