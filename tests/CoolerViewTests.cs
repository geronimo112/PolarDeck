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
        void CoolerClick(FrameworkElement host,string name)
        {
            LayoutAt(904,610);
            var button=TooltipTests.Elements(host).OfType<Button>().Single(b=>
                b.Content as string==name||AutomationProperties.GetName(b)==name);
            AssertHub(button.IsEnabled&&button.IsVisible==host.IsVisible&&button.ActualWidth>0,"reachable LCD option "+name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void CheckScreenEditor(Attached card,SimCooler mock,string art)
        {
            var previous=File.Exists(CoolerChoices.FileName)?File.ReadAllText(CoolerChoices.FileName):null;
            CoolerClick(productHeader,"水冷型号");LayoutAt(904,610);
            AssertHub(TooltipTests.Elements(overlay).OfType<ScrollViewer>().All(x=>x.ScrollableHeight<1),"appearance fits compact screen");
            foreach(string group in new[]{"B-GT 系列","SYN 与 E 系列","V LCD 系列"})
            {
                CoolerClick(overlay,group);LayoutAt(904,610);
                var illustrations=TooltipTests.Elements(overlay).OfType<Image>().ToArray();
                AssertHub(illustrations.Length==4&&illustrations.All(x=>x.Source.IsFrozen&&x.Source.Width>100&&x.Source.Height>50&&
                    x.ActualWidth>0&&x.ActualHeight>0),"four cooler illustrations "+group);
            }
            CoolerClick(overlay,"瓦尔基里 V360 LCD 白色款");
            AssertHub(overlay==null&&card.Name=="瓦尔基里 V360 LCD 白色款"&&card.Model==DeviceModel.Cooler&&
                card.Look.Key=="V360W"&&CoolerLook.Read(card.Profile.Panel,card.ScreenKey)==card.Look,"product selection changes no protocol");
            var offline=known.Cards(new System.Collections.Generic.List<Attached>(),Peripheral.MythCool).Single();
            AssertHub(offline.Name==card.Name&&offline.Remembered&&!offline.Ready&&!(GalleryCell(offline) is Button),"offline appearance stays read-only");
            var screenIcon=((Image)ProductPicture(card.Kind,187,card.Model)).Source;
            AssertHub(card.Model.Art=="MythCool.png"&&screenIcon is System.Windows.Media.Imaging.BitmapImage,"original LCD clock artwork");
            foreach(var item in new[]{card,offline})
            {
                var tile=GalleryCell(item,true);
                tile.Measure(new Size(258,211));tile.Arrange(new Rect(0,0,258,211));
                var image=TooltipTests.Elements(tile).OfType<Image>().Single();
                AssertHub(image.Source==screenIcon&&image.ActualHeight>0&&image.ActualWidth>0,
                    "model selection keeps screen icon on "+(item.Remembered?"offline":"connected")+" card");
            }
            CoolerClick(productHeader,"水冷型号");CoolerClick(overlay,"使用面板名称");
            AssertHub(card.Look==null&&card.Name==CoolerPanel.Default.Name,"restore detected name");
            CoolerClick(productScroll,"翻页");CoolerClick(productScroll,"字体");
            CoolerClick(productScroll,"衬线 · Georgia");CoolerClick(productScroll,"12 小时");LayoutAt(904,610);
            ClickSwitch(SwitchByName(productScroll,"显示秒钟"),false);
            AssertHub(coolerScene.ClockStyle==2&&coolerScene.Typeface==3&&coolerScene.TwelveHour&&!coolerScene.Seconds,"type and clock options");
            CoolerClick(productScroll,"样式");CoolerClick(productScroll,"自定义水冷屏配色");LayoutAt(904,610);
            var input=TooltipTests.Elements(overlay).OfType<TextBox>().Single();
            input.Text="#C3ACFC";CoolerClick(overlay,"使用此颜色");
            AssertHub(coolerScene.Palette==CoolerTheme.Custom&&coolerScene.CustomColor==0xc3acfc,"custom color");
            CoolerClick(productScroll,"底图");CoolerClick(productScroll,"试用极光湖");
            PumpUntil(()=>coolerFrame!=null&&coolerStart.IsEnabled);
            AssertHub(coolerScene.Source==CoolerPicture.Aurora&&coolerDraft.SourceSize.Width>=320,"embedded wallpaper");
            SetCoolerBackground(art);
            PumpUntil(()=>coolerFrame!=null&&coolerDraft.Ready);LayoutAt(904,610);
            var zoom=TooltipTests.Elements(productScroll).OfType<Rail>().Single(r=>AutomationProperties.GetName(r)=="底图缩放");
            zoom.Nudge(48);PumpUntil(()=>coolerStart.IsEnabled);
            AssertHub(coolerScene.Zoom==148&&coolerScene.Background==art&&coolerScene.Mode==CoolerMode.Clock,"zoom preview");
            CoolerClick(productScroll,"重置取景");
            CoolerClick(productScroll,"完整显示");CoolerClick(productScroll,"硬件监控");
            CoolerClick(productScroll,"趋势");CoolerClick(productScroll,"底图");
            AssertHub(coolerScene.Mode==CoolerMode.System&&coolerScene.SystemStyle==3&&coolerScene.ClockStyle==2&&coolerScene.Zoom==100&&
                coolerScene.Background==art&&coolerScene.BackgroundFit==CoolerFit.Contain,"independent styles, shared background");
            string gif=Path.Combine(DeviceFiles.Root,"animated.gif");
            CoolerMediaTests.MakeGif(gif);SetCoolerBackground(gif);CoolerClick(productScroll,"裁切填满");
            CoolerClick(productScroll,"30");PumpUntil(()=>coolerFrame!=null&&coolerStart.IsEnabled);
            LayoutAt(904,610);
            AssertHub(coolerScene.Fps==30&&productScroll.ScrollableHeight<1,"moving wallpaper and crop controls fit");
            CoolerClick(productScroll,"移除");
            AssertHub(coolerScene.Background==null&&mock.Writes==0&&mock.Claims==0&&mock.Frames==0&&
                previous==(File.Exists(CoolerChoices.FileName)?File.ReadAllText(CoolerChoices.FileName):null),"preview-only changes preserve the last send");
            coolerScene=new CoolerScene();coolerSection=0;PreviewCooler();DrawHub();
            PumpUntil(()=>coolerFrame!=null&&coolerStart.IsEnabled);
        }
        void CheckCoolerView()
        {
            var previous=attached;var savedKnown=known;var filter=galleryFilter;var wasScanned=scanned;
            var probe=coolerProbe;var port=coolerPort;var factory=createFeed;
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
                createFeed=s=>new CoolerFeed(s,()=>new CoolerStats{Cpu=52,Gpu=40,Degrees=48,Ram=37});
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
                CheckScreenEditor(card,screen,art);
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
                var previousSend=File.ReadAllBytes(CoolerChoices.FileName);
                screen.ShortWrite=true;
                PlayCooler();PumpUntil(()=>coolerPlayer==null);
                AssertHub(!coolerStart.IsEnabled&&screen.Releases==2&&coolerError!=null,"failed write blocks retry until re-read");
                AssertHub(previousSend.SequenceEqual(File.ReadAllBytes(CoolerChoices.FileName)),"failed write keeps the paused state");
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
                CloseCooler();coolerProbe=probe;coolerPort=port;createFeed=factory;coolerIdentity=null;coolerScene=null;coolerError=null;
                known=savedKnown;attached=previous;galleryFilter=filter;scanned=wasScanned;active=null;activePath=null;hubReading=false;hubNotice="";
                DrawHub();
            }
            Console.WriteLine("PASS LCD page, preview-only edits, background transfers, live replacement, stop, busy and retry without replay");
        }
    }
}
