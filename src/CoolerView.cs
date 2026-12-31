using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        Image coolerPreview;
        TextBlock coolerStatus,coolerPlaceholder;
        Button coolerStart,coolerStop;
        static readonly int[] CoolerRates={12,24,30};

        void EditCooler(Action<CoolerScene> change,bool redraw=true)
        {
            if(active!=Peripheral.MythCool||coolerScene==null)return;
            change(coolerScene);
            PreviewCooler();
            if(redraw)DrawHub(true);
        }
        void ChooseCoolerFile()
        {
            var pick=new OpenFileDialog{
                Title="选择水冷屏素材",
                Filter="图片、GIF 或视频|*.jpg;*.jpeg;*.bmp;*.png;*.gif;*.mp4;*.m4v|图片与动图|*.jpg;*.jpeg;*.png;*.bmp;*.gif|MP4 视频|*.mp4;*.m4v",
                Multiselect=false,CheckFileExists=true,RestoreDirectory=true};
            if(pick.ShowDialog(this)==true)SetCoolerFile(pick.FileName);
        }
        void SetCoolerFile(string file)
        {
            if(active!=Peripheral.MythCool||overlay!=null)return;
            if(!CoolerDriver.LocalPath(file))
            {HubMessage("请将素材放到本机磁盘后再选择。","Orange");return;}
            EditCooler(delegate(CoolerScene s){s.Mode=CoolerMode.Media;s.File=file;s.Selection++;});
        }
        static string DroppedFile(DragEventArgs e)
        {
            if(!e.Data.GetDataPresent(DataFormats.FileDrop,false))return null;
            var files=e.Data.GetData(DataFormats.FileDrop,false) as string[];
            return files!=null&&files.Length==1?files[0]:null;
        }
        FrameworkElement CoolerStage()
        {
            coolerPreview=new Image{Width=320,Height=240,Stretch=Stretch.Uniform,Source=coolerFrame,SnapsToDevicePixels=true};
            AutomationProperties.SetName(coolerPreview,"320 × 240 水冷屏画面预览");
            RenderOptions.SetBitmapScalingMode(coolerPreview,BitmapScalingMode.HighQuality);
            var panel=new Grid{Width=320,Height=240,Background=Brushes.Black};
            panel.Children.Add(coolerPreview);
            coolerPlaceholder=U.Text("加载预览…",14,"#B7C1CE");
            coolerPlaceholder.HorizontalAlignment=HorizontalAlignment.Center;
            panel.Children.Add(coolerPlaceholder);
            var glass=U.Box(panel,"#111217",15,9,9);
            glass.BorderBrush=U.B("#3D4049");glass.BorderThickness=new Thickness(1);
            glass.HorizontalAlignment=HorizontalAlignment.Center;
            var rim=new Grid{HorizontalAlignment=HorizontalAlignment.Center};
            rim.Children.Add(new Border{Background=U.B("#14151B"),CornerRadius=new CornerRadius(15),Effect=U.Shadow(14,.18)});
            rim.Children.Add(glass);
            var stage=U.Box(rim,"Inset",18,12,27);
            stage.AllowDrop=true;
            stage.DragOver+=delegate(object sender,DragEventArgs e){
                e.Effects=DroppedFile(e)==null?DragDropEffects.None:DragDropEffects.Copy;e.Handled=true;};
            stage.Drop+=delegate(object sender,DragEventArgs e){
                e.Handled=true;string file=DroppedFile(e);if(file!=null)SetCoolerFile(file);};
            var size=U.Text("320 × 240",13,"Dim");
            return U.V(U.Row(U.Text("画面预览",16,"Ink",true),size),U.Above(stage,13),
                U.Above(U.Paragraph("可直接拖入一张图片、GIF 或 MP4 视频。",12.5,"Dim"),12));
        }
        FrameworkElement CoolerBrightness()
        {
            var number=U.Text(coolerScene.Brightness+"%",14,"Blue",true);
            var rail=new Rail{Value=(coolerScene.Brightness-5)/95.0,Foreground=U.B("Blue"),Height=32};
            AutomationProperties.SetName(rail,"画面亮度");
            rail.Nudge=delegate(int delta){rail.Value=Math.Max(0,Math.Min(1,rail.Value+delta/95.0));};
            rail.ValueChanged+=delegate{
                int value=5+(int)Math.Round(rail.Value*95);
                if(coolerScene.Brightness==value)return;
                number.Text=value+"%";EditCooler(s=>s.Brightness=value,false);
            };
            return U.V(U.Row(U.Text("画面亮度",14,"Ink",true),number),U.Above(rail,3));
        }
        FrameworkElement CoolerOptions()
        {
            var s=coolerScene;
            var modes=U.Segments(new[]{"时钟","硬件监控","图片与视频"},(int)s.Mode,n=>EditCooler(c=>c.Mode=(CoolerMode)n));
            AutomationProperties.SetName(modes,"显示内容");
            var settings=U.V(U.Text("显示内容",16,"Ink",true),U.Above(modes,13));
            if(s.Mode==CoolerMode.Media)
            {
                bool selected=!String.IsNullOrEmpty(s.File);
                var file=U.Text(selected?Path.GetFileName(s.File):"尚未选择素材",13,selected?"Ink":"Dim");
                var choose=U.Btn(selected?"更换文件…":"选择文件…",ChooseCoolerFile,"BlueWash","Blue");
                settings.Children.Add(U.Above(U.Row(U.Right(file,8),choose),14));
                var fit=U.Segments(new[]{"裁切填满","完整显示","拉伸"},(int)s.Fit,n=>EditCooler(c=>c.Fit=(CoolerFit)n));
                AutomationProperties.SetName(fit,"画面适配");
                settings.Children.Add(U.Above(fit,10));
                if(selected&&(CoolerPicture.Video(s.File)||String.Equals(Path.GetExtension(s.File),".gif",StringComparison.OrdinalIgnoreCase)))
                {
                    var rates=U.Segments(new[]{"12","24","30"},Array.IndexOf(CoolerRates,s.Fps),n=>EditCooler(c=>c.Fps=CoolerRates[n]));
                    rates.Width=156;
                    AutomationProperties.SetName(rates,"每秒最多帧数");
                    settings.Children.Add(U.Above(U.Row(U.Text("帧率上限  FPS",13,"Muted"),rates),12));
                }
                settings.Children.Add(U.Above(U.Paragraph("视频静音循环。发送后在本机记住文件位置。",12.5,"Dim"),10));
            }
            else
            {
                var tones=U.Segments(new[]{"冰川蓝","珊瑚橙","月光白"},s.Palette,n=>EditCooler(c=>c.Palette=n));
                AutomationProperties.SetName(tones,"画面配色");
                settings.Children.Add(U.Above(U.Text("配色",14,"Ink",true),19));
                settings.Children.Add(U.Above(tones,9));
                settings.Children.Add(U.Above(U.Paragraph(s.Mode==CoolerMode.Clock?"使用 Windows 本地日期和 24 小时时钟。":
                    "CPU、内存占用和 NVIDIA 显卡温度、负载。无读数时显示横线。",12.5,"Dim"),10));
            }
            var rotation=U.Segments(new[]{"0°","90°","180°","270°"},s.Turn,n=>EditCooler(c=>c.Turn=n));
            AutomationProperties.SetName(rotation,"顺时针旋转");
            settings.Children.Add(U.Rule(16));
            settings.Children.Add(U.Text("顺时针旋转",14,"Ink",true));
            settings.Children.Add(U.Above(rotation,9));
            settings.Children.Add(U.Above(CoolerBrightness(),17));
            return settings;
        }
        void CoolerView(StackPanel body)
        {
            if(coolerScene==null)coolerScene=new CoolerScene();
            var main=new Grid{MaxWidth=1000};
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=365});
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(32)});
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            Put(main,CoolerStage(),0);
            Put(main,CoolerOptions(),0,2);
            body.Children.Add(U.Above(main,10));
            RefreshCoolerPicture();
        }
        FrameworkElement CoolerFooter()
        {
            hubStatus=U.Text("",12.5,"Dim");
            coolerStatus=U.Text("",13,"Muted",true);
            hubRefresh=U.IconBtn("refresh","重新检测水冷屏  F5",delegate{ReadProduct();},"Clear","Muted",16);
            coolerStart=U.Btn("发送到屏幕",PlayCooler,"Primary","White");
            coolerStart.MinWidth=115;
            coolerStop=U.Btn("停止显示",StopCooler,"Control","Ink");
            var row=new DockPanel();
            DockPanel.SetDock(hubRefresh,Dock.Left);row.Children.Add(U.Right(hubRefresh,10));
            var actions=U.H(U.Right(coolerStop,10),coolerStart);
            DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
            row.Children.Add(U.Right(U.V(coolerStatus,U.Above(hubStatus,3)),12));
            return U.V(U.Rule(0),U.Space(row,33,12,40,14));
        }
        void UpdateCoolerFooter()
        {
            if(coolerStatus==null||hubStatus==null||hubRefresh==null||active!=Peripheral.MythCool)return;
            bool live=coolerPlayer!=null,applied=live&&coolerDraft==coolerLive;
            bool ready=coolerDraft!=null&&coolerDraft.Ready&&coolerFrame!=null;
            bool idle=!coolerPending&&!coolerStopping&&!driverBusy&&!hubReading;
            string fault=coolerDraft==null?null:coolerDraft.Error;
            string status=driverBusy?"正在处理驱动":hubReading?"正在核对屏幕…":coolerStopping?"正在停止…":coolerPending?"正在发送…":
                live?applied?"正在显示":"正在显示上一幅画面":coolerIdentity!=null?"水冷屏已就绪":"仅本机预览";
            coolerStatus.Text=status;
            coolerStatus.Foreground=U.B(live||coolerIdentity!=null?"Green":"Muted");
            coolerStart.Content=live?"更新画面":"发送到屏幕";
            coolerStart.IsEnabled=idle&&!applied&&ready&&coolerIdentity!=null&&coolerIdentity.Path==activePath&&!hubMissing;
            coolerStop.IsEnabled=live&&!coolerStopping;
            coolerStop.Visibility=live?Visibility.Visible:Visibility.Collapsed;
            hubRefresh.IsEnabled=!live&&idle;
            coolerPlaceholder.Visibility=coolerFrame==null?Visibility.Visible:Visibility.Collapsed;
            coolerPlaceholder.Text=fault!=null?"预览不可用":coolerDraft==null?"将图片或视频拖到这里":"正在生成预览…";
            var message=String.IsNullOrEmpty(hubNotice)?(fault??coolerError):hubNotice;
            hubStatus.Text=message??(hubReading?"正在检查型号和视频接口。":coolerStopping?"正在释放 USB 接口。":
                coolerPending?"正在等待屏幕确认。":applied?"返回首页或收至托盘会继续播放，退出程序时停止。":
                coolerDraft==null?"请选择本机素材。":live?"预览不会打断播放，点「更新画面」替换。":"只有点「发送到屏幕」才会改变水冷屏。");
            hubStatus.ToolTip=hubStatus.Text;
            hubStatus.Foreground=U.B(!String.IsNullOrEmpty(hubNotice)?hubColor:message==null?"Dim":"Orange");
        }
    }
}
