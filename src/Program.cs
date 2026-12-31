using System;
using System.Windows;
using System.Threading;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    internal static class Program
    {
        internal const string VersionText=ReleaseInfo.Product+"   "+ReleaseInfo.DisplayVersion;
        internal const string WindowTitle=ReleaseInfo.Caption;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint msg,IntPtr w,IntPtr l);

        // MainWindowHandle skips hidden windows. FindWindow can reach the tray resident too.
        internal static bool WakeExisting(string title)
        {
            var hwnd=FindWindow(null,title);
            uint pid;
            if(hwnd==IntPtr.Zero||DesktopShell.RestoreMessage==0||GetWindowThreadProcessId(hwnd,out pid)==0)return false;
            AllowSetForegroundWindow(pid);
            return PostMessage(hwnd,DesktopShell.RestoreMessage,IntPtr.Zero,IntPtr.Zero);
        }
        [STAThread]
        public static int Main(string[] args)
        {
            if(args.Length>0&&args[0]==UpdateInstaller.Flag)return ReleaseInfo.LocalTest?2:UpdateInstaller.Run(args);
            if(args.Length==1&&args[0]==BoomWorker.Flag)
            {
                int status=1;
                var capture=new Thread(new ThreadStart(delegate{status=BoomWorker.Run();}));
                capture.SetApartmentState(ApartmentState.MTA);capture.Start();capture.Join();return status;
            }
            bool first,login=LoginStart.IsLogin(args);
            using (var guard=new Mutex(true,ReleaseInfo.MutexName,out first))
            {
                if(!first)
                {
                    if(login)return 0;
                    if(ReleaseInfo.LocalTest&&!WakeExisting(ReleaseInfo.Caption+" · 本地测试"))
                    {
                        MessageBox.Show("已有 PolarDeck 在运行。请先在原窗口按 Ctrl+Q 完全退出，再打开本地测试版。",
                            "PolarDeck 本地测试",MessageBoxButton.OK,MessageBoxImage.Information);
                    }
                    else if(!ReleaseInfo.LocalTest&&!WakeExisting(WindowTitle))WakeExisting(ReleaseInfo.LegacyCaption);
                    return 0;
                }
                try
                {
                    AppPaths.Prepare();
                    var app=new Application();
                    var preferences=new Preferences(System.IO.Path.Combine(DeviceFiles.Root,"preferences.txt"));
                    preferences.LoadLegacy();
                    preferences.Load();U.Theme(preferences.Dark);
                    var desk=new Desk(null,preferences);
                    desk.ConfigureStartup();
                    desk.RememberProducts();
                    desk.EnableDevices();
                    if(!ReleaseInfo.LocalTest)desk.EnableSoftwareUpdates();
                    app.SessionEnding+=delegate{desk.EndSession();};
                    app.MainWindow=desk;
                    int status=login&&desk.StartInTray()?app.Run():app.Run(desk);
                    if(status==0&&!ReleaseInfo.LocalTest)desk.InstallOnExit();
                    return status;
                }
                catch(Exception ex)
                {
                    MessageBox.Show("PolarDeck 暂时无法启动或继续运行。\n\n"+ex.GetBaseException().Message,
                        ReleaseInfo.Product,MessageBoxButton.OK,MessageBoxImage.Error);
                    return 1;
                }
                finally{guard.ReleaseMutex();}
            }
        }
    }
}
