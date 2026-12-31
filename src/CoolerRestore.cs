using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        // A single, bounded startup request. UI redraws, ordinary scans, driver
        // work and later reconnects cannot arm it again.
        CoolerMemory coolerRestore;
        CoolerFeed coolerLoading;
        CoolerIdentity loadingIdentity;
        bool restoreChecking,restoreArmed;
        string coolerNotice,restoreProblem;
        DateTime restoreUntil;
        DispatcherTimer restoreTimer;
        Func<Attached> discoverScreen=CoolerUsb.Discover;

        void BeginCoolerRestore()
        {
            if(!integrated||restoreArmed||closing||endingSession)return;
            restoreArmed=true;
            if(!prefs.ResumeCooler)return;
            var memory=CoolerChoices.Read();
            if(memory==null)
            {
                if(System.IO.File.Exists(CoolerChoices.FileName))
                    coolerNotice="上次的水冷屏设置不可用，请检查素材位置后重新发送。";
                return;
            }
            if(memory.Paused)return;
            coolerRestore=memory;restoreProblem=null;
            restoreUntil=DateTime.UtcNow.AddSeconds(90);
            restoreTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(3)};
            restoreTimer.Tick+=RestoreTick;
            restoreTimer.Start();
            if(!HubLive)TryCoolerRestore(null);
        }
        void RestoreTick(object sender,EventArgs e)
        {
            if(coolerRestore==null)return;
            if(DateTime.UtcNow>=restoreUntil)
            {
                if(restoreProblem!=null)RestoreFailed(restoreProblem);
                else CancelCoolerRestore();
                return;
            }
            // The normal gallery scan supplies its own verified card. In the
            // tray, poll only this screen and leave other device families asleep.
            if(!HubLive||active.HasValue||audioPage)TryCoolerRestore(null);
        }
        void CancelCoolerRestore()
        {
            if(restoreTimer!=null)
            {
                restoreTimer.Stop();restoreTimer.Tick-=RestoreTick;restoreTimer=null;
            }
            coolerRestore=null;restoreChecking=false;loadingIdentity=null;
            if(coolerLoading!=null)
            {
                coolerLoading.Changed-=RestoreFrameChanged;
                coolerLoading.Dispose();coolerLoading=null;
            }
        }
        void RestoreFailed(string reason)
        {
            CancelCoolerRestore();
            coolerNotice="水冷屏未恢复。"+reason;
            if(active==Peripheral.MythCool)HubMessage(coolerNotice,"Orange");
            else if(active==null&&!audioPage&&!catalogOpen)HubMessage(coolerNotice,"Orange");
        }
        bool CanRestore(CoolerMemory memory)
        {
            return memory!=null&&memory==coolerRestore&&!closing&&!endingSession&&!allowClose&&prefs.ResumeCooler&&
                !driverBusy&&coolerPlayer==null&&!coolerStopping&&!coolerPending&&DateTime.UtcNow<restoreUntil;
        }
        void RestoreAfterScan()
        {
            if(coolerRestore==null)return;
            var screens=attached.Where(x=>x.Kind==Peripheral.MythCool&&!x.Remembered).ToArray();
            if(screens.Length==1)TryCoolerRestore(screens[0]);
        }
        void TryCoolerRestore(Attached card)
        {
            var memory=coolerRestore;
            if(!CanRestore(memory)||restoreChecking||coolerLoading!=null)return;
            if(active==Peripheral.MythCool&&(hubReading||hubMissing||overlay!=null))return;
            if(card!=null&&(!card.Recognized||!card.Ready||card.Remembered||card.Kind!=Peripheral.MythCool))
            {
                if(card.Kind==Peripheral.MythCool&&!card.Remembered)restoreProblem="请核对 USB 连接并退出其他副屏软件。";
                return;
            }
            restoreChecking=true;
            Task.Run(delegate{
                CoolerIdentity id=null;string problem=null;bool retry=false;
                try
                {
                    var screen=card??discoverScreen();
                    if(screen!=null&&screen.Kind==Peripheral.MythCool&&screen.Ready&&screen.Recognized&&
                       !screen.Remembered&&!String.IsNullOrEmpty(screen.Receiver))
                    {
                        if(screen.Profile.Panel!=memory.Scene.Panel||
                            screen.ScreenKey!=null&&memory.Binding!=null&&screen.ScreenKey!=memory.Binding)
                            problem="屏幕已更换，请确认后重新发送。";
                        else
                        {
                            id=coolerProbe(screen.Receiver);
                            if(id==null||!String.Equals(id.Path,screen.Receiver,StringComparison.OrdinalIgnoreCase))
                                problem="设备连接已变化，请重新检测。";
                        }
                    }
                    else if(screen!=null&&!screen.Remembered)
                    {problem="请核对 USB 连接并退出其他副屏软件。";retry=true;}
                }
                // At login the HID can appear before the video driver. Retry
                // read-only discovery only, never a failed transfer or mismatch.
                catch(System.IO.IOException e){problem=FriendlyError(e);retry=true;}
                catch(Exception e){problem=FriendlyError(e);}
                PostDevice(delegate{
                    if(memory!=coolerRestore)return;
                    restoreChecking=false;
                    if(!CanRestore(memory))return;
                    if(retry){restoreProblem=problem;return;}
                    if(problem!=null){RestoreFailed(problem);return;}
                    if(id!=null)PrepareCoolerRestore(id);
                });
            });
        }
        void PrepareCoolerRestore(CoolerIdentity id)
        {
            var memory=coolerRestore;
            if(!CanRestore(memory))return;
            if(!memory.Matches(id)||active==Peripheral.MythCool&&(id.Path!=activePath||hubMissing))
            {RestoreFailed("屏幕已更换，请核对后重新发送。");return;}
            if(active==Peripheral.MythCool&&hubReading)return;
            if(coolerLoading!=null)
            {
                if(!id.Same(loadingIdentity))RestoreFailed("屏幕连接已变化，请重新检测。");
                else UseRestoredFrame();
                return;
            }
            loadingIdentity=id;
            coolerLoading=createFeed(memory.Scene);
            coolerLoading.Changed+=RestoreFrameChanged;
            coolerLoading.Begin(memory.Revision);
        }
        void RestoreFrameChanged(){PostDevice(UseRestoredFrame);}
        void UseRestoredFrame()
        {
            var memory=coolerRestore;
            var next=coolerLoading;
            if(next==null||!CanRestore(memory))return;
            if(next.Error!=null){RestoreFailed(next.Error);return;}
            if(!next.Ready)return;
            var id=loadingIdentity;
            if(active==Peripheral.MythCool&&hubReading)return;
            if(active==Peripheral.MythCool&&(id.Path!=activePath||hubMissing||
                coolerIdentity!=null&&!coolerIdentity.Same(id)))
            {CancelCoolerRestore();return;}
            next.Changed-=RestoreFrameChanged;
            coolerLoading=null;CancelCoolerRestore();
            coolerIdentity=id;coolerError=null;
            if(coolerScene==null)coolerScene=memory.Scene.Copy();
            StartCoolerStream(next);
            // A user may already be editing another draft during startup.
            if(active==Peripheral.MythCool&&HubLive&&coolerScene.Same(memory.Scene))PreviewCooler();
        }
    }
}
