using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NT1Desk
{
    internal enum AudioTarget { Rode, Boom, SystemPlayback, SystemCapture }

    internal sealed class EndpointInfo
    {
        public string Id;
        public int Rate, Bits, Channels;
        public float Min, Max, Step, Gain, Scalar;
        public bool Muted, HardwareVolume;
        public bool Compatible { get { return Rate==48000 && Bits==24; } }
        public string Format { get { return Rate>0 && Bits>0 ? (Rate/1000.0).ToString("0.#")+" kHz  ·  "+Bits+" bit" : "格式未知"; } }
        public EndpointInfo Copy() { return (EndpointInfo)MemberwiseClone(); }
    }

    // System controls follow the active Windows roles. Each product-specific mic
    // retains its own exact USB match. Reading levels never starts audio streams.
    internal sealed partial class Audio : IDisposable
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int f,uint state,out DeviceCollection devices);
            void GetDefaultAudioEndpoint(int f,int role,out IDevice dev);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out IDevice dev);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDevice
        {
            void Activate(ref Guid iid,uint context,IntPtr data,[MarshalAs(UnmanagedType.IUnknown)] out object result);
            void OpenPropertyStore(uint mode,out IProps store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetState(out uint state);
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct PropertyKey { public Guid fmtid; public uint index; }
        [StructLayout(LayoutKind.Explicit,Size=24)]
        internal struct Variant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public uint Length;
            [FieldOffset(8)] public IntPtr Pointer;
            [FieldOffset(16)] public IntPtr Data;
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IProps
        {
            void GetCount(out uint count);
            void GetAt(uint i,out PropertyKey key);
            void GetValue(ref PropertyKey key,out Variant value);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            void RegisterControlChangeNotify(IntPtr p);
            void UnregisterControlChangeNotify(IntPtr p);
            void GetChannelCount(out uint n);
            void SetMasterVolumeLevel(float v,ref Guid g);
            void SetMasterVolumeLevelScalar(float v,ref Guid g);
            void GetMasterVolumeLevel(out float v);
            void GetMasterVolumeLevelScalar(out float v);
            void SetChannelVolumeLevel(uint c,float v,ref Guid g);
            void SetChannelVolumeLevelScalar(uint c,float v,ref Guid g);
            void GetChannelVolumeLevel(uint c,out float v);
            void GetChannelVolumeLevelScalar(uint c,out float v);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool v,ref Guid g);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool v);
            void GetVolumeStepInfo(out uint step,out uint count);
            void VolumeStepUp(ref Guid g);
            void VolumeStepDown(ref Guid g);
            void QueryHardwareSupport(out uint flags);
            void GetVolumeRange(out float min,out float max,out float step);
        }
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter
        {
            void GetPeakValue(out float v);
            void GetMeteringChannelCount(out uint channels);
            void GetChannelsPeakValues(uint channels,IntPtr values);
            void QueryHardwareSupport(out uint flags);
        }
        IMeter meter;
        public Sample Peak()
        {
            if(meter==null)
            {
                Guid g=typeof(IMeter).GUID;
                object raw;
                device.Activate(ref g,23,IntPtr.Zero,out raw);
                meter=(IMeter)raw;
            }
            float value;
            meter.GetPeakValue(out value);
            return new Sample(Clock.Now,value>0 ? 20*Math.Log10(value) : -120,-120,-120,4);
        }
        const string Root=@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
        static Guid context = new Guid("AA945921-6DC4-4B69-A7FA-61D90FF1984D");
        IDevice device;
        IVolume volume;
        readonly string id;
        readonly AudioTarget target;

        internal static IDevice Find(out string id)
        {
            return Find(AudioTarget.Rode,out id);
        }
        internal static IDevice Find(AudioTarget target,out string id)
        {
            if(target==AudioTarget.SystemPlayback||target==AudioTarget.SystemCapture)
            {
                var manager=(IDevices)new Enumerator();
                IDevice active=null;
                try
                {
                    manager.GetDefaultAudioEndpoint(target==AudioTarget.SystemCapture?1:0,0,out active);
                    active.GetId(out id);
                    return active;
                }
                catch{if(active!=null)Marshal.ReleaseComObject(active);throw;}
                finally{Marshal.ReleaseComObject(manager);}
            }
            // Match the capture function, never a translated friendly name or the current default.
            string function=target==AudioTarget.Rode?@"USB\VID_19F7&PID_0054&MI_00\":@"USB\VID_1532&PID_0555&MI_00\";
            var ids=new List<string>();
            using (var root=Registry.LocalMachine.OpenSubKey(Root))
            {
                if (root==null) throw new IOException("没有找到 Windows 录音设备");
                foreach (var name in root.GetSubKeyNames())
                {
                    using (var k=root.OpenSubKey(name))
                    {
                        if (k==null || Convert.ToInt32(k.GetValue("DeviceState",0))!=1) continue;
                        using (var props=k.OpenSubKey("Properties"))
                        {
                            if (props==null) continue;
                            string path=props.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},2","") as string;
                            if (!String.IsNullOrEmpty(path) && path.IndexOf(function,StringComparison.OrdinalIgnoreCase)>=0)
                                ids.Add("{0.0.1.00000000}."+name);
                        }
                    }
                }
            }
            if (ids.Count!=1) throw new IOException(target==AudioTarget.Rode?"无法唯一匹配 NT1 的 Windows 录音端点":"未检测到唯一的雷蛇耳麦输入");
            id=ids[0];
            var list=(IDevices)new Enumerator();
            try
            {
                IDevice dev;
                list.GetDevice(id,out dev);
                return dev;
            }
            finally { Marshal.ReleaseComObject(list); }
        }
        public Audio():this(AudioTarget.Rode){}
        internal Audio(AudioTarget target)
        {
            this.target=target;
            device=Find(target,out id);
            try
            {
                Guid iid=typeof(IVolume).GUID;
                object raw;
                device.Activate(ref iid,23,IntPtr.Zero,out raw);
                volume=(IVolume)raw;
            }
            catch { Dispose();throw; }
        }
        public EndpointInfo Read()
        {
            uint state,flags;
            device.GetState(out state);
            if (state!=1) throw new IOException("音频端点已断开");
            var a=new EndpointInfo { Id=id };
            volume.GetVolumeRange(out a.Min,out a.Max,out a.Step);
            volume.GetMasterVolumeLevel(out a.Gain);
            volume.GetMasterVolumeLevelScalar(out a.Scalar);
            volume.GetMute(out a.Muted);
            volume.QueryHardwareSupport(out flags);
            a.HardwareVolume=(flags&1)!=0;
            if (target==AudioTarget.Rode&&!(a.Min<a.Max && a.Step>0 && a.Gain>=a.Min-0.01f && a.Gain<=a.Max+0.01f))
                throw new IOException("录音端点的音量范围异常");
            IProps props;
            device.OpenPropertyStore(0,out props);
            try
            {
                PropertyKey key=new PropertyKey{fmtid=new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c"),index=0};
                Variant v;
                props.GetValue(ref key,out v);
                try
                {
                    if (v.Type==65 && v.Length>=16 && v.Data!=IntPtr.Zero)
                    {
                        a.Channels=(ushort)Marshal.ReadInt16(v.Data,2);
                        a.Rate=Marshal.ReadInt32(v.Data,4);
                        a.Bits=(ushort)Marshal.ReadInt16(v.Data,14);
                        if ((ushort)Marshal.ReadInt16(v.Data)==65534 && v.Length>=40)
                        {
                            int valid=(ushort)Marshal.ReadInt16(v.Data,18);
                            if (valid>0 && valid<=a.Bits) a.Bits=valid;
                        }
                    }
                }
                finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(props); }
            return a;
        }
        public EndpointInfo SetGain(double db)
        {
            if(target!=AudioTarget.Rode)throw new InvalidOperationException();
            var a=Read();
            if (Double.IsNaN(db)||db<a.Min||db>a.Max) throw new ArgumentOutOfRangeException("db");
            volume.SetMasterVolumeLevel((float)db,ref context);
            return Read();
        }
        internal string FriendlyName(){return DisplayName(device);}
        static string DisplayName(IDevice device)
        {
            IProps props;
            device.OpenPropertyStore(0,out props);
            try
            {
                var key=new PropertyKey{fmtid=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),index=14};
                Variant v;
                props.GetValue(ref key,out v);
                try{return v.Type==31&&v.Pointer!=IntPtr.Zero?Marshal.PtrToStringUni(v.Pointer):"";}
                finally{PropVariantClear(ref v);}
            }
            finally{Marshal.ReleaseComObject(props);}
        }
        internal EndpointInfo SetScalar(float value)
        {
            if(target==AudioTarget.Rode||!(value>=0 && value<=1))throw new ArgumentOutOfRangeException("value");
            volume.SetMasterVolumeLevelScalar(value,ref context);
            return Read();
        }
        public EndpointInfo Mute(bool muted)
        {
            volume.SetMute(muted,ref context);
            var a=Read();
            if (a.Muted!=muted) throw new IOException("Windows 未确认静音状态");
            return a;
        }
        public void Dispose()
        {
            if (meter!=null) {Marshal.ReleaseComObject(meter);meter=null;}
            if (volume!=null) {Marshal.ReleaseComObject(volume);volume=null;}
            if (device!=null) {Marshal.ReleaseComObject(device);device=null;}
        }
    }
}
