using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NT1Desk
{
    internal sealed class CoolerUsb : ICoolerWire
    {
        const string HidPrefix=@"\\?\hid#vid_345f&pid_9132&mi_00#";
        const string Library="libusb0.dll";
        const string Occupied="请先从托盘退出 Myth.Cool 或其他副屏软件，然后重新检测。";
        internal const string Missing="没有找到匹配的 MS USB Display 驱动。请打开「USB 驱动」检查或恢复。";
        // libusb-win32 1.2.2 x64, packed usb_bus / usb_device, two links
        // and a 512-byte name. No pointers outlive the current exclusive lease.
        const int DevicesOffset=2*8+512,DescriptorOffset=DevicesOffset+8;
        static readonly object lease=new object();
        static volatile CoolerUsb streaming;
        readonly string devicePath;
        SafeFileHandle control;
        IntPtr video;
        bool claimed,locked;
        string serial;
        CoolerIdentity output;

        [DllImport("hid.dll",ExactSpelling=true)]
        static extern bool HidD_SetFeature(SafeFileHandle handle,byte[] data,int length);
        [DllImport("hid.dll",ExactSpelling=true)]
        static extern bool HidD_GetFeature(SafeFileHandle handle,[In,Out] byte[] data,int length);
        [DllImport("hid.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool HidD_GetSerialNumberString(SafeFileHandle handle,StringBuilder serial,int size);

        // Only the OS-installed, verified MS USB Display driver is used. Do not
        // search the program directory, PATH, the current directory or Myth.Cool.
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern void usb_init();
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_find_busses();
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_find_devices();
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr usb_get_busses();
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern IntPtr usb_open(IntPtr device);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_close(IntPtr handle);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_get_descriptor(IntPtr handle,byte type,byte index,[Out] byte[] data,int size);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_get_string_simple(IntPtr handle,int index,[Out] byte[] data,int size);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_claim_interface(IntPtr handle,int number);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_release_interface(IntPtr handle,int number);
        [DllImport(Library),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int usb_bulk_write(IntPtr handle,int endpoint,byte[] data,int length,int timeout);

        internal static bool Match(HidInfo h)
        {
            return h!=null&&h.Path!=null&&h.Path.StartsWith(HidPrefix,StringComparison.OrdinalIgnoreCase)&&
                h.Vid==0x345f&&h.Pid==0x9132&&h.Version==0x110&&h.Page==0xff00&&h.Usage==1&&
                h.Input==0&&h.Output==0&&h.Feature==9&&h.Maker=="USB Display"&&h.ProductName=="usb extscreen";
        }
        internal static bool SamePanelVideo(byte[] descriptor,byte[] config,string expected,string actual)
        {
            return descriptor!=null&&descriptor.Length==18&&descriptor[0]==18&&descriptor[1]==1&&
                descriptor[8]==0x5f&&descriptor[9]==0x34&&descriptor[10]==0x32&&descriptor[11]==0x91&&
                descriptor[12]==0x10&&descriptor[13]==1&&descriptor[16]!=0&&descriptor[17]==1&&
                config!=null&&config.Length==25&&config[0]==9&&config[1]==2&&config[2]==25&&config[3]==0&&
                config[4]==1&&config[5]==1&&config[9]==9&&config[10]==4&&config[11]==3&&config[12]==0&&
                config[13]==1&&config[14]==255&&config[18]==7&&config[19]==5&&config[20]==4&&
                config[21]==2&&config[22]==0&&config[23]==2&&
                !String.IsNullOrWhiteSpace(expected)&&expected==actual;
        }
        static readonly HashSet<string> ScreenApps=new HashSet<string>(
            new[]{"MythCool.exe","MythCoolLite.exe","Myth.Cool.exe","LcdFusion.exe"},StringComparer.OrdinalIgnoreCase);
        static bool OtherOwner(){return Hid.RunningEditor(ScreenApps,"无法确认其他屏幕软件的运行状态。");}
        internal static Attached Discover()
        {
            var ids=Hid.Describe(0x345f,0x9132);
            var first=ids.FirstOrDefault(Match);
            if(first==null)return null;
            var card=new Attached{Kind=Peripheral.MythCool,Model=DeviceModel.Cooler,Receiver=first.Path};
            if(ids.Count!=1){card.State="有多个副屏";return card;}
            var live=streaming;
            if(live!=null&&live.devicePath==first.Path)
            {
                card.IdentifyScreen(live.output);
                card.State="正在显示";card.Ready=card.Recognized=true;return card;
            }
            try
            {
                using(var link=new CoolerUsb(first.Path,first))
                    card.IdentifyScreen(new CoolerProtocol(link,first.Path,CancellationToken.None).Identify());
                card.State="USB 已连接";card.Recognized=card.Ready=true;
            }
            catch(InvalidDataException){return null;} // same chip in other products
            catch(Exception){card.State="接口待检查";}
            return card;
        }
        internal static CoolerIdentity Probe(string path)
        {
            using(var wire=new CoolerUsb(path))
            {
                var id=new CoolerProtocol(wire,path,CancellationToken.None).Identify();
                wire.CheckVideo();
                return id;
            }
        }
        internal CoolerUsb(string path):this(path,null){}
        CoolerUsb(string path,HidInfo detected)
        {
            devicePath=path;
            if(!Monitor.TryEnter(lease,350))throw new IOException("水冷屏正在使用中。");
            locked=true;
            try
            {
                // The gallery has just enumerated this collection. OpenData
                // checks the freshly opened handle again. Probe and playback
                // always require a fresh, unambiguous enumeration.
                if(detected==null)
                {
                    var ids=Hid.Describe(0x345f,0x9132);
                    if(ids.Count==1)detected=ids[0];
                }
                if(!Match(detected)||!String.Equals(detected.Path,path,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请只连接一块匹配的水冷屏，再重新检测。");
                if(OtherOwner())throw new IOException(Occupied);
                control=Hid.OpenData(detected);
                var name=new StringBuilder(128);
                if(!HidD_GetSerialNumberString(control,name,256)||name.Length==0)
                    throw new IOException("无法核对屏幕的 USB 标识。");
                serial=name.ToString();
            }
            catch{Dispose();throw;}
        }
        public byte[] Feature(byte[] request,bool read)
        {
            if(request==null||request.Length!=9||request[0]!=0||
                (read?(request[1]!=0xf5&&request[1]!=0xb5):(!claimed||(request[1]!=0xa6&&request[1]!=0xb6))))
                throw new InvalidDataException("屏幕控制报告无效。");
            if(!HidD_SetFeature(control,request,9))throw new IOException("无法发送屏幕控制请求，请检查 USB 连接。");
            if(!read)return null;
            var reply=new byte[9];
            if(!HidD_GetFeature(control,reply,9))throw new IOException("水冷屏没有回应，请重新检测。");
            return reply;
        }
        static IntPtr OnlyVideo()
        {
            usb_init();
            if(usb_find_busses()<0||usb_find_devices()<0)throw new IOException(Missing);
            IntPtr selected=IntPtr.Zero;
            for(var bus=usb_get_busses();bus!=IntPtr.Zero;bus=Marshal.ReadIntPtr(bus))
            for(var d=Marshal.ReadIntPtr(bus,DevicesOffset);d!=IntPtr.Zero;d=Marshal.ReadIntPtr(d))
            {
                if(Marshal.ReadInt16(d,DescriptorOffset+8)!=0x345f||
                    (ushort)Marshal.ReadInt16(d,DescriptorOffset+10)!=0x9132)continue;
                if(selected!=IntPtr.Zero)throw new IOException("检测到多块相同的 USB 副屏，请只连接一块。");
                selected=d;
            }
            if(selected==IntPtr.Zero)throw new IOException(Missing);
            return selected;
        }
        void CheckVideo()
        {
            if(!CoolerDriver.Installed())throw new IOException(Missing);
            try
            {
                video=usb_open(OnlyVideo());
                if(video==IntPtr.Zero)throw new IOException(Occupied);
                byte[] device=new byte[18],config=new byte[25],name=new byte[128];
                if(usb_get_descriptor(video,1,0,device,18)!=18||device[16]==0||
                    usb_get_descriptor(video,2,0,config,25)!=25)
                    throw new IOException("无法读取屏幕视频接口，可能被其他程序占用。");
                int n=usb_get_string_simple(video,device[16],name,name.Length);
                if(n<=0||n>=name.Length||!SamePanelVideo(device,config,serial,Encoding.ASCII.GetString(name,0,n)))
                    throw new InvalidDataException("屏幕控制与视频接口不匹配，已取消发送。");
            }
            catch(DllNotFoundException){throw new IOException(Missing);}
            catch(EntryPointNotFoundException){throw new IOException(Missing);}
            catch(BadImageFormatException){throw new IOException(Missing);}
        }
        public void OpenVideo(CoolerIdentity identity)
        {
            if(video!=IntPtr.Zero||identity==null||!String.Equals(identity.Path,devicePath,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            CheckVideo();
            if(OtherOwner()||usb_claim_interface(video,3)!=0)throw new IOException(Occupied);
            claimed=true;
            output=identity;streaming=this;
        }
        public int WriteFrame(byte[] data)
        {
            if(!claimed)throw new InvalidOperationException();
            CoolerFrame.Validate(data,output.Panel);
            return usb_bulk_write(video,4,data,data.Length,750);
        }
        public void Dispose()
        {
            if(!locked)return;
            try
            {
                if(claimed)usb_release_interface(video,3);
                if(video!=IntPtr.Zero)usb_close(video);
            }
            finally
            {
                if(control!=null)control.Dispose();
                if(streaming==this)streaming=null;
                locked=false;Monitor.Exit(lease);
            }
        }
    }
}
