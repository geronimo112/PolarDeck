using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;

namespace NT1Desk
{
    // ATK stores a short chord per button and twelve longer macros by slot.
    // Presets contain typed actions only. No address or wire bytes come from a file.
    internal sealed class MouseScript
    {
        internal const int Count=12,Limit=70;
        internal const string Unknown="reserved";
        internal readonly bool Chord;
        internal readonly int Slot;
        internal readonly List<Stroke> Steps=new List<Stroke>();
        internal string Id{get{return (Chord?"S":"M")+Slot.ToString(CultureInfo.InvariantCulture);}}
        internal int Address{get{return Chord?256+32*Slot:768+384*Slot;}}
        internal int Offset{get{return Chord?0:31;}}
        internal int Length{get{return Chord?3:5;}}
        internal int Capacity{get{return Chord?6:Limit;}}
        internal MouseScript(bool chord,int slot)
        {
            Require(slot>=0&&slot<(chord?6:Count),"鼠标动作编号超出范围。");
            Chord=chord;Slot=slot;
        }
        internal static MouseScript Empty(string id)
        {
            int n;
            if(id.Length<2||id.Length>3||(id[0]!='M'&&id[0]!='S')||
                !int.TryParse(id.Substring(1),NumberStyles.None,CultureInfo.InvariantCulture,out n))
                throw new InvalidDataException("鼠标动作编号不正确。");
            var script=new MouseScript(id[0]=='S',n);
            Require(script.Id==id,"鼠标动作编号不匹配。");return script;
        }
        static void Require(bool value,string why){if(!value)throw new InvalidDataException(why);}
        internal static readonly int[] MouseCodes={0x030000,0x130000,0x230000,0x430000,0x330000};
        internal static readonly int[] WheelCodes={0x930001,0xa300ff};
        internal static readonly Dictionary<int,string> ExtraMedia=new Dictionary<int,string>{{0x6f,"屏幕亮度 +"},{0x70,"屏幕亮度 −"}};
        internal static bool IsMedia(int key)
        {return Made68.Tag(key)==2&&(Made68.MediaKeys.ContainsKey(key&65535)||ExtraMedia.ContainsKey(key&65535));}
        internal static bool CanUse(int key,bool chord)
        {
            return Made68.KeyboardUsage(key)&&key!=102||IsMedia(key)||!chord&&(MouseCodes.Contains(key)||WheelCodes.Contains(key));
        }
        internal static MouseScript Shortcut(int slot,int key,params int[] modifiers)
        {
            Require(modifiers.Length<=2&&modifiers.Distinct().Count()==modifiers.Length&&modifiers.All(i=>i>=224&&i<=231),
                "组合键最多支持两个不同的修饰键。");
            var item=new MouseScript(true,slot);
            foreach(int action in new[]{1,2})
            foreach(int usage in modifiers.Concat(new[]{key}))item.Steps.Add(new Stroke(usage,action));
            item.Validate();return item;
        }
        internal int Events{get{return Steps.Sum(t=>WheelCodes.Contains(t.Key)?2:1);}}
        internal void Validate()
        {
            Require(Steps.Count>=1&&Events<=Capacity,Chord?"组合键最多支持 3 个按键。":"每个宏最多支持 70 个动作。滚轮动作占两个位置。");
            var held=new HashSet<int>();
            foreach(var t in Steps)
            {
                Require(CanUse(t.Key,Chord),"包含无法识别的输出键。");
                Require(Chord?t.Delay==0:t.Delay>=0&&t.Delay<=65535,"请检查动作延迟。");
                if(WheelCodes.Contains(t.Key))
                {
                    Require(t.State==3,"请检查滚轮方向。");continue;
                }
                Require(t.State==1?held.Add(t.Key):t.State==2&&held.Remove(t.Key),"请检查重复按下或多余的松开动作。");
            }
            Require(held.Count==0,"请补全每个按键的松开动作。");
            if(Chord)
            {
                int n=Steps.Count/2;
                Require(Steps.Take(n).All(t=>t.State==1)&&Steps.Skip(n).All(t=>t.State==2)&&
                    Steps.Take(n-1).All(t=>t.Key>=224&&t.Key<=231),"请选择修饰键和一个输出键。");
            }
        }
        internal string Text()
        {
            return String.Join(";",Steps.Select(t=>String.Format(CultureInfo.InvariantCulture,"{0},{1},{2}",t.Key,t.State,t.Delay)));
        }
        internal static MouseScript Parse(string id,string text)
        {
            var script=Empty(id);
            foreach(string part in text.Split(';'))
            {
                var fields=part.Split(',');int k,state,delay;
                if(fields.Length!=3||!int.TryParse(fields[0],out k)||!int.TryParse(fields[1],out state)||!int.TryParse(fields[2],out delay))
                    throw new InvalidDataException("鼠标动作记录不完整。");
                script.Steps.Add(new Stroke(k,state,delay));
            }
            script.Validate();Require(script.Text()==text,"鼠标动作记录的格式不正确。");
            return script;
        }
        static int DecodeKey(int kind,int value)
        {
            if(kind==0)
            {
                for(int i=0;i<8;i++)if(1<<i==value)return 224+i;
            }
            if(kind==1&&value<224&&Made68.KeyboardUsage(value))return value;
            if(kind==2)return Made68.Usage(2,value);
            if(kind==4)
                for(int i=0;i<MouseCodes.Length;i++)if(1<<i==value)return MouseCodes[i];
            throw new InvalidDataException("此按键使用了设备专用的动作。");
        }
        internal void Decode(byte[] payload)
        {
            Require(payload.Length>1&&payload[0]>0&&payload[0]<=Capacity&&payload.Length==2+Length*payload[0]&&
                Duckbill.Check(payload,0,payload.Length)==0,"按键动作数据校验失败。");
            Steps.Clear();
            for(int p=1;p<payload.Length-1;p+=Length)
            {
                int mode=payload[p],value=payload[p+1]+payload[p+2]*256;
                int delay=Chord?0:payload[p+3]*256+payload[p+4];
                if(!Chord&&mode==6)
                {
                    Require((value==1||value==255)&&p+10<payload.Length&&payload[p+5]==6&&payload[p+6]==0&&
                        payload[p+7]==0&&payload[p+8]==payload[p+3]&&payload[p+9]==payload[p+4],"滚轮动作不完整。");
                    Steps.Add(new Stroke(WheelCodes[value==1?0:1],3,delay));p+=5;continue;
                }
                Require((mode&0xf8)==128||(mode&0xf8)==64,"无法识别的按键动作。");
                Steps.Add(new Stroke(DecodeKey(mode&7,value),mode>=128?1:2,delay));
            }
            Validate();
        }
        internal byte[] Encode()
        {
            Validate();
            var body=new List<byte>{(byte)Events};
            foreach(var step in Steps)
            {
                int code=step.Key;
                if(WheelCodes.Contains(code))
                {
                    foreach(int amount in new[]{code==WheelCodes[0]?1:255,0})
                        body.AddRange(new byte[]{6,(byte)amount,0,(byte)(step.Delay>>8),(byte)step.Delay});
                    continue;
                }
                int kind=1,value=code;
                if(code>=224&&code<=231){kind=0;value=1<<(code-224);}
                else if(IsMedia(code)){kind=2;value=code&65535;}
                else if(MouseCodes.Contains(code)){kind=4;value=1<<Array.IndexOf(MouseCodes,code);}
                body.AddRange(new byte[]{(byte)((step.State==1?128:64)|kind),(byte)value,(byte)(value>>8)});
                if(!Chord)body.AddRange(new byte[]{(byte)(step.Delay>>8),(byte)step.Delay});
            }
            body.Add(Duckbill.Check(body.ToArray(),0,body.Count));
            return body.ToArray();
        }
        internal static byte[] Prefix()
        {
            var prefix=Enumerable.Repeat((byte)255,31).ToArray();prefix[0]=8;
            for(int i=1;i<=8;i++)prefix[i]=2;
            return prefix;
        }
    }
}
