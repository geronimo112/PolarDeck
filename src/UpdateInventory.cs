using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NT1Desk
{
    internal enum ReleaseKind
    {
        Made68, Duckbill, Receiver, Headset, NT1
    }
    internal enum ReleaseStatus
    {
        Local, Checking, Current, New, Unavailable, Offline, Unlisted, Older, Unknown
    }
    internal sealed class ReleaseItem
    {
        internal readonly ReleaseKind Id;
        internal readonly Peripheral Device;
        internal readonly string Title;
        internal readonly DeviceModel Model;
        internal string Interface,CardPath;
        internal bool SameCard(ReleaseItem other)
        {return other!=null&&Model==other.Model&&Offline==other.Offline&&CardPath==other.CardPath;}
        internal bool Matches(ReleaseItem other){return SameCard(other)&&Id==other.Id&&Interface==other.Interface;}
        internal string Local,Remote,Detail,Hardware,Build,PackageUrl;
        internal ReleaseStatus Status;
        internal bool Offline,MouseSleeping;
        internal ReleaseItem(Peripheral device,ReleaseKind kind,string title,DeviceModel model=null)
        {
            Device=device;Id=kind;Title=title;Model=model??DeviceModel.Default(device);
            if(Model.Kind!=Device)throw new ArgumentException("固件对应的型号不匹配。");
        }
        internal ReleaseItem Clone(){return (ReleaseItem)MemberwiseClone();}
        internal void Reset()
        {
            Remote=Detail=PackageUrl=null;
            Status=Offline?ReleaseStatus.Offline:ReleaseStatus.Local;
            if(!Offline&&Id==ReleaseKind.Headset&&Numeric(Local))
            {
                Status=ReleaseStatus.Unlisted;
                Detail="BlackShark V2 Pro 2023（RZ04-0453）。当前版本由接收器返回，暂未找到可核对此型号的公开固件清单。";
            }
        }
        internal static bool Numeric(string version)
        {
            return !String.IsNullOrEmpty(version)&&version.Length<=28&&
                Regex.IsMatch(version,@"\A[0-9]{1,6}(?:\.[0-9]{1,6}){1,3}\z",RegexOptions.CultureInvariant);
        }
        internal static int Compare(string a,string b)
        {
            if(!Numeric(a)||!Numeric(b))throw new InvalidDataException("无法比较版本号。");
            var left=a.Split('.');var right=b.Split('.');
            for(int i=0;i<4;i++)
            {
                int x=i<left.Length?Int32.Parse(left[i],CultureInfo.InvariantCulture):0;
                int y=i<right.Length?Int32.Parse(right[i],CultureInfo.InvariantCulture):0;
                if(x!=y)return x.CompareTo(y);
            }
            return 0;
        }
        internal void Decide(string version)
        {
            if(!Numeric(version))throw new InvalidDataException("官方清单中的版本号格式已改变。");
            Remote=version;
            if(Offline){Status=ReleaseStatus.Offline;return;}
            if(!Numeric(Local)){Status=ReleaseStatus.Unknown;return;}
            int order=Compare(version,Local);
            Status=order>0?ReleaseStatus.New:order<0?ReleaseStatus.Older:ReleaseStatus.Current;
        }
    }
    internal static class DeviceInventory
    {
        static void ReadLocal(ReleaseItem row)
        {
            if(row.Offline)return;
            try
            {
                switch(row.Id)
                {
                    case ReleaseKind.Made68:
                        using(var wire=new DeviceWire(Peripheral.MelGeek,false,row.Interface))
                        {
                            if(wire.Profile!=row.Model)throw new IOException("键盘型号已发生变化。");
                            var state=new DeviceSettings(Peripheral.MelGeek,row.Model.Id,0);
                            new Made68(wire).ReadVersion(state);
                            row.Local=state.Firmware;row.Hardware=state.Hardware;row.Build=state.ReleaseDate;
                        }
                        break;
                    case ReleaseKind.Duckbill:
                    case ReleaseKind.Receiver:
                        using(var m=new Duckbill(new DeviceWire(Peripheral.Atk,row.Id==ReleaseKind.Receiver,row.Interface)))
                        {
                            var version=row.Id==ReleaseKind.Duckbill?m.MouseVersion():m.ReceiverVersion();
                            if(row.Id==ReleaseKind.Duckbill&&m.Profile!=row.Model)throw new IOException("鼠标型号已变化，请重新检测。");
                            row.Local=version;
                        }
                        break;
                    case ReleaseKind.Headset:
                        using(var h=new BlackShark(new DeviceWire(Peripheral.Razer)))row.Local=h.HeadsetVersion();
                        break;
                    case ReleaseKind.NT1:
                        // The USB release is a BCD version. Read the descriptor
                        // even if the DSP editor does not yet support a revision.
                        var ids=Hid.Describe(0x19f7,0x54).Where(x=>x.Page==0xff00&&x.Usage==1).ToArray();
                        if(ids.Length==1)
                        {
                            string value=ids[0].Version.ToString("X4");
                            if(value.All(Char.IsDigit))
                                row.Local=Int32.Parse(value.Substring(0,2),CultureInfo.InvariantCulture)+"."+value[2]+"."+value[3];
                        }
                        break;
                }
            }
            catch(SleepingMouse){row.MouseSleeping=true;row.Detail="接收器仍然在线。移动鼠标唤醒后，再检查鼠标固件。";}
            catch(Exception){row.Detail="设备没有回应版本请求，请确认连接后重试。";}
        }
        internal static ReleaseItem[] Scan(Attached[] products,object gate)
        {
            var rows=new List<ReleaseItem>();
            foreach(var device in products)
            {
                bool offline=device.Remembered;
                Action<ReleaseKind,string> add=delegate(ReleaseKind id,string title){
                    var row=new ReleaseItem(device.Kind,id,title,device.Profile){Offline=offline,CardPath=device.Receiver,
                        Interface=id==ReleaseKind.Receiver?device.ReceiverPath??(device.WiredMouse?null:device.Receiver):device.Receiver};
                    row.Reset();
                    if(!offline)
                    {
                        lock(gate)ReadLocal(row);
                        if(row.Local==null)row.Status=ReleaseStatus.Unknown;
                        else if(id==ReleaseKind.Headset)row.Reset();
                    }
                    rows.Add(row);
                };
                switch(device.Kind)
                {
                    case Peripheral.MelGeek:
                        add(ReleaseKind.Made68,"键盘固件");break;
                    case Peripheral.Atk:
                        if(device.Recognized||device.Ready||offline)add(ReleaseKind.Duckbill,"鼠标固件");
                        if(!device.WiredMouse||device.ReceiverPresent)add(ReleaseKind.Receiver,"8K 接收器固件");
                        break;
                    case Peripheral.Razer:
                        add(ReleaseKind.Headset,"耳机固件");break;
                    case Peripheral.Rode:
                        add(ReleaseKind.NT1,"麦克风固件");break;
                }
            }
            return rows.ToArray();
        }
    }
}
