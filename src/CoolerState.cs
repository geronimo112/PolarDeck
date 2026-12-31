using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        CoolerScene coolerScene;
        CoolerIdentity coolerIdentity;
        CoolerFeed coolerDraft,coolerLive;
        CoolerPlayer coolerPlayer;
        bool coolerPending,coolerStopping,driverBusy;
        string coolerError;
        Func<string,CoolerIdentity> coolerProbe=CoolerUsb.Probe;
        Func<string,ICoolerWire> coolerPort=path=>new CoolerUsb(path);
        Func<CoolerScene,CoolerFeed> createFeed=scene=>new CoolerFeed(scene);
        int coolerQueued;
        long coolerSeen;
        byte[] coolerPixels;
        WriteableBitmap coolerFrame;
        bool pauseSaveFailed;

        void ReadCooler()
        {
            if(driverBusy)return;
            if(coolerScene==null)coolerScene=CoolerChoices.Load();
            if(coolerPlayer!=null)
            {
                if(coolerIdentity==null||coolerIdentity.Path!=activePath)InterruptCooler();
                PreviewCooler();DrawHub();return;
            }
            if(ActiveCard!=null&&ActiveCard.Recognized&&coolerScene.Panel!=ActiveCard.Profile.Panel)
                coolerScene=new CoolerScene{Panel=ActiveCard.Profile.Panel};
            coolerError=null;coolerIdentity=null;hubNotice="";hubReading=true;
            string path=activePath;int ticket=++job;
            PreviewCooler();DrawHub();
            Task.Run(delegate{
                CoolerIdentity identity=null;string error=null;
                try{identity=coolerProbe(path);}
                catch(Exception e){error=FriendlyError(e);}
                PostDevice(delegate{
                    if(closing||ticket!=job||active!=Peripheral.MythCool)return;
                    if(identity!=null&&identity.Path!=path){identity=null;error="屏幕连接已变化，请重新检测。";}
                    coolerIdentity=identity;coolerError=error;hubReading=false;
                    hubMissing=false;
                    if(identity!=null&&ActiveCard!=null)
                    {
                        ActiveCard.Ready=ActiveCard.Recognized=true;ActiveCard.State="USB 已连接";
                        bool redraw=ActiveCard.ScreenKey!=identity.Binding||ActiveCard.Profile.Panel!=identity.Panel;
                        ActiveCard.IdentifyScreen(identity);
                        known.Observe(attached);
                        if(coolerScene.Panel!=identity.Panel)
                        {
                            coolerScene=new CoolerScene{Panel=identity.Panel};
                            PreviewCooler();redraw=true;
                        }
                        if(redraw)DrawHub(true);
                        PrepareCoolerRestore(identity);
                    }
                    else if(coolerLoading!=null)RestoreFailed(error??"请重新检测。");
                    UpdateHubFooter();ResumeScan();
                });
            });
        }
        void CoolerVisibility(bool visible)
        {
            if(!visible){DetachCoolerPreview();return;}
            // Restoring a minimized window does not call ReadProduct. Recreate
            // the detached Image and re-subscribe without reopening live USB.
            if(coolerPreview==null){PreviewCooler();DrawHub(true);}
        }
        void DetachCoolerPreview()
        {
            if(coolerDraft!=null)
            {
                coolerDraft.Changed-=QueueCoolerPicture;
                if(coolerDraft!=coolerLive)coolerDraft.Dispose();
            }
            coolerDraft=null;coolerSeen=0;
            if(coolerPreview!=null)coolerPreview.Source=null;
            coolerPreview=null;coolerFrame=null;coolerPixels=null;
        }
        void PreviewCooler()
        {
            if(coolerScene==null||active!=Peripheral.MythCool)return;
            var old=coolerDraft;
            bool empty=coolerScene.Mode==CoolerMode.Media&&String.IsNullOrEmpty(coolerScene.File);
            bool useLive=coolerLive!=null&&coolerLive.Options.Same(coolerScene);
            hubNotice="";
            if(old!=null&&old!=coolerLive&&!empty&&!useLive&&old.Restyle(coolerScene))
            {
                UpdateHubFooter();return;
            }
            if(old!=null)
            {
                old.Changed-=QueueCoolerPicture;
                if(old!=coolerLive)old.Dispose();
            }
            coolerSeen=0;coolerFrame=null;
            if(coolerPreview!=null)coolerPreview.Source=null;
            coolerDraft=empty?null:useLive?coolerLive:createFeed(coolerScene);
            if(coolerDraft!=null)
            {
                coolerDraft.Changed+=QueueCoolerPicture;
                if(!useLive)coolerDraft.Begin();else RefreshCoolerPicture();
            }
            UpdateHubFooter();
        }
        void QueueCoolerPicture()
        {
            if(Interlocked.Exchange(ref coolerQueued,1)!=0)return;
            PostDevice(delegate{
                Interlocked.Exchange(ref coolerQueued,0);
                if(!closing&&active==Peripheral.MythCool)RefreshCoolerPicture();
            });
        }
        void RefreshCoolerPicture()
        {
            if(coolerDraft==null||coolerPreview==null)return;
            bool before=coolerFrame!=null;
            var panel=coolerScene.Panel;
            if(coolerPixels==null||coolerPixels.Length!=panel.Pixels*4)coolerPixels=new byte[panel.Pixels*4];
            try
            {
                if(coolerDraft.Copy(coolerPixels,ref coolerSeen))
                {
                    if(coolerFrame==null)coolerFrame=new WriteableBitmap(panel.Width,panel.Height,96,96,System.Windows.Media.PixelFormats.Bgra32,null);
                    coolerFrame.WritePixels(new Int32Rect(0,0,panel.Width,panel.Height),coolerPixels,panel.Width*4,0);
                    if(coolerPreview.Source!=coolerFrame)coolerPreview.Source=coolerFrame;
                }
            }
            catch(IOException){coolerFrame=null;coolerPreview.Source=null;}
            if(!before||coolerFrame==null||coolerStart!=null&&!coolerStart.IsEnabled&&coolerDraft!=coolerLive&&coolerIdentity!=null)
                UpdateHubFooter();
        }
        void PlayCooler()
        {
            if(active!=Peripheral.MythCool||overlay!=null||driverBusy||hubReading||coolerPending||coolerStopping||
               coolerIdentity==null||coolerIdentity.Path!=activePath||coolerDraft==null||!coolerDraft.Ready||
               coolerLive==coolerDraft||hubMissing||coolerIdentity.Panel!=coolerDraft.Options.Panel)return;
            CancelCoolerRestore();
            StartCoolerStream(coolerDraft);
        }
        void StartCoolerStream(CoolerFeed next)
        {
            var old=coolerLive;
            coolerPending=true;coolerNotice=null;pauseSaveFailed=false;
            if(active==Peripheral.MythCool)hubNotice="";
            if(coolerPlayer==null)
            {
                coolerPlayer=new CoolerPlayer(coolerIdentity,next,coolerPort,CoolerNotification);
                coolerLive=next;
                coolerPlayer.Begin();
            }
            else
            {
                if(!coolerPlayer.Replace(next)){coolerPending=false;return;}
                coolerLive=next;
                if(old!=null)old.Dispose();
            }
            if(active==Peripheral.MythCool)UpdateHubFooter();
        }
        void CoolerNotification(CoolerPlayer player,CoolerFeed source,string error)
        {
            PostDevice(delegate{
                if(closing||player!=coolerPlayer)return;
                coolerPending=false;
                if(source==null)
                {
                    if(coolerLive!=null&&coolerLive!=coolerDraft)coolerLive.Dispose();
                    coolerLive=null;coolerPlayer=null;coolerStopping=false;
                    if(error!=null){coolerIdentity=null;coolerError=error;coolerNotice="水冷屏已停止。"+error;}
                    if(active==Peripheral.MythCool)HubMessage(error??(pauseSaveFailed?"已停止，但暂停状态保存失败，请关闭启动恢复。":"已停止显示。再次发送后可恢复启动播放。"),error!=null?"Red":pauseSaveFailed?"Orange":"Dim");
                    else if(error!=null&&active==null&&!audioPage&&!catalogOpen)HubMessage("水冷屏已停止。"+error,"Orange");
                }
                else if(source==coolerLive&&!coolerStopping)
                {
                    bool saved=CoolerChoices.Save(source.Options,coolerIdentity,false,source.Revision);
                    if(!saved)coolerNotice="水冷屏已显示，但未能保存上次画面。";
                    if(active==Peripheral.MythCool)
                        HubMessage(saved?"":"已发送画面，但无法保存本机选项。",saved?"Dim":"Orange");
                }
                if(active==null&&!audioPage&&!catalogOpen)Scan(false);
            });
        }
        void StopCooler()
        {
            if(coolerPlayer==null||coolerStopping)return;
            // Stop is an explicit choice. Exiting, disconnecting, or losing
            // the driver leaves the last successful send eligible for startup.
            var previous=CoolerChoices.Read();
            pauseSaveFailed=previous!=null&&previous.Matches(coolerIdentity)&&
                !CoolerChoices.Save(previous.Scene,coolerIdentity,true,previous.Revision);
            InterruptCooler();
        }
        void InterruptCooler()
        {
            CancelCoolerRestore();
            if(coolerPlayer==null||coolerStopping)return;
            coolerStopping=true;coolerPlayer.Dispose();
            if(active==Peripheral.MythCool)UpdateHubFooter();
        }
        void CloseCooler()
        {
            CancelCoolerRestore();
            DetachCoolerPreview();
            if(coolerPlayer!=null)
            {
                coolerPlayer.Dispose();coolerPlayer.Join(2000);coolerPlayer=null;
            }
            if(coolerLive!=null){coolerLive.Dispose();coolerLive=null;}
            coolerPending=coolerStopping=false;
        }
    }
}
