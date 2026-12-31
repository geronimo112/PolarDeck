using System;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CheckCoolerView()
        {
            var previous=attached;var savedKnown=known;var filter=galleryFilter;var wasScanned=scanned;
            var probe=coolerProbe;var port=coolerPort;
            var screen=new SimCooler();
            var card=new Attached{Kind=Peripheral.MythCool,Ready=true,Recognized=true,State="USB 已连接",Receiver=SimCooler.Path};
            var art=Path.Combine(DeviceFiles.Root,"synthetic-waterblock.png");
            Directory.CreateDirectory(DeviceFiles.Root);
            using(var image=new System.Drawing.Bitmap(16,16))
            {
                using(var g=System.Drawing.Graphics.FromImage(image))g.Clear(System.Drawing.Color.Red);
                image.Save(art,ImageFormat.Png);
            }
            try
            {
                known=new KnownProducts();attached=new[]{card}.ToList();scanned=true;
                coolerScene=new CoolerScene();
                coolerProbe=p=>screen.Identity;coolerPort=p=>screen;
                active=null;galleryFilter=Peripheral.MythCool;known.Observe(attached);
                DrawHub();CheckHubLayout();
                AssertHub(TooltipTests.Elements(hubHost).OfType<Image>().Single().Source!=null,"LCD picture");
                AssertHub(DeviceInventory.Scan(known.Cards(attached,null).ToArray(),deviceGate).Length==0,"no firmware route for LCD");
                EnterProduct(card);
                PumpUntil(()=>!hubReading&&coolerFrame!=null);
                CheckHubLayout();
                LayoutAt(904,610);
                AssertHub(productScroll.ScrollableHeight<1,"clock fits compact height");
                AssertHub(active==Peripheral.MythCool&&coolerStart.IsEnabled&&screen.Writes==0&&current==null&&edit==null&&
                    hubReset==null&&hubLibrary==null&&!HubDirty,"isolated clock preview");
                CoolerVisibility(false);
                AssertHub(coolerDraft==null&&coolerFrame==null,"hidden preview releases decoder");
                CoolerVisibility(true);PumpUntil(()=>coolerFrame!=null);
                LayoutAt(904,610);
                AssertHub(coolerPreview.Source==coolerFrame&&screen.Claims==0,"restored preview without a write");
                var missing=new Attached{Kind=Peripheral.MythCool,Remembered=true,State="未连接"};
                AssertHub(!(GalleryCell(missing) is Button),"no offline send");
                var rail=TooltipTests.Elements(productScroll).OfType<Rail>().Single();rail.Nudge(-10);
                PumpUntil(()=>coolerStart.IsEnabled);
                AssertHub(screen.Frames==0&&screen.Writes==0&&coolerScene.Brightness==90,"brightness preview only");
                PlayCooler();PumpUntil(()=>!coolerPending);
                AssertHub(screen.Frames>0&&screen.Claims==1&&!coolerStart.IsEnabled&&coolerStop.IsEnabled,"start verified stream");
                var first=coolerLive;
                CoolerVisibility(false);
                AssertHub(coolerDraft==null&&coolerPlayer!=null&&first.Ready,"minimize preserves active stream");
                CoolerVisibility(true);PumpUntil(()=>coolerFrame!=null);
                AssertHub(coolerPreview.Source==coolerFrame&&first==coolerDraft&&screen.Claims==1,"resume uses live stream");
                EditCooler(s=>s.Mode=CoolerMode.Media);
                CheckHubLayout();
                AssertHub(!coolerStart.IsEnabled&&coolerLive==first&&coolerDraft==null,"empty media keeps live picture");
                SetCoolerFile(art);PumpUntil(()=>coolerStart.IsEnabled);
                AssertHub(coolerLive==first&&coolerLive!=coolerDraft,"new media preview is private");
                EditCooler(s=>s.Turn=1);PumpUntil(()=>coolerStart.IsEnabled);
                PlayCooler();PumpUntil(()=>!coolerPending);
                AssertHub(screen.Claims==1&&screen.Last[8]==94&&screen.Last[10]>220,"replace picture without USB restart");
                var red=coolerLive;
                string replacement=art+".next";
                using(var image=new System.Drawing.Bitmap(16,16))
                {
                    using(var g=System.Drawing.Graphics.FromImage(image))g.Clear(System.Drawing.Color.Blue);
                    image.Save(replacement,ImageFormat.Png);
                }
                File.Replace(replacement,art,null);
                SetCoolerFile(art);
                AssertHub(coolerDraft!=red&&coolerLive==red,"explicit same-path selection reloads a separate preview");
                PumpUntil(()=>coolerStart.IsEnabled);
                AssertHub(coolerPixels[0]>220&&coolerPixels[2]<5&&screen.Last[8]==94,"replaced file stays local before send");
                PlayCooler();PumpUntil(()=>!coolerPending);
                AssertHub(screen.Claims==1&&screen.Last[8]>220&&screen.Last[10]<115,"same-path replacement commits once");
                ReturnToDevices();AssertHub(coolerPlayer!=null&&coolerDraft==null&&coolerPreview==null,"keep playing off page");
                EnterProduct(card);PumpUntil(()=>coolerFrame!=null);
                AssertHub(!hubReading&&coolerPlayer!=null&&coolerLive==coolerDraft,"return to active preview");
                StopCooler();PumpUntil(()=>coolerPlayer==null);
                AssertHub(screen.Releases==1&&!screen.claimed&&coolerStart.IsEnabled,"stop releases both interfaces");
                screen.ShortWrite=true;
                PlayCooler();PumpUntil(()=>coolerPlayer==null);
                AssertHub(!coolerStart.IsEnabled&&screen.Releases==2&&coolerError!=null,"failed write blocks retry until re-read");
                int count=screen.Frames;
                coolerProbe=delegate{throw new IOException("模拟占用");};
                ReadCooler();PumpUntil(()=>!hubReading);
                AssertHub(coolerIdentity==null&&coolerError=="模拟占用"&&screen.Frames==count,"busy leaves preview, no replay");
                coolerProbe=p=>screen.Identity;
                ReadCooler();PumpUntil(()=>!hubReading);
                AssertHub(coolerStart.IsEnabled&&screen.Frames==count,"reconnect does not replay");
                SetCoolerFile(art+".gone");PumpUntil(()=>coolerDraft.Error!=null);
                RefreshCoolerPicture();
                AssertHub(!coolerStart.IsEnabled&&coolerFrame==null,"no stale frame on bad media");
                ReturnToDevices();
                AssertHub(coolerDraft==null&&coolerPlayer==null,"closed preview");
            }
            finally
            {
                CloseCooler();coolerProbe=probe;coolerPort=port;coolerIdentity=null;coolerScene=null;coolerError=null;
                known=savedKnown;attached=previous;galleryFilter=filter;scanned=wasScanned;active=null;activePath=null;hubReading=false;hubNotice="";
                DrawHub();
            }
            Console.WriteLine("PASS LCD page, preview-only edits, background transfers, live replacement, stop, busy and retry without replay");
        }
    }
}
