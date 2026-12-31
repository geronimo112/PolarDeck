using Microsoft.Win32;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace NT1Desk
{
    // Optional, capture-only adapter for the locally installed 0555 microphone APO.
    // No endpoint selection, system policy, media stream or playback API is bound.
    // Run in the private one-shot helper, never inside the WPF process.
    internal sealed class BoomNative : IBoomControl, IDisposable
    {
        const string Hash="5DE7CBBCDB0DDB70E5622D6570FB2DEBB5186AE1182E693D4F212E5DF1EC835A";
        const string Prefix="{0.0.1.00000000}.";
        const string Root=@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\";
        const string Processor="{868989EE-5D2F-42AE-A7E4-EA830D24A684}";
        static readonly string[] Features={"VoiceGate","NoiseReduction","VocalClarity","Normalization","Highpass","EQ"};
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=131072,RecursionLimit=8};

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr module,string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);

        [return:MarshalAs(UnmanagedType.I1)] delegate bool ReadFlag(string container);
        [return:MarshalAs(UnmanagedType.I1)] delegate bool WriteFlag(string container,[MarshalAs(UnmanagedType.I1)] bool on);
        delegate int ReadInt(string container);
        [return:MarshalAs(UnmanagedType.I1)] delegate bool WriteInt(string container,int level);
        delegate float ReadFloat(string container);
        [return:MarshalAs(UnmanagedType.I1)] delegate bool WriteFloat(string container,float level);
        delegate IntPtr ReadJson(string container);
        [return:MarshalAs(UnmanagedType.I1)] delegate bool WriteJson(string container,string value);
        delegate void Release(IntPtr buffer);
        delegate void Finish();

        readonly BoomSettings device;
        readonly string container;
        IntPtr module;
        bool initialized;
        static BoomSettings Identify()
        {
            string id;
            var matched=Audio.Find(AudioTarget.Boom,out id);
            Marshal.ReleaseComObject(matched);
            Guid endpoint;
            if(!id.StartsWith(Prefix,StringComparison.Ordinal)||!Guid.TryParseExact(id.Substring(Prefix.Length),"B",out endpoint))
                throw new IOException("无法确定雷蛇耳麦的输入端点。");
            string key=Root+endpoint.ToString("B");
            using(var properties=Registry.LocalMachine.OpenSubKey(key+@"\Properties"))
            using(var fx=Registry.LocalMachine.OpenSubKey(key+@"\FxProperties"))
            {
                byte[] raw=properties==null?null:properties.GetValue("{8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c},2") as byte[];
                if(raw==null||raw.Length!=24)throw new IOException("无法匹配耳麦所属设备。");
                var handlers=fx==null?null:fx.GetValue("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15") as string[];
                if(handlers==null||!handlers.Contains(Processor,StringComparer.OrdinalIgnoreCase))
                    throw new IOException("此耳麦输入没有可用的雷蛇麦克风音频处理组件。");
                return new BoomSettings{Endpoint=endpoint,Container=new Guid(raw.Skip(8).ToArray()),
                    Bypassed=Convert.ToInt32(fx.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5",0))!=0};
            }
        }
        internal static bool Verified(Stream file)
        {
            if(file.Length!=3351240)return false;
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==Hash;
        }
        internal BoomNative()
        {
            device=Identify();
            if(device.Container==Guid.Empty)throw new IOException("无法确认雷蛇耳麦身份。");
            container=device.Container.ToString("B").ToUpperInvariant();
            using(var file=BoomModule.OpenForUse())
            {
                module=LoadLibraryEx(file.Name,IntPtr.Zero,0x800); // dependency search limited to System32
            }
            if(module==IntPtr.Zero)throw new IOException("本机耳麦控制组件无法加载。");
            try
            {
                initialized=Bind<ReadFlag>("DeviceInitialize")(container);
                if(!initialized)throw new IOException("耳麦音频处理暂时不可用。");
                Confirm();
            }
            catch{Dispose();throw;}
        }
        T Bind<T>(string method) where T:class
        {
            var address=GetProcAddress(module,method);
            if(address==IntPtr.Zero)throw new IOException("不支持当前耳麦控制组件版本。");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
        }
        Dictionary<string,object> Query(string method)
        {
            var release=Bind<Release>("FreeMalloc");
            IntPtr data=Bind<ReadJson>(method)(container);
            if(data==IntPtr.Zero)throw new IOException("无法获取耳麦设置。");
            try
            {
                int size=0;
                while(size<131072&&Marshal.ReadByte(data,size)!=0)size++;
                if(size==0||size==131072)throw new InvalidDataException("耳麦设置数据长度无效。");
                var bytes=new byte[size];Marshal.Copy(data,bytes,0,size);
                var result=Json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string,object>;
                if(result==null||!result.ContainsKey("result")||!Object.Equals(result["result"],true))
                    throw new IOException("耳麦没有返回有效的处理设置。");
                return result;
            }
            finally{release(data);}
        }
        void Confirm()
        {
            var devices=(IEnumerable)Query("GetCaptureDeviceList")["devices"];
            string id=Prefix+device.Endpoint.ToString("B");
            int matches=0;
            foreach(Dictionary<string,object> entry in devices)
                if(String.Equals(entry["id"] as string,id,StringComparison.OrdinalIgnoreCase)&&
                    String.Equals(entry["deviceContainerId"] as string,container,StringComparison.OrdinalIgnoreCase))matches++;
            if(matches!=1||!device.SameTarget(Identify()))
                throw new IOException("耳麦输入已改变，已停止调节。");
        }
        static int Integer(double n)
        {
            if(!(n>=-1000&&n<=1000)||Math.Abs(Math.Round(n)-n)>.001)
                throw new IOException("耳麦返回了不支持的精度。");
            return (int)Math.Round(n);
        }
        static bool Floating(int index){return index==BoomSettings.Gate||index==BoomSettings.Highpass;}
        public BoomSettings Read()
        {
            Confirm();
            var s=device.Copy();
            var eq=(IEnumerable)Query("GetCaptureEQGains")["eq"];
            s.Gains=eq.Cast<object>().Select(x=>Integer(Convert.ToDouble(x,System.Globalization.CultureInfo.InvariantCulture))).ToArray();
            for(int i=0;i<Features.Length;i++)
            {
                string getter="GetCapture"+Features[i];
                s.On[i]=Bind<ReadFlag>(getter)(container);
                if(i<s.Values.Length)s.Values[i]=Floating(i)?Integer(Bind<ReadFloat>(getter+"Level")(container)):Bind<ReadInt>(getter+"Level")(container);
            }
            s.Validate();return s;
        }
        public void Switch(int index,bool on)
        {
            Confirm();
            if(!Bind<WriteFlag>("SetCapture"+Features[index])(container,on))throw new IOException("耳麦开关未生效。");
        }
        public void Level(int index,int value)
        {
            Confirm();
            string setter="SetCapture"+Features[index]+"Level";
            if(!(Floating(index)?Bind<WriteFloat>(setter)(container,value):Bind<WriteInt>(setter)(container,value)))
                throw new IOException("未能调节耳麦处理强度。");
        }
        public void Curve(int[] gains)
        {
            Confirm();
            if(!Bind<WriteJson>("SetCaptureEQGains")(container,Json.Serialize(gains)))throw new IOException("未能调节耳麦均衡器。");
        }
        public void Dispose()
        {
            if(module==IntPtr.Zero)return;
            try
            {
                if(initialized)Bind<ReadFlag>("DeviceTerminate")(container);
                Bind<Finish>("Terminate")();
            }
            finally{FreeLibrary(module);module=IntPtr.Zero;}
        }
    }
}
