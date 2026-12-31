using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NT1Desk
{
    internal enum Peripheral { Rode, MelGeek, Atk, Razer, MythCool }
    internal interface IDeviceWire : IDisposable
    {
        void Send(byte[] report);
        void Pause(int milliseconds);
        byte[] Wait(Predicate<byte[]> accepts,int timeout);
        string Path {get;}
    }

    internal sealed class DeviceWire : IDeviceWire,IProfiledWire
    {
        readonly SafeFileHandle file;
        readonly EventWaitHandle signal;
        readonly HidInfo info;
        readonly byte reportId;
        public string Path{get{return info.Path;}}
        public DeviceModel Profile{get;private set;}
        internal static bool DirectMouse(string path){return DeviceModel.Wired(path)!=null;}
        internal static bool Match(Peripheral target,HidInfo i)
        {
            if(i==null||i.Feature!=0||i.Input!=i.Output)return false;
            switch(target)
            {
                case Peripheral.MelGeek:
                    return i.Vid==0x416&&i.Pid==0x110&&i.Version==0x101&&i.Page==0xff60&&i.Usage==0x61&&
                        i.Input==65&&i.Maker=="MelGeek"&&DeviceModel.FromKeyboardName(i.ProductName)!=null;
                case Peripheral.Atk:
                    if(!i.MouseChannel)return false;
                    if(i.Pid==0x11d8)return i.Version==0x301&&i.Maker=="compx"&&i.ProductName=="Wireless mouse 8k dongle-H";
                    var model=DeviceModel.Wired(i.Path);
                    return model!=null&&i.Pid==model.Pid&&i.Version>0&&i.Version<0xffff&&
                        String.Equals(i.ProductName,model.Title,StringComparison.OrdinalIgnoreCase);
                case Peripheral.Razer:
                    return i.Vid==0x1532&&i.Pid==0x0555&&i.Version==1&&i.Page==0xff00&&i.Usage==1&&
                        i.Input==64&&i.ProductName=="Razer BlackShark V2 Pro 2.4";
                default:return false;
            }
        }
        internal static System.Collections.Generic.List<HidInfo> Descriptors(Peripheral target)
        {
            int vp;
            switch(target)
            {
                case Peripheral.MelGeek:vp=0x04160110;break;
                case Peripheral.Atk:
                    return Hid.Describe(0x373b,DeviceModel.Mice.Select(m=>m.Pid).Concat(new[]{0x11d8}).ToArray());
                case Peripheral.Razer:vp=0x15320555;break;
                default:throw new ArgumentOutOfRangeException("target");
            }
            return Hid.Describe(vp>>16,vp&65535);
        }
        internal static HidInfo[] Candidates(Peripheral target,System.Collections.Generic.IEnumerable<HidInfo> all,bool receiverOnly=false)
        {
            var candidates=all.Where(h=>Match(target,h)).ToArray();
            if(target!=Peripheral.Atk)return candidates;
            if(receiverOnly)return candidates.Where(h=>h.Pid==0x11d8).ToArray();
            // A charging cable and a plugged-in 8K receiver share one mouse card.
            // Never fall back to the other device midway through a transaction.
            var direct=candidates.Where(h=>h.Pid!=0x11d8).ToArray();
            return direct.Length>0?direct:candidates;
        }
        internal static HidInfo Identify(Peripheral target,bool receiverOnly=false,string path=null)
        {
            var possible=Descriptors(target);
            if(path!=null)possible=possible.Where(i=>String.Equals(path,i.Path,StringComparison.OrdinalIgnoreCase)).ToList();
            var found=Candidates(target,possible,receiverOnly);
            if(found.Length>1)throw new IOException("检测到多个相同设备，请只连接要调节的那一个。");
            if(found.Length==0)
            {
                if(possible.Count>0)throw new IOException("型号或 USB 接口版本与本机已验证的设备不一致。");
                throw new IOException(target==Peripheral.MelGeek?"请通过 USB 连接键盘。":target==Peripheral.Atk&&!receiverOnly?
                    "请连接鼠标数据线或 2.4 GHz 接收器。":"请连接对应的 2.4 GHz USB 接收器。");
            }
            return found[0];
        }
        internal DeviceWire(Peripheral target,bool receiverOnly=false,string path=null)
        {
            info=Identify(target,receiverOnly,path);
            Profile=DeviceModel.Descriptor(target,info);
            reportId=(byte)(target==Peripheral.Razer?2:target==Peripheral.Atk?8:0);
            file=Hid.OpenData(info);
            signal=new EventWaitHandle(false,EventResetMode.ManualReset);
        }
        public void Send(byte[] report)
        {
            if(report.Length!=info.Output||report[0]!=reportId)throw new InvalidDataException("设备报告格式不匹配。");
            if(!Hid.Transfer(file,signal,report,true,500))throw new IOException("发送超时，请检查 USB 连接。");
        }
        public void Pause(int milliseconds){Thread.Sleep(milliseconds);}
        public byte[] Wait(Predicate<byte[]> accepts,int timeout)
        {
            double end=Clock.Now+timeout*.001;
            byte[] report=new byte[info.Input];
            for(;;)
            {
                int left=(int)Math.Ceiling((end-Clock.Now)*1000);
                if(left<=0||!Hid.Transfer(file,signal,report,false,left))return null;
                if(report[0]==reportId&&accepts(report))return report;
            }
        }
        public void Dispose(){file.Dispose();signal.Dispose();}
    }
}
