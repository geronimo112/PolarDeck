using System;
using System.Linq;

namespace NT1Desk
{
    internal sealed partial class Made68
    {
        internal static readonly string[] BarNames={"关闭","常亮","呼吸","彩虹渐变","彩虹流动","贪吃蛇","骑士","圣诞","三原色","交替","随机","旋转"};
        static readonly string[] BarFields={"hue","sat","lum","tempo"};
        readonly byte[] colorTail=new byte[Count];
        internal static bool ExtraLightField(string key)
        {return key.StartsWith("random",StringComparison.Ordinal)||key.StartsWith("rising",StringComparison.Ordinal);}
        internal static bool IsLightField(string key)
        {return ExtraLightField(key)||key=="bar"||key.StartsWith("rgb",StringComparison.Ordinal)||BarFields.Any(k=>key.StartsWith(k,StringComparison.Ordinal));}
        void ReadColors(DeviceSettings s)
        {
            Require(Get(3,0x80,2).SequenceEqual(new byte[]{1,Count})&&Get(3,0x81,1)[0]==0,"按键灯光布局不匹配。");
            for(int start=0;start<Count;start+=13)
            {
                int end=Math.Min(start+12,Count-1);
                byte[] header={0,(byte)start,(byte)end,0};
                var part=Get(3,0x83,4+4*(end-start+1),header);
                Require(part.Take(4).SequenceEqual(header),"按键灯光数据顺序不正确。");
                for(int i=start;i<=end;i++)
                {
                    int p=4+4*(i-start);
                    s["rgb"+i]=(part[p]<<16)|(part[p+1]<<8)|part[p+2];
                    colorTail[i]=part[p+3];
                }
            }
            int enabled=Get(7,0x80,1)[0];
            var ids=Get(7,0x84,12);
            var table=Get(7,0x82,52,0);
            Require(ids.Select(i=>(int)i).SequenceEqual(Enumerable.Range(0,12))&&table[0]==12&&table[1]<12&&
                table[2]==1&&table[3]==0&&enabled<=1&&(table[1]==0)==(enabled==0),"顶部灯条模式不匹配，请重新读取。");
            s["bar"]=table[1];
            for(int i=1;i<BarNames.Length;i++)
                for(int j=0;j<BarFields.Length;j++)s[BarFields[j]+i]=table[4+i*4+j];
        }
        static bool BarChanged(DeviceSettings a,DeviceSettings b,int i)
        {return BarFields.Any(f=>a[f+i]!=b[f+i]);}
        static void ValidateColors(DeviceSettings a,DeviceSettings b)
        {
            for(int i=0;i<Count;i++)Range(b["rgb"+i],0,0xffffff,"按键颜色");
            Range(b["bar"],0,11,"灯条模式");
            for(int i=1;i<BarNames.Length;i++)
            {
                if(!BarChanged(a,b,i))continue;
                Range(b["hue"+i],0,255,"灯条色相");
                Range(b["sat"+i],0,255,"灯条饱和度");
                Range(b["lum"+i],0,248,"灯条亮度");
                Range(b["tempo"+i],1,8,"灯条速度");
            }
        }
        void SetBar(DeviceSettings s,int i)
        {
            Set(7,0x83,(byte)i,(byte)s["hue"+i],(byte)s["sat"+i],(byte)s["lum"+i],(byte)s["tempo"+i]);
        }
        void WriteColors(DeviceSettings a,DeviceSettings b)
        {
            int sent=0;
            for(int i=0;i<Count;i++)
            {
                if(a["rgb"+i]==b["rgb"+i])continue;
                if(sent++%10==0)Require(Slot()==a.Slot&&Get(3,0x81,1)[0]==0,"键盘灯光配置已切换。");
                int rgb=b["rgb"+i];
                Set(3,0x84,0,(byte)i,(byte)i,0,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,colorTail[i]);
            }
            // A write to a mode activates it, even when the light bar was off.
            // Write the desired active mode last and explicitly switch off if requested.
            int final=b["bar"];
            bool finish=a["bar"]!=final;
            for(int i=1;i<BarNames.Length;i++)
            {
                if(!BarChanged(a,b,i))continue;
                if(i!=final)SetBar(b,i);
                finish=true;
            }
            if(!finish)return;
            if(final==0)Set(7,0x81,0);
            else SetBar(b,final);
        }
        protected override void RecoverRelated(DeviceSettings before,DeviceSettings target,DeviceSettings actual,DeviceSettings recovery)
        {
            if(Enumerable.Range(1,11).Any(i=>BarChanged(before,target,i)))recovery["bar"]=before["bar"];
        }
    }
}
