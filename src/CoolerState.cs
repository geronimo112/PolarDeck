using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace NT1Desk
{
    // Only the last explicitly sent choices are retained on this PC. No USB
    // identity, copied media or automatic playback flag goes into a preset.
    internal static class CoolerChoices
    {
        static string FileName{get{return Path.Combine(DeviceFiles.Root,"MythCool.display");}}
        internal static CoolerScene Load()
        {
            try
            {
                if(!File.Exists(FileName)||new FileInfo(FileName).Length>4096)return new CoolerScene();
                var lines=File.ReadAllLines(FileName);
                if(lines.Length!=8||lines[0]!="MCVKA03-1")return new CoolerScene();
                var state=new CoolerScene{Mode=(CoolerMode)Int32.Parse(lines[1]),Turn=Int32.Parse(lines[2]),
                    Palette=Int32.Parse(lines[3]),Brightness=Int32.Parse(lines[4]),Fit=(CoolerFit)Int32.Parse(lines[5]),
                    Fps=Int32.Parse(lines[6])};
                state.Validate();
                if(state.Mode==CoolerMode.Media&&CoolerDriver.LocalPath(lines[7]))state.File=lines[7];
                return state;
            }
            catch(Exception){return new CoolerScene();}
        }
        internal static bool Save(CoolerScene state)
        {
            string temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                state.Validate();
                Directory.CreateDirectory(DeviceFiles.Root);
                File.WriteAllLines(temp,new[]{"MCVKA03-1",((int)state.Mode).ToString(),state.Turn.ToString(),
                    state.Palette.ToString(),state.Brightness.ToString(),((int)state.Fit).ToString(),state.Fps.ToString(),
                    state.Mode==CoolerMode.Media?state.File??"":""},Encoding.UTF8);
                if(File.Exists(FileName))File.Replace(temp,FileName,null);else File.Move(temp,FileName);
                return true;
            }
            catch(Exception){return false;}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(Exception){}}
        }
    }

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
        int coolerQueued;
        long coolerSeen;
        byte[] coolerPixels;
        WriteableBitmap coolerFrame;

        void ReadCooler()
        {
            if(driverBusy)return;
            if(coolerScene==null)coolerScene=CoolerChoices.Load();
            if(coolerPlayer!=null)
            {
                if(coolerIdentity==null||coolerIdentity.Path!=activePath)StopCooler();
                PreviewCooler();DrawHub();return;
            }
            coolerError=null;coolerIdentity=null;hubNotice="";hubReading=true;
            string path=activePath;int ticket=++job;
            PreviewCooler();DrawHub();
            Task.Run(delegate{
                CoolerIdentity identity=null;string error=null;
                try{identity=coolerProbe(path);}
                catch(Exception e){error=FriendlyError(e);}
                PostDevice(delegate{
                    if(closing||ticket!=job||active!=Peripheral.MythCool)return;
                    coolerIdentity=identity;coolerError=error;hubReading=false;
                    hubMissing=false;
                    if(identity!=null&&ActiveCard!=null)
                    {
                        ActiveCard.Ready=ActiveCard.Recognized=true;ActiveCard.State="USB 已连接";
                        known.Observe(attached);
                    }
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
            coolerDraft=empty?null:useLive?coolerLive:new CoolerFeed(coolerScene);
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
            if(coolerPixels==null)coolerPixels=new byte[CoolerFrame.Pixels*4];
            try
            {
                if(coolerDraft.Copy(coolerPixels,ref coolerSeen))
                {
                    if(coolerFrame==null)coolerFrame=new WriteableBitmap(320,240,96,96,System.Windows.Media.PixelFormats.Bgra32,null);
                    coolerFrame.WritePixels(new Int32Rect(0,0,320,240),coolerPixels,1280,0);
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
               coolerLive==coolerDraft||hubMissing)return;
            var next=coolerDraft;
            var old=coolerLive;
            coolerPending=true;hubNotice="";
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
            UpdateHubFooter();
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
                    if(error!=null){coolerIdentity=null;coolerError=error;}
                    if(active==Peripheral.MythCool)HubMessage(error??"已停止显示，USB 接口已释放。",error==null?"Dim":"Red");
                    else if(error!=null&&active==null&&!audioPage&&!catalogOpen)HubMessage("水冷屏已停止。"+error,"Orange");
                }
                else if(source==coolerLive&&!coolerStopping)
                {
                    bool saved=CoolerChoices.Save(source.Options);
                    if(active==Peripheral.MythCool)
                        HubMessage(saved?"":"已发送画面，但无法保存本机选项。",saved?"Dim":"Orange");
                }
                if(active==null&&!audioPage&&!catalogOpen)Scan(false);
            });
        }
        void StopCooler()
        {
            if(coolerPlayer==null||coolerStopping)return;
            coolerStopping=true;coolerPlayer.Dispose();
            if(active==Peripheral.MythCool)UpdateHubFooter();
        }
        void CloseCooler()
        {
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
