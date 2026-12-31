using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace NT1Desk
{
    // Physical pitch in key units. One switch per position, including
    // stabilized keys. The diffuser is on the operator side of the stem.
    internal static class MadeLayout
    {
        internal const double Pitch=48,Left=22,Top=47;
        internal const double Width=16*Pitch+Left*2,Height=Top+5*Pitch+17;
        internal static readonly int[] RowCounts={15,15,14,14,10};
        internal static readonly Point[] Switches=new Point[Made68.Count],Lights=new Point[Made68.Count];
        internal static readonly Rect[] Keys=new Rect[Made68.Count];
        internal static double Units(int i)
        {
            if(i==13)return 2;
            if(i==15||i==28)return 1.5;
            if(i==30||i==55)return 1.75;
            if(i==42||i==44)return 2.25;
            if(i>=58&&i<=60)return 1.25;
            return i==61?6.25:1;
        }
        static MadeLayout()
        {
            int i=0;
            for(int y=0;y<RowCounts.Length;y++)
            {
                double x=Left;
                for(int column=0;column<RowCounts[y];column++,i++)
                {
                    double w=Units(i)*Pitch;
                    Keys[i]=new Rect(x,Top+y*Pitch,w,Pitch);
                    Switches[i]=new Point(x+w/2,Top+(y+.5)*Pitch);
                    Lights[i]=Switches[i]+new Vector(0,11.6);
                    x+=w;
                }
                if(x!=Width-Left)throw new InvalidOperationException("轴位表宽度有误。");
            }
        }
        internal static int At(Point point)
        {
            for(int i=0;i<Keys.Length;i++)if(Keys[i].Contains(point))return i;
            return -1;
        }
    }
    internal sealed class SwitchLights
    {
        struct Flash{internal int Index;internal double Time;}
        readonly Queue<Flash> recent=new Queue<Flash>();
        internal void Strike(int key,double time)
        {
            if(key<0||key>=Made68.Count)return;
            if(recent.Count>=18)recent.Dequeue();
            recent.Enqueue(new Flash{Index=key,Time=time});
        }
        internal void Clear(){recent.Clear();}
        static double Clamp(double v){return v<=0?0:v>=1?1:v;}
        static double Fraction(double x){return x-Math.Floor(x);}
        static double Pulse(double x){return .5-.5*Math.Cos(2*Math.PI*x);}
        static int Rgb(double r,double g,double b)
        {return ((int)(Clamp(r)*255+.5)<<16)|((int)(Clamp(g)*255+.5)<<8)|(int)(Clamp(b)*255+.5);}
        internal static int Hsv(double h,double s,double v)
        {
            double f=Fraction(h)*6;
            double low=v*(1-s),desc=v*(1-s*(f-(int)f)),rise=v*(1-s*(1-f+(int)f));
            switch((int)f)
            {
                case 0:return Rgb(v,rise,low);
                case 1:return Rgb(desc,v,low);
                case 2:return Rgb(low,v,rise);
                case 3:return Rgb(low,desc,v);
                case 4:return Rgb(rise,low,v);
                default:return Rgb(v,low,desc);
            }
        }
        static int Scale(int rgb,double value)
        {
            if(value<=0)return 0;
            if(value>=1)return rgb;
            return ((int)((rgb>>16)*value+.5)<<16)|((int)(((rgb>>8)&255)*value+.5)<<8)|(int)((rgb&255)*value+.5);
        }
        static double Noise(int key,int cycle)
        {
            uint h=unchecked((uint)(key*27193+cycle*47599+913));
            h=((h>>16)^h)*0x45d9f3b;h=((h>>16)^h)*0x45d9f3b;return ((h>>16)^h)/4294967296.0;
        }
        static double Ray(double d,double width)
        {double a=1-Math.Abs(d)/width;return a>0?a*a:0;}

        // Render colors entirely in memory from the settings read from the
        // device. Timing, light diffusion and wave shapes are approximations.
        internal void Render(DeviceSettings s,bool palette,double seconds,int[] keys,int[] bar)
        {
            while(recent.Count>0&&seconds-recent.Peek().Time>4)recent.Dequeue();
            int mode=s["mode"];
            bool rainbow=s.Has("random"+mode)&&s["random"+mode]==1;
            bool rising=s.Has("rising"+mode)&&s["rising"+mode]==1;
            double level=Math.Pow(s["light"+mode]/60.0,.60);
            double speed=.15+.105*s["speed"+mode];
            double time=seconds*speed;
            for(int i=0;i<Made68.Count;i++)
            {
                int rgb=s["rgb"+i];
                if(palette){keys[i]=rgb;continue;}
                double x=(MadeLayout.Switches[i].X-MadeLayout.Left)/MadeLayout.Pitch-.5;
                double y=(MadeLayout.Switches[i].Y-MadeLayout.Top)/MadeLayout.Pitch-.5;
                double v=1;
                switch(mode)
                {
                    case 0:v=0;break;
                    case 1:break;
                    case 2:rgb=Hsv(.1+time*.4,.95,1);break;
                    case 3:
                        v=.02+.98*Pulse(time);
                        if(rainbow)rgb=Hsv(Noise(0,(int)time),.9,1);
                        break;
                    case 4:rgb=Hsv(x/16.0+y*.045-time*.6,.94,1);break;
                    case 5:case 6:
                        double flash=0;
                        foreach(var hit in recent)
                        {
                            double t=(seconds-hit.Time)*(.75+speed);
                            double distance=(MadeLayout.Switches[hit.Index]-MadeLayout.Switches[i]).Length/MadeLayout.Pitch;
                            double a=mode==5?Ray(distance-t*8,2.4)*Clamp(1.25-t*.52):
                                hit.Index==i?Clamp(1-t*1.2):0;
                            if(a<=flash)continue;
                            flash=a;if(rainbow)rgb=Hsv(Fraction(hit.Time*.61+hit.Index*.31),.9,1);
                        }
                        v=rising?flash:1-flash;break;
                    case 7:
                        double seed=time*1.5+3.7*Noise(i,1);
                        if(rainbow)rgb=Hsv(Noise(i,(int)seed),.98,1);
                        v=.1+.9*Pulse(seed)*(.3+.7*Noise(i,10+(int)seed));break;
                    case 8:
                        double progress=Fraction(time*.57+Noise((int)y,7)),tail=progress*23-x;
                        v=.045+(tail>=0?Math.Exp(-tail*.43):Ray(tail,1));
                        rgb=Hsv(y*.123+time*.2,.8,1);break;
                    case 9:
                        double dist=Math.Sqrt((x-7.5)*(x-7.5)+(y-2)*(y-2));
                        v=.035+.965*Pulse(dist*.175-time);
                        rgb=Hsv(dist*.13-time*.5,.95,1);break;
                    case 10:
                        double streak=time*(1.3+Noise((int)x,0))+.2+Noise((int)x,2)*3;
                        double f=Fraction(streak)*9-y;
                        v=.03+(f>=0?Math.Exp(-f*.75):Ray(f,1));
                        rgb=Hsv(Noise((int)x,(int)streak),.82,1);break;
                }
                keys[i]=Scale(rgb,v*level);
            }
            int m=s["bar"];
            if(m==0){Array.Clear(bar,0,bar.Length);return;}
            double h=s["hue"+m]/255.0,sat=s["sat"+m]/255.0,brightness=Math.Pow(s["lum"+m]/248.0,.72);
            double phase=seconds*(.13+s["tempo"+m]*.11);
            for(int i=0;i<bar.Length;i++)
            {
                double x=(i+.5)/bar.Length;
                double hue=h,intensity=1,saturation=sat;
                switch(m)
                {
                    case 2:intensity=Pulse(phase);break;
                    case 3:hue=phase*.34;saturation=1;break;
                    case 4:hue=x-phase*.45;saturation=1;break;
                    case 5:intensity=.015+.985*Ray(Fraction(x-phase+.5)-.5,.23);break;
                    case 6:intensity=.02+.98*Ray(x-Pulse(phase*.72),.25);break;
                    case 7:hue=((int)(phase*3)+i/5)%2==0?0:.36;saturation=1;break;
                    case 8:hue=((int)(phase*2)%3)/3.0;saturation=1;break;
                    case 9:intensity=i<bar.Length/2?Pulse(phase):1-Pulse(phase);break;
                    case 10:hue=Noise(i/3,(int)(phase*6));saturation=1;break;
                    case 11:intensity=.06+.94*Pulse(phase*1.25-x*2);break;
                }
                bar[i]=Hsv(hue,saturation,brightness*intensity);
            }
        }
    }
}
