using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    internal sealed partial class Duckbill
    {
        internal const int Shortcut=19,Fire=20,Macro=21;
        internal static readonly int[] DefaultActions={1,2,3,4,5,6};
        internal static readonly string[] RepeatOptions={"指定次数","按住重复","再次按下停止","任意键停止"};
        internal static readonly int[] RepeatCodes={1,254,253,255};
        sealed class Part
        {
            internal int Address,Slot;
            internal byte[] Old,Next;
        }
        // Used only by the transaction in flight, never serialized or replayed on startup.
        readonly List<Part> journal=new List<Part>();
        readonly Dictionary<string,byte[]> images=new Dictionary<string,byte[]>();
        static void ReadButton(DeviceSettings s,int i,int raw)
        {
            int code=Array.IndexOf(Bindings,raw);
            if(raw==0)code=0;
            if(raw==5)code=Shortcut;
            if((raw&255)==4)code=Fire;
            if((raw&255)==6)code=Macro;
            s["button"+i]=code<0?-raw-2:code;
            s["arg"+i]=code==Fire||code==Macro?(raw>>8)&255:0;
            s["repeat"+i]=code==Fire||code==Macro?raw>>16:0;
        }
        internal static void CompleteLegacy(DeviceSettings s,DeviceSettings basis)
        {
            for(int i=0;i<6;i++)
            {
                string name="button"+i;
                Require(s.Has(name)&&s[name]>=-1&&s[name]<=12,"旧版鼠标预设包含未识别的按键。");
                if(s[name]<0||basis[name]<0||basis[name]>=Shortcut||i<2)s[name]=basis[name];
                s["arg"+i]=basis["arg"+i];s["repeat"+i]=basis["repeat"+i];
            }
        }
        internal static bool CanRemap(DeviceSettings s,int i)
        {
            if(i<0||i>=6||i==5&&(s.Profile==null||!s.Profile.BottomButton))return false;
            int code=s["button"+i],arg=s["arg"+i],count=s["repeat"+i];
            if(code==Shortcut)return s.Programs.ContainsKey("S"+i)&&s.Programs["S"+i]!=MouseScript.Unknown;
            if(code==Fire)return arg>=3&&arg<=255&&count>=0&&count<=3;
            if(code==Macro)return arg>=0&&arg<MouseScript.Count&&count>0&&count<=255;
            return code>=0&&code<Bindings.Length;
        }
        internal static void Assign(DeviceSettings s,int i,int action,int arg=0,int count=0,MouseScript chord=null)
        {
            Range(i,0,s.Profile!=null&&s.Profile.BottomButton?5:4,"鼠标按键");
            s["button"+i]=action;s["arg"+i]=arg;s["repeat"+i]=count;
            s.Programs.Remove("S"+i);
            if(action==Shortcut)
            {
                Require(chord!=null&&chord.Chord&&chord.Slot==i,"请重新选择快捷键。");
                chord.Validate();s.Programs.Add(chord.Id,chord.Text());
            }
        }
        static int ButtonCode(DeviceSettings s,int i)
        {
            int code=s["button"+i];
            if(code==Shortcut)return 5;
            if(code==Fire||code==Macro)return (code==Fire?4:6)|(s["arg"+i]<<8)|(s["repeat"+i]<<16);
            return Bindings[code];
        }
        static bool ScriptChanged(DeviceSettings a,DeviceSettings b,string id)
        {
            string old,next;
            a.Programs.TryGetValue(id,out old);b.Programs.TryGetValue(id,out next);
            return old!=next;
        }
        static bool ButtonChanged(DeviceSettings a,DeviceSettings b,int i)
        {return Changed(a,b,"button"+i,"arg"+i,"repeat"+i);}
        static void CheckButtons(DeviceSettings a,DeviceSettings b)
        {
            bool any=false;
            foreach(string id in a.Programs.Keys.Union(b.Programs.Keys))
            {
                if(!ScriptChanged(a,b,id))continue;
                var script=MouseScript.Empty(id);
                if(a.Programs.ContainsKey(id))Require(a.Programs[id]!=MouseScript.Unknown,"请保留未识别的设备动作。");
                if(b.Programs.ContainsKey(id))
                {
                    MouseScript.Parse(id,b.Programs[id]);
                    if(script.Chord)Require(b["button"+script.Slot]==Shortcut,"快捷键与按键位置不匹配。");
                }
                if(script.Chord)any=true;
            }
            for(int i=0;i<6;i++)
            {
                int code=b["button"+i],value=b["arg"+i],repeat=b["repeat"+i];
                if(code==Macro&&(ButtonChanged(a,b,i)||ScriptChanged(a,b,"M"+value)))
                    Require(b.Programs.ContainsKey("M"+value)&&b.Programs["M"+value]!=MouseScript.Unknown,"请先建立宏，删除时需先解除所有绑定。");
                if(!ButtonChanged(a,b,i)&&!ScriptChanged(a,b,"S"+i))continue;
                any=true;
                Require(CanRemap(a,i)&&CanRemap(b,i),"按键功能不可用或包含无法识别的设置。");
                if(code!=Fire&&code!=Macro)Require(value==0&&repeat==0,"按键功能附加参数无效。");
                Require((code==Shortcut)==b.Programs.ContainsKey("S"+i),"按键和快捷键数据不匹配。");
            }
            if(any)Require(Enumerable.Range(0,6).Any(i=>b["button"+i]==1),"至少保留一个左键。请先将另一颗按键设为左键。");
        }
        byte[] ReadRange(int address,int length)
        {
            var data=new List<byte>(length);
            while(data.Count<length)data.AddRange(Query(8,address+data.Count,Math.Min(10,length-data.Count)));
            return data.ToArray();
        }
        void LoadScript(DeviceSettings s,MouseScript script)
        {
            int offset=script.Address+script.Offset;
            int count=Query(8,offset,1)[0];
            images.Add(script.Id,new[]{(byte)count});
            if(!script.Chord&&(count==0||count==255))return;
            if(count==0||count>script.Capacity){s.Programs.Add(script.Id,MouseScript.Unknown);return;}
            var payload=ReadRange(offset,2+count*script.Length);
            Require(payload[0]==count,"读取期间，鼠标动作数量已改变。");
            images[script.Id]=payload;
            try{script.Decode(payload);s.Programs.Add(script.Id,script.Text());}
            catch(InvalidDataException){s.Programs.Add(script.Id,MouseScript.Unknown);}
        }
        void ReadScripts(DeviceSettings s)
        {
            images.Clear();
            for(int i=0;i<6;i++)if(s["button"+i]==Shortcut)LoadScript(s,new MouseScript(true,i));
            for(int i=0;i<MouseScript.Count;i++)LoadScript(s,new MouseScript(false,i));
            if(s.Programs.Values.Contains(MouseScript.Unknown))s.Notice="存在未识别的动作，已保留原值。";
        }
        void PutPart(int slot,int address,byte[] old,byte[] next)
        {
            Require(old.Length==next.Length&&old.Length<=10&&old.Length>0,"鼠标动作写入长度异常。");
            if(old.SequenceEqual(next))return;
            Require(CheckedSlot()==slot&&Query(8,address,old.Length).SequenceEqual(old),"动作已被其他程序修改，请重新读取。");
            journal.Add(new Part{Slot=slot,Address=address,Old=(byte[])old.Clone(),Next=(byte[])next.Clone()});
            Query(7,address,next.Length,next);
            Wire.Pause(12);
            Require(Query(8,address,next.Length).SequenceEqual(next),"鼠标动作读回不一致。");
        }
        protected override void BeforeRecovery()
        {
            if(journal.Count==0)return;
            Identify();
            // A lost acknowledgement may still mean success. Roll back only
            // blocks whose contents match a write attempted by this session.
            foreach(var p in journal.AsEnumerable().Reverse())
            {
                Require(CheckedSlot()==p.Slot,"鼠标配置已切换。");
                var live=Query(8,p.Address,p.Old.Length);
                if(live.SequenceEqual(p.Old))continue;
                Require(live.SequenceEqual(p.Next),"鼠标动作已被其他程序修改。");
                Query(7,p.Address,p.Old.Length,p.Old);
                Wire.Pause(12);
                Require(Query(8,p.Address,p.Old.Length).SequenceEqual(p.Old),"鼠标动作恢复未确认。");
            }
            journal.Clear();
        }
        void WriteScript(DeviceSettings a,DeviceSettings b,string id)
        {
            var script=MouseScript.Empty(id);
            bool removing=!b.Programs.ContainsKey(id);
            if(removing&&script.Chord)return; // The inactive shortcut bank is left intact.
            byte[] header=script.Chord?new byte[0]:MouseScript.Prefix();
            var record=removing?new byte[]{0}:MouseScript.Parse(id,b.Programs[id]).Encode();
            byte[] data=header.Concat(record).ToArray();
            byte[] saved;
            images.TryGetValue(id,out saved);
            int length=Math.Max(data.Length,script.Offset+(saved==null?0:saved.Length));
            var prior=ReadRange(script.Address,length);
            if(saved!=null)Require(prior.Skip(script.Offset).Take(saved.Length).SequenceEqual(saved),"按键动作已变化。");
            // Populate the tail before the count becomes visible to firmware.
            for(int p=(data.Length-1)/10*10;p>=0;p-=10)
            {
                var chunk=data.Skip(p).Take(10).ToArray();
                PutPart(a.Slot,script.Address+p,prior.Skip(p).Take(chunk.Length).ToArray(),chunk);
            }
        }
        void WriteButtons(DeviceSettings a,DeviceSettings b)
        {
            var scripts=a.Programs.Keys.Union(b.Programs.Keys).Where(id=>ScriptChanged(a,b,id)).ToArray();
            foreach(var id in scripts.Where(b.Programs.ContainsKey))WriteScript(a,b,id);
            // Establish the replacement left click before changing its previous location.
            foreach(int i in Enumerable.Range(0,6).Where(i=>ButtonChanged(a,b,i)).OrderBy(i=>b["button"+i]==1?0:1))
            {
                byte[] old=blocks[96+8*(i/2)].Skip(4*(i%2)).Take(4).ToArray();
                int raw=ButtonCode(b,i);
                var next=new byte[]{(byte)raw,(byte)(raw>>8),(byte)(raw>>16),0};
                next[3]=Check(next,0,3);
                PutPart(a.Slot,96+4*i,old,next);
            }
            foreach(var id in scripts.Where(n=>!b.Programs.ContainsKey(n)))WriteScript(a,b,id);
        }
    }
}
