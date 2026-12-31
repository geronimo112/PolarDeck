using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly Dictionary<DeviceModel,ImageSource> products=new Dictionary<DeviceModel,ImageSource>();
        static BitmapImage ProductAsset(string resource,Int32Rect bounds,int height=0)
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                var source=new BitmapImage();
                source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.StreamSource=stream;
                if(!bounds.IsEmpty)source.SourceRect=bounds;
                if(height>0)source.DecodePixelHeight=height;
                source.EndInit();source.Freeze();return source;
            }
        }
        static ImageSource MadeProduct()
        {
            // Two separately installed parts. All 68 keys, legends, sides and chassis
            // are from the unmodified GL catalog asset. Only the top 17 units use the
            // transparent replacement light box. Exclude the detached switch.
            var board=ProductAsset("Made68.png",new Int32Rect(33,181,445,143));
            var bar=ProductAsset("ClearBar.png",new Int32Rect(8,14,2075,85));
            var parts=new DrawingGroup();
            parts.Children.Add(new ImageDrawing(bar,new Rect(0,0,445,17.4)));
            parts.Children.Add(new ImageDrawing(board,new Rect(0,17,445,143)));
            var image=new DrawingImage(parts);image.Freeze();return image;
        }
        static FrameworkElement ReceiverPicture(double height)
        {
            var icon=U.Icon("receiver","Dim",Math.Min(height*.74,84));
            var picture=new Grid{MaxHeight=height,IsHitTestVisible=false};
            picture.Children.Add(icon);
            AutomationProperties.SetName(picture,"ATK 8K 接收器");
            return picture;
        }
        static FrameworkElement ProductPicture(Peripheral kind,double maxHeight=220,DeviceModel profile=null)
        {
            profile=profile??DeviceModel.Default(kind);
            ImageSource pixels;
            if(!products.TryGetValue(profile,out pixels))
            {
                pixels=profile==DeviceModel.GL?MadeProduct():profile.Panel!=null&&profile.Panel!=CoolerPanel.Default?
                    PanelPicture(profile.Panel):ProductAsset(profile.Art,Int32Rect.Empty,kind==Peripheral.Atk?700:0);
                products.Add(profile,pixels);
            }
            var image=new Image{Source=pixels,Stretch=Stretch.Uniform,MaxHeight=maxHeight,
                HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,
                IsHitTestVisible=false};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(image,profile.Title+(profile.Panel==null?" 产品图":" 屏幕图标"));
            return image;
        }
        static Grid HubRows(params double[] heights)
        {
            var g=new Grid();
            foreach(double h in heights)g.RowDefinitions.Add(new RowDefinition{
                Height=h<0?GridLength.Auto:h==0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
            return g;
        }
        static void Put(Grid grid,UIElement child,int row,int col=0)
        {Grid.SetRow(child,row);Grid.SetColumn(child,col);grid.Children.Add(child);}
        static Brush PhotoBackdrop()
        {
            var glow=new RadialGradientBrush(U.B("#73747C").Color,U.B("#00323238").Color);
            glow.GradientStops.Insert(1,new GradientStop(U.B("#99494952").Color,.68));
            glow.RadiusX=.45;glow.RadiusY=.54;glow.Freeze();
            return glow;
        }
        FrameworkElement GalleryCell(Attached item,bool narrow=false)
        {
            var kind=item.Kind;
            bool wait=!item.Ready||kind==Peripheral.Razer&&linked==false;
            var face=HubRows(-1,0,-1);
            var name=U.Text(item.Name,narrow?16:17.5,item.Remembered?"Dim":"Ink",true);
            if(item.Look!=null)name.ToolTip=item.Name+"   ·   手动确认";
            var status=U.H(U.Right(U.Dot(item.Remembered?"Off":wait?"Orange":kind==Peripheral.Razer&&linked!=true?"Blue":"Green",6),7),
                U.Text(item.State,12.5,"Dim"));
            Put(face,U.Row(U.Text(Attached.Category(kind),13,"Muted",true),status),0);
            var picture=item.ReceiverOnly?ReceiverPicture(187):ProductPicture(kind,kind==Peripheral.MelGeek?139:187,item.Model);
            if(kind==Peripheral.MelGeek)picture.MaxWidth=372;
            if(kind==Peripheral.Razer)picture.Margin=new Thickness(18,0,-18,0);
            var art=new Grid{Margin=new Thickness(10,7,10,9)};
            if(U.Dark&&kind!=Peripheral.MelGeek)art.Background=PhotoBackdrop();
            art.Children.Add(picture);
            Put(face,art,1);
            if(item.Remembered)
            {
                art.Opacity=U.Dark?.34:.32;
                var remove=U.Btn("移除记录",delegate{ForgetProduct(item.Profile);},"Clear","Dim","只从首页移除，预设和备份保留");
                remove.FontSize=12;remove.Padding=new Thickness(6,1,3,1);remove.MinHeight=23;
                Put(face,U.Row(name,remove),2);
                var offline=U.Box(face,U.Dark?"#222225":"#FAFAFB",19,24,20);
                offline.BorderBrush=U.B("Rule");offline.BorderThickness=new Thickness(1);
                AutomationProperties.SetName(offline,item.Name+" · 未连接");
                return offline;
            }
            Put(face,U.Row(name,U.Icon("next","Dim",17)),2);
            var button=U.Btn(face,delegate{EnterProduct(item);},"Surface","Ink");
            button.Style=(Style)Application.Current.FindResource("ProductCard");
            button.VerticalContentAlignment=VerticalAlignment.Stretch;
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=narrow?new Thickness(18,20,18,21):new Thickness(24,20,24,21);
            AutomationProperties.SetName(button,item.Name+" · "+item.State);
            if(item.Profile==DeviceModel.GL)button.ToolTip="MADE68 Ultra+ 绿光   ·   透明灯箱";
            return button;
        }
        FrameworkElement Gallery()
        {
            var canvas=HubRows(-1,0,-1);
            canvas.MaxWidth=1250;canvas.MaxHeight=908;
            var refreshButton=U.IconBtn("refresh","刷新设备  F5",delegate{Scan(true);},"Clear","Muted",18);
            var options=U.IconBtn("gear","应用设置",ApplicationOptions,"Clear","Muted",19);
            var cards=known.Cards(attached,galleryFilter).ToList();
            int present=cards.Count(x=>!x.Remembered&&x.Ready&&(x.Kind!=Peripheral.Razer||linked==true));
            int missing=cards.Count(x=>x.Remembered),waiting=cards.Count-present-missing;
            string summary=scanned?present+" 台已连接"+(waiting>0?"  ·  "+waiting+" 台待检查":"")+(missing>0?"  ·  "+missing+" 台未连接":""):"正在检测…";
            var title=U.Text("我的设备",27,"Ink",true);
            var categories=U.Segments(new[]{"全部","键盘","鼠标","耳机","麦克风","水冷屏"},
                galleryFilter.HasValue?Array.IndexOf(KnownProducts.Order,galleryFilter.Value)+1:0,delegate(int selected){
                    galleryFilter=selected==0?(Peripheral?)null:KnownProducts.Order[selected-1];hubNotice="";DrawHub();
                });
            categories.Width=342;categories.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(categories,"设备分类");
            int updates=catalog.Count(x=>x.Status==ReleaseStatus.New);
            var sound=U.ActionBtn("wave","音频设置",OpenAudioPage);
            sound.Padding=new Thickness(11,1,11,1);sound.MinHeight=31;sound.Height=31;
            var update=U.ActionBtn("update","固件更新"+(updates==0?"":"  "+updates),OpenCatalog);
            update.Padding=new Thickness(11,1,11,1);update.MinHeight=31;update.Height=31;
            Put(canvas,U.Space(U.Row(title,U.H(U.Right(categories,16),U.Right(sound,8),U.Right(update,10),U.Right(refreshButton,5),options)),8,0,8,15),0);
            if(scanned&&cards.Count>0)
            {
                // Keep the desk's five live devices visible without scrolling.
                // The wide top row gives the keyboard its full landscape space.
                bool five=cards.Count==5;
                int cols=five?6:cards.Count==1?1:2;
                int rows=five?2:(cards.Count+cols-1)/cols;
                Grid grid=new Grid{MaxHeight=rows==1?345:rows==2?740:Double.PositiveInfinity,MaxWidth=cols==1?565:1250};
                for(int i=0;i<cols;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
                for(int i=0;i<rows;i++)grid.RowDefinitions.Add(new RowDefinition());
                for(int i=0;i<cards.Count;i++)
                {
                    var card=GalleryCell(cards[i],five&&i>=2);card.Margin=new Thickness(9);
                    if(five)
                    {
                        Grid.SetColumnSpan(card,i<2?3:2);
                        Put(grid,card,i<2?0:1,i<2?i*3:(i-2)*2);
                    }
                    else Put(grid,card,i/cols,i%cols);
                }
                if(rows==1)grid.VerticalAlignment=VerticalAlignment.Top;
                if(rows==1)grid.Height=324;
                if(rows>2)
                {
                    grid.Height=rows*257;
                    Put(canvas,new ScrollViewer{Content=grid,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility=ScrollBarVisibility.Auto,CanContentScroll=false,Focusable=false},1);
                }
                else Put(canvas,grid,1);
            }
            else
            {
                string none=galleryFilter.HasValue?"还没有连接过"+Attached.Category(galleryFilter.Value):"没有检测到支持的设备";
                var empty=U.V(U.Icon("overview","Dim",35),U.Above(U.Text(scanned?none:"正在检测设备…",18,"Ink",true),16));
                if(scanned)
                {
                    empty.Children.Add(U.Above(U.Paragraph("插入 USB 设备或无线接收器，设备会自动显示在这里。"),9));
                    empty.Children.Add(U.Above(U.Btn("重新检测",delegate{Scan(true);},"Primary","White"),18));
                }
                empty.VerticalAlignment=VerticalAlignment.Center;
                foreach(FrameworkElement child in empty.Children)child.HorizontalAlignment=HorizontalAlignment.Center;
                Put(canvas,empty,1);
            }
            var notice=String.IsNullOrEmpty(hubNotice)?scanWarning:hubNotice;
            if(String.IsNullOrEmpty(notice))notice=coolerNotice;
            hubStatus=U.Text(String.IsNullOrEmpty(notice)?summary:notice,12.5,!String.IsNullOrEmpty(notice)&&(notice==scanWarning||notice==coolerNotice)?"Orange":"Dim");
            hubStatus.ToolTip=hubStatus.Text;
            var signature=U.H(U.Right(new Border{Background=new ImageBrush(Icon),Width=18,Height=18},7),
                U.Text(ReleaseInfo.Product,12.5,"Muted",true),U.Space(U.Text(ReleaseInfo.DisplayVersion,12,"Dim"),7,0,0,0));
            var check=softwareButton=U.Btn(UpdateLabel,CheckSoftwareUpdate,"Clear","Blue",ReleaseInfo.LocalTest?"本地测试说明":"检查 PolarDeck 软件更新");
            check.MinHeight=24;check.Height=24;check.FontSize=12.5;check.Padding=new Thickness(6,0,6,0);
            Put(canvas,U.Space(U.Row(U.Right(hubStatus,12),U.H(U.Right(signature,10),check)),9,9,4,0),2);
            return U.Space(canvas,40,45,40,23);
        }
        void ApplicationOptions()
        {
            var appearance=U.Segments(new[]{"浅色","深色"},prefs.Dark?1:0,delegate(int n){
                if(prefs.Dark==(n==1))return;
                Dismiss();prefs.Dark=n==1;SavePrefs();U.Theme(prefs.Dark);BuildShell();ApplicationOptions();
            });
            appearance.Width=149;
            var resident=U.Switch("关闭到系统托盘",prefs.Resident,SetResident);
            var storage=U.H(U.Right(U.Btn("外设",delegate{OpenHubFolder(DeviceFiles.Root);},"Control","Ink","打开外设预设与备份文件夹"),8),
                U.Btn("麦克风",delegate{OpenHubFolder(Profiles.Home);},"Control","Ink","打开罗德麦克风预设与备份文件夹"));
            var settings=U.V(Setting("外观","所有设备共用这个配色。",appearance),U.Rule(9),
                LoginSetting(),U.Rule(9),
                Setting("关闭到系统托盘","托盘中保留水冷屏播放。按 Ctrl+Q 可退出。",resident),U.Rule(9),
                ResumeSetting(),U.Rule(9),
                Setting("预设与备份",ReleaseInfo.LocalTest?"保存在程序旁的 TestData 文件夹。":
                    ReleaseInfo.Portable?"保存在程序旁的 Data 文件夹。":"保存在当前 Windows 用户的数据目录。",storage),
                U.Rule(9),Setting(ReleaseInfo.LocalTest?"本地测试":"软件更新",ReleaseInfo.LocalTest?"独立数据目录，软件更新已停用。":"GitHub  ·  "+UpdateModeName,U.Btn(UpdateLabel,CheckSoftwareUpdate,"BlueWash","Blue")),
                U.Rule(9),U.Row(U.H(U.Right(new Image{Source=Icon,Width=36,Height=36},11),
                    U.V(U.Text(Program.VersionText,14,"Ink",true),
                        U.Above(U.Text(ReleaseInfo.Edition+"    ·    "+ReleaseInfo.Developer,12.5,"Dim"),2))),
                    U.H(U.Right(U.Btn("使用指南",Guide,"Clear","Blue"),6),U.Btn("关于与许可",AboutHub,"Clear","Blue"))));
            ShowSheet("应用设置",settings,554);
        }
        void Guide()
        {
            var body=U.V();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("guide.txt"))
            {
                if(stream==null)body.Children.Add(U.Paragraph("请查看随附的《使用指南》。"));
                else using(var reader=new StreamReader(stream))
                {
                    var guide=reader.ReadToEnd().Replace("\r\n","\n").Trim();
                    foreach(var block in guide.Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries))
                    {
                        string part=block.Trim();
                        if(part.Length==0)continue;
                        bool heading=part.IndexOf('\n')<0&&part.Length<18;
                        var text=heading?U.Text(part,17,"Ink",true):U.Paragraph(part,13.5,"Muted");
                        body.Children.Add(U.Above(text,body.Children.Count==0?0:heading?20:10));
                    }
                }
            }
            ShowSheet("使用指南",body,646);
        }
        void OpenHubFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});
            }
            catch(Exception){Dismiss();HubMessage("无法打开数据文件夹。请检查文件夹权限。","Red");}
        }
        void AboutHub()
        {
            var identity=U.H(U.Right(new Image{Source=Icon,Width=62,Height=62},15),
                U.V(U.Text(ReleaseInfo.Product,25,"Ink",true),U.Above(U.Text(ReleaseInfo.DisplayVersion,14,"Muted"),2)));
            var edition=U.Box(U.Text(ReleaseInfo.Edition+"  ·  x64",12.5,"Muted",true),"Inset",8,11,6);
            edition.VerticalAlignment=VerticalAlignment.Center;
            ShowSheet("关于 PolarDeck",U.V(U.Row(identity,edition),U.Rule(18),
                U.Row(U.Text("开发者",14,"Muted"),U.Text(ReleaseInfo.Developer,15,"Ink",true)),U.Rule(12),
                U.Row(U.H(U.Right(U.Text(ReleaseInfo.LocalTest?"基础版本":"版本号",14,"Muted"),13),U.Text(ReleaseInfo.Version,14,"Ink")),
                    U.Btn(ReleaseInfo.LocalTest?"测试说明":"检查更新",CheckSoftwareUpdate,"BlueWash","Blue")),U.Rule(12),
                U.Paragraph(ReleaseInfo.LocalTest?"本地测试版，独立保存设置，已停用软件更新。":"在本机管理键盘、鼠标、耳机、麦克风和水冷屏。软件更新来自 GitHub，设备固件由你单独检查。",14),
                U.Above(U.Paragraph(ReleaseInfo.LocalTest?"预设和备份放在测试程序旁的 TestData 文件夹。请勿分享个人数据。":
                    ReleaseInfo.Portable?"预设和备份放在程序旁的 Data 文件夹。分享软件时请使用原始压缩包，避免带上个人数据。":
                    "预设和备份保存在当前 Windows 用户的数据目录，卸载时保留。",13,"Dim"),9),
                U.Above(U.Row(U.Text(ReleaseInfo.Copyright,12.5,"Dim"),
                    U.Btn("第三方声明",ThirdPartyNotices,"Clear","Blue")),15)),490);
        }
        void ThirdPartyNotices()
        {
            string notices;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("THIRD-PARTY.txt"))
            {
                if(stream==null)notices="见随附说明。";
                else using(var reader=new StreamReader(stream))notices=reader.ReadToEnd();
            }
            ShowSheet("第三方声明",U.V(U.Paragraph(notices,12.5),U.Above(U.Btn("返回关于",AboutHub),14)),600);
        }
    }
}
