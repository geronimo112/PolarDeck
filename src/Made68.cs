using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    // MADE68 family, protocol 0101 on USB collection FF60:61. All distances are integers in
    // hundredths of a millimetre. Reserved and firmware-specific bits stay on device.
    internal sealed partial class Made68 : DeviceSession
    {
        internal const int Count=68;
        internal static string KeyName(int i)
        {
            string side=i==44||i==58||i==60?"左 ":i==55||i==62||i==64?"右 ":"";
            return side+Names[i];
        }
        // GL switch type 17 reached 45 at full stroke in a physical press.
        internal static int DepthHundredths(int level,int max)
        {return level<=1?0:Math.Min(max,(level*max+22)/45);}
        internal static readonly string[] Names=("Esc 1 2 3 4 5 6 7 8 9 0 - = ⌫ Home "+
            "Tab Q W E R T Y U I O P [ ] \\ Del "+
            "Caps A S D F G H J K L ; ' Enter PgUp "+
            "Shift Z X C V B N M , . / Shift ↑ PgDn "+
            "Ctrl Win Alt Space Alt Fn Ctrl ← ↓ →").Split(' ');
        internal static readonly byte[] Defaults={
            0,30,31,32,33,34,35,36,37,38,39,45,46,42,74,
            43,20,26,8,21,23,28,24,12,18,19,47,48,49,76,
            57,4,22,7,9,10,11,13,14,15,51,52,40,75,
            225,29,27,6,25,5,17,16,54,55,56,229,82,78,
            224,227,226,44,230,0,228,80,81,79};
        internal static readonly string[] LightNames={"关闭","常亮","光谱循环","呼吸","彩虹波浪","涟漪","指尖灵动","随机","流光飞射","中心奇点","落雨"};
        internal static int LightSpeedMax(int level){return Math.Max(1,Math.Min(12,level/3));}
        readonly byte[][] lights=new byte[11][];
        readonly byte[][] rapid=new byte[Count][];
        readonly byte[][] dead=new byte[Count][];
        readonly byte[][] travel=new byte[Count][];
        internal Made68(IDeviceWire wire):base(wire){}
        internal static bool NewField(string key)
        {
            return ExtraLightField(key)||key=="autoCal"||key=="split"||key.StartsWith("fn",StringComparison.Ordinal)||key.StartsWith("duo",StringComparison.Ordinal)||key.StartsWith("adaptive",StringComparison.Ordinal)||
                key.StartsWith("preference",StringComparison.Ordinal)||key.StartsWith("extreme",StringComparison.Ordinal);
        }
        internal static ushort Crc(byte[] data)
        {
            int c=65535;
            foreach(byte value in data)
            {
                c^=value<<8;
                for(int k=0;k<8;k++)c=((c<<1)^((c&0x8000)==0?0:0x1021))&65535;
            }
            return (ushort)c;
        }
        internal static byte[] Report(int group,int op,byte[] values)
        {
            Require(values.Length<=56,"键盘报文过长。");
            var frame=new byte[65];frame[1]=(byte)group;frame[2]=(byte)op;
            if(group!=1||op!=0x92)
            {
                frame[3]=(byte)values.Length;
                ushort crc=Crc(values);
                frame[7]=(byte)crc;frame[8]=(byte)(crc>>8);
                values.CopyTo(frame,9);
            }
            return frame;
        }
        static int Word(byte[] data,int pos){return data[pos]+256*data[pos+1];}
        static byte[] Slice(byte[] data,int start,int length)
        {return data.Skip(start).Take(length).ToArray();}
        byte[] Exchange(int group,int op,bool writing,params byte[] data)
        {
            byte[] frame=Report(group,op,data);
            for(int attempt=0;attempt<(writing?1:2);attempt++)
            {
                // Each successful read already waited for the device's response.
                // Extra sleeps cost an entire Windows timer tick on each of 78 reads.
                if(writing||attempt!=0)Wire.Pause(5);
                Wire.Send(frame);
                var reply=Wire.Wait(r=>r.Length==65&&r[0]==0&&r[1]==group&&r[2]==(op&127),writing?500:320);
                if(reply==null)continue;
                Require(reply[3]<=56&&reply[4]==0&&reply[5]==0&&reply[6]==0,"键盘返回了未知的响应格式。");
                byte[] payload=Slice(reply,9,reply[3]);
                Require(Word(reply,7)==Crc(payload)||(writing&&payload.Length==0&&Word(reply,7)==0),"键盘数据校验未通过。");
                return payload;
            }
            throw new IOException("键盘未回应 "+group.ToString("X2")+" · "+op.ToString("X2")+"，请关闭其他设置程序后重试。");
        }
        byte[] Get(int group,int op,int length,params byte[] request)
        {
            byte[] value=Exchange(group,op,false,request);
            Require(value.Length==length,"键盘返回的设置长度不匹配。");return value;
        }
        void Set(int group,int op,params byte[] request)
        {
            var reply=Exchange(group,op,true,request);
            bool valid=reply.Length==1&&reply[0]==0;
            if((group==2||group==3)&&op==0x84)valid=reply.Length==8&&reply.Take(4).All(v=>v==0)&&reply.Skip(4).SequenceEqual(request.Take(4));
            if(group==6||group==7||(group==10&&(op==0x9d||op==0xa5)))valid=reply.Length==4&&reply.All(v=>v==0);
            if(group==10&&(op==0x95||op==0xa0||op==0xa2)&&reply.Length==4)valid=reply.All(v=>v==0);
            if(group==4&&op==0x84||group==1&&op==0x98)valid=reply.Length==4&&reply.All(v=>v==0);
            Require(valid,"键盘没有确认这项设置。");
            Wire.Pause(16);
        }
        void ReadTable(int op,int stride,byte[][] output)
        {
            int k=0;
            while(k<Count)
            {
                byte[] part=Exchange(10,op,false,0,(byte)(k==0?0:128));
                Require(part.Length>=2&&part[1]>0&&k+part[1]+part[0]==Count&&part.Length==2+stride*part[1],"键盘分段数据不完整。");
                for(int j=0;j<part[1];j++,k++)
                {
                    int start=2+j*stride;
                    Require(part[start]==k,"键盘分段顺序不匹配。");
                    output[k]=Slice(part,start+1,stride-1);
                }
            }
        }
        int Slot(){return Get(1,0x93,1)[0];}
        internal static string VersionCode(int n)
        {return n/100+"."+(n%100)/10+"."+n%10;}
        internal void ReadVersion(DeviceSettings s)
        {
            var bytes=Get(1,0x87,28);
            s.Firmware=VersionCode(Word(bytes,0));
            s.Hardware=VersionCode(Word(bytes,2));
            // Only the 16 build-date digits are used. The trailing device
            // identifier never enters settings, backups or network requests.
            if(bytes.Skip(4).Take(16).All(v=>v<=9))
                s.ReleaseDate=new string(bytes.Skip(4).Take(16).Select(v=>(char)('0'+v)).ToArray());
        }
        protected override int CheckedSlot(){return Slot();}
        protected override void ChooseSlot(int n)
        {
            // The number is the stored theme, not a keyboard mapping layer.
            Wire.Send(Report(1,0x94,new byte[]{(byte)n}));
            Wire.Pause(240);
        }
        internal override DeviceSettings Read()
        {
            Require(Word(Get(1,0x92,2),0)==257,"不支持此键盘协议版本。");
            var meta=Get(2,0x80,2);
            Require(meta[0]==4&&meta[1]==Count,"此键盘布局与 68 键版本不同。");
            int slot=Slot();
            Range(slot,0,3,"板载配置");
            var identified=Wire as IProfiledWire;
            var model=identified==null?DeviceModel.GL:identified.Profile;
            Require(model!=null&&model.Kind==Peripheral.MelGeek,"无法确认 68 键键盘型号。");
            var s=new DeviceSettings(Peripheral.MelGeek,model.Id,slot){Path=Wire.Path};
            ReadVersion(s);
            s.SlotNames=new string[4];
            for(int i=0;i<s.SlotNames.Length;i++)s.SlotNames[i]=ReadName(i);
            s.SlotName=BoardNames.Title(s,slot);
            int layer=Get(2,0x81,1)[0];
            Range(layer,0,3,"按键层");s["layer"]=layer;
            ReadLayers(s);
            ReadTable(0x97,11,travel);
            s.SwitchTypes=travel.Select(v=>(int)v[0]).ToArray();
            var supported=Exchange(10,0xa3,false);
            Require(supported.Length>=3&&supported[1]==supported.Length-2&&supported.Skip(2).All(v=>v!=0)
                &&supported.Skip(2).Distinct().Count()==supported[1],"此键盘的可选轴体信息不完整。");
            s.SupportedSwitches=supported.Skip(2).Select(v=>(int)v).ToArray();
            ReadTable(0x83,6,rapid);
            ReadTable(0x9a,3,dead);
            for(int i=0;i<Count;i+=11)
            {
                int end=Math.Min(i+10,Count-1);
                var part=Get(10,0x81,1+5*(end-i+1),(byte)i,(byte)end);
                Require(part[0]==end-i+1,"按键行程数据不完整。");
                for(int j=i;j<=end;j++)
                {
                    int off=1+(j-i)*5;
                    Require(part[off]==j,"按键编号不一致。");
                    s["ap"+j]=Word(part,off+1);
                    s["release"+j]=Word(part,off+3);
                    s["max"+j]=Word(travel[j],1);
                    s["down"+j]=rapid[j][0];s["up"+j]=rapid[j][1];
                    s["rt"+j]=rapid[j][2]&1;s["cont"+j]=(rapid[j][2]>>1)&1;
                    s["extreme"+j]=(rapid[j][2]>>2)&1;
                    s["adaptive"+j]=rapid[j][3];s["preference"+j]=rapid[j][4];
                    s["dead"+j]=dead[j][1];
                }
            }
            s["nkro"]=Get(10,0x9e,1)[0];
            s["report"]=Get(10,0x94,1)[0];
            s["autoCal"]=Get(10,0xa1,1)[0];
            s["split"]=Get(10,0xa6,1)[0];
            var led=Get(6,0x80,2);
            Require(led[0]==11&&led[1]==Count,"键盘灯效版本不匹配。");
            s["mode"]=Get(6,0x81,1)[0];
            Range(s["mode"],0,lights.Length-1,"当前灯效");
            for(int m=0;m<lights.Length;m++)
            {
                var raw=lights[m]=Get(6,0x86,12,(byte)m);
                Require((raw[0]&31)==m,"键盘灯效序号不匹配。");
                s["light"+m]=(Word(raw,1)>>6)&63;
                s["speed"+m]=(Word(raw,3)>>2)&63;
                if(m==3||m==7)s["random"+m]=(raw[1]>>3)&1;
                if(m==5||m==6)
                {
                    s["random"+m]=(raw[1]>>4)&1;
                    s["rising"+m]=(raw[1]>>5)&1;
                }
            }
            ReadColors(s);
            ReadPairs(s);
            ReadPrograms(s);
            Require(Slot()==slot&&Get(2,0x81,1)[0]==layer,"读取时切换了板载配置，请重新读取。");
            return s;
        }
        internal static bool Standard(int code)
        {return (code>=4&&code<=82)||(code>=224&&code<=231);}
        internal static int Release(int ap){return Math.Max(0,ap-10);}
        internal override void Validate(DeviceSettings a,DeviceSettings b)
        {
            Require(a.Compatible(b)&&a["layer"]==b["layer"],"板载层已变化，请重新读取。");
            for(int i=0;i<Count;i++)
            {
                Require(a["max"+i]==b["max"+i],"轴体行程已改变。");
                if(Changed(a,b,"ap"+i,"release"+i))
                {
                    Range(b["ap"+i],10,Math.Min(330,a["max"+i]),"触发行程");
                    Require(b["ap"+i]%10==0,"触发行程请按 0.1 毫米调节。");
                    Require(b["release"+i]==Release(b["ap"+i]),"抬起行程不匹配。");
                }
                if(Changed(a,b,"rt"+i,"up"+i,"down"+i,"cont"+i,"adaptive"+i,"preference"+i,"extreme"+i))
                {
                    Range(b["rt"+i],0,1,"快速触发");Range(b["cont"+i],0,1,"连续触发");
                    Range(b["down"+i],1,240,"按下灵敏度");Range(b["up"+i],1,240,"抬起灵敏度");
                    Range(b["adaptive"+i],0,1,"RT 模式");Range(b["preference"+i],0,2,"RT 偏好");
                    Range(b["extreme"+i],0,1,"极致模式");
                }
                if(Changed(a,b,"dead"+i))Range(b["dead"+i],0,10,"死区");
            }
            if(Changed(a,b,"mode"))Range(b["mode"],0,10,"灯效");
            for(int m=0;m<lights.Length;m++)
            {
                if(Changed(a,b,"light"+m))Range(b["light"+m],0,60,"亮度");
                if(Changed(a,b,"speed"+m))Range(b["speed"+m],1,12,"速度");
                if(b.Has("random"+m))Range(b["random"+m],0,1,"随机灯色");
                if(b.Has("rising"+m))Range(b["rising"+m],0,1,"灯效方向");
            }
            ValidateColors(a,b);
            KeyPair.Validate(a,b);
            ValidatePrograms(a,b);ValidateLayers(a,b);
            if(Changed(a,b,"nkro"))Range(b["nkro"],0,1,"全键无冲");
            if(Changed(a,b,"autoCal"))Range(b["autoCal"],0,1,"自动校准");
            if(Changed(a,b,"split"))Range(b["split"],0,1,"独立灵敏度");
            Require(!Changed(a,b,"report"),"设备的上报状态已变化，请重新读取。");
        }
        protected override void Write(DeviceSettings a,DeviceSettings b)
        {
            Require(Slot()==a.Slot&&Get(2,0x81,1)[0]==a["layer"],"键盘配置已切换。");
            Require(a["report"]==0&&ReportMode()==0&&CalibrationState()!=1,"行程监测或校准占用中，请先退出。");
            if(Changed(a,b,"autoCal"))Set(10,0xa0,(byte)b["autoCal"]);
            if(Changed(a,b,"split"))Set(10,0xa5,(byte)b["split"]);
            var changed=Enumerable.Range(0,Count).Where(i=>Changed(a,b,"ap"+i,"release"+i)).ToArray();
            for(int start=0;start<changed.Length;start+=11)
            {
                var body=new List<byte>{0};
                foreach(int i in changed.Skip(start).Take(11))
                {
                    int ap=b["ap"+i];
                    int off=b["release"+i];
                    body[0]++;body.AddRange(new byte[]{(byte)i,(byte)ap,(byte)(ap>>8),(byte)off,(byte)(off>>8)});
                }
                Set(10,0x80,body.ToArray());
            }
            var rt=Enumerable.Range(0,Count).Where(i=>Changed(a,b,"rt"+i,"up"+i,"down"+i,"cont"+i,"adaptive"+i,"preference"+i,"extreme"+i));
            foreach(var group in rt.GroupBy(i=>new{D=b["down"+i],U=b["up"+i],M=(byte)b["adaptive"+i],S=(byte)b["preference"+i]}))
            {
                int[] indexes=group.ToArray();
                for(int start=0;start<indexes.Length;start+=25)
                {
                    var body=new List<byte>{0,(byte)group.Key.D,(byte)group.Key.U,group.Key.M,group.Key.S};
                    foreach(int i in indexes.Skip(start).Take(25))
                    {
                        int flags=(rapid[i][2]&~7)|b["rt"+i]|(b["cont"+i]<<1)|(b["extreme"+i]<<2);
                        body[0]++;body.Add((byte)i);body.Add((byte)flags);
                    }
                    Set(10,0x82,body.ToArray());
                }
            }
            changed=Enumerable.Range(0,Count).Where(i=>Changed(a,b,"dead"+i)).ToArray();
            for(int start=0;start<changed.Length;start+=18)
            {
                var body=new List<byte>{0};
                foreach(int i in changed.Skip(start).Take(18))
                {
                    body[0]++;body.Add((byte)i);body.Add(dead[i][0]);body.Add((byte)b["dead"+i]);
                }
                Set(10,0x99,body.ToArray());
            }
            WritePrograms(a,b,false);
            WriteLayers(a,b);
            WritePrograms(a,b,true);
            if(Changed(a,b,"nkro"))Set(10,0x9d,(byte)b["nkro"]);
            for(int m=0;m<lights.Length;m++)
            {
                if(!Changed(a,b,"light"+m,"speed"+m)&&
                    !(b.Has("random"+m)&&Changed(a,b,"random"+m))&&!(b.Has("rising"+m)&&Changed(a,b,"rising"+m)))continue;
                SetLight(m,b);
            }
            WriteColors(a,b);
            WritePairs(a,b);
            if(Changed(a,b,"mode"))Set(6,0x82,(byte)b["mode"]);
        }
        void SetLight(int m,DeviceSettings b)
        {
            int level=b["light"+m],speed=b["speed"+m];
            for(int attempt=0;attempt<2;attempt++)
            {
                int value=level+attempt;
                var raw=(byte[])lights[m].Clone();
                raw[1]=(byte)((raw[1]&63)|(value<<6));
                raw[2]=(byte)((raw[2]&240)|(value>>2));
                raw[3]=(byte)((raw[3]&3)|(speed<<2));
                if(m==3||m==7)raw[1]=(byte)((raw[1]&~8)|(b["random"+m]<<3));
                if(m==5||m==6)raw[1]=(byte)((raw[1]&~48)|(b["random"+m]<<4)|(b["rising"+m]<<5));
                Set(6,0x87,raw);
                Wire.Pause(55);
                var check=Get(6,0x86,12,(byte)m);
                int actual=(Word(check,1)>>6)&63;
                if(actual==level)return;
                // Some GL firmware revisions quantize one level lower on the way
                // to PWM. Only compensate that particular observed discrepancy.
                if(actual!=level-1||level>=60)break;
            }
            throw new IOException("键盘未能精确保存该亮度。");
        }
    }
}
