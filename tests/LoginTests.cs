using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static void CheckLogin(bool ok,string label){Tests.Check(ok,"Windows startup "+label);}
        static void ClickSwitch(ToggleButton button,bool value)
        {
            button.IsChecked=value;button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        static ToggleButton SwitchByName(FrameworkElement host,string name)
        {
            return TooltipTests.Elements(host).OfType<ToggleButton>().Single(b=>AutomationProperties.GetName(b)==name);
        }
        static void LoginCommands()
        {
            const string exe=@"D:\我的程序\Polar Deck\PolarDeck.exe";
            string stored=null;int changes=0;bool other;
            var reg=new LoginStart(exe,()=>stored,v=>{stored=v;changes++;});
            CheckLogin(reg.Command=="\""+exe+"\" --login","quoted Unicode path and exact flag");
            CheckLogin(LoginStart.IsLogin(new[]{"--login"})&&!LoginStart.IsLogin(null)&&!LoginStart.IsLogin(new string[0])&&
                !LoginStart.IsLogin(new[]{"--login","extra"})&&!LoginStart.IsLogin(new[]{"--LOGIN"}),"strict startup invocation");
            CheckLogin(!reg.Enabled(out other)&&!other&&changes==0,"read only, opt-in default");
            reg.Set(true);reg.Set(true);
            CheckLogin(stored==reg.Command&&reg.Enabled(out other)&&!other&&changes==1,"enable once");
            stored=stored.ToUpperInvariant();reg.Set(false);reg.Set(false);
            CheckLogin(stored==null&&changes==2,"disable only own registration");
            foreach(string existing in new[]{@"C:\Other.exe","\"C:\\foreign.exe\" --login","\"C:\\other\\PolarDeck.exe\" --login extra",
                "\"C:\\other\\PolarDeck.exe\" \"C:\\other\\PolarDeck.exe\" --login"})
            {
                stored=existing;
                CheckLogin(!reg.Enabled(out other)&&other,"foreign entry recognized");
                reg.Set(false);bool rejected=false;
                try{reg.Set(true);}catch(IOException){rejected=true;}
                CheckLogin(rejected&&stored==existing&&changes==2,"unowned registration untouched");
            }
            stored="\"C:\\former\\PolarDeck.exe\" --login";
            reg.Set(true);
            CheckLogin(stored==reg.Command&&changes==3,"user moves portable program and opts in again");
            bool failed=false;stored=null;
            try{new LoginStart(exe,()=>null,v=>{}).Set(true);}catch(IOException){failed=true;}
            CheckLogin(failed,"verify registration after writing");
            failed=false;
            try{new LoginStart(@"D:\"+new string('z',240)+@"\PolarDeck.exe",()=>null,v=>{}).Set(true);}
            catch(IOException){failed=true;}
            CheckLogin(failed,"Windows Run length bound");
        }
        static void CheckLoginPage(bool dark)
        {
            string path=Path.Combine(DeviceFiles.Root,"login-prefs.txt"),command=null;
            if(File.Exists(path))File.Delete(path);
            var p=new Preferences(path){Dark=dark,Live=true,Seconds=24,Rate=2};
            bool deny=false;int writes=0;
            var d=OffscreenDesk(p,new Simulated(),new FakeTray(),false);
            d.EnableDevices();
            d.loginStart=new LoginStart(@"C:\测试 A\PolarDeck.exe",()=>command,v=>{
                if(deny)throw new UnauthorizedAccessException();command=v;writes++;
            });
            try
            {
                d.ApplicationOptions();d.LayoutAt(904,610);
                var login=SwitchByName(d.overlay,"开机自启");
                var replay=SwitchByName(d.overlay,"启动时恢复水冷屏");
                CheckLogin(login.IsEnabled&&login.IsChecked==false&&replay.IsChecked==true&&writes==0,"two independent settings");
                CheckLogin(!TooltipTests.Elements(d.overlay).OfType<ScrollViewer>().Any(x=>x.ScrollableHeight>1),"compact preferences fit");
                ClickSwitch(login,true);
                CheckLogin(command==d.loginStart.Command&&writes==1&&p.ResumeCooler,"registration without preference mutation");
                deny=true;ClickSwitch(login,false);
                CheckLogin(command!=null&&login.IsChecked==true&&writes==1,"registry denial restores switch");
                deny=false;ClickSwitch(login,false);
                CheckLogin(command==null&&writes==2&&login.IsChecked==false,"explicit disable");
                foreach(bool value in new[]{false,true})
                {
                    ClickSwitch(replay,value);
                    var roundtrip=new Preferences(path);
                    roundtrip.Load();
                    CheckLogin(roundtrip.ResumeCooler==value&&roundtrip.Dark==dark&&roundtrip.Live&&roundtrip.Rate==2&&
                        roundtrip.Seconds==24&&roundtrip.Resident&&writes==2,"resume setting persists without changing other settings");
                }
                d.Dismiss();d.loginStart=new LoginStart(@"C:\test\PolarDeck.exe",delegate{throw new IOException();},v=>writes++);
                d.ApplicationOptions();d.LayoutAt(1076,804);
                CheckLogin(!SwitchByName(d.overlay,"开机自启").IsEnabled&&writes==2,"failed Run read does not offer overwrite");
                d.Dismiss();
            }
            finally{d.StopHub();d.engine.Dispose();}
        }
        internal static void TestLogin()
        {
            bool dark=U.Dark;
            try
            {
                LoginCommands();
                CheckLoginPage(false);CheckLoginPage(true);
                CheckScreenStartup();
                Console.WriteLine("PASS login settings with fake Run store, hidden tray, normal start, one-shot resume, stop, changed screen, bad media and cancellation");
            }
            finally{U.Theme(dark);}
        }
    }
}
