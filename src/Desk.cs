using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace NT1Desk
{
    internal enum Page { Main,Gate,Compressor,Tone,Simple,Presets,Device }
    internal sealed class Preferences
    {
        public bool Dark,Live;
        public bool GateFocus=true,Resident=true,ResumeCooler=true;
        public int Rate=1;
        public int Seconds=12;
        // 0 manual, 1 notify, 2 download and install at a normal exit.
        public int UpdateMode=1;
        public long LastReleaseCheck;
        public string KnownRelease;
        readonly string FileName;
        internal Preferences():this(Path.Combine(Profiles.Home,"preferences.txt")){}
        internal Preferences(string fileName){FileName=fileName;}
        internal void LoadLegacy()
        {
            if(File.Exists(FileName))return;
            var old=new Preferences();old.Load();
            Dark=old.Dark;Rate=old.Rate;Seconds=old.Seconds;GateFocus=old.GateFocus;
            Resident=old.Resident;Live=old.Live;
            UpdateMode=old.UpdateMode;LastReleaseCheck=old.LastReleaseCheck;KnownRelease=old.KnownRelease;
        }
        public void Load()
        {
            try
            {
                if(!File.Exists(FileName)||new FileInfo(FileName).Length>256)return;
                var lines=File.ReadAllLines(FileName);
                Dark=lines.Contains("dark");
                Live=lines.Contains("live");
                Rate=lines.Contains("low")?0:lines.Contains("high")?2:1;
                Seconds=lines.Contains("24s")?24:12;
                GateFocus=!lines.Contains("full-scale");
                Resident=!lines.Contains("exit-on-close");
                ResumeCooler=!lines.Contains("cooler-manual");
                UpdateMode=lines.Contains("updates-manual")?0:lines.Contains("updates-on-exit")?2:1;
                string check=lines.FirstOrDefault(line=>line.StartsWith("checked=",StringComparison.Ordinal));
                if(check!=null)Int64.TryParse(check.Substring(8),System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out LastReleaseCheck);
                string latest=lines.FirstOrDefault(line=>line.StartsWith("release=",StringComparison.Ordinal));
                if(latest!=null&&SoftwareRelease.Parse(latest.Substring(8))!=null)KnownRelease=latest.Substring(8);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            File.WriteAllLines(FileName,new[]{Dark?"dark":"light",Live?"live":"manual",Rate==0?"low":Rate==2?"high":"normal",Seconds+"s",GateFocus?"thresholds":"full-scale",Resident?"tray":"exit-on-close",
                ResumeCooler?"cooler-resume":"cooler-manual",UpdateMode==0?"updates-manual":UpdateMode==2?"updates-on-exit":"updates-notify",
                "checked="+LastReleaseCheck.ToString(System.Globalization.CultureInfo.InvariantCulture),"release="+KnownRelease});
        }
    }

    internal sealed partial class Desk : Window
    {
        const string ModelName="RØDE NT1 5th";
        readonly IEngine engine;
        readonly Preferences prefs;
        readonly History history=new History();
        readonly List<Action> updates=new List<Action>();
        readonly List<Knob> knobs=new List<Knob>();
        readonly Stack<Setup> past=new Stack<Setup>(),future=new Stack<Setup>();
        readonly DispatcherTimer liveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        readonly DispatcherTimer noticeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
        readonly string[] titles={"调音台","噪声门","压缩器","音色","简易模式","预设","设置"};
        readonly string[] navIcons={"tone","gate","comp","wave","quick","presets","gear"};
        readonly List<Button> nav=new List<Button>();
        Grid root,shell;
        Border overlay,deviceDot;
        ScrollViewer scroll;
        FrameworkElement pageBody;
        TextBlock heading,deviceName,deviceFormat,deviceStatus,feedback;
        Button undo,redo,discard,apply,save,calibrate,refresh,maximize,modeButton;
        Page page;
        bool online,busy,paused,closing,allowClose,livePending;
        string offlineReason="正在连接麦克风",notice,noticeColor;
        Setup original=new Setup(State.Natural(),0),draft;
        EndpointInfo info;
        int[] simple={70,74,70,1}, remembered={70,74,70,1};
        bool gateOnly;
        string identity;
        LevelPlot chart;
        Action<Sample> meterView;
        Action onDismiss;
        IInputElement previousFocus;
        bool Dirty {get{return draft.Changes(original)>0;}}
        bool CanChange {get{return MicActive&&online&&!busy&&!inTray;}}
        internal Desk(IEngine supplied,Preferences settings)
        {
            prefs=settings;draft=original.Copy();
            engine=supplied??new Engine(PostDevice);
            Title=Program.WindowTitle+(ReleaseInfo.LocalTest?" · 本地测试":"");
            Icon=Mark.Bitmap(64);
            FontFamily=U.Typeface;FontSize=14;UseLayoutRounding=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            MinWidth=904;MinHeight=610;
            var area=SystemParameters.WorkArea;
            Width=Math.Max(MinWidth,Math.Min(1076,area.Width-50));
            Height=Math.Max(MinHeight,Math.Min(804,area.Height-48));
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this,DesktopShell.Chrome());
            SourceInitialized+=AttachDesktop;
            engine.Connected+=OnConnected;engine.Offline+=OnOffline;engine.Meter+=Receive;engine.Endpoint+=OnEndpoint;
            liveTimer.Tick+=delegate{liveTimer.Stop();if(livePending&&overlay==null&&CanChange&&Dirty)CommitDraft();};
            noticeTimer.Tick+=delegate{noticeTimer.Stop();notice=null;SyncBottom();};
            StateChanged+=delegate{
                if(WindowState!=WindowState.Minimized)returnState=WindowState;
                engine.Sleeping=!MicActive||inTray||WindowState==WindowState.Minimized;
                HubVisibilityChanged();
                if(engine.Sleeping&&calibrating)CalFailed("窗口已最小化，测量已停止。准备好后可以重新测量。");
                ShellInset();
                if(maximize!=null)maximize.Content=U.Icon(WindowState==WindowState.Maximized?"restore":"max","Muted",14);
                UpdatePolling();
            };
            Loaded+=delegate{BeginDesk();};
            PreviewKeyDown+=Shortcut;
            PreviewKeyUp+=CaptureUp;
            Closing+=ClosingDesk;
            Closed+=delegate{FinishDesktop();};
            BuildShell();
        }
        // Meter samples and device state must retain FIFO order. Background priority can
        // wait indefinitely while Windows has continuous mouse input pending.
        void PostDevice(Action action)
        {
            if(!closing)Dispatcher.BeginInvoke(DispatcherPriority.Render,action);
        }
        void ShellInset()
        {
            root.Margin=WindowState==WindowState.Maximized?new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4):new Thickness(0);
        }
        void BuildShell()
        {
            Background=U.B("Background");Foreground=U.B("Ink");
            root=new Grid{Background=U.B("Background")};
            shell=new Grid();
            shell.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(190)});
            shell.ColumnDefinitions.Add(new ColumnDefinition());
            root.Children.Add(shell);
            if(integrated)
            {
                hubHost=new Grid{Visibility=MicActive?Visibility.Collapsed:Visibility.Visible};
                root.Children.Add(hubHost);
                shell.Visibility=MicActive?Visibility.Visible:Visibility.Collapsed;
            }
            shell.Children.Add(Sidebar());
            var right=new Grid();
            right.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            right.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            right.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            Grid.SetColumn(right,1);shell.Children.Add(right);
            heading=U.Text("",21,"Ink",true);heading.FontWeight=FontWeights.Bold;
            save=U.Btn("保存预设…",SaveCurrent,"Control","Ink","保存当前参数  Ctrl+S");
            calibrate=U.Btn("测量门限…",StartCalibration,"Clear","Blue","测量环境声或同伴的说话声");
            calibrate.MinWidth=74;
            var head=U.Row(heading,U.H(U.Right(calibrate,9),save));
            right.Children.Add(U.Space(head,34,36,34,24));
            scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                CanContentScroll=false,Padding=new Thickness(34,0,34,20),Focusable=false};
            Grid.SetRow(scroll,1);right.Children.Add(scroll);
            var bottom=BottomBar();Grid.SetRow(bottom,2);right.Children.Add(bottom);
            var chrome=U.H(WindowButton("minus","最小化",delegate{WindowState=WindowState.Minimized;}),
                maximize=WindowButton(WindowState==WindowState.Maximized?"restore":"max","最大化或还原",delegate{SystemCommands.Toggle(this);}),
                closeButton=WindowButton("close","关闭",Close));
            UpdateCloseTip();
            DesktopShell.StyleWindow(this,prefs.Dark);
            chrome.HorizontalAlignment=HorizontalAlignment.Right;chrome.VerticalAlignment=VerticalAlignment.Top;
            WindowChrome.SetIsHitTestVisibleInChrome(chrome,true);
            root.Children.Add(U.Space(chrome,0,2,3,0));
            Content=root;ShellInset();
            Navigate(page,false);
            if(!MicActive)DrawHub();
        }
        Button WindowButton(string icon,string tip,Action click)
        {
            var b=U.IconBtn(icon,tip,click,"Clear","Muted",14);b.Width=40;b.MinHeight=b.Height=28;
            b.IsTabStop=false;return b;
        }
        FrameworkElement Sidebar()
        {
            var sidebar=new DockPanel();
            FrameworkElement brand=integrated?(FrameworkElement)BackToDevices():U.Text("PolarDeck",17,"Ink",true);
            DockPanel.SetDock(brand,Dock.Top);
            sidebar.Children.Add(integrated?U.Space(brand,13,33,13,22):U.Space(brand,25,39,8,27));
            deviceName=U.Text(ModelName,14,"Ink",true);
            deviceFormat=U.Text("",12,"Dim");
            deviceDot=U.Right(U.Dot("Green",6),6);
            deviceStatus=U.Text("",12,"Dim");
            var label=U.H(deviceDot,deviceStatus);
            var bottom=U.V(deviceName,U.Above(label,6),U.Above(deviceFormat,3));
            foreach(FrameworkElement f in bottom.Children)f.HorizontalAlignment=HorizontalAlignment.Center;
            DockPanel.SetDock(bottom,Dock.Bottom);sidebar.Children.Add(U.Space(bottom,10,6,10,27));
            var menu=new StackPanel();nav.Clear();
            DockPanel.SetDock(menu,Dock.Top);
            for(int i=0;i<titles.Length;i++)
            {
                int n=i;
                if(i==5)menu.Children.Add(U.Space(U.Rule(0),13,16,13,16));
                var b=U.Btn("",delegate{Navigate((Page)n,true);},"Clear");
                b.Height=37;b.HorizontalContentAlignment=HorizontalAlignment.Left;
                b.Padding=new Thickness(13,0,6,0);
                AutomationProperties.SetName(b,titles[i]);b.ToolTip=titles[i]+"  Ctrl+"+(i+1);
                nav.Add(b);menu.Children.Add(U.Above(b,2));
            }
            sidebar.Children.Add(U.Space(menu,13,0,13,0));
            var mic=new Microphone{MaxHeight=161,MaxWidth=178,IsHitTestVisible=false};
            mic.VerticalAlignment=VerticalAlignment.Stretch;
            sidebar.Children.Add(U.Space(mic,6,16,6,0));
            return new Border{Child=sidebar,Background=U.B("Sidebar"),
                BorderBrush=U.B("Divider"),BorderThickness=new Thickness(0,0,1,0)};
        }
        FrameworkElement BottomBar()
        {
            feedback=U.Text("",12.5,"Muted");feedback.VerticalAlignment=VerticalAlignment.Center;
            modeButton=U.Btn("",ShowDiff,"Clear","Blue");modeButton.MinHeight=26;modeButton.Padding=new Thickness(6,0,6,0);
            undo=U.IconBtn("undo","撤销上一次应用  Ctrl+Z",delegate{Recall(false);});
            redo=U.IconBtn("redo","重做  Ctrl+Y",delegate{Recall(true);});
            refresh=U.IconBtn("refresh","从麦克风重新读取  F5",Refresh);
            discard=U.Btn("放弃更改",Discard,"Clear","Muted");
            apply=U.Btn("应用",CommitDraft,"Primary","White");apply.MinWidth=84;apply.ToolTip="应用到麦克风  Ctrl+Enter";
            var actions=U.H(U.Right(modeButton,5),U.Right(undo,4),U.Right(redo,4),U.Right(refresh,7),U.Right(discard,6),apply);
            return new Border{Background=U.B("Surface"),BorderBrush=U.B("Rule"),BorderThickness=new Thickness(0,1,0,0),
                Child=U.Space(U.Row(feedback,actions),33,11,33,11)};
        }
        internal void Navigate(Page dest,bool reset)
        {
            if(overlay!=null)return;
            if(dest!=page)paused=false;
            page=dest;
            foreach(Page p in Enum.GetValues(typeof(Page)))
            {
                bool selected=p==page;int i=(int)p;
                var b=nav[i];
                b.Content=U.H(U.Right(U.Icon(navIcons[i],selected?"Ink":"Muted",17),11),U.Text(titles[i],14,"Ink",selected));
                b.Background=U.B(selected?"ActiveNav":"Clear");
                b.Effect=null;
                AutomationProperties.SetItemStatus(b,selected?"当前页面":"");
            }
            heading.Text=titles[(int)page];
            Rebuild(reset);
        }
        void Rebuild(bool top)
        {
            updates.Clear();knobs.Clear();chart=null;meterView=null;
            var body=new StackPanel{MaxWidth=1000};
            if(!online&&info==null&&page!=Page.Device&&page!=Page.Presets)
                body.Children.Add(EmptyCard());
            else
            {
                if(info==null||!info.Compatible)
                {
                    var banner=U.Box(U.Row(U.Paragraph(info==null?offlineReason:"机内处理需要 48 kHz、24 位。请检查 Windows 录音格式。",13,"Orange"),
                        U.Btn(info==null?"重试":"声音设置",info==null?(Action)Refresh:SoundSettings,"OrangeWash","Orange")),"OrangeWash",12,14,9);
                    body.Children.Add(U.Space(banner,0,0,0,14));
                }
                switch(page)
                {
                    case Page.Main: Overview(body);break;
                    case Page.Gate: GatePage(body);break;
                    case Page.Compressor: CompressorPage(body);break;
                    case Page.Tone: TonePage(body);break;
                    case Page.Simple: SimplePage(body);break;
                    case Page.Presets: PresetsPage(body);break;
                    case Page.Device: DevicePage(body);break;
                }
            }
            pageBody=body;scroll.Content=body;
            if(top)scroll.ScrollToTop();
            Sync();UpdatePolling();
        }
        FrameworkElement EmptyCard()
        {
            var p=U.V(new Microphone{Height=174},U.Above(U.Text(offlineReason,17,"Ink",true),15),
                U.Above(U.Paragraph("使用 USB 连接 NT1 5th。连接后会自动读取设备设置。"),7),
                U.Above(U.ActionBtn("refresh","重新检测",Refresh,true),22));
            foreach(FrameworkElement c in p.Children)c.HorizontalAlignment=HorizontalAlignment.Center;
            return U.Card(p,30,50);
        }
        void Sync()
        {
            foreach(var a in updates)a();
            foreach(var k in knobs)k.Sync();
            SyncBottom();
        }
        void SyncBottom()
        {
            int n=draft.Changes(original);
            string title=online?(info.Muted?"已静音":"已连接"):"未连接";
            deviceStatus.Text=title;deviceDot.Background=U.B(!online?"Dim":info.Muted?"Orange":"#30AF66");
            deviceFormat.Text=online?info.Format:"USB 麦克风";
            heading.Text=titles[(int)page];
            refresh.IsEnabled=!busy;
            save.IsEnabled=!busy&&info!=null;
            calibrate.Visibility=page==Page.Gate?Visibility.Visible:Visibility.Collapsed;
            save.Visibility=page==Page.Device?Visibility.Collapsed:Visibility.Visible;
            calibrate.IsEnabled=CanChange&&info!=null&&info.Compatible&&!info.Muted;
            undo.IsEnabled=CanChange&&past.Count>0&&!Dirty;
            redo.IsEnabled=CanChange&&future.Count>0&&!Dirty;
            discard.IsEnabled=!busy;discard.Visibility=n==0?Visibility.Collapsed:Visibility.Visible;
            apply.IsEnabled=CanChange&&n>0&&(info.Compatible||draft.Dsp.Changes(original.Dsp)==0);
            apply.Background=U.B(apply.IsEnabled?"Primary":"RailBase");apply.Foreground=U.B(apply.IsEnabled?"White":"Ink");
            modeButton.Visibility=n==0?Visibility.Collapsed:Visibility.Visible;
            modeButton.Content="查看 "+n+" 项改动";
            pageBody.IsEnabled=!busy;
            string text=busy?"正在同步…":!String.IsNullOrEmpty(notice)?notice:!online?offlineReason:
                !info.Compatible?"录音格式不支持机内效果":n>0?livePending?"准备实时应用…":"预览中，尚未应用":
                prefs.Live?"已同步   ·   实时应用":"设置已同步";
            feedback.Foreground=U.B(!String.IsNullOrEmpty(notice)&&!busy?noticeColor:!online?"Orange":"Dim");
            feedback.Text=text;feedback.ToolTip=text;
        }
        void Tell(string msg,string color="Muted")
        {
            notice=msg;noticeColor=color;noticeTimer.Stop();noticeTimer.Start();SyncBottom();
        }
        void SavePrefs()
        {
            try{prefs.Save();}catch(Exception){Tell("偏好仅在本次运行中生效","Orange");}
        }
        static class SystemCommands
        {
            internal static void Toggle(Window w){w.WindowState=w.WindowState==WindowState.Normal?WindowState.Maximized:WindowState.Normal;}
        }
    }
}
