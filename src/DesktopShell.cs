using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace NT1Desk
{
    internal interface ITray
    {
        bool Ensure();
        void Remove();
    }

    // A single top-level HWND owns the frame, tray callbacks and single-instance signal.
    // No transparent layered window, second UI framework or timer is needed.
    internal sealed class DesktopShell : ITray
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int key,ref int value,int size);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr w,IntPtr l);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint command,ref IconData data);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string text);
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] static extern bool SetMenuDefaultItem(IntPtr menu,uint item,uint byPosition);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr menu,uint flags,int x,int y,int reserved,IntPtr owner,IntPtr rect);
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IconId icon,out NativeRect rect);

        [StructLayout(LayoutKind.Sequential)] struct NativePoint {public int X,Y;}
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)] struct IconId {public int Size;public IntPtr Window;public uint Id;public Guid Guid;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct IconData
        {
            public int Size;
            public IntPtr Window;
            public uint Id,Flags,Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Tip;
            public uint State,Mask;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string InfoTitle;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr Balloon;
        }

        const int DwmCorners=33,Round=2,DwmDarkMode=20;
        const uint Add=0,Modify=1,Delete=2,SetFocus=3,SetVersion=4;
        const uint IconNumber=1;
        internal const int CallbackMessage=0x8000+87;
        const int Select=0x400,KeySelect=0x401,ContextMenu=0x7B,LeftUp=0x202,RightUp=0x205;
        internal static readonly uint RestoreMessage=RegisterWindowMessage("DeviceDesk.Restore.Native.2");
        internal static readonly uint TaskbarCreated=RegisterWindowMessage("TaskbarCreated");
        internal const double CornerSize=8;
        readonly IntPtr hwnd;
        bool visible,modern,menuOpen;
        internal DesktopShell(IntPtr window){hwnd=window;}

        internal static WindowChrome Chrome()
        {
            // WPF installs a window region with zero glass. On Windows 11 leave a thin
            // DWM frame so the compositor can round and shadow the actual outer edge.
            var native=Environment.OSVersion.Version.Build>=22000;
            return new WindowChrome{
                CaptionHeight=30,GlassFrameThickness=new Thickness(native?1:0),
                CornerRadius=new CornerRadius(CornerSize),ResizeBorderThickness=new Thickness(6),
                UseAeroCaptionButtons=false};
        }
        internal static void StyleWindow(Window window,bool dark)
        {
            IntPtr h=new WindowInteropHelper(window).Handle;
            if(h==IntPtr.Zero)return;
            int theme=dark?1:0,corner=Round;
            DwmSetWindowAttribute(h,DwmDarkMode,ref theme,sizeof(int));
            var chrome=WindowChrome.GetWindowChrome(window);
            if(chrome.GlassFrameThickness.Left>0&&DwmSetWindowAttribute(h,DwmCorners,ref corner,sizeof(int))<0)
                chrome.GlassFrameThickness=new Thickness(0);
        }

        IconData Data()
        {
            return new IconData{Size=Marshal.SizeOf(typeof(IconData)),Window=hwnd,Id=IconNumber};
        }
        public bool Ensure()
        {
            var data=Data();
            // WM_GETICON returns an icon owned by WPF. Re-query on every add/modify.
            data.Icon=SendMessage(hwnd,0x7F,IntPtr.Zero,IntPtr.Zero);
            if(data.Icon==IntPtr.Zero)data.Icon=SendMessage(hwnd,0x7F,new IntPtr(1),IntPtr.Zero);
            if(data.Icon==IntPtr.Zero)return false;
            data.Flags=1|2|4|0x80; // message, icon, tooltip and NIF_SHOWTIP
            data.Callback=CallbackMessage;
            data.Tip=Program.VersionText+"  ·  "+ReleaseInfo.Edition;
            if(visible&&Shell_NotifyIcon(Modify,ref data))return true;
            visible=Shell_NotifyIcon(Add,ref data)||Shell_NotifyIcon(Modify,ref data);
            if(!visible)return false;
            data=Data();data.Version=4;
            modern=Shell_NotifyIcon(SetVersion,ref data);
            return true;
        }
        public void Remove()
        {
            if(!visible)return;
            var data=Data();
            Shell_NotifyIcon(Delete,ref data);
            visible=false;
        }
        internal bool IsOpenEvent(IntPtr param)
        {
            int code=(int)(param.ToInt64()&65535);
            return visible&&(code==Select||code==KeySelect||!modern&&code==LeftUp);
        }
        internal bool IsMenuEvent(IntPtr param)
        {
            int code=(int)(param.ToInt64()&65535);
            return visible&&(code==ContextMenu||!modern&&code==RightUp);
        }
        internal int Menu()
        {
            if(!visible||menuOpen)return 0;
            IntPtr menu=CreatePopupMenu();
            if(menu==IntPtr.Zero)return 0;
            menuOpen=true;
            try
            {
                AppendMenu(menu,0,new UIntPtr(1),"打开 PolarDeck");
                AppendMenu(menu,0x800,UIntPtr.Zero,null);
                AppendMenu(menu,0,new UIntPtr(2),"退出 PolarDeck");
                SetMenuDefaultItem(menu,1,0);
                var id=new IconId{Size=Marshal.SizeOf(typeof(IconId)),Window=hwnd,Id=IconNumber};
                NativePoint p;NativeRect r;
                GetCursorPos(out p);
                if(Shell_NotifyIconGetRect(ref id,out r)==0&&
                    (p.X<r.Left||p.X>=r.Right||p.Y<r.Top||p.Y>=r.Bottom))
                {p.X=(r.Left+r.Right)/2;p.Y=r.Top;}
                SetForegroundWindow(hwnd);
                // TPM_RETURNCMD | TPM_NONOTIFY | TPM_BOTTOMALIGN | TPM_RIGHTBUTTON
                int item=TrackPopupMenu(menu,0x1A2,p.X,p.Y,0,hwnd,IntPtr.Zero);
                PostMessage(hwnd,0,IntPtr.Zero,IntPtr.Zero);
                if(item==0){var data=Data();Shell_NotifyIcon(SetFocus,ref data);}
                return item;
            }
            finally{DestroyMenu(menu);menuOpen=false;}
        }
    }
}
