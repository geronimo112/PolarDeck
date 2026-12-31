using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Path=System.IO.Path;
using Stroke=System.Windows.Shapes.Path;

namespace PolarDeckSetup
{
    // The UI never installs, deletes, launches an application or changes the
    // registry. Its only output is a request in the installer's private folder.
    internal sealed class SetupInfo
    {
        internal string Mode,Folder,DefaultFolder,Previous,Release,Shortcut,Login;
        internal int Owner,Size;
        internal bool Remove{get{return Mode=="remove";}}
        internal bool Upgrade{get{return !Remove&&Previous.Length!=0;}}
        internal static SetupInfo Read(string root)
        {
            var a=File.ReadAllLines(Path.Combine(root,"info.txt"),Encoding.Unicode);
            if(a.Length!=9||(a[1]!="install"&&a[1]!="remove"))throw new InvalidDataException();
            return new SetupInfo{Owner=Int32.Parse(a[0]),Mode=a[1],Folder=a[2],DefaultFolder=a[3],
                Previous=a[4],Size=Int32.Parse(a[5]),Release=a[6],Shortcut=a[7],Login=a[8]};
        }
    }

    internal sealed class SetupWindow : Window
    {
        internal enum Page {Options,Move,Remove,Working,Success,Failure}
        readonly SetupInfo info;
        readonly Process owner;
        readonly string root;
        readonly DispatcherTimer timer;
        internal readonly Grid View;
        internal Page Current{get;private set;}
        internal bool Launch{get;private set;}
        internal string Target{get;private set;}
        readonly TextBox folder;
        readonly CheckBox desktop,login;
        readonly Button primary,secondary;
        readonly TextBlock error;
        readonly bool dark;
        int phase;
        internal T Part<T>(string name) where T:FrameworkElement
        {
            var part=View.FindName(name) as T;
            if(part==null)throw new InvalidDataException("缺少界面元素 "+name);
            return part;
        }
        static bool Same(string left,string right){return String.Equals(left,right,StringComparison.OrdinalIgnoreCase);}
        internal static bool DarkMode()
        {
            try{return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}
            catch(Exception){return false;}
        }
        void ColorKey(string key,string bright,string dim)
        {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?dim:bright));b.Freeze();View.Resources[key]=b;
        }
        Brush Paint(string name){return (Brush)View.Resources[name];}
        internal SetupWindow(SetupInfo settings,string directory,Process parent,bool night)
        {
            info=settings;root=directory;owner=parent;dark=night;
            var assembly=typeof(SetupWindow).Assembly;
            using(var stream=assembly.GetManifestResourceStream("SetupWindow.xaml"))
                View=(Grid)XamlReader.Load(stream);
            ColorKey("Canvas","#FFFFFF","#171B23");ColorKey("Input","#F8F9FC","#10141C");
            ColorKey("Ink","#131C2D","#F4F7FB");ColorKey("Muted","#59657A","#A9B4C7");
            ColorKey("Edge","#D5DBE6","#393F4B");ColorKey("Line","#DDE3EC","#363E4B");
            ColorKey("ControlLine","#99A6BC","#718096");ColorKey("Hover","#ECF1F9","#293242");
            ColorKey("Accent","#165DDB","#78B6FF");ColorKey("Action","#1762E9","#2366DF");
            ColorKey("Success","#00856A","#51D6B6");ColorKey("SuccessLight","#DCF6EE","#143937");
            ColorKey("ErrorBrush","#BE3543","#FF9199");ColorKey("Danger","#C73B48","#CF4050");
            ColorKey("DangerLight","#FCE7EB","#42252E");

            var lake=new BitmapImage();
            using(var stream=assembly.GetManifestResourceStream("Aurora.png"))
            {
                lake.BeginInit();lake.CacheOption=BitmapCacheOption.OnLoad;lake.StreamSource=stream;lake.EndInit();lake.Freeze();
            }
            Part<Border>("Scenery").Background=new ImageBrush(lake){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center};
            var mark=new DrawingGroup();
            using(var context=mark.Open())NT1Desk.Mark.DrawBars(context,34);
            mark.Freeze();Part<Image>("MarkImage").Source=new DrawingImage(mark);
            Part<TextBlock>("Version").Text="v"+info.Release+"   ·   Windows x64";
            Icon=NT1Desk.Mark.Bitmap(64);
            Title=(info.Remove?"卸载":info.Upgrade?"更新":"安装")+" PolarDeck";
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;AllowsTransparency=true;
            Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var area=SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min((area.Width-10)/840,(area.Height-10)/528));
            Width=840*scale;Height=528*scale;
            var surround=new Border{Width=840,Height=528,Padding=new Thickness(16),Child=View};
            Content=new Viewbox{Stretch=Stretch.Uniform,Child=surround};
            MouseButtonEventHandler drag=delegate(object sender,MouseButtonEventArgs e){
                if(e.ButtonState==MouseButtonState.Pressed)DragMove();
            };
            Part<Border>("Grip").MouseLeftButtonDown+=drag;Part<Grid>("Hero").MouseLeftButtonDown+=drag;
            Part<Button>("CloseButton").Click+=delegate{Close();};
            Part<Button>("Minimize").Click+=delegate{WindowState=WindowState.Minimized;};
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(Current==Page.Working)e.Cancel=true;};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key!=Key.Escape||Current==Page.Working)return;
                if(Current==Page.Move)Present(Page.Options);else Close();e.Handled=true;
            };
            folder=Part<TextBox>("Folder");desktop=Part<CheckBox>("Shortcut");login=Part<CheckBox>("Startup");
            error=Part<TextBlock>("Error");primary=Part<Button>("Primary");secondary=Part<Button>("Secondary");
            desktop.IsChecked=info.Shortcut=="1";login.IsChecked=info.Login=="1";
            if(info.Shortcut=="2")Disable(desktop,"桌面已有同名快捷方式，将保留原文件。");
            if(info.Login=="2")Disable(login,"另一份程序已设置自启，将保留原设置。");
            folder.Text=info.Folder;Target=info.Folder;
            folder.TextChanged+=delegate{SetError(null);ShowSpace();};
            Part<Button>("DefaultButton").Click+=delegate{folder.Text=info.DefaultFolder;};
            Part<Button>("Browse").Click+=delegate{
                try
                {
                    var selection=FolderDialog.Choose(this,folder.Text);
                    if(selection!=null)folder.Text=selection;
                }
                catch(Exception){SetError("无法打开文件夹选择器，请直接输入路径。");}
            };
            primary.Click+=delegate{Proceed();};
            secondary.Click+=delegate{if(Current==Page.Move)Present(Page.Options);else Close();};
            Present(info.Remove?Page.Remove:Page.Options);
            if(parent!=null)
            {
                timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(110)};
                timer.Tick+=Tick;Closed+=delegate{timer.Stop();};timer.Start();
            }
        }
        static void Disable(CheckBox box,string message)
        {
            box.IsEnabled=false;box.ToolTip=message;ToolTipService.SetShowOnDisabled(box,true);
        }
        internal void SetError(string message)
        {
            error.Text=message??"";
            error.Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        }
        static string Capacity(long bytes)
        {
            return bytes>=1073741824?(bytes/1073741824d).ToString("0.#")+" GB":Math.Ceiling(bytes/1048576d)+" MB";
        }
        void ShowSpace()
        {
            var path=folder.Text.Trim();
            string line="所需空间  "+Capacity(info.Size*1024L);
            if(path.Length>=3&&path[1]==':'&&path[2]=='\\')
            {
                try
                {
                    var drive=new DriveInfo(path.Substring(0,3));
                    if(drive.DriveType==DriveType.Fixed&&drive.IsReady)line+="      可用空间  "+Capacity(drive.AvailableFreeSpace);
                }
                catch(Exception){}
            }
            Part<TextBlock>("Storage").Text=line;
            Part<Button>("DefaultButton").Visibility=Same(path,info.DefaultFolder)?Visibility.Hidden:Visibility.Visible;
            folder.ToolTip=path;
            if(Current==Page.Options)MainAction();
        }
        bool Moving{get{return info.Upgrade&&!Same(info.Previous,folder.Text.Trim().TrimEnd('\\'));}}
        void MainAction()
        {
            var caption=Current==Page.Working?"正在处理":Current==Page.Remove?"确认卸载":Current==Page.Move?"确认更改并更新":
                Current==Page.Success&&!info.Remove?"打开 PolarDeck":Current==Page.Failure||Current==Page.Success?"关闭":
                Moving?"确认新位置":info.Upgrade?"立即更新":"立即安装";
            Part<TextBlock>("PrimaryLabel").Text=caption;
            AutomationProperties.SetName(primary,caption);
        }
        internal void Present(Page page)
        {
            Current=page;SetError(null);
            bool form=page==Page.Options,summary=page==Page.Remove||page==Page.Move;
            bool busy=page==Page.Working,done=page==Page.Success,failed=page==Page.Failure;
            Part<StackPanel>("Form").Visibility=form?Visibility.Visible:Visibility.Collapsed;
            Part<StackPanel>("Summary").Visibility=summary?Visibility.Visible:Visibility.Collapsed;
            Part<StackPanel>("Feedback").Visibility=form||summary?Visibility.Collapsed:Visibility.Visible;
            Part<TextBlock>("PriorCaption").Text=info.Remove?"安装位置":"原位置";
            var oldPath=Part<TextBlock>("PriorPath");oldPath.Text=info.Remove?info.Folder:info.Previous;oldPath.ToolTip=oldPath.Text;
            var newPath=Part<TextBlock>("NewPath");newPath.Text=Target;newPath.ToolTip=Target;
            Part<TextBlock>("NewCaption").Visibility=newPath.Visibility=info.Remove?Visibility.Collapsed:Visibility.Visible;
            Part<Button>("CloseButton").IsEnabled=!busy;
            Part<DockPanel>("Actions").Visibility=busy?Visibility.Hidden:Visibility.Visible;
            secondary.Visibility=summary||done&&!info.Remove?Visibility.Visible:Visibility.Collapsed;
            secondary.Content=page==Page.Move?"返回修改":done?"完成":"取消";
            primary.Background=Paint(page==Page.Remove?"Danger":"Action");
            Part<Stroke>("Arrow").Visibility=form||page==Page.Move||done&&!info.Remove?Visibility.Visible:Visibility.Collapsed;
            MainAction();
            Part<Border>("Badge").Visibility=busy?Visibility.Collapsed:Visibility.Visible;
            Part<Border>("Badge").Background=Paint(failed?"DangerLight":"SuccessLight");
            var badge=Part<Stroke>("BadgeIcon");
            badge.Data=Geometry.Parse(failed?"M 1,1 L 19,19 M 1,19 L 19,1":"M 1,11 L 9,19 25,2");
            badge.Stroke=Paint(failed?"ErrorBrush":"Success");
            Part<Border>("Track").Visibility=busy?Visibility.Visible:Visibility.Collapsed;
            string verb=info.Remove?"卸载":info.Upgrade?"更新":"安装";
            Part<TextBlock>("Heading").Text=form?Title:page==Page.Remove?"卸载 PolarDeck？":page==Page.Move?"更改安装位置？":
                busy?"正在"+verb+" PolarDeck":failed?verb+"未完成":verb+"完成";
            Part<TextBlock>("Intro").Text=form?(info.Upgrade?"可沿用原位置或另选文件夹，预设和备份都会保留。":"本次安装仅对当前 Windows 用户生效。"):
                page==Page.Move?"只移动程序文件。其他文件、预设和备份留在原处。":
                page==Page.Remove?"将移除程序和快捷方式，保留预设、备份和设备设置。":
                busy?"完成后会自动显示结果。":failed?"解决以下问题后，请重新运行"+verb+"程序。":
                info.Remove?"已移除程序和快捷方式。":"PolarDeck 已准备就绪。";
            Part<TextBlock>("Detail").Text=info.Remove?"你的预设和备份已保留，重新安装后可以继续使用。":
                "在首页选择已连接的设备，即可调整设置。";
            if(form)ShowSpace();
            if(busy)Progress(1);
        }
        internal void Progress(int step)
        {
            phase=step;
            Part<Border>("Progress").Width=420*(step==1?.14:step==2?.43:step==3?.74:.94);
            Part<TextBlock>("Detail").Text=step==1?"正在检查安装位置…":info.Remove?"正在移除程序文件…":
                step==2?"正在解压程序文件…":step==3?"正在更新程序和安装记录…":"正在处理快捷方式…";
        }
        static readonly string[] Files={"PolarDeck.exe","PolarDeck.Test.exe","Uninstall.exe","使用指南.txt","THIRD-PARTY.txt"};
        internal string ValidateFolder()
        {
            var text=folder.Text.Trim().TrimEnd('\\');
            if(text.Length<4||text[1]!=':'||text[2]!='\\'||!Char.IsLetter(text[0])||
               text.IndexOfAny(Path.GetInvalidPathChars())>=0)return "请输入完整的文件夹路径，或点击「浏览」选择位置。";
            try
            {
                if(text.Substring(3).Split('\\').Any(s=>s.Length==0||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                    s.EndsWith(".",StringComparison.Ordinal)||s.EndsWith(" ",StringComparison.Ordinal))||
                    !Same(Path.GetFullPath(text),text))return "路径包含无效字符，请检查输入。";
                if(text.Length+@"\.PolarDeck-Update-00000000000000000000000000000000\PolarDeck--Setup-x64.exe".Length+
                    info.Release.Length>=260)return "路径太长，请选择层级较少的文件夹。";
                var drive=new DriveInfo(text.Substring(0,3));
                if(!drive.IsReady)return "磁盘不可用，请改选其他位置。";
                if(drive.AvailableFreeSpace<info.Size*1024L)return "磁盘空间不足，请清理空间或更换位置。";
                var parent=new DirectoryInfo(text);
                while(parent!=null)
                {
                    if(File.Exists(parent.FullName))return "路径中有同名文件，请选择其他文件夹。";
                    if(parent.Exists&&(parent.Attributes&FileAttributes.ReparsePoint)!=0)return "请直接选择实际文件夹，路径中不能包含目录链接。";
                    parent=parent.Parent;
                }
                if(!Same(text,info.Previous)&&Files.Any(name=>File.Exists(Path.Combine(text,name))||Directory.Exists(Path.Combine(text,name))))
                    return "文件夹里已有同名文件。为避免覆盖，请另选文件夹。";
                Target=text;return null;
            }
            catch(Exception){return "无法访问这个位置，请检查文件夹路径或更换位置。";}
        }
        static string Choice(CheckBox option,string original)
        {
            bool selected=option.IsChecked==true;
            return !option.IsEnabled||selected==(original=="1")?"-":selected?"1":"0";
        }
        internal void Proceed()
        {
            if(Current==Page.Working)return;
            if(Current==Page.Success||Current==Page.Failure)
            {
                Launch=Current==Page.Success&&!info.Remove;
                Close();return;
            }
            if(!info.Remove)
            {
                string message=ValidateFolder();
                if(message!=null){Present(Page.Options);SetError(message);return;}
                if(Current==Page.Options&&Moving){Present(Page.Move);return;}
            }
            string data=Choice(desktop,info.Shortcut)+Choice(login,info.Login)+Target;
            try
            {
                var temp=Path.Combine(root,"request.tmp");
                File.WriteAllText(temp,data,new UnicodeEncoding(false,false));
                File.Move(temp,Path.Combine(root,"request.txt"));
                Present(Page.Working);
            }
            catch(Exception){Fail("无法向安装程序提交请求。请检查临时文件夹权限后重试。");}
        }
        internal void Fail(string reason)
        {
            Present(Page.Failure);Part<TextBlock>("Detail").Text=reason;
        }
        internal void Tick(object sender,EventArgs args)
        {
            try
            {
                if(owner!=null&&owner.HasExited)
                {
                    timer.Stop();Fail("安装程序已退出。请关闭窗口后重试。");return;
                }
                if(Current!=Page.Working)return;
                var result=Path.Combine(root,"result.txt");
                if(File.Exists(result))
                {
                    var status=File.ReadAllText(result,Encoding.Unicode);
                    if(status.Length==0)return;
                    if(status.StartsWith("?",StringComparison.Ordinal))
                    {
                        File.Delete(result);
                        Present(Page.Options);SetError(status.Substring(1));return;
                    }
                    if(timer!=null)timer.Stop();
                    if(status=="OK")Present(Page.Success);else Fail(status);
                    return;
                }
                for(int i=4;i>phase;i--)
                    if(File.Exists(Path.Combine(root,"step"+i))){Progress(i);break;}
            }
            catch(IOException){} // Wait for the host to finish closing its file.
            catch(UnauthorizedAccessException){Fail("请检查临时文件夹的访问权限。");}
        }
        [STAThread]
        static int Main()
        {
            try
            {
                var dir=Path.GetDirectoryName(typeof(SetupWindow).Assembly.Location);
                var conf=SetupInfo.Read(dir);
                using(var parent=Process.GetProcessById(conf.Owner))
                {
                    if(parent.HasExited)return 2;
                    var app=new Application();
                    var window=new SetupWindow(conf,dir,parent,DarkMode());
                    app.Run(window);
                    return window.Launch?10:0;
                }
            }
            catch(Exception){return 2;}
        }
    }

    // Use the current Windows folder picker, including its address bar,
    // filesystem navigation, keyboard shortcuts and New Folder command.
    internal static class FolderDialog
    {
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig]int Show(IntPtr owner);
            void SetFileTypes(uint n,IntPtr p);void SetFileTypeIndex(uint i);void GetFileTypeIndex(out uint i);
            void Advise(IntPtr events,out uint i);void Unadvise(uint i);
            void SetOptions(uint options);void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string text);void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void GetResult(out IShellItem result);
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bind,ref Guid handler,ref Guid iid,out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint flags,[MarshalAs(UnmanagedType.LPWStr)]out string text);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);
        internal static string Choose(Window window,string path)
        {
            var type=Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"));
            var picker=(IFileDialog)Activator.CreateInstance(type);
            IShellItem initial=null,selected=null;
            try
            {
                picker.SetOptions(0x20|0x40|0x800|0x8|0x02000000);
                picker.SetTitle("选择安装位置");picker.SetOkButtonLabel("选择文件夹");
                string parent=path;
                try
                {
                    if(String.IsNullOrEmpty(parent)||parent.Length<3||parent[1]!=':'||parent[2]!='\\')parent=null;
                    while(!String.IsNullOrEmpty(parent)&&!Directory.Exists(parent))parent=Path.GetDirectoryName(parent);
                }
                catch(ArgumentException){parent=null;}
                var id=typeof(IShellItem).GUID;
                if(!String.IsNullOrEmpty(parent)&&SHCreateItemFromParsingName(parent,IntPtr.Zero,ref id,out initial)==0)
                    picker.SetFolder(initial);
                int hr=picker.Show(new WindowInteropHelper(window).Handle);
                if(hr==unchecked((int)0x800704C7))return null;
                Marshal.ThrowExceptionForHR(hr);
                picker.GetResult(out selected);
                string result;selected.GetDisplayName(0x80058000,out result);
                return result.Length==3?Path.Combine(result,"PolarDeck"):result;
            }
            finally
            {
                if(initial!=null)Marshal.ReleaseComObject(initial);
                if(selected!=null)Marshal.ReleaseComObject(selected);
                Marshal.ReleaseComObject(picker);
            }
        }
    }
}
