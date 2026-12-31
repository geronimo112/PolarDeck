using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NT1Desk
{
    // One worker owns this object. Only fixed NT1 DSP messages are allowed.
    internal interface IPort : IDisposable
    {
        byte[] Read(Param key);
        void Write(Param key, byte[] value);
        Sample Meter(int stage);
    }

    internal sealed partial class Hid : IPort
    {
        const ushort Vid = 0x19f7, Pid = 0x0054, Version = 0x0114;
        const int Length = 29;
        readonly SafeFileHandle file;
        readonly EventWaitHandle signal = new EventWaitHandle(false, EventResetMode.ManualReset);
        readonly byte[] input = new byte[Length], output = new byte[Length];
        public readonly string Path;
        bool disposed;

        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData { public uint Size; public Guid Interface; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct Attributes { public uint Size; public ushort Vendor, Product, Release; }
        [StructLayout(LayoutKind.Sequential)]
        struct Capabilities
        {
            public ushort Usage, Page, In, Out, Feature;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Other;
        }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes data);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Capabilities caps);
        [DllImport("hid.dll")] static extern bool HidD_FlushQueue(SafeFileHandle h);
        [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, string enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError=true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr list, IntPtr info, ref Guid g, uint i, ref InterfaceData item);
        [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr list, ref InterfaceData item, IntPtr detail, int size, out int required, IntPtr info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint sharing, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError=true)] static extern unsafe bool ReadFile(SafeFileHandle h, byte* buffer, uint length, IntPtr done, NativeOverlapped* state);
        [DllImport("kernel32.dll", SetLastError=true)] static extern unsafe bool WriteFile(SafeFileHandle h, byte* buffer, uint length, IntPtr done, NativeOverlapped* state);
        [DllImport("kernel32.dll", SetLastError=true)] static extern unsafe bool GetOverlappedResult(SafeFileHandle h, NativeOverlapped* state, out uint done, bool wait);
        [DllImport("kernel32.dll", SetLastError=true)] static extern unsafe bool CancelIoEx(SafeFileHandle h, NativeOverlapped* state);

        public static List<string> Find()
        {
            return Paths(@"\\?\hid#vid_19f7&pid_0054&mi_02#");
        }
        static List<string> Paths(string prefix)
        {
            var matches = new List<string>();
            Guid g;
            HidD_GetHidGuid(out g);
            var list = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            if (list == new IntPtr(-1)) throw new Win32Exception();
            try
            {
                InterfaceData item = new InterfaceData();
                item.Size = (uint)Marshal.SizeOf(item);
                for (uint i = 0; ; i++)
                {
                    if (!SetupDiEnumDeviceInterfaces(list, IntPtr.Zero, ref g, i, ref item))
                    {
                        if (Marshal.GetLastWin32Error() == 259) break;
                        throw new Win32Exception();
                    }
                    int n;
                    SetupDiGetDeviceInterfaceDetail(list, ref item, IntPtr.Zero, 0, out n, IntPtr.Zero);
                    if (n <= 6 || n > 65536) continue;
                    IntPtr buf = Marshal.AllocHGlobal(n);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size==8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(list, ref item, buf, n, out n, IntPtr.Zero)) continue;
                        var p = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                        if (p != null && p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) matches.Add(p);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(list); }
            return matches;
        }

        public static Hid Open()
        {
            var list = Find();
            if (list.Count == 0) throw new IOException("请通过 USB 连接 NT1 5th");
            if (list.Count != 1) throw new IOException("检测到多支 NT1，请只连接要调节的一支");
            if (OtherEditor()) throw new IOException("请退出 RØDE Connect 或 Central，避免两个调音软件同时写入");
            var h = CreateFile(list[0], 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            try
            {
                if (h.IsInvalid) throw new IOException("无法打开麦克风控制接口，请检查其他调音软件");
                var a = new Attributes();
                a.Size = (uint)Marshal.SizeOf(a);
                if (!HidD_GetAttributes(h,ref a) || a.Vendor!=Vid || a.Product!=Pid) throw new IOException("USB 型号不符");
                if (a.Release != Version) throw new IOException("当前设备版本 " + a.Release.ToString("X4") + " 尚未验证，已停止设备通信");
                IntPtr pre;
                if (!HidD_GetPreparsedData(h, out pre)) throw new IOException("无法检查控制接口");
                try
                {
                    Capabilities c;
                    if (HidP_GetCaps(pre, out c) != 0x110000 || c.Page!=0xff00 || c.Usage!=1 || c.In!=Length || c.Out!=Length || c.Feature!=0)
                        throw new IOException("设备报告格式不匹配");
                }
                finally { HidD_FreePreparsedData(pre); }
                HidD_FlushQueue(h);
                return new Hid(h,list[0]);
            }
            catch { h.Dispose(); throw; }
        }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        unsafe struct ProcessEntry
        {
            public uint Size,Usage,Id;
            public UIntPtr Heap;
            public uint Module,Threads,Parent;
            public int Priority;
            public uint Flags;
            public fixed char File[260];
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint id);
        [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
        static extern bool Process32FirstW(SafeFileHandle snapshot,ref ProcessEntry entry);
        [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
        static extern bool Process32NextW(SafeFileHandle snapshot,ref ProcessEntry entry);
        static readonly HashSet<string> Editors=new HashSet<string>(new[]{"RODE Connect.exe","RØDE Connect.exe","RODE Central.exe",
            "RØDE Central.exe","RODE UNIFY.exe","RØDE UNIFY.exe","rodecentral.exe"},StringComparer.OrdinalIgnoreCase);

        public static bool OtherEditor(){return RunningEditor(Editors,"无法确认调音软件状态");}
        internal static unsafe bool RunningEditor(HashSet<string> names,string failure)
        {
            // One bounded native snapshot. Never open other processes, read their memory or retain the list.
            using(var snap=CreateToolhelp32Snapshot(2,0))
            {
                if(snap.IsInvalid)throw new IOException(failure);
                ProcessEntry entry=new ProcessEntry();entry.Size=(uint)sizeof(ProcessEntry);
                if(!Process32FirstW(snap,ref entry))throw new IOException(failure);
                do
                {
                    if(names.Contains(new string(entry.File)))return true;
                } while(Process32NextW(snap,ref entry));
                if(Marshal.GetLastWin32Error()!=18)throw new IOException(failure);
                return false;
            }
        }

        Hid(SafeFileHandle handle, string path) { file=handle; Path=path; }

        // The buffer and OVERLAPPED structure stay pinned through cancellation completion.
        void Io(byte[] bytes, bool sending)
        {
            if (disposed) throw new ObjectDisposedException("HID");
            if(!Transfer(file,signal,bytes,sending,600))throw new IOException("设备响应超时，请重新连接");
        }
        internal static unsafe bool Transfer(SafeFileHandle file, EventWaitHandle signal, byte[] bytes, bool sending, int timeout)
        {
            signal.Reset();
            NativeOverlapped ov=new NativeOverlapped();
            ov.EventHandle=signal.SafeWaitHandle.DangerousGetHandle();
            NativeOverlapped* state=&ov;
            uint length=(uint)bytes.Length;
            fixed (byte* b = bytes)
            {
                bool ok = sending ? WriteFile(file,b,length,IntPtr.Zero,state) : ReadFile(file,b,length,IntPtr.Zero,state);
                uint count;
                if (!ok)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error!=997) throw new IOException("USB 通信中断 ("+error+")");
                    if (!signal.WaitOne(timeout))
                    {
                        CancelIoEx(file,state);
                        GetOverlappedResult(file,state,out count,true);
                        return false;
                    }
                }
                if (!GetOverlappedResult(file,state,out count,false) || count!=length)
                    throw new IOException("设备响应长度不完整");
                return true;
            }
        }
        void Exchange(int report,int selector,int action,int index,byte[] data)
        {
            Array.Clear(output,0,Length);
            output[0]=(byte)report;
            output[1]=(byte)selector;
            output[2]=(byte)action;
            if (report==4) output[3]=(byte)index;
            if (data!=null) Buffer.BlockCopy(data,0,output,report==4 ? 4 : 3,data.Length);
            Io(output,true);
            Io(input,false);
            if (input[0]!=report-1 || input[1]!=selector || input[2]!=0x41)
                throw new IOException("设备未确认请求，请关闭其他调音软件后重试");
        }
        public byte[] Read(Param p)
        {
            var d=Codec.Def(p);
            if (p==Param.Filter) Exchange(8,1,1,0,null);
            else Exchange(4,d.Group,3,d.Index,null);
            byte[] result=new byte[d.Size];
            Buffer.BlockCopy(input,3,result,0,d.Size);
            for (int i=3+d.Size;i<Length;i++) if(input[i]!=0) throw new IOException("设备参数长度与已验证版本不一致");
            Codec.Validate(p,result);
            return result;
        }
        public void Write(Param p, byte[] value)
        {
            Codec.Validate(p,value);
            var d=Codec.Def(p);
            if (p==Param.Filter) Exchange(8,1,0,0,value);
            else Exchange(4,d.Group,2,d.Index,value);
        }
        public int[] ReadSimple()
        {
            // Only read the remembered UI positions. They are independent of current DSP values.
            int[] values=new int[4];
            Exchange(8,11,1,0,null);
            values[3]=input[3];
            for(int i=0;i<3;i++)
            {
                Exchange(8,12,1,0,new[]{(byte)i});
                if(input[3]!=i||input[4]>100) throw new IOException("简易模式的位置数据无效");
                values[i]=input[4];
            }
            return values;
        }
        public Sample Meter(int stage)
        {
            if(stage<0||stage>3)throw new ArgumentOutOfRangeException("stage");
            Exchange(6,stage,0,0,null);
            return new Sample(Clock.Now,Level(input,3),Level(input,7),Level(input,11),stage);
        }
        static double Level(byte[] b,int pos)
        {
            double v=BitConverter.ToUInt32(b,pos)/2147483648.0;
            if (v>1.001) throw new IOException("电平数据超出范围");
            return v<=0 ? -120 : Math.Max(-120,20*Math.Log10(v));
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            file.Dispose();
            signal.Dispose();
        }
    }
    internal static class Clock
    {
        static readonly Stopwatch timer=Stopwatch.StartNew();
        public static double Now { get { return timer.Elapsed.TotalSeconds; } }
    }
    internal struct Sample
    {
        public readonly double Time, Input, Output, Auxiliary;
        public readonly int Stage;
        internal bool StartsSegment;
        public Sample(double time,double before,double after,double auxiliary,int stage)
        { Time=time; Input=before; Output=after; Auxiliary=auxiliary; Stage=stage; StartsSegment=false; }
    }
}
