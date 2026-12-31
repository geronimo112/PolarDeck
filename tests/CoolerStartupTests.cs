using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows.Controls;
using System.Windows;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        sealed class StartupRig : IDisposable
        {
            internal readonly Desk View;
            internal readonly FakeTray Icon=new FakeTray();
            internal readonly Simulated Mic=new Simulated();
            internal readonly SimCooler Screen=new SimCooler();
            internal Attached Card;
            internal CoolerIdentity Identity;
            internal int Probes,Ports,Discoveries,Scans;
            internal StartupRig(bool resume=true,bool resident=true)
            {
                string path=Path.Combine(DeviceFiles.Root,"startup-test.txt");
                View=OffscreenDesk(new Preferences(path){ResumeCooler=resume,Resident=resident},Mic,Icon,false);
                View.loginStart=new LoginStart(@"D:\test\PolarDeck.exe",()=>null,v=>{throw new Exception("no registry writes at startup");});
                View.EnableDevices();Identity=Screen.Identity;
                Card=new Attached{Kind=Peripheral.MythCool,Receiver=SimCooler.Path,Recognized=true,Ready=true,State="已连接"};
                Card.IdentifyScreen(Identity);
                View.probes=new DeviceDiscovery(delegate(Peripheral kind,bool mouse,bool headset){
                    Interlocked.Increment(ref Scans);
                    var result=new DiscoveryResult();
                    if(kind==Peripheral.MythCool&&Card!=null)result.Devices.Add(Card);
                    return result;
                });
                View.discoverScreen=delegate{Interlocked.Increment(ref Discoveries);return Card;};
                View.coolerProbe=delegate{Interlocked.Increment(ref Probes);return Identity;};
                View.coolerPort=delegate{Interlocked.Increment(ref Ports);return Screen;};
                View.createFeed=scene=>new CoolerFeed(scene,()=>new CoolerStats{Cpu=45,Gpu=100,Ram=75,Degrees=74});
            }
            internal void Hidden()
            {
                CheckLogin(View.StartInTray(),"registered hidden login");
                CheckLogin(View.started&&View.inTray&&!View.IsVisible&&Icon.shown&&Mic.starts==1,"login does not flash a window");
            }
            internal void WaitLive()
            {
                View.PumpUntil(()=>View.coolerPlayer!=null&&!View.coolerPending);
                CheckLogin(Screen.Claims==1&&Screen.Frames>=1&&Ports==1&&View.coolerRestore==null&&
                    View.restoreTimer==null&&View.coolerLoading==null,"single confirmed stream and no pending retries");
            }
            public void Dispose()
            {
                View.EndSession();
                View.Close();View.DispatchAll();
                CheckLogin(View.closing&&View.coolerPlayer==null&&!Icon.shown&&!Screen.claimed&&Mic.disposals==1,"shutdown releases owner");
            }
        }
        static void CheckScreenStartup()
        {
            var owner=new SimCooler().Identity;
            string file=CoolerChoices.FileName;
            string art=Path.Combine(DeviceFiles.Root,"示例底图.png");
            using(var image=new System.Drawing.Bitmap(24,16))
            {
                using(var gfx=System.Drawing.Graphics.FromImage(image))gfx.Clear(System.Drawing.Color.Red);
                image.Save(art,System.Drawing.Imaging.ImageFormat.Png);
            }
            var saved=new CoolerScene{Mode=CoolerMode.System,Background=art,Palette=8,CustomColor=0xaaff33,SystemStyle=2,
                ClockStyle=4,Typeface=1,Turn=1,Shade=51,Fps=12,Brightness=77,BackgroundFit=CoolerFit.Contain};
            if(File.Exists(file))File.Delete(file);
            using(var r=new StartupRig())
            {
                r.Hidden();
                CheckLogin(!File.Exists(file)&&r.View.coolerRestore==null&&r.Discoveries==0&&r.Ports==0&&r.Scans==0,"blank library stays idle");
            }
            using(var r=new StartupRig())
            {
                r.Icon.available=false;
                CheckLogin(!r.View.StartInTray()&&!r.View.inTray&&!r.View.started,"Explorer missing, fall back to foreground");
                r.View.Show();r.View.PumpUntil(()=>r.View.scanned);
                CheckLogin(r.View.IsVisible&&r.Mic.starts==1&&r.Discoveries==0,"accessible foreground fallback");
            }
            CheckLogin(CoolerChoices.Save(saved,owner),"existing last send");
            using(var r=new StartupRig(false))
            {
                r.Hidden();
                CheckLogin(r.View.coolerRestore==null&&r.Ports==0&&r.Discoveries==0&&CoolerChoices.Load().Same(saved),"resume disabled preserves saved scene");
            }
            using(var r=new StartupRig(true,false))
            {
                var d=r.View;
                CheckLogin(!d.StartInTray(),"explicit no tray");
                d.Show();r.WaitLive();
                CheckLogin(!d.inTray&&d.IsVisible&&d.coolerLive.Options.Same(saved)&&r.Discoveries==0&&r.Scans>=5&&r.Probes==1,
                    "foreground gallery scan restores saved monitor and wallpaper");
                d.BeginCoolerRestore();d.RestoreAfterScan();d.DispatchAll();
                CheckLogin(r.Screen.Claims==1&&r.Probes==1&&d.coolerDraft==null,"ordinary scans never rearm");
                d.EnterProduct(r.Card);d.PumpUntil(()=>d.coolerFrame!=null);
                CheckLogin(d.coolerDraft==d.coolerLive&&d.coolerScene.Same(saved)&&!d.coolerStart.IsEnabled,"editor attaches to restored stream");
                d.EditCooler(s=>s.SystemStyle=5);d.PumpUntil(()=>d.coolerStart.IsEnabled);
                CheckLogin(CoolerChoices.Read().Scene.Same(saved)&&d.coolerLive.Options.SystemStyle==2,"unconfirmed edits stay private");
                d.RestoreSentPreview();d.PumpUntil(()=>d.coolerFrame!=null);
                CheckLogin(d.coolerDraft==d.coolerLive&&d.coolerScene.Same(saved),"revert preview");
                d.EditCooler(s=>s.Mode=CoolerMode.Clock);d.PumpUntil(()=>d.coolerStart.IsEnabled);
                d.StopCooler();d.PumpUntil(()=>d.coolerPlayer==null);
                CheckLogin(CoolerChoices.Read().Paused&&CoolerChoices.Load().Same(saved)&&r.Screen.Releases==1,"manual stop remembers live, not draft");
            }
            using(var r=new StartupRig())
            {
                r.Hidden();
                CheckLogin(r.View.coolerRestore==null&&r.Discoveries==0&&r.Ports==0,"stop remains paused across a real window lifetime");
                CheckLogin(Program.WakeExisting(r.View.Title),"a second launch reaches the login-created hidden window");
                r.View.PumpUntil(()=>r.View.scanned);
                CheckLogin(!r.View.inTray&&r.View.IsVisible&&r.Mic.starts==1,"tray wake starts no second engine");
                r.View.EnterProduct(r.Card);r.View.PumpUntil(()=>r.View.coolerStart!=null&&r.View.coolerStart.IsEnabled);
                r.View.PlayCooler();r.WaitLive();
                CheckLogin(!CoolerChoices.Read().Paused,"explicit send re-enables replay");
            }
            CheckLogin(!CoolerChoices.Read().Paused,"normal shutdown is not a manual stop");
            using(var r=new StartupRig())
            {
                r.Hidden();r.WaitLive();
                CheckLogin(r.Scans==0&&r.Discoveries==1&&r.Probes==1&&r.View.coolerLive.Options.Same(saved),"hidden start touches only the saved screen");
                r.View.ShowDesk();r.View.PumpUntil(()=>r.View.scanned);
                r.View.Close();r.View.DispatchAll();
                CheckLogin(r.View.inTray&&r.Screen.Claims==1&&r.Screen.Releases==0&&r.View.coolerPlayer!=null,"window hide keeps restored stream");
            }
            using(var r=new StartupRig())
            {
                var card=r.Card;r.Card=null;
                r.Hidden();r.View.PumpUntil(()=>!r.View.restoreChecking);
                CheckLogin(r.Ports==0&&r.View.restoreTimer!=null,"cold boot, HID not ready");
                r.Card=card;
                var probe=r.View.coolerProbe;
                r.View.coolerProbe=p=>{throw new IOException("模拟视频接口启动延迟");};
                r.View.RestoreTick(null,EventArgs.Empty);r.View.PumpUntil(()=>!r.View.restoreChecking);
                CheckLogin(r.View.restoreProblem!=null&&r.Ports==0&&r.View.coolerRestore!=null,"retry only the read-only probe");
                r.View.coolerProbe=probe;r.View.RestoreTick(null,EventArgs.Empty);r.WaitLive();
            }
            using(var r=new StartupRig())
            {
                r.Card=null;r.Hidden();r.View.PumpUntil(()=>!r.View.restoreChecking);
                r.View.restoreUntil=DateTime.UtcNow.AddSeconds(-1);r.View.RestoreTick(null,EventArgs.Empty);
                r.View.BeginCoolerRestore();r.View.RestoreTick(null,EventArgs.Empty);
                CheckLogin(r.View.coolerRestore==null&&r.View.restoreTimer==null&&r.Discoveries==1&&r.Ports==0,"bounded once per process");
            }
            using(var r=new StartupRig())
            {
                r.Identity=new CoolerIdentity(SimCooler.Path,"MCVKA030320*0240S000000002");
                r.Hidden();r.View.PumpUntil(()=>r.View.coolerRestore==null);
                CheckLogin(r.Ports==0&&r.View.coolerNotice!=null&&r.Screen.Writes==0,"same panel, different serial");
            }
            using(var r=new StartupRig())
            {
                r.Card.IdentifyScreen(new CoolerIdentity(SimCooler.Path,"MCVKA050480*0480S000000002"));
                r.Hidden();r.View.PumpUntil(()=>r.View.coolerRestore==null);
                CheckLogin(r.Ports==0&&r.Probes==0&&r.Screen.Writes==0,"different model cannot inherit display");
            }
            using(var r=new StartupRig())
            {
                var d=r.View;
                r.Hidden();d.CancelCoolerRestore();d.DispatchAll();
                CheckLogin(r.Ports==0&&d.coolerLoading==null&&d.restoreTimer==null,"cancel invalidates queued result");
            }
            using(var r=new StartupRig())
            {
                var old=File.ReadAllBytes(file);
                r.Screen.ShortWrite=true;r.Hidden();r.View.PumpUntil(()=>r.Screen.Releases!=0&&r.View.coolerPlayer==null);
                r.View.RestoreTick(null,EventArgs.Empty);
                CheckLogin(r.Ports==1&&old.SequenceEqual(File.ReadAllBytes(file))&&r.View.coolerNotice!=null,"failed transfer never retries or replaces the last scene");
            }
            var modified=File.GetLastWriteTimeUtc(art).AddMinutes(2);
            File.SetLastWriteTimeUtc(art,modified);
            using(var r=new StartupRig())
            {
                r.Hidden();r.View.PumpUntil(()=>r.View.coolerRestore==null);
                CheckLogin(r.Ports==0&&r.Screen.Writes==0&&r.View.coolerNotice!=null&&r.View.coolerNotice.Contains("更换")&&
                    CoolerChoices.Load().Same(saved),"same-path changes require a fresh preview and send");
            }
            File.Delete(art);
            using(var r=new StartupRig())
            {
                r.Hidden();r.View.PumpUntil(()=>r.View.coolerRestore==null);
                CheckLogin(r.Ports==0&&r.Screen.Writes==0&&r.View.coolerNotice!=null&&CoolerChoices.Load().Same(saved),"missing wallpaper prevents any USB playback");
            }
            File.WriteAllLines(file,new[]{"MCVKA03-1","0","0","0","100","0","24",""});
            using(var r=new StartupRig())
            {
                r.Hidden();r.WaitLive();
                CheckLogin(CoolerChoices.Read().Binding==owner.Binding&&r.View.coolerLive.Options.Same(new CoolerScene()),"successful original clock replay gains exact binding");
            }
            foreach(string code in new[]{"MCVKA01","MCVKA02","MCVKA07","MCVKA12"})
            using(var r=new StartupRig())
            {
                var p=CoolerPanel.Find(code);
                r.Screen.Model=p.Prefix+"000000007";
                r.Identity=new CoolerIdentity(SimCooler.Path,r.Screen.Model);
                r.Card.IdentifyScreen(r.Identity);
                var face=new CoolerScene{Panel=p,Turn=1,ClockStyle=5,Typeface=5,Background=CoolerPicture.Aurora,Zoom=143};
                CheckLogin(CoolerChoices.Save(face,r.Identity),"saved alternate panel "+code);
                r.Hidden();r.WaitLive();
                CheckLogin(r.Screen.Last.Length==p.FrameSize&&r.View.coolerLive.Options.Same(face),"native restored scene "+code);
                r.View.ShowDesk();r.View.PumpUntil(()=>r.View.scanned);
                r.View.EnterProduct(r.Card);r.View.PumpUntil(()=>r.View.coolerFrame!=null);
                r.View.LayoutAt(904,610);
                CheckLogin(r.View.coolerFrame.PixelWidth==p.Width&&r.View.coolerFrame.PixelHeight==p.Height&&
                    r.View.coolerExamples.All(ex=>ex.PixelWidth==p.Width&&ex.PixelHeight==p.Height)&&
                    r.View.productScroll.ScrollableHeight<1&&r.View.productScroll.ScrollableWidth<1&&
                    r.View.coolerPreview.Parent is Grid&&(((Grid)r.View.coolerPreview.Parent).Clip!=null)==p.Round,
                    "shape, rotation, native examples and compact preview "+code);
            }
            File.Delete(file);
        }
    }
}
