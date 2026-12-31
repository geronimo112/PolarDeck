using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    internal sealed class SleepingMouse : IOException
    {
        internal SleepingMouse():base("接收器已连接，请移动鼠标唤醒后再读取。"){}
    }

    internal sealed partial class Duckbill : DeviceSession
    {
        internal static readonly int[] Rates={125,250,500,1000,2000,4000,8000};
        static readonly int[] Codes={8,4,2,1,16,32,64};
        internal static readonly int[] SleepValues={3,6,12,18,30,120,150,180};
        internal static readonly string[] Actions={"停用","左键","右键","中键","后退","前进","循环 DPI","提高 DPI","降低 DPI","向上滚动","向下滚动","向左滚动","向右滚动",
            "切换回报率","板载配置 1","板载配置 2","板载配置 3","板载配置 4","循环板载配置"};
        static readonly int[] Bindings={0x0001,0x0101,0x0201,0x0401,0x0801,0x1001,0x0102,0x0202,0x0302,0x010b,0x020b,0x0103,0x0203,
            0x0007,0xa109,0xa209,0xa309,0xa409,0xff09};
        internal static readonly string[] Options={"debounce","sync","sleep","snap","ripple","moveDark","peakTimer","peakDuration","power"};
        readonly Dictionary<int,byte[]> blocks=new Dictionary<int,byte[]>();
        internal Duckbill(IDeviceWire wire):base(wire){}
        bool Wired{get{return Wire!=null&&DeviceWire.DirectMouse(Wire.Path);}}
        internal static byte Check(byte[] bytes,int offset,int size)
        {
            int sum=0x55;
            for(int i=offset;i<offset+size;i++)sum-=bytes[i];
            return unchecked((byte)sum);
        }
        internal static byte[] Report(int command,int address,int size,byte[] src)
        {
            Require(size>=0&&size<=10&&address>=0&&address<=65535,"鼠标报文超出范围。");
            var request=new byte[17];
            request[0]=8;request[1]=(byte)command;
            request[3]=(byte)(address>>8);request[4]=(byte)address;request[5]=(byte)size;
            if(src!=null){Require(size==src.Length,"鼠标设置长度错误。");src.CopyTo(request,6);}
            request[16]=Check(request,0,16);
            return request;
        }
        byte[] Query(int cmd,int address=0,int size=0,byte[] values=null)
        {
            var message=Report(cmd,address,size,values);
            for(int i=0;i<(values==null?3:1);i++)
            {
                // HID completion already serializes consecutive reads. A delay
                // belongs before writes and retries, not every successful read.
                if(values!=null||i!=0)Wire.Pause(14);
                Wire.Send(message);
                var reply=Wire.Wait(p=>p.Length==17&&p[0]==8&&p[1]==cmd&&
                    p[3]==message[3]&&p[4]==message[4],values==null?390:850);
                if(reply==null)continue;
                Require(reply[2]==0&&reply[5]<=10&&Check(reply,0,17)==0,"ATK 设备响应无效。");
                if(values!=null&&cmd==7)Require(message.SequenceEqual(reply),"鼠标没有确认写入。");
                if(size>0)Require(size==reply[5],"鼠标返回的数据长度不匹配。");
                return reply.Skip(6).Take(reply[5]).ToArray();
            }
            throw new IOException("鼠标未回应，请移动鼠标后重新读取。");
        }
        internal bool Online()
        {
            if(Wired)return true;
            var answer=Query(3);
            Require(answer.Length>=1&&answer[0]<=1,"接收器状态不可用。");
            return answer[0]==1;
        }
        internal static string VersionString(byte[] data)
        {
            Require(data.Length>=2,"读取到的版本不完整。");
            return data[0].ToString("X")+"."+data[1].ToString("X2");
        }
        internal string ReceiverVersion(){Require(!Wired,"当前使用 USB 有线连接。");return VersionString(Query(29));}
        internal string MouseVersion(){Identify();return VersionString(Query(18));}
        internal DeviceModel Profile{get;private set;}
        internal override void Expect(DeviceSettings state)
        {
            base.Expect(state);
            Require(state.Profile!=null&&state.Profile.Kind==Peripheral.Atk&&(Profile==null||Profile==state.Profile),
                "鼠标型号已改变，请重新读取。");
            // Bind the following CID/MID query to the original device before reading any blocks.
            Profile=state.Profile;
        }
        internal void Identify()
        {
            if(!Online())throw new SleepingMouse();
            var id=Query(16);
            var matched=id.Length>=2?DeviceModel.Pair(id[0],id[1]):null;
            var usb=DeviceModel.Wired(Wire.Path);
            Require(matched!=null&&(Profile==null||Profile==matched)&&(usb==null||usb==matched),
                "无法确认鼠标型号，已停止调节。");
            Profile=matched;
        }
        int Slot()
        {
            var result=Query(14);
            Require(result.Length>=1&&result[0]<4,"无法识别当前鼠标配置。");
            return result[0];
        }
        protected override int CheckedSlot(){Identify();return Slot();}
        protected override void ChooseSlot(int n)
        {
            Wire.Send(Report(15,0,1,new[]{(byte)n}));
            Wire.Pause(290);
        }
        byte[] Block(int address,int count,int stride)
        {
            byte[] data=Query(8,address,count);
            for(int i=0;i<count;i+=stride)
                Require(Check(data,i,stride)==0,"鼠标配置校验失败，位置 "+(address+i).ToString("X2")+"。");
            blocks[address]=data;
            return data;
        }
        internal static int Decode(int low,int mode)
        {
            int count=low+((mode>>2)&3)*256;
            int dpi=(mode&2)!=0?10050+50*count:10*(count+1);
            return (mode&1)!=0?dpi*2:dpi;
        }
        internal static int Step(int dpi){return dpi<10000?10:dpi<30000?50:100;}
        internal static int Encode(int dpi)
        {
            Range(dpi,10,42000,"DPI");
            Require(dpi%Step(dpi)==0,"请使用传感器支持的 DPI 步长。");
            int flags=0;
            if(dpi>30000){dpi/=2;flags=1;}
            int count=dpi/10-1;
            if(dpi>10000){count=(dpi-10050)/50;flags|=2;}
            return (count&255)|((flags|((count>>8)<<2))<<8);
        }
        static int Colour(byte[] data,int i){return (data[i]<<16)+(data[i+1]<<8)+data[i+2];}
        internal MouseStatus Status()
        {
            Identify();
            var s=new MouseStatus{Slot=Slot(),Battery=-1,Profile=Profile};
            var battery=Query(4);
            if(battery.Length>=2&&battery[0]<=100){s.Battery=battery[0];s.Charging=battery[1]!=0;}
            var system=Block(0,10,2);
            int rate=Array.IndexOf(Codes,(int)system[0]);
            Require(rate>=0&&system[2]>0&&system[2]<=6&&system[4]<system[2],"鼠标当前档位不可用。");
            s.Rate=Rates[rate];s.Count=system[2];s.Stage=system[4];
            return s;
        }
        internal override DeviceSettings Read()
        {
            blocks.Clear();
            var status=Status();
            var s=new DeviceSettings(Peripheral.Atk,Profile.Id,status.Slot){Path=Wire.Path,Battery=status.Battery,Charging=status.Charging};
            s.SlotNames=BoardNames.ReadMouseLabels(Profile);s.SlotName=BoardNames.Title(s,s.Slot);
            var version=Query(18);
            if(version.Length>=2)s.Firmware=VersionString(version);
            if(!Wired)s.Hardware=ReceiverVersion();
            s["rate"]=status.Rate;s["count"]=status.Count;s["stage"]=status.Stage;
            s["bhop"]=blocks[0][6]*10;
            s["far"]=Wired?-1:ReadMode(23,1);
            s["receiverLed"]=Wired?-1:ReadMode(21,3);
            s["lod"]=Block(10,2,2)[0];
            for(int i=0;i<6;i+=2)
            {
                var dpi=Block(12+4*i,8,4);
                var colors=Profile.DpiLight?Block(44+4*i,8,4):null;
                var buttons=Block(96+4*i,i==4&&!Profile.BottomButton?4:8,4);
                for(int j=0;j<2;j++)
                {
                    int k=i+j,o=4*j;
                    s["x"+k]=Decode(dpi[o],dpi[o+2]&15);
                    s["y"+k]=Decode(dpi[o+1],dpi[o+2]>>4);
                    s["rgb"+k]=colors==null?0:Colour(colors,o);
                    if(k==5&&!Profile.BottomButton){ReadButton(s,k,0);continue;}
                    int raw=buttons[o]+256*buttons[o+1]+65536*buttons[o+2];
                    ReadButton(s,k,raw);
                }
            }
            var led=Profile.DpiLight?Block(76,8,2):new byte[8];
            s["effect"]=led[0];s["brightness"]=led[2];s["speed"]=led[4];s["led"]=led[6];
            var ops=Block(169,10,2).Concat(Block(179,10,2)).ToArray();
            for(int i=0;i<Options.Length;i++)s[Options[i]]=ops[2*i];
            var rotation=Block(189,4,2);
            s["angle"]=unchecked((sbyte)rotation[0]);s["rotate"]=rotation[2];
            ReadScripts(s);
            Identify();
            Require(Slot()==s.Slot,"读取时切换了鼠标配置，请重新读取。");
            return s;
        }
        internal override void Validate(DeviceSettings a,DeviceSettings b)
        {
            Require(a.Compatible(b)&&a.Profile!=null&&a.Profile.Kind==Peripheral.Atk,"鼠标配置已改变。");
            if(!a.Profile.DpiLight)
                Require(!Changed(a,b,"led","brightness","effect","speed","moveDark")&&
                    !Enumerable.Range(0,6).Any(i=>Changed(a,b,"rgb"+i)),"此型号没有 DPI 灯。");
            if(!a.Profile.BottomButton)
                Require(!Changed(a,b,"button5","arg5","repeat5")&&!b.Programs.ContainsKey("S5"),"此型号没有底部按键。");
            Range(b["count"],1,6,"DPI 档位数");Range(b["stage"],0,b["count"]-1,"当前档位");
            Require(Rates.Contains(b["rate"]),"不支持该回报率。");
            for(int i=0;i<6;i++)
            {
                if(i<b["count"]||Changed(a,b,"x"+i,"y"+i)){Encode(b["x"+i]);Encode(b["y"+i]);}
                Range(b["rgb"+i],0,0xffffff,"指示灯颜色");
            }
            CheckButtons(a,b);
            if(Changed(a,b,"lod"))Range(b["lod"],1,11,"抬升高度");
            if(Changed(a,b,"debounce"))Require(new[]{0,1,2,4,8,15,20}.Contains(b["debounce"]),"不支持该消抖时间。");
            if(Changed(a,b,"sleep"))Require(SleepValues.Contains(b["sleep"]),"不支持此休眠时间。");
            if(Changed(a,b,"angle"))Range(b["angle"],-30,30,"传感器角度");
            if(Changed(a,b,"power"))Range(b["power"],0,2,"性能模式");
            foreach(string flag in new[]{"sync","snap","ripple","moveDark","peakTimer","led","rotate"})
                if(Changed(a,b,flag))Range(b[flag],0,1,"开关");
            if(Changed(a,b,"peakDuration"))Range(b["peakDuration"],3,180,"传感器休眠时间");
            if(Changed(a,b,"bhop"))Require(b["bhop"]==0||b["bhop"]>=100&&b["bhop"]<=1000&&b["bhop"]%10==0,"滚轮确认时间应为 100 至 1000 ms。");
            if(a.WiredMouse||Wired)Require(!Changed(a,b,"receiverLed","far"),"请在无线连接时调节接收器。");
            if(Changed(a,b,"receiverLed"))Range(b["receiverLed"],0,3,"接收器指示灯");
            if(Changed(a,b,"far"))Range(b["far"],0,1,"远距离模式");
            if(Changed(a,b,"brightness"))Require(new[]{16,128,255}.Contains(b["brightness"]),"不支持该亮度。");
            if(Changed(a,b,"speed"))Require(new[]{1,3,5}.Contains(b["speed"]),"不支持该速度。");
            if(Changed(a,b,"effect"))Range(b["effect"],0,2,"灯效模式");
        }
        static void SetPair(byte[] dest,int off,int value)
        {dest[off]=unchecked((byte)value);dest[off+1]=Check(dest,off,1);}
        byte[] Copy(int addr){return (byte[])blocks[addr].Clone();}
        int ReadMode(int cmd,int max)
        {
            var value=Query(cmd);
            Require(value.Length==10&&value[0]<=max,"接收器模式不可用。");
            return value[0];
        }
        void WriteMode(int cmd,int max,string key,DeviceSettings a,DeviceSettings b)
        {
            if(!Changed(a,b,key))return;
            Require(!Wired,"有线连接不发送接收器设置。");
            Require(CheckedSlot()==a.Slot&&ReadMode(cmd+1,max)==a[key],"接收器设置已在别处更改。");
            var payload=new byte[10];payload[0]=(byte)b[key];
            // The receiver may include other status bytes in its acknowledgement.
            // Only the dedicated GET operation can confirm the setting itself.
            Query(cmd,0,10,payload);
            Wire.Pause(30);
            Require(ReadMode(cmd+1,max)==b[key],"未能确认接收器设置。");
        }
        void Store(int slot,int address,byte[] values)
        {
            int len=values.Length;
            var original=blocks.LastOrDefault(p=>p.Key<=address&&address+len<=p.Key+p.Value.Length);
            Require(original.Value!=null,"鼠标写入范围不正确。");
            var before=original.Value.Skip(address-original.Key).Take(len).ToArray();
            // Journal individual blocks too. A receiver can change its paired mouse
            // in the middle of a preset, including during rollback.
            PutPart(slot,address,before,values);
        }
        protected override void Write(DeviceSettings a,DeviceSettings b)
        {
            journal.Clear();
            Identify();
            Require(Profile==a.Profile&&Slot()==a.Slot,"当前鼠标或板载配置已切换。");
            WriteButtons(a,b);
            for(int i=0;i<6;i+=2)
            {
                var dpi=Copy(12+4*i);
                var rgb=Profile.DpiLight?Copy(44+4*i):null;
                for(int j=0;j<2;j++)
                {
                    int k=i+j,o=j*4;
                    if(Changed(a,b,"x"+k,"y"+k))
                    {
                        int x=Encode(b["x"+k]),y=Encode(b["y"+k]);
                        dpi[o]=(byte)x;dpi[o+1]=(byte)y;
                        dpi[o+2]=(byte)((x>>8)|((y>>8)<<4));dpi[o+3]=Check(dpi,o,3);
                    }
                    if(rgb!=null&&Changed(a,b,"rgb"+k))
                    {
                        int color=b["rgb"+k];
                        rgb[o]=(byte)(color>>16);rgb[o+1]=(byte)(color>>8);rgb[o+2]=(byte)color;
                        rgb[o+3]=Check(rgb,o,3);
                    }
                }
                Store(a.Slot,12+4*i,dpi);if(rgb!=null)Store(a.Slot,44+4*i,rgb);
            }
            if(Profile.DpiLight)
            {
                var leds=Copy(76);
                SetPair(leds,0,b["effect"]);SetPair(leds,2,b["brightness"]);SetPair(leds,4,b["speed"]);SetPair(leds,6,b["led"]);
                Store(a.Slot,76,leds);
            }
            var pair=new byte[2];SetPair(pair,0,b["lod"]);Store(a.Slot,10,pair);
            for(int i=0;i<Options.Length;i++)
            {
                if(i>=6||!Changed(a,b,Options[i]))continue;
                SetPair(pair,0,b[Options[i]]);Store(a.Slot,169+2*i,pair);
            }
            var performance=blocks[179].Skip(2).Take(6).ToArray();
            for(int i=0;i<3;i++)SetPair(performance,2*i,b[Options[i+6]]);
            Store(a.Slot,181,performance);
            var turn=Copy(189);
            SetPair(turn,0,b["angle"]);SetPair(turn,2,b["rotate"]);Store(a.Slot,189,turn);
            var system=Copy(0);SetPair(system,0,Codes[Array.IndexOf(Rates,b["rate"])]);
            SetPair(system,2,b["count"]);SetPair(system,4,b["stage"]);
            SetPair(system,6,b["bhop"]/10);
            Store(a.Slot,0,system);
            WriteMode(20,3,"receiverLed",a,b);
            WriteMode(22,1,"far",a,b);
        }
    }
}
