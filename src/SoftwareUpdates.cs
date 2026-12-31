using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly string[] updateModes={"手动检查","有新版时提醒","退出时自动安装"};
        string UpdateModeName {get{return updateModes[prefs.UpdateMode];}}
        DispatcherTimer updateTimer,softwareTimeout;
        CancellationTokenSource softwareStop;
        Button softwareButton;
        SoftwareRelease softwareLatest;
        SignedUpdate preparedUpdate;
        Action repaintSoftware;
        Action<int> softwareProgress;
        bool downloadingSoftware,interactiveDownload,restartAfterUpdate,endingSession;
        int downloadPercent;
        string downloadProblem;
        bool NewVersion {get{return softwareLatest!=null&&softwareLatest.CompareTo(SoftwareRelease.Current)>0;}}
        string UpdateLabel
        {
            get{return ReleaseInfo.LocalTest?"测试说明":preparedUpdate!=null?"更新就绪":downloadingSoftware?"正在下载":NewVersion?"发现新版":"检查更新";}
        }
        void PaintSoftware()
        {
            if(softwareButton!=null)softwareButton.Content=UpdateLabel;
            if(repaintSoftware!=null)repaintSoftware();
        }
        internal static bool CheckDue(Preferences preferences,long now)
        {
            return preferences.UpdateMode>0&&(preferences.LastReleaseCheck<=0||preferences.LastReleaseCheck>now||
                now-preferences.LastReleaseCheck>=TimeSpan.TicksPerDay);
        }
        // Called by the production entry point only. No network request
        // participates in window creation, HID detection or offline tests.
        internal void EnableSoftwareUpdates()
        {
            if(ReleaseInfo.LocalTest)return;
            // Cached text is only a notice. A new network check and a signed
            // package are always needed before a previous download can resume.
            var remembered=SoftwareRelease.Parse(prefs.KnownRelease);
            if(remembered!=null&&(SoftwareRelease.Current.Preview||!remembered.Preview)&&
                remembered.CompareTo(SoftwareRelease.Current)>0)softwareLatest=remembered;
            bool resume=NewVersion&&prefs.UpdateMode==2;
            PaintSoftware();
            updateTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(15)};
            updateTimer.Tick+=delegate{
                updateTimer.Interval=TimeSpan.FromHours(1);
                if(!closing&&!endingSession&&softwareStop==null&&preparedUpdate==null&&repaintSoftware==null&&
                    (resume&&prefs.UpdateMode==2||CheckDue(prefs,DateTime.UtcNow.Ticks)))StartSoftwareCheck(SoftwareRelease.Check);
                resume=false;
            };
            updateTimer.Start();
            Task.Run((Action)UpdateInstaller.ClearOldHosts);
        }
        void StopSoftwareUpdates()
        {
            if(updateTimer!=null){updateTimer.Stop();updateTimer=null;}
            repaintSoftware=null;softwareProgress=null;
            CancelSoftwareCheck();
        }
        void CancelSoftwareCheck()
        {
            if(softwareTimeout!=null){softwareTimeout.Stop();softwareTimeout=null;}
            var stop=softwareStop;softwareStop=null;
            downloadingSoftware=interactiveDownload=false;
            if(stop!=null)stop.Cancel();
        }
        void CloseSoftwareSheet()
        {
            repaintSoftware=null;softwareProgress=null;
            if(!downloadingSoftware||interactiveDownload)CancelSoftwareCheck();
            PaintSoftware();
        }
        void FinishSoftwareRequest(CancellationTokenSource stop)
        {
            if(softwareTimeout!=null){softwareTimeout.Stop();softwareTimeout=null;}
            softwareStop=null;stop.Dispose();
        }
        void StartSoftwareCheck(Func<CancellationToken,SoftwareRelease> lookup)
        {
            if(softwareStop!=null||preparedUpdate!=null)return;
            var stop=softwareStop=new CancellationTokenSource();
            var token=stop.Token;
            downloadProblem=null;softwareLatest=null;
            PaintSoftware();
            softwareTimeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(26)};
            softwareTimeout.Tick+=delegate{
                if(softwareStop==stop){CancelSoftwareCheck();PaintSoftware();}
            };
            softwareTimeout.Start();
            Task.Run(delegate{
                SoftwareRelease found=null;
                try {found=lookup(token);}
                catch(Exception){/* Network messages and response bodies stay out of the UI. */}
                PostDevice(delegate{
                    if(softwareStop!=stop){stop.Dispose();return;}
                    FinishSoftwareRequest(stop);
                    softwareLatest=found;
                    if(found!=null&&updateTimer!=null)
                    {
                        prefs.LastReleaseCheck=DateTime.UtcNow.Ticks;
                        prefs.KnownRelease=found.Version;
                        try{prefs.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                    if(prefs.UpdateMode==2&&NewVersion&&found.Installable)DownloadSoftware(false);
                    else PaintSoftware();
                });
            });
        }
        void SetUpdateMode(int mode)
        {
            if(mode==prefs.UpdateMode)return;
            prefs.UpdateMode=mode;SavePrefs();
            if(mode!=2)
            {
                if(downloadingSoftware&&!interactiveDownload)CancelSoftwareCheck();
                if(!restartAfterUpdate)preparedUpdate=null;
            }
            if(mode==2&&softwareStop==null&&NewVersion&&softwareLatest.Installable)DownloadSoftware(false);
            else PaintSoftware();
        }
        void DownloadSoftware(bool interactive)
        {
            if(softwareStop!=null||!NewVersion||!softwareLatest.Installable)return;
            if(preparedUpdate!=null){if(interactive)RestartSoftware();return;}
            if(!UpdateInstaller.CanUpdate())
            {
                downloadProblem=ReleaseInfo.Portable?"请在可写的原目录中运行 PolarDeck.exe，再重试。":
                    "请从开始菜单打开已安装的 PolarDeck，或在发布页获取安装包。";
                PaintSoftware();return;
            }
            var release=softwareLatest;
            var stop=softwareStop=new CancellationTokenSource();
            var token=stop.Token;
            stop.CancelAfter(TimeSpan.FromMinutes(10));
            downloadingSoftware=true;interactiveDownload=interactive;downloadPercent=-1;downloadProblem=null;
            PaintSoftware();
            Task.Run(delegate{
                SignedUpdate result=null;
                string problem=null;
                try
                {
                    result=SignedUpdate.Fetch(release,token,delegate(int n){
                        PostDevice(delegate{
                            if(softwareStop!=stop)return;
                            downloadPercent=n;
                            if(softwareProgress!=null)softwareProgress(n);
                        });
                    });
                }
                catch(InvalidDataException){problem="签名、文件内容或版本不匹配。已停止更新，当前版本未改动。";}
                catch(System.Security.Cryptography.CryptographicException){problem="无法验证发布签名。已停止更新，当前版本未改动。";}
                catch(Exception){problem="无法从 GitHub 完成下载。请检查网络后重试，当前版本未改动。";}
                PostDevice(delegate{
                    if(softwareStop!=stop){stop.Dispose();return;}
                    FinishSoftwareRequest(stop);
                    downloadingSoftware=interactiveDownload=false;
                    preparedUpdate=result;downloadProblem=problem;
                    if(result!=null&&interactive&&repaintSoftware!=null&&!inTray)RestartSoftware();
                    else PaintSoftware();
                });
            });
        }
        void RestartSoftware()
        {
            if(preparedUpdate==null||closing||endingSession)return;
            if(busy||SavingChanges||MicActive&&Dirty)
            {
                downloadProblem="请先完成当前设备操作并保存修改，再重启软件。";
                PaintSoftware();return;
            }
            restartAfterUpdate=true;
            RequestExit();
            if(!closing){restartAfterUpdate=false;PaintSoftware();}
        }
        internal void InstallOnExit()
        {
            if(endingSession||preparedUpdate==null||!restartAfterUpdate&&prefs.UpdateMode!=2)return;
            try{UpdateInstaller.Start(preparedUpdate,restartAfterUpdate);}
            catch(Exception)
            {
                System.Windows.MessageBox.Show("无法准备更新。请确认程序文件夹可写、空间充足，然后重新打开 PolarDeck。当前版本未改动。",
                    ReleaseInfo.Product,System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Warning);
            }
        }
    }
}
