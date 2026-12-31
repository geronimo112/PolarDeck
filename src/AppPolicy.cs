using System;
using System.IO;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    // Optional Windows app preference. Each object is confined to one MTA work item.
    // The Windows 10 and 11 contracts have distinct IIDs. Never call through an
    // unrecognized version, or use a global reset to clear an individual preference.
    internal sealed class AppPolicy : IDisposable
    {
        const string Factory="Windows.Media.Internal.AudioPolicyConfig";
        const string Start=@"\\?\SWD#MMDEVAPI#";
        static readonly string[] Ends={"#{e6327cad-dcec-4949-ae8a-991e976a79d2}","#{2eef81be-33fa-4800-9670-1cd474972c3f}"};
        [DllImport("combase.dll")] static extern int RoInitialize(int type);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr factory);
        [DllImport("combase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int WindowsCreateString(string s,uint length,out IntPtr value);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr text,out uint length);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int ReadChoice(IntPtr self,uint pid,int flow,int role,out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int WriteChoice(IntPtr self,uint pid,int flow,int role,IntPtr value);
        IntPtr factory;
        bool initialized;
        readonly ReadChoice get;
        readonly WriteChoice set;
        static IntPtr StringRef(string text)
        {
            if(String.IsNullOrEmpty(text))return IntPtr.Zero;
            IntPtr p;
            Marshal.ThrowExceptionForHR(WindowsCreateString(text,(uint)text.Length,out p));
            return p;
        }
        internal AppPolicy()
        {
            Marshal.ThrowExceptionForHR(RoInitialize(1));initialized=true;
            IntPtr s=IntPtr.Zero;
            try
            {
                s=StringRef(Factory);
                var contract=new Guid("ab3d4648-e242-459f-b02f-541c70306324");
                int result=RoGetActivationFactory(s,ref contract,out factory);
                if(result==unchecked((int)0x80004002))
                {
                    contract=new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
                    result=RoGetActivationFactory(s,ref contract,out factory);
                }
                Marshal.ThrowExceptionForHR(result);
                if(factory==IntPtr.Zero)throw new IOException("此系统不支持单独分配应用音频设备。");
                // IInspectable (6) + 19 policy methods before Set/GetPersistedDefaultAudioEndpoint.
                IntPtr table=Marshal.ReadIntPtr(factory);
                set=(WriteChoice)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,25*IntPtr.Size),typeof(WriteChoice));
                get=(ReadChoice)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,26*IntPtr.Size),typeof(ReadChoice));
            }
            catch{Dispose();throw;}
            finally{if(s!=IntPtr.Zero)WindowsDeleteString(s);}
        }
        internal static string Encode(string id,bool input)
        {
            return String.IsNullOrEmpty(id)?null:Start+id+Ends[input?1:0];
        }
        internal static string Decode(string value,bool input)
        {
            if(String.IsNullOrEmpty(value))return null;
            var suffix=Ends[input?1:0];
            if(!value.StartsWith(Start,StringComparison.OrdinalIgnoreCase)||
               !value.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)||value.Length<=Start.Length+suffix.Length)
                throw new IOException("无法识别此应用的音频设备偏好。");
            return value.Substring(Start.Length,value.Length-Start.Length-suffix.Length);
        }
        internal string Read(uint pid,bool capture,int role)
        {
            IntPtr raw=IntPtr.Zero;
            try
            {
                int result=get(factory,pid,capture?1:0,role,out raw);
                if(result==unchecked((int)0x80070490))return null;
                Marshal.ThrowExceptionForHR(result);
                if(raw==IntPtr.Zero)return null;
                uint n;IntPtr chars=WindowsGetStringRawBuffer(raw,out n);
                return Decode(Marshal.PtrToStringUni(chars,checked((int)n)),capture);
            }
            finally{if(raw!=IntPtr.Zero)WindowsDeleteString(raw);}
        }
        internal void Write(uint pid,bool capture,int role,string id)
        {
            var raw=StringRef(Encode(id,capture));
            try{Marshal.ThrowExceptionForHR(set(factory,pid,capture?1:0,role,raw));}
            finally{if(raw!=IntPtr.Zero)WindowsDeleteString(raw);}
        }
        public void Dispose()
        {
            if(factory!=IntPtr.Zero){Marshal.Release(factory);factory=IntPtr.Zero;}
            if(initialized){RoUninitialize();initialized=false;}
        }
    }
}
