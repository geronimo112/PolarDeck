using System;
using System.Collections.Generic;
using System.Linq;

namespace NT1Desk
{
    internal sealed partial class Made68
    {
        internal static readonly Dictionary<int,string> MediaKeys=new Dictionary<int,string>{
            {0xcd,"播放 / 暂停"},{0xb5,"下一首"},{0xb6,"上一首"},{0xb7,"停止播放"},
            {0xe9,"音量 +"},{0xea,"音量 −"},{0xe2,"静音"},{0x192,"计算器"},{0x18a,"邮件"},
            {0x223,"主页"},{0x224,"后退"},{0x225,"前进"},{0x227,"刷新"},{0x226,"停止加载"},
            {0x221,"搜索"},{0x22a,"收藏夹"},{0x194,"此电脑"},{0x183,"音乐播放器"}};
        internal static readonly Dictionary<int,string> HardwareKeys=new Dictionary<int,string>{
            {0x0400f0,"第 1 层"},{0x0400f1,"Fn 层"},{0x0400f2,"第 3 层"},{0x0400f3,"第 4 层"},
            {0x740005,"配置 1"},{0x740006,"配置 2"},{0x740007,"配置 3"},{0x740008,"配置 4"},
            {0x740000,"切换系统"},{0x740001,"全键无冲"},{0x740002,"切换 RT"},{0x740003,"切换 CRT"},
            {0x340000,"背光开关"},{0x340001,"下个灯效"},{0x340002,"切换灯色"},{0x340003,"背光 +"},{0x340004,"背光 −"},
            {0x640000,"灯箱开关"},{0x640001,"灯箱效果"},{0x640002,"灯箱 +"},{0x640003,"灯箱 −"},
            {0x060000,"Esc / ~"},{0x060001,"Esc / VLT"}};
        internal static readonly Dictionary<int,string> PointerKeys=new Dictionary<int,string>{
            {0x030000,"鼠标左键"},{0x130000,"鼠标右键"},{0x230000,"鼠标中键"},
            {0x430000,"鼠标后退"},{0x330000,"鼠标前进"},{0x930001,"滚轮向上"},{0xa300ff,"滚轮向下"},
            {0x530002,"鼠标上移"},{0x630002,"鼠标下移"},{0x730002,"鼠标左移"},{0x830002,"鼠标右移"}};
        internal static int Usage(int type,int code){return type==1?code:type*65536+code;}
        internal static int Tag(int usage){return usage<=255?1:usage>>16;}
        internal static bool KeyboardUsage(int value){return Standard(value)||value>=83&&value<=115;}
        internal static bool ActionUsage(int value)
        {return KeyboardUsage(value)||PointerKeys.ContainsKey(value)||Tag(value)==2&&MediaKeys.ContainsKey(value&65535);}
        internal static int ProgramUsage(int group,int index){return Usage(5+16*group,index);}
        internal static bool ProgramCode(int value)
        {int tag=Tag(value);return tag==5||tag==21||tag==37;}
        internal static string ProgramId(int value)
        {return "DAM"[(Tag(value)>>4)]+(value&65535).ToString();}
        internal static string MapField(DeviceSettings state,int layer,int i)
        {return layer==state["layer"]?"map"+i:"fn"+layer+"."+i;}
        internal static int Binding(DeviceSettings state,int layer,int i){return state[MapField(state,layer,i)];}
        static int ReadAssignment(byte[] raw,int p)
        {
            if(raw[p]!=1)return -1;
            if(raw[p+1]==0)return Word(raw,p+2)==0?0:-1;
            int value=Usage(raw[p+1],Word(raw,p+2));
            return value>0?value:-1;
        }
        internal static bool AllowedBinding(DeviceSettings settings,int value)
        {
            if(ProgramCode(value))return settings.Programs.ContainsKey(ProgramId(value));
            return value==0||value==1||ActionUsage(value)||HardwareKeys.ContainsKey(value);
        }
        internal static bool Reserved(int layer,int position,int value)
        {return layer==0&&(position==0||position==63)||value<0||value==0x740004;}
        void ReadLayers(DeviceSettings s)
        {
            for(int layer=0;layer<4;layer++)
            for(int first=0;first<Count;first+=13)
            {
                int last=Math.Min(first+12,Count-1);
                var part=Get(2,0x83,4+4*(last-first+1),(byte)layer,(byte)first,(byte)last,0);
                Require(part[0]==layer&&part[1]==first&&part[2]==last&&part[3]==0,"键盘映射不完整。");
                for(int j=first;j<=last;j++)
                {
                    int raw=ReadAssignment(part,4+(j-first)*4);
                    s[MapField(s,layer,j)]=layer==0&&(j==0||j==63)?-1:raw;
                }
            }
        }
        internal static void ValidateLayers(DeviceSettings a,DeviceSettings b)
        {
            for(int layer=0;layer<4;layer++)
            for(int i=0;i<Count;i++)
            {
                int old=Binding(a,layer,i),next=Binding(b,layer,i);
                if(old==next)
                {
                    if(ProgramCode(next)&&a.Programs.ContainsKey(ProgramId(next)))
                        Require(b.Programs.ContainsKey(ProgramId(next)),"请先解除这个超级键的所有绑定。");
                    continue;
                }
                Require(!Reserved(layer,i,old)&&AllowedBinding(b,next)&&AllowedBinding(a,old),"保留系统键、Fn 和未知的设备专用按键。");
            }
        }
        void WriteLayers(DeviceSettings a,DeviceSettings b)
        {
            for(int layer=0;layer<4;layer++)
            {
                var changes=Enumerable.Range(0,Count).Where(i=>Binding(a,layer,i)!=Binding(b,layer,i)).ToArray();
                foreach(int i in changes)
                {
                    int value=Binding(b,layer,i);
                    var check=Get(2,0x83,8,(byte)layer,(byte)i,(byte)i,0);
                    Require(Slot()==a.Slot&&check[0]==layer&&check[1]==i&&check[2]==i&&ReadAssignment(check,4)==Binding(a,layer,i),
                        "改键前按键层或配置已有变化，已停止写入。");
                    Set(2,0x84,(byte)layer,(byte)i,(byte)i,0,1,(byte)(value==0?0:Tag(value)),(byte)value,(byte)(value>>8));
                }
            }
        }
    }
}
