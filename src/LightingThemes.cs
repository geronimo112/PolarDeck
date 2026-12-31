using System;
using System.Linq;

namespace NT1Desk
{
    // A theme expands to ordinary firmware parameters. No streaming, background
    // writes, custom firmware or resident process is required to keep it running.
    internal sealed class LightingTheme
    {
        internal readonly string Name;
        internal readonly int Mode,Strip,Hue,Saturation;
        internal readonly int[] Colors;
        internal static readonly string[] Directions={"横向","纵向","斜向","环形"};
        internal static readonly int[] AllKeys=Enumerable.Range(0,Made68.Count).ToArray();
        internal static readonly int[] Move={17,31,32,33};
        static readonly int[] Arrows={56,65,66,67};
        static readonly int[] Edge={0,13,14,15,29,30,42,43,44,55,57,58,59,60,61,62,63,64};
        LightingTheme(string name,int mode,int strip,int hue,int saturation,Func<int,int> color)
        {
            Name=name;Mode=mode;Strip=strip;Hue=hue;Saturation=saturation;
            Colors=AllKeys.Select(color).ToArray();
        }
        static LightingTheme Fade(string name,int mode,int strip,int hue,int sat,int direction,params int[] colors)
        {
            var palette=Gradient(AllKeys,direction,colors);
            return new LightingTheme(name,mode,strip,hue,sat,k=>palette[k]);
        }
        internal static int Blend(int a,int b,double t)
        {
            if(t<=0)return a;if(t>=1)return b;
            int rgb=0;
            for(int shift=0;shift<=16;shift+=8)
            {
                int first=(a>>shift)&255,last=(b>>shift)&255;
                rgb|=(int)Math.Round(first*(1-t)+last*t)<<shift;
            }
            return rgb;
        }
        // Use physical switch centers, including the staggered keys and the one
        // LED under the space bar. Normalize to the actual selection bounds.
        internal static int[] Gradient(int[] positions,int direction,params int[] colors)
        {
            if(direction<0||direction>=Directions.Length||colors==null||colors.Length<2||
                colors.Any(c=>c<0||c>0xffffff)||positions.Any(i=>i<0||i>=Made68.Count))
                throw new ArgumentException("配色范围无效。");
            if(positions.Length==0)return new int[0];
            var points=positions.Select(i=>MadeLayout.Lights[i]).ToArray();
            double left=points.Min(p=>p.X),top=points.Min(p=>p.Y);
            double width=points.Max(p=>p.X)-left,height=points.Max(p=>p.Y)-top;
            var values=points.Select(p=>{
                double x=width==0?.5:(p.X-left)/width,y=height==0?.5:(p.Y-top)/height;
                switch(direction)
                {
                    case 0:return x;
                    case 1:return y;
                    case 2:return .64*x+.36*y;
                    default:return Math.Sqrt((x-.5)*(x-.5)+(y-.5)*(y-.5));
                }
            }).ToArray();
            double start=values.Min(),span=values.Max()-start;
            return values.Select(z=>{
                double t=span<1e-6?0:(z-start)*(colors.Length-1)/span;
                int n=Math.Min((int)t,colors.Length-2);
                return Blend(colors[n],colors[n+1],t-n);
            }).ToArray();
        }
        internal static readonly LightingTheme[] Library={
            new LightingTheme("碳纤青柠",1,1,57,249,i=>i==0||i==42?0xbaff00:Move.Contains(i)?0xd6ff32:
                Arrows.Contains(i)?0xbeee42:Edge.Contains(i)?0x58728e:0xc8dae9),
            Fade("冰川蓝",1,2,136,174,1,0xf4fdff,0x68eeff,0x079cff,0x3048eb),
            Fade("极光",3,11,116,239,2,0x4d2be6,0x106bff,0x08ffe5,0x5effa6,0x5757fa),
            Fade("日落海岸",1,1,15,227,1,0xffc14a,0xff6936,0xff3e71,0x9733cd,0x392895),
            Fade("霓虹",1,6,210,230,0,0x1be7ff,0x2447ff,0xaa16ff,0xff167b,0xff9652),
            Fade("樱雾",3,2,231,148,2,0xfe59a5,0xffb5da,0xfff2fb,0xb793ff,0x6142ff),
            Fade("蓝焰",5,5,146,243,3,0xf1ffff,0x0ce4ff,0x076bff,0x4c17be),
            new LightingTheme("星尘",7,2,166,134,i=>i%13==0?0xffdb94:i%5==1?0xe4fdff:i%3==1?0x934fff:0x2769ff),
            new LightingTheme("夜航",1,1,143,255,i=>Move.Contains(i)?0x00e6ff:Arrows.Contains(i)?0x2b73ff:
                i==0||i==42?0xff8320:i==44||i==58||i==61?0x455b96:0),
            Fade("余烬",6,2,4,252,3,0xffe87a,0xff7020,0xff3222,0xc20644),
            Fade("霜火",1,9,151,241,0,0x006bff,0x00d5ff,0xffecd9,0xff5218,0xff0936),
            new LightingTheme("月白",1,1,145,26,i=>Move.Contains(i)?0xffffff:Edge.Contains(i)?0xacc6ff:0xe3ecff)
        };
        internal static void UseMode(DeviceSettings s,int mode)
        {
            s["mode"]=mode;
            if(s["light"+mode]==0)s["light"+mode]=24;
            if(s.Has("random"+mode))s["random"+mode]=0;
            if(s.Has("rising"+mode))s["rising"+mode]=1;
        }
        internal void Apply(DeviceSettings s,bool includeBar)
        {
            for(int i=0;i<Colors.Length;i++)s["rgb"+i]=Colors[i];
            UseMode(s,Mode);
            if(!includeBar)return;
            s["bar"]=Strip;s["hue"+Strip]=Hue;s["sat"+Strip]=Saturation;
            if(s["lum"+Strip]==0)s["lum"+Strip]=120;
            if(s["tempo"+Strip]<1||s["tempo"+Strip]>8)s["tempo"+Strip]=3;
        }
        internal bool Matches(DeviceSettings s)
        {
            return s["mode"]==Mode&&(!s.Has("random"+Mode)||s["random"+Mode]==0)&&
                (!s.Has("rising"+Mode)||s["rising"+Mode]==1)&&AllKeys.All(i=>Colors[i]==s["rgb"+i]);
        }
    }
}
