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
        int coolerSection;
        static readonly int[] CoolerRates={12,24,30};

        void EditCooler(Action<CoolerScene> change,bool redraw=true)
        {
            if(active!=Peripheral.MythCool||coolerScene==null)return;
            change(coolerScene);
            PreviewCooler();
            if(redraw)DrawHub(true);
        }
        void ChooseCoolerFile(bool background=false)
        {
            var pick=new OpenFileDialog{
                Title=background?"选择时钟或监控底图":"选择水冷屏素材",
                Filter="图片、GIF 或视频|*.jpg;*.jpeg;*.bmp;*.png;*.gif;*.mp4;*.m4v|图片与动图|*.jpg;*.jpeg;*.png;*.bmp;*.gif|MP4 视频|*.mp4;*.m4v",
                Multiselect=false,CheckFileExists=true,RestoreDirectory=true};
            if(pick.ShowDialog(this)==true)
            {
                if(background)SetCoolerBackground(pick.FileName);else SetCoolerFile(pick.FileName);
            }
        }
        void SetCoolerFile(string file)
        {
            if(active!=Peripheral.MythCool||overlay!=null)return;
            if(!CoolerDriver.LocalPath(file))
            {HubMessage("请将素材放到本机磁盘后再选择。","Orange");return;}
            EditCooler(delegate(CoolerScene s){s.Mode=CoolerMode.Media;s.File=file;s.Selection++;});
        }
        void SetCoolerBackground(string file)
        {
            if(active!=Peripheral.MythCool||overlay!=null||coolerScene.Mode==CoolerMode.Media)return;
            if(file!=null&&file!=CoolerPicture.Aurora&&!CoolerDriver.LocalPath(file))
            {HubMessage("请选择本机磁盘上的底图。","Orange");return;}
            coolerSection=2;
            EditCooler(delegate(CoolerScene s){
                if(s.Background!=file)CoolerCrop.Reset(s);
                s.Background=file;s.BackgroundSelection++;
            });
        }
        static string DroppedFile(DragEventArgs e)
        {
            if(!e.Data.GetDataPresent(DataFormats.FileDrop,false))return null;
            var files=e.Data.GetData(DataFormats.FileDrop,false) as string[];
            return files!=null&&files.Length==1?files[0]:null;
        }
        FrameworkElement CoolerStage()
        {
            var screen=coolerScene.Panel;
            double scale=Math.Min(320.0/screen.Width,240.0/screen.Height);
            double w=Math.Round(screen.Width*scale),h=Math.Round(screen.Height*scale);
            coolerPreview=new Image{Width=w,Height=h,Stretch=Stretch.Uniform,Source=coolerFrame,SnapsToDevicePixels=true};
            AutomationProperties.SetName(coolerPreview,screen.Size+" 水冷屏画面预览");
            RenderOptions.SetBitmapScalingMode(coolerPreview,BitmapScalingMode.HighQuality);
            var panel=new Grid{Width=w,Height=h,Background=Brushes.Black};
            if(screen.Round)panel.Clip=new EllipseGeometry(new Point(w/2,h/2),w/2,h/2);
            panel.Children.Add(coolerPreview);
            coolerPlaceholder=U.Text("加载预览…",13,"#B7C1CE");
            coolerPlaceholder.HorizontalAlignment=HorizontalAlignment.Center;
            panel.Children.Add(coolerPlaceholder);
            if(coolerSection==2&&coolerScene.Mode!=CoolerMode.Media&&coolerScene.BackgroundFit==CoolerFit.Cover&&
                !String.IsNullOrEmpty(coolerScene.Background))EnableWallpaperPan(panel);
            var radius=screen.Round?w:14;
            var glass=U.Box(panel,"#111217",radius,8,8);
            glass.BorderBrush=U.B("#3D4049");glass.BorderThickness=new Thickness(1);
            var rim=new Grid{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            rim.Children.Add(new Border{Background=U.B("#14151B"),CornerRadius=new CornerRadius(radius),Effect=U.Shadow(12,.2)});
            rim.Children.Add(glass);
            var stage=U.Box(rim,"Inset",18,8,8);stage.Height=280;
            stage.AllowDrop=true;
            stage.ToolTip=coolerScene.Mode==CoolerMode.Media?"拖入图片、GIF 或视频来播放":"拖入图片、GIF 或视频作为底图";
            stage.DragOver+=delegate(object sender,DragEventArgs e){
                e.Effects=DroppedFile(e)==null?DragDropEffects.None:DragDropEffects.Copy;e.Handled=true;};
            stage.Drop+=delegate(object sender,DragEventArgs e){
                e.Handled=true;string file=DroppedFile(e);
                if(file==null)return;
                if(coolerScene.Mode==CoolerMode.Media)SetCoolerFile(file);else SetCoolerBackground(file);
            };
            var rotation=U.Segments(new[]{"0°","90°","180°","270°"},coolerScene.Turn,n=>EditCooler(c=>c.Turn=n));
            AutomationProperties.SetName(rotation,"顺时针旋转");
            var size=U.Text(screen.Size,13,"Dim");
            var row=new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(78)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Put(row,U.Text("顺时针旋转",13,"Muted"),0);Put(row,rotation,0,1);
            return U.V(U.Row(U.Text("画面预览",16,"Ink",true),size),U.Above(stage,10),
                U.Above(row,13),U.Above(CoolerSlider("画面亮度",coolerScene.Brightness,5,100,(s,n)=>s.Brightness=n),7));
        }
        FrameworkElement CoolerSlider(string title,int initial,int min,int max,Action<CoolerScene,int> change)
        {
            var number=U.Text(initial+"%",13,"Blue",true);number.TextAlignment=TextAlignment.Right;number.Width=48;
            int range=max-min,last=initial;
            var rail=new Rail{Value=(initial-min)/(double)range,Foreground=U.B("Blue"),Height=29,
                SmallChange=1.0/range,LargeChange=10.0/range};
            AutomationProperties.SetName(rail,title);
            rail.Nudge=delegate(int delta){rail.Value=Math.Max(0,Math.Min(1,rail.Value+delta/(double)range));};
            rail.ValueChanged+=delegate{
                int value=min+(int)Math.Round(rail.Value*range);
                if(last==value)return;
                last=value;number.Text=value+"%";EditCooler(s=>change(s,value),false);
            };
            var row=new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(78)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Put(row,U.Text(title,13,"Muted"),0);Put(row,U.Row(rail,number),0,1);
            return row;
        }
        void RestoreSentPreview()
        {
            var saved=coolerLive!=null?coolerLive.Options:CoolerChoices.Load();
            if(saved.Panel!=coolerScene.Panel)saved=new CoolerScene{Panel=coolerScene.Panel};
            coolerScene=saved;coolerSection=0;PreviewCooler();DrawHub(true);
        }
        FrameworkElement CoolerOptions()
        {
            var s=coolerScene;
            var modes=U.Segments(new[]{"时钟","硬件监控","图片与视频"},(int)s.Mode,delegate(int n){
                if(n==(int)s.Mode)return;
                coolerSection=0;EditCooler(c=>c.Mode=(CoolerMode)n);
            });
            AutomationProperties.SetName(modes,"显示内容");
            var revert=U.Btn("还原预览",RestoreSentPreview,"Clear","Blue","回到上次发送的画面，未发送的修改将丢弃");
            revert.Padding=new Thickness(4,0,4,0);revert.Height=revert.MinHeight=22;revert.FontSize=12.5;
            var settings=U.V(U.Row(U.Text("显示内容",16,"Ink",true),revert),U.Above(modes,10));
            if(s.Mode==CoolerMode.Media)settings.Children.Add(U.Above(CoolerSource(false),18));
            else
            {
                settings.Children.Add(U.Above(CoolerTabs(),12));
                settings.Children.Add(U.Above(coolerSection==1?CoolerFonts():coolerSection==2?CoolerSource(true):CoolerStyles(),12));
            }
            return settings;
        }
        FrameworkElement CoolerSource(bool background)
        {
            var s=coolerScene;string source=s.Source;
            bool selected=!String.IsNullOrEmpty(source);
            bool builtIn=source==CoolerPicture.Aurora;
            var file=U.Text(builtIn?"极光湖  ·  内置":selected?Path.GetFileName(source):background?"使用样式自带背景":"尚未选择素材",13,selected?"Ink":"Muted",true);
            file.ToolTip=selected?file.Text:null;
            var choose=U.Btn(selected?"更换文件…":background?"选择底图…":"选择文件…",()=>ChooseCoolerFile(background),"BlueWash","Blue");
            var actions=U.H();
            if(background&&selected)actions.Children.Add(U.Right(U.Btn("移除",()=>SetCoolerBackground(null),"Control","Muted"),7));
            actions.Children.Add(choose);
            var content=U.V(U.Row(U.Right(file,8),actions));
            string hint=background?"把图片、GIF 或 MP4 拖到左侧，作为时钟和监控的底图。":"把本机图片、GIF 或 MP4 拖到左侧即可预览。";
            if(!selected)
            {
                if(background)
                {
                    var image=new Image{Source=ProductAsset("Aurora.png",Int32Rect.Empty,174),
                        Width=116,Height=87,Stretch=Stretch.UniformToFill,Clip=new RectangleGeometry(new Rect(0,0,116,87),9,9)};
                    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                    var caption=U.V(U.Text("极光湖",15,"Ink",true),U.Above(U.Text("内置底图",12.5,"Dim"),3),
                        U.Above(U.Text("点击预览",13,"Blue",true),9));
                    caption.VerticalAlignment=VerticalAlignment.Center;
                    var sample=U.Btn(U.Row(U.H(U.Right(image,16),caption),U.Icon("next","Dim",16)),
                        ()=>SetCoolerBackground(CoolerPicture.Aurora),"Inset","Ink");
                    sample.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    sample.Padding=new Thickness(11,10,17,10);
                    AutomationProperties.SetName(sample,"试用极光湖");
                    content.Children.Add(U.Above(sample,13));
                    content.Children.Add(U.Above(U.Paragraph(hint,13,"Muted"),12));
                }
                else content.Children.Add(U.Above(U.Box(U.V(U.Text("图片与视频",15,"Ink",true),
                    U.Above(U.Paragraph(hint,13,"Muted"),8),U.Above(U.Paragraph("支持 JPG、PNG、BMP、GIF、MP4 和 M4V。",12.5,"Dim"),7)),"Inset",13,18,17),16));
            }
            else
            {
                var fit=U.Segments(new[]{"裁切填满","完整显示","拉伸"},(int)(background?s.BackgroundFit:s.Fit),
                    n=>EditCooler(delegate(CoolerScene c){if(background)c.BackgroundFit=(CoolerFit)n;else c.Fit=(CoolerFit)n;}));
                AutomationProperties.SetName(fit,background?"底图适配":"画面适配");
                content.Children.Add(U.Above(fit,11));
                if(background)
                {
                    content.Children.Add(U.Above(CoolerSlider("底图压暗",s.Shade,0,90,(c,n)=>c.Shade=n),9));
                    if(s.BackgroundFit==CoolerFit.Cover)
                    {
                        content.Children.Add(U.Above(CoolerSlider("底图缩放",s.Zoom,100,250,(c,n)=>c.Zoom=n),4));
                        var reset=U.Btn("重置取景",()=>EditCooler(CoolerCrop.Reset),"Clear","Blue");
                        reset.Height=reset.MinHeight=24;reset.Padding=new Thickness(3,0,3,0);reset.FontSize=12.5;
                        content.Children.Add(U.Row(U.Text("拖动左侧预览或用方向键调整取景。",12.5,"Dim"),reset));
                    }
                }
                if(CoolerPicture.Video(source)||String.Equals(Path.GetExtension(source),".gif",StringComparison.OrdinalIgnoreCase))
                {
                    var rates=U.Segments(new[]{"12","24","30"},Array.IndexOf(CoolerRates,s.Fps),n=>EditCooler(c=>c.Fps=CoolerRates[n]));
                    rates.Width=170;AutomationProperties.SetName(rates,"每秒最多帧数");
                    content.Children.Add(U.Above(U.Row(U.Text("帧率上限  FPS",13,"Muted"),rates),9));
                }
                if(background&&s.BackgroundFit!=CoolerFit.Cover)
                    content.Children.Add(U.Above(U.Paragraph("底图压暗只改变背景。画面亮度会同时调整文字与背景。",12.5,"Dim"),10));
            }
            string detail=builtIn?"内置底图随程序保存。移除后恢复样式自带背景。":
                "视频静音循环。发送后记住本机文件位置，请保留原文件。";
            content.Children.Add(U.Above(U.Paragraph(detail,12.5,"Dim"),12));
            return content;
        }
        void CoolerView(StackPanel body)
        {
            if(coolerScene==null)coolerScene=new CoolerScene();
            var main=new Grid{MaxWidth=1000};
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=365});
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(32)});
            main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            Put(main,CoolerStage(),0);Put(main,CoolerOptions(),0,2);
            body.Children.Add(U.Above(main,6));RefreshCoolerPicture();
        }
        FrameworkElement CoolerFooter()
        {
            hubStatus=U.Text("",12.5,"Dim");
            coolerStatus=U.Text("",13,"Muted",true);
            hubRefresh=U.IconBtn("refresh","重新检测水冷屏  F5",delegate{ReadProduct();},"Clear","Muted",16);
            coolerStart=U.Btn("发送到屏幕",PlayCooler,"Primary","White");
            coolerStart.MinWidth=115;
            coolerStop=U.Btn("停止显示",StopCooler,"Control","Ink","释放 USB 接口并暂停启动恢复，再次发送后恢复");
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
            coolerStart.IsEnabled=idle&&!applied&&ready&&coolerIdentity!=null&&coolerIdentity.Path==activePath&&
                coolerIdentity.Panel==coolerScene.Panel&&!hubMissing;
            coolerStop.IsEnabled=live&&!coolerStopping;
            coolerStop.Visibility=live?Visibility.Visible:Visibility.Collapsed;
            hubRefresh.IsEnabled=!live&&idle;
            coolerPlaceholder.Visibility=coolerFrame==null?Visibility.Visible:Visibility.Collapsed;
            coolerPlaceholder.Text=fault!=null?"预览不可用":coolerDraft==null?"将图片或视频拖到这里":"正在生成预览…";
            var message=String.IsNullOrEmpty(hubNotice)?(fault??coolerError):hubNotice;
            hubStatus.Text=message??(hubReading?"正在检查型号和视频接口。":coolerStopping?"正在释放 USB 接口。":
                coolerPending?"正在等待屏幕确认。":applied?prefs.ResumeCooler?"托盘中继续播放，下次启动自动恢复。":"托盘中继续播放，已关闭启动恢复。":
                coolerDraft==null?"请选择本机素材。":live?"预览不会打断播放，点「更新画面」替换。":
                !coolerScene.Panel.Tested?"此面板仅通过模拟测试，请核对型号后发送。":prefs.ResumeCooler?"预览仅在本机。发送成功后，下次启动自动恢复。":"预览仅在本机。点「发送到屏幕」开始播放。");
            hubStatus.ToolTip=hubStatus.Text;
            hubStatus.Foreground=U.B(!String.IsNullOrEmpty(hubNotice)?hubColor:message==null?"Dim":"Orange");
        }
    }
}
