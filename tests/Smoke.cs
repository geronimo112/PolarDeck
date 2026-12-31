using System;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading;
using System.Diagnostics;

// Read-only integration run against the release executable, not the test assembly.
// It only visits the gallery, sound settings, each attached product and the tray. No device settings,
// media keys, recording streams or user preferences are modified.
internal static class HubSmoke
{
    static Window window;
    static Assembly product;
    const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type Class(string name){return product.GetType("NT1Desk."+name,true);}
    static object Field(string key,object instance=null)
    {var o=instance??window;return o.GetType().GetField(key,All).GetValue(o);}
    static void Call(string name,params object[] args)
    {window.GetType().GetMethod(name,All).Invoke(window,args);}
    static void Check(bool ok,string name){if(!ok)throw new Exception("FAILED "+name);Console.WriteLine("PASS "+name);}
    static void WaitUntil(Func<bool> done,int timeout=13000)
    {
        var timer=Stopwatch.StartNew();
        do
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
            if(done())return;
            Thread.Sleep(18);
        }while(timer.ElapsedMilliseconds<timeout);
        throw new TimeoutException("Window state timed out");
    }
    static int Rails(DependencyObject node)
    {
        int total=node.GetType().Name=="Rail"?1:0;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)total+=Rails(VisualTreeHelper.GetChild(node,i));
        return total;
    }
    static void ReadCapturePage()
    {
        var group=Field("active");
        Call("SelectProductPage",group,1);
        Check((int)Field("tab")==1&&Field("boom")==null,"playback EQ independent of capture");
        Call("SelectProductPage",group,2);
        WaitUntil(()=>!(bool)Field("readingBoom")&&(Field("boom")!=null||Field("boomError")!=null),16000);
        window.UpdateLayout();
        var state=Field("boom");var panel=(StackPanel)Field("boomPanel");
        if(state==null)
        {
            Check(Field("boomError")!=null&&Rails(panel)==1,"capture component unavailable, hardware monitoring remains");
            Console.WriteLine(Field("boomError"));
        }
        else
        {
            Check(((bool[])Field("On",state)).Length==6&&((int[])Field("Values",state)).Length==5&&
                ((int[])Field("Gains",state)).Length==10&&Rails(panel)==16,"native capture read and all 16 controls");
        }
        Check(!(bool)Field("hubWriting")&&!((DispatcherTimer)Field("sendChanges")).IsEnabled,"opening capture page is read only");
        Call("SelectProductPage",group,0);
        Check(Field("boom")==null&&Field("boomEdit")==null&&Field("boomPanel")==null,"leaving input page releases capture state");
    }
    static void Visit()
    {
        WaitUntil(()=>(bool)Field("scanned"));
        var list=(IEnumerable)Field("attached");
        var products=list.Cast<object>().Select(d=>new{Kind=Field("Kind",d).ToString(),Path=(string)Field("Receiver",d)}).ToArray();
        Check(products.Length>0&&products.Distinct().Count()==products.Length,"unique USB paths "+String.Join(", ",products.Select(x=>x.Kind)));
        Call("OpenAudioPage");
        WaitUntil(()=>!((bool)Field("readingAudio"))&&Field("sessionSnapshot")!=null);
        Check((bool)Field("audioPage")&&Field("active")==null&&Field("Target",Field("input")).ToString()=="SystemCapture",
            "independent Windows audio page");
        Check(Field("sessionList")!=null&&((DispatcherTimer)Field("soundRefresh")).IsEnabled,"mixer initialized");
        Call("ReturnToDevices");WaitUntil(()=>!(bool)Field("scanning"));
        Check(!(bool)Field("audioPage")&&!((DispatcherTimer)Field("soundRefresh")).IsEnabled&&Field("sessionSnapshot")==null,
            "audio page releases session list and polling");
        foreach(var device in products)
        {
            var name=device.Kind;
            var all=(IEnumerable)Field("attached");
            var entry=all.Cast<object>().First(x=>Field("Kind",x).ToString()==name&&(string)Field("Receiver",x)==device.Path);
            // Exercise a card still on screen after an automatic discovery pass.
            Call("Scan",false);
            WaitUntil(()=>!(bool)Field("scanning"));
            Call("EnterProduct",entry);
            Check(Field("active")!=null&&Field("active").ToString()==name,"open "+name+" after discovery refresh");
            Check((string)Field("activePath")==device.Path,"same selected USB path");
            if(name=="Rode")
            {
                WaitUntil(()=>(bool)Field("online")||Field("offlineReason").ToString()!="正在连接麦克风");
                Console.WriteLine("NT1 connected="+Field("online"));
                if(!(bool)Field("online"))Console.WriteLine(Field("offlineReason"));
            }
            else
            {
                WaitUntil(()=>!(bool)Field("hubReading"));
                bool loaded=Field("current")!=null;
                Console.WriteLine("Board data available="+loaded+" "+Field("readError"));
                if(name=="MelGeek")Check(loaded,"real keyboard snapshot");
                if(name=="MythCool")
                {
                    Check(!loaded&&Field("coolerPlayer")==null,"no board settings or stream on entry");
                    Console.WriteLine("LCD USB identity verified="+(Field("coolerIdentity")!=null));
                }
                if(name=="Atk")Check(loaded||(bool)Field("mouseSleeping"),"mouse or sleeping receiver");
                if(name=="Razer")
                {
                    Check(Field("sessionList")==null,"no per-app mixer on headset page");
                    WaitUntil(()=>Field("output")!=null&&Field("State",Field("output"))!=null&&Field("State",Field("input"))!=null);
                    Check(Field("Id",Field("State",Field("output"))).ToString()!=Field("Id",Field("State",Field("input"))).ToString(),"separate playback and boom controls");
                    if(loaded)ReadCapturePage();
                }
            }
            Call("ReturnToDevices");WaitUntil(()=>Field("active")==null&&!(bool)Field("scanning"));
            Check(((Grid)Field("shell")).Visibility==Visibility.Collapsed,"return from "+name);
        }
        window.Close();
        WaitUntil(()=>!window.IsVisible&&(bool)Field("inTray"));
        Check(!((DispatcherTimer)Field("discovery")).IsEnabled&&!((DispatcherTimer)Field("soundRefresh")).IsEnabled&&!(bool)Field("receiving")&&
            !((DispatcherTimer)Field("mouseWatch")).IsEnabled&&!(bool)Field("watchingMouse"),"parked with discovery, mouse, link events and audio stopped");
        var result=Class("Program").GetMethod("WakeExisting",All).Invoke(null,new object[]{window.Title});
        Check((bool)result,"second-launch notification");
        WaitUntil(()=>window.IsVisible&&!(bool)Field("inTray"));
        WaitUntil(()=>!(bool)Field("scanning"));
        Check(((DispatcherTimer)Field("discovery")).IsEnabled,"resumed on tray restore");
        Call("RequestExit");
        WaitUntil(()=>(bool)Field("closing"));
        Check(!window.IsVisible,"clean exit");
    }
    [STAThread]public static int Main(string[] args)
    {
        try
        {
            // Use the actual release path. The capture helper starts from the same executable.
            product=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Class("U").GetMethod("Theme",All).Invoke(null,new object[]{false});
            object p=Activator.CreateInstance(Class("Preferences"),true);
            window=(Window)Activator.CreateInstance(Class("Desk"),All,null,new object[]{null,p},null);
            window.ShowInTaskbar=false;window.ShowActivated=false;window.Focusable=false;
            window.Title="PolarDeck integration "+Guid.NewGuid().ToString("N");
            window.WindowStartupLocation=WindowStartupLocation.Manual;
            window.Left=SystemParameters.VirtualScreenLeft-5200;window.Top=SystemParameters.VirtualScreenTop-4800;
            Call("EnableDevices");window.Show();Visit();app.Shutdown();return 0;
        }
        catch(Exception e)
        {
            Console.WriteLine(e.GetBaseException());
            if(window!=null&&!(bool)Field("closing")){Call("EndSession");window.Close();}
            return 1;
        }
    }
}
