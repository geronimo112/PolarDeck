using System;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    // SOCD and RS reference physical positions. END additionally carries a
    // four-byte output action, so its second field is a usage, not a position.
    internal sealed class KeyPair
    {
        internal const int Socd=3,End=4,Rs=5,Capacity=8;
        internal readonly int Family,Index;
        internal int A=-1,B=-1,Mode,Bottom;
        internal KeyPair(int family,int index){Family=family;Index=index;}
        internal bool Used{get{return A>=0;}}
        internal bool Editable{get{return !Used||A<Made68.Count&&(Family==End?Made68.Standard(B):B>=0&&B<Made68.Count)&&Mode>=0&&Mode<4&&Bottom>=0&&Bottom<=1;}}
        internal string Prefix{get{return "duo"+Family+"."+Index+".";}}
        internal string Title{get{return Family==Socd?"SOCD":Family==End?"END":"RS";}}
        internal static readonly string[] Priorities={"后输入优先","第一键优先","第二键优先","同时按下时中立"};
        internal static KeyPair From(DeviceSettings s,int kind,int index)
        {
            var item=new KeyPair(kind,index);string prefix=item.Prefix;
            item.A=s[prefix+"a"];item.B=s[prefix+"b"];
            item.Mode=s[prefix+"mode"];item.Bottom=s[prefix+"bottom"];
            return item;
        }
        internal void Store(DeviceSettings s)
        {
            string prefix=Prefix;
            s[prefix+"a"]=A;s[prefix+"b"]=B;s[prefix+"mode"]=Mode;s[prefix+"bottom"]=Bottom;
        }
        internal bool Same(KeyPair x)
        {return x.Family==Family&&x.Index==Index&&x.A==A&&x.B==B&&x.Mode==Mode&&x.Bottom==Bottom;}
        internal bool Includes(int i){return A==i||Family!=End&&B==i;}
        internal bool Intersects(KeyPair other)
        {return Used&&other.Used&&(other.Includes(A)||Family!=End&&other.Includes(B));}
        internal byte[] Command(int change)
        {
            int b=Family==End&&B<0?-B-2:B;
            if(Family==End)return new byte[]{(byte)Index,(byte)change,(byte)A,5,1,(byte)b,0};
            if(Family==Rs)return new byte[]{(byte)Index,(byte)change,(byte)A,(byte)B};
            return new byte[]{(byte)Index,(byte)change,(byte)A,(byte)B,(byte)Mode,(byte)Bottom};
        }
        internal static KeyPair[] All(DeviceSettings s)
        {
            return Enumerable.Range(Socd,3).SelectMany(type=>Enumerable.Range(0,Capacity)
                .Select(i=>From(s,type,i))).ToArray();
        }
        internal static void Validate(DeviceSettings before,DeviceSettings next)
        {
            var all=All(next);
            foreach(var item in all)
            {
                var old=From(before,item.Family,item.Index);
                if(old.Same(item))continue;
                if(!old.Editable||!item.Editable)throw new InvalidDataException("当前规则包含专用键值，不能直接覆盖。");
                if(!item.Used)
                {
                    if(!item.Same(new KeyPair(item.Family,item.Index)))throw new InvalidDataException("空规则内容异常。");
                    continue;
                }
                if(item.Family!=Socd&&(item.Mode!=0||item.Bottom!=0))throw new InvalidDataException("该规则不支持优先模式。");
                if(item.Family==End?next["map"+item.A]==item.B:item.A==item.B)throw new InvalidDataException("请使用两个不同的按键。");
                if(all.Any(other=>item!=other&&item.Intersects(other)))throw new InvalidDataException("有按键已经用于其他 SOCD、RS 或 END 规则。");
            }
        }
    }

    internal sealed partial class Made68
    {
        static int PairReadCode(int kind){return kind==3?0x8a:kind==4?0x8c:0x8e;}
        static int PairLength(int kind){return kind==3?4:kind==4?5:2;}
        byte[] SuperMeta(int kind)
        {
            var info=Get(4,0x80,12,(byte)kind);
            Require(info[0]==kind&&info[1]==(kind==1?16:8)&&info[2]<=info[1],"超级键槽位数量与设备不一致。");
            return info;
        }
        static bool Occupied(byte[] meta,int index){return (meta[4+index/8]&(1<<(index%8)))!=0;}
        void ReadPairs(DeviceSettings s)
        {
            for(int kind=KeyPair.Socd;kind<=KeyPair.Rs;kind++)
            {
                int stride=PairLength(kind);
                var meta=SuperMeta(kind);
                var table=Get(4,PairReadCode(kind),KeyPair.Capacity*stride);
                int used=0;
                for(int i=0;i<KeyPair.Capacity;i++)
                {
                    int offset=i*stride;
                    var item=new KeyPair(kind,i);
                    if(Occupied(meta,i))
                    {
                        used++;
                        item.A=table[offset];
                        item.B=table[offset+1];
                        if(kind==KeyPair.Socd){item.Mode=table[offset+2];item.Bottom=table[offset+3];}
                        if(kind==KeyPair.End)
                        {
                            int value=BitConverter.ToInt32(table,offset+1);
                            item.B=table[offset+1]==5&&table[offset+2]==1&&table[offset+4]==0?
                                table[offset+3]:unchecked(value|Int32.MinValue);
                        }
                    }
                    item.Store(s);
                }
                Require(used+meta[2]==KeyPair.Capacity,"超级键使用数量已变化，请重新读取。");
            }
        }
        void WritePairs(DeviceSettings a,DeviceSettings b)
        {
            var changed=KeyPair.All(a).Where(r=>!r.Same(KeyPair.From(b,r.Family,r.Index))).ToArray();
            if(changed.Length==0)return;
            foreach(var item in changed.OrderBy(r=>KeyPair.From(b,r.Family,r.Index).Used?1:0))
            {
                var next=KeyPair.From(b,item.Family,item.Index);
                Require(Slot()==a.Slot&&Occupied(SuperMeta(item.Family),item.Index)==item.Used,"超级键已被其他程序更改。");
                int action=next.Used?(item.Used?2:1):0;
                Set(4,PairReadCode(item.Family)-1,(next.Used?next:item).Command(action));
            }
        }
    }
}
