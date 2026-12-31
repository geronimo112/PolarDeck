using System;
using System.Linq;
using System.Globalization;

namespace NT1Desk
{
    // Entries are protocol profiles, never a list of cards to display. USB
    // enumeration and, for receivers, the paired device determine membership.
    internal sealed class DeviceModel
    {
        internal readonly Peripheral Kind;
        internal readonly string Id,Title,Art,Firmware;
        internal readonly int Pid,Mid;
        internal readonly bool BottomButton,DpiLight;
        DeviceModel(Peripheral kind,string id,string title,string art,string firmware,int pid,int mid=0,bool bottom=false,bool light=false)
        {
            Kind=kind;Id=id;Title=title;Art=art+".png";Firmware=firmware;Pid=pid;
            Mid=mid;BottomButton=bottom;DpiLight=light;
        }
        static DeviceModel Keyboard(string id,string title,string art,string firmware)
        {return new DeviceModel(Peripheral.MelGeek,id,"MelGeek MADE68 "+title,art,firmware,0x0110);}
        static DeviceModel Mouse(string id,string title,string image,string firmware,int pid,int mid,bool bottom,bool light)
        {return new DeviceModel(Peripheral.Atk,id,"ATK "+title,image,firmware,pid,mid,bottom,light);}

        // Preserve the existing local keys for the original hardware.
        internal static readonly DeviceModel GL=Keyboard("MADE68ULTRA-GL","Ultra+ GL","Made68","MADE68ULTRA+");
        internal static readonly DeviceModel Ultra=Keyboard("MADE68ULTRA","Ultra","M68Ultra","MADE68ULTRA");
        internal static readonly DeviceModel UltraPlus=Keyboard("MADE68ULTRA-PLUS","Ultra+","M68UltraPlus","MADE68ULTRA+");
        internal static readonly DeviceModel Pro=Keyboard("MADE68PRO","Pro","M68Pro","MADE68PRO");
        internal static readonly DeviceModel ProPlus=Keyboard("MADE68PRO-PLUS","Pro+","M68ProPlus","MADE68PRO+");
        internal static readonly DeviceModel Duck=Mouse("Duckbill-Ultra","Duckbill Ultra","Duckbill","duckbill",0x11a6,2,true,true);
        internal static readonly DeviceModel Headset=new DeviceModel(Peripheral.Razer,"BlackShark-V2-Pro-2023",
            "Razer BlackShark V2 Pro","BlackShark",null,0x0555);
        internal static readonly DeviceModel Mic=new DeviceModel(Peripheral.Rode,"NT1-5th","RØDE NT1 5th","NT1",null,0x54);
        internal readonly CoolerPanel Panel;
        DeviceModel(CoolerPanel panel):this(Peripheral.MythCool,(panel.Tested?"MythCool-":"Valkyrie-")+panel.Code,
            panel.Name,"MythCool",null,0x9132)
        {Panel=panel;}
        internal static readonly DeviceModel[] Coolers=CoolerPanel.All.Select(p=>new DeviceModel(p)).ToArray();
        internal static readonly DeviceModel Cooler=Coolers[0];
        internal static DeviceModel ForPanel(CoolerPanel panel){return Coolers.Single(m=>m.Panel==panel);}
        internal static readonly DeviceModel[] Keyboards={GL,UltraPlus,Ultra,ProPlus,Pro};

        // ATK Hub 54H20 / PAW3950 Ultra. The shared dongle PID does not
        // identify the mouse. Both CID (1) and MID are checked before use.
        internal static readonly DeviceModel[] Mice={
            Duck,
            Mouse("Duckbill-Extreme","Duckbill EXTREME","DuckExtreme","duckbill",0x1230,25,true,true),
            Mouse("Ghost-Extreme","Ghost EXTREME","GhostExtreme","ghost",0x120d,23,true,true),
            Mouse("Zero-EX","ZERO EX","ZeroEx","duckbill",0x11cc,4,false,false),
            Mouse("F1-Extreme-2","F1 EXTREME 2.0","F1Extreme","f1",0x11e3,7,false,false),
            Mouse("F1-Leviatan-2","F1 LEVIATAN 2.0","F1Lev","f1",0x11f0,13,false,false),
            Mouse("X1-Extreme-2","X1 EXTREME 2.0","X1Extreme","x1",0x11e5,9,false,true),
            Mouse("X1-Extreme-GT","X1 EXTREME GT","X1GT","x1",0x120b,22,false,true)
        };
        internal static readonly DeviceModel[] All=Keyboards.Concat(Mice).Concat(new[]{Headset,Mic}).Concat(Coolers).ToArray();
        internal static DeviceModel Default(Peripheral kind)
        {
            switch(kind)
            {
                case Peripheral.MelGeek:return GL;
                case Peripheral.Atk:return Duck;
                case Peripheral.Razer:return Headset;
                case Peripheral.Rode:return Mic;
                case Peripheral.MythCool:return Cooler;
                default:throw new ArgumentOutOfRangeException("kind");
            }
        }
        internal static DeviceModel Find(Peripheral kind,string id)
        {return All.FirstOrDefault(m=>m.Kind==kind&&m.Id==id);}
        internal static DeviceModel FromKeyboardName(string product)
        {
            if(String.IsNullOrWhiteSpace(product))return null;
            string name=product.Trim().ToUpperInvariant();
            if(name=="MADE68ULTRA+ GL"||name=="MADE68ULTRA+GL")return GL;
            foreach(var profile in new[]{UltraPlus,ProPlus,Ultra,Pro})
            {
                if(!name.StartsWith(profile.Firmware,StringComparison.Ordinal))continue;
                var suffix=name.Substring(profile.Firmware.Length).Trim();
                if(suffix.Length==0)return profile;
                var allowed=profile==UltraPlus?"BL EV EVA MA VA PL RL":profile==ProPlus?"BL PA PL ZG":
                    profile==Pro?"HA ZG PQ QA PL SA TA":"BL GL LR LB SB RL";
                if(allowed.Split(' ').Contains(suffix))return profile;
            }
            return null;
        }
        internal static DeviceModel Wired(string path)
        {
            const string prefix=@"\\?\hid#vid_373b&pid_";
            int pid;
            if(path==null||!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||path.Length<=prefix.Length+4||
                path[prefix.Length+4]!='&'||!Int32.TryParse(path.Substring(prefix.Length,4),NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,out pid))return null;
            return Mice.FirstOrDefault(m=>m.Pid==pid);
        }
        internal static DeviceModel Pair(int cid,int mid)
        {return cid==1?Mice.FirstOrDefault(m=>m.Mid==mid):null;}
        internal static DeviceModel Descriptor(Peripheral kind,HidInfo info)
        {
            if(kind==Peripheral.MelGeek)return FromKeyboardName(info.ProductName);
            if(kind==Peripheral.Atk)return Wired(info.Path);
            return Default(kind);
        }
    }

    internal interface IProfiledWire
    {
        DeviceModel Profile{get;}
    }
}
