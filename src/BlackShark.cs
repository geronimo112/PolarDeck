using System;
using System.Linq;
using System.IO;

namespace NT1Desk
{
    // 2023 PC receiver 1532:0555. The headset stores its EQ and sidetone.
    // System playback level and capture gain are deliberately outside this protocol.
    internal sealed class BlackShark : DeviceSession
    {
        internal const int Custom=0xff;
        internal static readonly int[] Presets={7,8,9,Custom,0xfa,0xfe,0xfb,0xfd,0xfc};
        internal static readonly string[] PresetNames={"游戏","音乐","电影","自定义","Apex 英雄","使命召唤","CS:GO","堡垒之夜","无畏契约"};
        internal static readonly string[] Bands={"31","63","125","250","500","1k","2k","4k","8k","16k"};
        // ODESSA / 1365. 0x15 reads the user bank, not the response of a
        // fixed standard mode. These are the model's ten named-band gains,
        // not the 31-band spatial processor or a generic Razer profile.
        internal static bool Fixed(int preset){return preset==7||preset==8||preset==9;}
        internal static int[] ReferenceCurve(int preset)
        {
            switch(preset)
            {
                case 7:return new[]{-3,-3,-4,0,5,5,4,1,0,-1};
                case 8:return new[]{2,2,1,1,2,3,3,3,1,0};
                case 9:return new[]{4,4,3,0,-3,-1,3,5,2,1};
                // Esports defaults are for the brief switch in progress only.
                // Once confirmed, always display the live slot, even if flat.
                case 0xfa:return new[]{-1,0,0,0,-1,0,2,3,2,3};
                case 0xfe:return new[]{-2,0,3,3,3,3,0,0,0,0};
                case 0xfb:return new[]{-5,-4,3,5,3,-2,1,5,4,-4};
                case 0xfd:return new[]{-4,5,5,3,-2,3,4,4,-1,4};
                case 0xfc:return new[]{0,0,0,0,0,1,4,4,4,-3};
                default:return null;
            }
        }
        internal BlackShark(IDeviceWire wire):base(wire){}
        internal static byte[] Frame(int command,params byte[] values)
        {
            Require(values.Length<=10,"耳机设置数据过长。");
            var r=new byte[64];r[0]=2;r[1]=128;r[5]=80;r[6]=65;r[10]=(byte)command;
            if(command==0xe1)
            {
                r[2]=7;r[7]=14;r[9]=2;r[11]=values[0];
            }
            else
            {
                r[2]=(byte)(8+values.Length);r[7]=8;r[9]=(byte)(3+values.Length);r[12]=(byte)values.Length;
                values.CopyTo(r,13);
            }
            return r;
        }
        void Remote(bool enable)
        {
            Wire.Send(Frame(0xe1,(byte)(enable?1:0)));
            Wire.Pause(36);
        }
        byte[] Query(int cmd,int min=1)
        {
            try
            {
                Remote(true);
                for(int i=0;i<3;i++)
                {
                    Remote(true);
                    Wire.Send(Frame(cmd));
                    byte[] answer=null;
                    var packet=Wire.Wait(p=>(answer=HeadsetPacket.Reply(p,cmd))!=null,192);
                    if(packet==null)continue;
                    Require(answer.Length>=min,"耳机回复不完整。");
                    return answer;
                }
                throw new IOException("接收器已连接，耳机设置暂时无响应。请检查 2.4 GHz 连接后重试。");
            }
            finally{Remote(false);}
        }
        int Value(int cmd){return Query(cmd)[0];}
        void Set(int cmd,int value)
        {
            try
            {
                Remote(true);Remote(true);
                Wire.Send(Frame(cmd|0x80,(byte)value));Wire.Pause(38);
            }
            finally{Remote(false);}
        }
        internal void VerifyModel()
        {
            var id=Query(3,2);
            Require(id[0]==5&&id[1]==0x56,"接收器配对的耳机型号与已适配版本不符。");
        }
        internal string HeadsetVersion()
        {
            VerifyModel();var fw=Query(2,2);return fw[0]+"."+fw[1];
        }
        internal override DeviceSettings Read()
        {
            VerifyModel();
            var s=new DeviceSettings(Peripheral.Razer,"BlackShark-V2-Pro-2023",0){Path=Wire.Path,SlotName="2.4 GHz"};
            var fw=Query(2,2);s.Firmware=fw[0]+"."+fw[1];
            int battery=Value(0x21);
            s.Battery=battery<=100?battery:-1;
            s.Charging=Value(0x2a)!=0;
            s.PhysicalMute=Value(0x55)!=0;
            s["side"]=Value(0x18);s["level"]=Value(0x19);
            s["dnd"]=Value(0x27);s["idle"]=Value(0x2c);
            int preset=Value(0x13);
            Require(Presets.Contains(preset),"耳机使用了未知的均衡器模式。");
            s["preset"]=preset;
            if(!Fixed(preset))
            {
                byte[] eq=Query(0x15,10);
                s.ReportedBands=eq.Take(10).Select(v=>(int)unchecked((sbyte)v)).ToArray();
                Require(s.ReportedBands.All(x=>x>=-12&&x<=12),"耳机返回的均衡器增益超出范围。");
                s.ReportedPreset=preset;
            }
            Require(Value(0x13)==preset,"读取时切换了均衡器，请重新读取。");
            // No reference curve is ever sent as part of a preset selection.
            for(int i=0;i<10;i++)s["eq"+i]=preset==Custom?s.ReportedBands[i]:-128;
            return s;
        }
        internal static bool CurveChanged(DeviceSettings a,DeviceSettings b)
        {return Enumerable.Range(0,10).Any(i=>a["eq"+i]!=b["eq"+i]);}
        internal override void Validate(DeviceSettings a,DeviceSettings b)
        {
            Require(a.Compatible(b),"当前耳机配置已改变。");
            Require(Presets.Contains(b["preset"]),"不支持该均衡器模式。");
            if(Changed(a,b,"side"))Range(b["side"],0,1,"麦克风监听");
            if(Changed(a,b,"level"))Range(b["level"],0,15,"监听音量");
            if(Changed(a,b,"dnd"))Range(b["dnd"],0,1,"蓝牙免打扰");
            if(Changed(a,b,"idle")&&b["idle"]!=0)Range(b["idle"],5,60,"自动关机时间");
            if(CurveChanged(a,b)&&b["preset"]==Custom)
            {
                Require(a["preset"]==Custom,"请先应用自定义均衡器，再加载这条曲线。");
                for(int i=0;i<10;i++)Range(b["eq"+i],-12,12,"均衡器增益");
            }
            if(a["preset"]==b["preset"]&&a["preset"]!=Custom)Require(!CurveChanged(a,b),"预置模式不可覆盖。");
        }
        // The 2023 receiver keeps the preset number and its standard/esports
        // group separately. A lost command can update just one of them.
        static int Group(int preset){return preset>=250&&preset<=254?2:1;}
        bool Selected(int preset){return Value(0x13)==preset&&Value(0x1d)==Group(preset);}
        int priorPreset=-1,requestedPreset;
        internal override void Expect(DeviceSettings state)
        {
            base.Expect(state);priorPreset=-1;
        }
        protected override void BeforeRecovery()
        {
            if(priorPreset<0)return;
            VerifyModel();
            int prior=priorPreset,slot=Value(0x13),group=Value(0x1d);
            priorPreset=-1;
            Require((slot==prior||slot==requestedPreset)&&(group==Group(prior)||group==Group(requestedPreset)),
                "耳机上的音效已被其他操作切换。");
            if(slot==prior&&group==Group(prior))return;
            Select(prior,null);
            Require(Selected(prior),"未能确认恢复耳机音效组。");
        }
        void Select(int target,byte[] bands)
        {
            Require(bands==null||(target==Custom&&Selected(Custom)),"自定义模式未生效，未写入均衡器。");
            try
            {
                Remote(true);Remote(true);Wire.Send(Frame(0x1e));
                Remote(true);Wire.Send(Frame(0x93,(byte)target));
                Remote(true);Wire.Send(Frame(0x9d,(byte)Group(target)));
                if(bands!=null){Remote(true);Wire.Send(Frame(0x95,bands));}
                Remote(true);
            }
            finally{Remote(false);}
            Wire.Pause(110);
        }
        protected override void Write(DeviceSettings a,DeviceSettings b)
        {
            VerifyModel();
            if(Changed(a,b,"idle"))Set(0x2c,b["idle"]);
            if(Changed(a,b,"dnd"))Set(0x27,b["dnd"]);
            if(Changed(a,b,"level"))Set(0x19,b["level"]);
            if(Changed(a,b,"side"))Set(0x18,b["side"]);
            if(Changed(a,b,"preset"))
            {
                Require(Selected(a["preset"]),"耳机上的预设或音效组已变化，请重新读取。");
                priorPreset=a["preset"];requestedPreset=b["preset"];
                for(int i=0;i<3;i++)
                {
                    Select(b["preset"],null);
                    int slot=Value(0x13),group=Value(0x1d);
                    if(slot==requestedPreset&&group==Group(requestedPreset))return;
                    Require((slot==priorPreset||slot==requestedPreset)&&(group==Group(priorPreset)||group==Group(requestedPreset)),
                        "耳机上的音效已被其他操作切换。");
                }
                throw new IOException("耳机未确认所选的预设与音效组。");
            }
            if(b["preset"]==Custom&&CurveChanged(a,b))
            {
                var bytes=Enumerable.Range(0,10).Select(i=>unchecked((byte)b["eq"+i])).ToArray();
                Select(Custom,bytes);
                Require(Selected(Custom),"耳机上的均衡器已切换。");
                Select(Custom,null);
                Require(Selected(Custom),"耳机未确认自定义音效。");
            }
        }
        protected override bool Verified(DeviceSettings a,DeviceSettings b,DeviceSettings result)
        {
            if(a["preset"]==b["preset"])return result.Same(b);
            return b.Compatible(result)&&b.Values.All(p=>p.Key.StartsWith("eq",StringComparison.Ordinal)||result[p.Key]==p.Value);
        }
        protected override void RecoverRelated(DeviceSettings before,DeviceSettings target,DeviceSettings actual,DeviceSettings recovery)
        {
            // Switching slots never changes the stored curve. Return to the old slot
            // without sending bands to a factory preset, then verify the full state.
            if(before["preset"]==target["preset"])return;
            for(int i=0;i<10;i++)recovery["eq"+i]=actual["eq"+i];
        }
    }
}
