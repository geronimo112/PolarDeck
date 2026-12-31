using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        sealed class FakeTray : ITray
        {
            internal bool available=true,shown;
            internal int calls;
            public bool Ensure(){calls++;return shown=available;}
            public void Remove(){shown=false;}
        }
        void DispatchAll()
        {
            Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
        }
        // Exercise the real WPF close/cancel/show sequence and hidden HWND message.
        // Never display a test icon, activate a window or use the user's preferences.
        static Desk OffscreenDesk(Preferences p,Simulated mic,FakeTray icon,bool show=true)
        {
            U.Theme(p.Dark);
            var d=new Desk(mic,p){
                tray=icon,Title="PolarDeck test "+Guid.NewGuid().ToString("N"),
                ShowInTaskbar=false,ShowActivated=false,IsHitTestVisible=false,Focusable=false,
                WindowStartupLocation=WindowStartupLocation.Manual,
                Left=SystemParameters.VirtualScreenLeft-5500,Top=SystemParameters.VirtualScreenTop-4200};
            if(show){d.Show();d.DispatchAll();}
            return d;
        }
        void TestSetting(string path,FakeTray icon)
        {
            Navigate(Page.Device,true);DispatchAll();
            var controls=TooltipTests.Elements(pageBody);
            Tests.Check(controls.OfType<TextBlock>().Any(t=>t.Text=="RØDE NT1 5th"),"model in settings");
            var toggle=controls.OfType<ToggleButton>().Single(b=>AutomationProperties.GetName(b)=="后台常驻");
            foreach(bool value in new[]{false,true})
            {
                toggle.IsChecked=value;
                toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Tests.Check(prefs.Resident==value&&icon.shown==value,"resident toggle");
                Tests.Check(AutomationProperties.GetName(closeButton)==(value?"关闭到系统托盘":"退出 PolarDeck"),"close action");
                var saved=new Preferences(path);saved.Load();
                Tests.Check(saved.Resident==value&&saved.Dark&&saved.Live&&!saved.GateFocus&&saved.Seconds==24&&saved.Rate==0,
                    "preference migration, retention and round trip");
            }
        }
        void TestRestore(Simulated mic,FakeTray icon)
        {
            Tests.Check(online&&mic.starts==1&&icon.shown&&!AllowsTransparency,"initial startup");
            Tests.Check(WindowChrome.GetWindowChrome(this).CornerRadius.TopLeft==8,"outer corner fallback");
            Tests.Check(deviceName.Text=="RØDE NT1 5th"&&!deviceName.Text.Contains("5TH"),"model in sidebar");
            Navigate(Page.Gate,true);DispatchAll();
            var plotted=chart;
            busy=true;
            Close();DispatchAll();
            Tests.Check(IsVisible&&!inTray&&!closing&&mic.parks==0,"cannot interrupt write");
            busy=false;
            icon.available=false;Close();DispatchAll();
            Tests.Check(IsVisible&&!inTray&&!closing&&!mic.Sleeping&&mic.parks==0,"failed tray registration leaves an accessible window");
            icon.available=true;
            draft.Gain=38;Edit(true);
            Tests.Check(livePending&&liveTimer.IsEnabled,"pending live edit");
            mic.Fire(new Sample(0,-20,-21,0,chart.Stage));
            int count=history.Series.Count;
            for(int i=0;i<24;i++)
            {
                closeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));DispatchAll();
                Tests.Check(inTray&&!IsVisible&&!closing&&mic.Sleeping&&!mic.Listen,"hide and suspend");
                Tests.Check(!liveTimer.IsEnabled&&!livePending&&!noticeTimer.IsEnabled&&deferLive,"no deferred writes or timer");
                mic.Fire(new Sample(i+1,-18,-20,0,chart.Stage));
                Tests.Check(history.Series.Count==count&&!CanChange&&mic.writes==0,"ignore stale frames and writes");
                if(i==0||i==23)
                    Tests.Check(Program.WakeExisting(Title),"relaunch signal reaches hidden window");
                else ShowDesk();
                DispatchAll();
                Tests.Check(IsVisible&&!inTray&&busy&&!CanChange&&!mic.Sleeping,"wait for fresh session");
                mic.Refresh();DispatchAll();
                Tests.Check(CanChange&&mic.Listen&&Dirty&&draft.Gain==38&&page==Page.Gate&&chart==plotted,"return with draft and same chart");
                Tests.Check(mic.starts==1&&mic.writes==0&&mic.parks==i+1&&mic.disposals==0,"single engine lifecycle");
            }
            Close();DispatchAll();RequestExit();DispatchAll();
            Tests.Check(IsVisible&&!inTray&&!closing&&Dirty&&overlay!=null,"dirty exit reveals confirmation outside Closing");
            mic.Refresh();DispatchAll();Dismiss();
            Tests.Check(!exitRequested&&!allowClose&&Dirty&&mic.writes==0,"cancel exit preserves draft");
            Discard();
            Navigate(Page.Simple,true);simple[2]=48;Sync();
            Close();DispatchAll();ShowDesk();mic.Refresh();DispatchAll();
            Tests.Check(page==Page.Simple&&simple[2]==48&&!Dirty&&!mic.Listen,"unpreviewed simple positions survive the tray");
            Navigate(Page.Gate,true);
            StartCalibration();BeginMeasure(false);
            Tests.Check(calibrating&&calWatch!=null,"measurement active");
            Close();DispatchAll();
            Tests.Check(inTray&&!calibrating&&calWatch==null&&calibrationPanel==null&&overlay==null,"stop partial measurement");
            var h=new WindowInteropHelper(this).Handle;
            bool handled=false;
            int n=icon.calls;
            DesktopMessage(h,(int)DesktopShell.TaskbarCreated,IntPtr.Zero,IntPtr.Zero,ref handled);DispatchAll();
            Tests.Check(inTray&&icon.shown&&icon.calls==n+1,"recreate icon on shell restart");
            icon.available=false;
            DesktopMessage(h,(int)DesktopShell.TaskbarCreated,IntPtr.Zero,IntPtr.Zero,ref handled);DispatchAll();
            Tests.Check(!inTray&&IsVisible&&!icon.shown,"recover when Explorer cannot restore icon");
            mic.Refresh();icon.available=true;
            Close();DispatchAll();RequestExit();DispatchAll();
            Tests.Check(closing&&!IsVisible&&!icon.shown&&mic.disposals==1&&mic.writes==0,"clean exit while hidden");
        }
        internal static void TestDesktop()
        {
            string path=Path.Combine(Path.GetTempPath(),"NT1Desk-prefs-"+Guid.NewGuid().ToString("N")+".txt");
            Desk d=null;
            try
            {
                File.WriteAllLines(path,new[]{"dark","live","low","24s","full-scale"});
                var p=new Preferences(path);p.Load();
                Tests.Check(p.Resident&&p.Dark&&p.Live&&p.Rate==0&&p.Seconds==24&&!p.GateFocus,"legacy preferences");
                var icon=new FakeTray();var mic=new Simulated();
                d=OffscreenDesk(p,mic,icon);
                d.TestSetting(path,icon);
                d.TestRestore(mic,icon);
                p.Resident=false;
                mic=new Simulated();
                d=OffscreenDesk(p,mic,icon);
                Tests.Check(!icon.shown,"no icon when disabled");
                d.draft.Gain=40;d.Edit(false);d.Close();d.DispatchAll();
                Tests.Check(!d.closing&&d.overlay!=null&&d.IsVisible&&!d.inTray,"dirty close with tray disabled");
                var ok=TooltipTests.Elements(d.overlay).OfType<Button>().Single(b=>b.Content as string=="放弃并退出");
                ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));d.DispatchAll();
                Tests.Check(d.closing&&mic.disposals==1&&mic.writes==0,"confirmed shutdown without writing");
                mic=new Simulated();d=OffscreenDesk(p,mic,icon);
                d.Close();d.DispatchAll();
                Tests.Check(d.closing&&mic.parks==0&&mic.disposals==1,"close exits when disabled");
                p.Resident=true;mic=new Simulated();d=OffscreenDesk(p,mic,icon);
                d.Close();d.DispatchAll();d.EndSession();d.Close();d.DispatchAll();
                Tests.Check(!icon.shown&&d.closing&&mic.disposals==1,"Windows session termination");
                Console.WriteLine("PASS NT1 5th labels, settings migration, 24 hide/restore cycles, tray loss, dirty exit, live-edit and session shutdown");
            }
            finally
            {
                if(d!=null&&!d.closing){d.EndSession();d.Close();}
                if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
