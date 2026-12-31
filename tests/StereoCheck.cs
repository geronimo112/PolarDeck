using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace NT1Desk
{
    // Optional developer diagnostic, excluded from the app and all automated checks.
    // Shared-mode WASAPI. No endpoint changes, no recording, no changes to
    // the default device, system effects, or existing audio session volumes.
    internal static class StereoCheck
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ClientProperties { internal uint Size,Offload,Category,Options; }
        [ComImport,Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient2
        {
            void Initialize(int share,uint flags,long duration,long period,IntPtr format,IntPtr guid);
            void GetBufferSize(out uint frames);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out uint filled);
            void IsFormatSupported();
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle();
            void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object service);
            void IsOffloadCapable();
            void SetClientProperties(ref ClientProperties properties);
        }
        [ComImport,Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRender
        {
            void GetBuffer(uint frames,out IntPtr ptr);
            void ReleaseBuffer(uint frames,uint flags);
        }
        internal static bool IsBlackShark(string id)
        {
            if(string.IsNullOrEmpty(id)||!id.StartsWith("{0.0.0.00000000}."))return false;
            Guid endpoint;
            if(!Guid.TryParse(id.Substring(id.IndexOf("}.",StringComparison.Ordinal)+2),out endpoint))return false;
            string path=@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\"+endpoint.ToString("B")+@"\Properties";
            using(var k=Registry.LocalMachine.OpenSubKey(path))
            {
                var value=k==null?null:k.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},2","") as string;
                return value!=null&&value.IndexOf(@"USB\VID_1532&PID_0555&MI_00\",StringComparison.OrdinalIgnoreCase)>=0;
            }
        }
        // Short rising stereo notes. Scale at source, never touch the system fader.
        internal static void Samples(float[] target,int first,int count,int rate,bool raw)
        {
            for(int n=0;n<count;n++)
            {
                double t=(n+first)/(double)rate-.14;
                int channel=t<.81?0:1;
                if(channel!=0)t-=.81;
                double hz=channel==0?(raw?660:440):(raw?784:523.25);
                double ramp=Math.Min(1,Math.Max(0,Math.Min(t,.595-t)/.045));
                double envelope=.5-.5*Math.Cos(Math.PI*ramp);
                target[2*n]=target[2*n+1]=0;
                target[2*n+channel]=(float)(.04*envelope*Math.Sin(2*Math.PI*hz*t));
            }
        }
        internal static double Run(string expected,bool raw,bool probeOnly,Func<bool> cancel)
        {
            string id;var device=Audio.Find(AudioTarget.SystemPlayback,out id);
            object obj=null,stream=null;IntPtr format=IntPtr.Zero;
            IClient2 client=null;bool playing=false;
            try
            {
                if(expected!=id||!IsBlackShark(id))throw new IOException("请先把 BlackShark 设为 Windows 默认播放设备。");
                using(var audio=new Audio(AudioTarget.SystemPlayback))
                {
                    var info=audio.Read();
                    if(info.Id!=id||info.Muted||info.Scalar<.01f)throw new IOException("请先检查系统音量和静音状态。");
                    Guid iid=typeof(IClient2).GUID;
                    device.Activate(ref iid,23,IntPtr.Zero,out obj);client=(IClient2)obj;
                    var props=new ClientProperties{Size=(uint)Marshal.SizeOf(typeof(ClientProperties)),Options=raw?1u:0u};
                    client.SetClientProperties(ref props);client.GetMixFormat(out format);
                    int rate=Marshal.ReadInt32(format,4);
                    int tag=(ushort)Marshal.ReadInt16(format,0);
                    bool floats=tag==3||tag==65534&&Marshal.ReadInt16(format,16)>=22&&
                        ((Guid)Marshal.PtrToStructure(IntPtr.Add(format,24),typeof(Guid)))==new Guid("00000003-0000-0010-8000-00AA00389B71");
                    if(!floats||Marshal.ReadInt16(format,2)!=2||Marshal.ReadInt16(format,12)!=8||Marshal.ReadInt16(format,14)!=32||rate<16000||rate>192000)
                        throw new IOException("当前输出格式不支持立体声试听。");
                    client.Initialize(0,0x80000,1000000,0,format,IntPtr.Zero);
                    iid=typeof(IRender).GUID;client.GetService(ref iid,out stream);
                    var render=(IRender)stream;uint capacity;client.GetBufferSize(out capacity);
                    if(capacity==0||capacity>rate)throw new IOException("音频缓冲区不可用。");
                    if(probeOnly)return -120;
                    var samples=new float[2*capacity];double peak=-120;
                    uint total=(uint)(rate*1.7),sent=0;
                    var timer=Stopwatch.StartNew();
                    while(true)
                    {
                        if(cancel!=null&&cancel())throw new OperationCanceledException();
                        if(timer.ElapsedMilliseconds>3900)throw new IOException("等待音频播放超时。");
                        uint queued;client.GetCurrentPadding(out queued);
                        if(sent==total&&queued==0)break;
                        uint count=Math.Min(total-sent,capacity-queued);
                        if(count>0)
                        {
                            Samples(samples,(int)sent,(int)count,rate,raw);
                            IntPtr memory;render.GetBuffer(count,out memory);
                            try{Marshal.Copy(samples,0,memory,(int)count*2);}
                            finally{render.ReleaseBuffer(count,0);}
                            sent+=count;
                        }
                        if(!playing){client.Start();playing=true;}
                        peak=Math.Max(peak,audio.Peak().Input);Thread.Sleep(8);
                    }
                    return peak;
                }
            }
            finally
            {
                if(playing)try{client.Stop();}catch(COMException){}
                if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);
                if(stream!=null)Marshal.ReleaseComObject(stream);
                if(obj!=null)Marshal.ReleaseComObject(obj);
                Marshal.ReleaseComObject(device);
            }
        }
    }
}
