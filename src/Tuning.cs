using System;
using System.Collections.Generic;
using System.Linq;

namespace NT1Desk
{
    internal static class Quick
    {
        public static readonly int[] StartingPositions={70,74,70};
        // Target values after entering simple mode and applying the NT1 default macros.
        // Excludes Windows gain, mute, HPF, and all values belonging to a user profile.
        public static double? Reference(Param p)
        {
            switch(p)
            {
                case Param.Threshold:return -38;
                case Param.Attenuation:return 9.1;
                case Param.Attack:return 30;
                case Param.Hold:return 50;
                case Param.Release:return 200;
                case Param.Hysteresis:return 2.4;
                case Param.CompThreshold:return -25.2;
                case Param.CompAttack:return .7;
                case Param.CompRelease:return 21;
                case Param.Ratio:return 2;
                case Param.Makeup:return 2.1;
                case Param.Drive:return 63;
                case Param.Mix:return 66.6;
                case Param.Tone:return 3500;
                case Param.BassFreq:return 90;
                default:return null;
            }
        }
        static void Base(State state,params Param[] keys)
        {
            foreach(var key in keys)state.Set(key,Codec.Original(key,(float)Reference(key).Value));
        }
        // Only change the selected module. Never touch the manufacturer's private mode state.
        public static void Apply(State s,int index,int position,bool gateOnly,bool resetOthers=false)
        {
            if(index<0||index>2||position<0||position>100)throw new ArgumentOutOfRangeException();
            float f=position/100f;
            if(index==0)
            {
                if(resetOthers)Base(s,Param.BassFreq);
                s[Param.Bass]=1; s.Set(Param.Drive,Codec.Original(Param.Drive,90f*f));
            }
            if(index==1)
            {
                if(resetOthers)Base(s,Param.Tone);
                s[Param.Bright]=1; s.Set(Param.Mix,Codec.Original(Param.Mix,90f*f));
            }
            if(index==2)
            {
                if(resetOthers)Base(s,Param.Attack,Param.Hold,Param.Release,Param.Hysteresis);
                s[Param.Gate]=1;
                s.Set(Param.Threshold,Codec.Original(Param.Threshold,10f*f-45f));
                s.Set(Param.Attenuation,Codec.Original(Param.Attenuation,13f*f));
                if (!gateOnly)
                {
                    if(resetOthers)Base(s,Param.Ratio,Param.CompAttack,Param.CompRelease);
                    s[Param.Comp]=1;
                    s.Set(Param.CompThreshold,Codec.Original(Param.CompThreshold,-14f-16f*f));
                    s.Set(Param.Makeup,Codec.Original(Param.Makeup,3f*f));
                }
            }
        }
        public static string Goal(int index,int position)
        {
            if(index<0||index>3||position<0||position>100)throw new ArgumentOutOfRangeException();
            double p=position/100.0;
            double v=index==0?-45+10*p:index==1?13*p:index==2?-14-16*p:3*p;
            return v.ToString(index==3?"+0.##;-0.##;0":"0.##").Replace('-','−');
        }
        public static string[] Explanations(int[] values)
        {
            return new[]{
                String.Format("低频增强量 {0:0.#}%",values[0]*.9),
                String.Format("高频混合量 {0:0.#}%",values[1]*.9),
                String.Format("开门 {0} dB    ·    衰减 {1} dB",Goal(0,values[2]),Goal(1,values[2])),
                String.Format("压缩阈值 {0} dB    ·    补偿 {1} dB",Goal(2,values[2]),Goal(3,values[2]))
            };
        }
        public static void GamingGate(State s,double open,double gap)
        {
            s[Param.Gate]=1;s[Param.Threshold]=open;s[Param.Hysteresis]=gap;
            s[Param.Attenuation]=50;s[Param.Attack]=6;s[Param.Hold]=110;s[Param.Release]=150;
        }
        public static void LightCompression(State s)
        {
            s[Param.Comp]=1;s[Param.CompThreshold]=-18;s[Param.Ratio]=2;
            s[Param.CompAttack]=4;s[Param.CompRelease]=110;s[Param.Makeup]=0;
        }
        public static void GateProfile(State state,int k)
        {
            if(k<0||k>2)throw new ArgumentOutOfRangeException();
            state[Param.Gate]=1;
            state[Param.Attenuation]=new double[]{12,24,42}[k];
            state[Param.Hysteresis]=new double[]{3,4,5}[k];
            state[Param.Attack]=new double[]{15,10,6}[k];
            state[Param.Hold]=new double[]{240,180,140}[k];
            state[Param.Release]=new double[]{330,250,185}[k];
        }
    }

    internal sealed class Advice
    {
        public double Noise, Speech, Peak, Threshold, Gap, Reduction;
        public string Message;
        public bool Good,Shared;
        public void Use(State state)
        {
            if(!Good) throw new InvalidOperationException("当前测量不适合推荐参数");
            if(Shared){Quick.GamingGate(state,Threshold,Gap);return;}
            state[Param.Gate]=1;
            state[Param.Threshold]=Threshold;
            state[Param.Hysteresis]=Gap;
            state[Param.Attenuation]=Reduction;
            state[Param.Attack]=8;
            state[Param.Hold]=190;
            state[Param.Release]=270;
        }
        internal static double Percentile(double[] sorted,double f)
        {
            double i=(sorted.Length-1)*f;
            int j=(int)i;
            return sorted[j]+(sorted[Math.Min(j+1,sorted.Length-1)]-sorted[j])*(i-j);
        }
        // Peak levels only. Two independent windows allow an explicit low-confidence outcome.
        public static Advice Measure(IList<double> room,IList<double> talking)
        {
            var a=new Advice();
            var quiet=room.Where(x=>x>=-120&&x<=.1).OrderBy(x=>x).ToArray();
            var speech=talking.Where(x=>x>=-120&&x<=.1).OrderBy(x=>x).ToArray();
            if(quiet.Length<45||speech.Length<65||quiet.Distinct().Count()<5||speech.Distinct().Count()<8)
            {a.Message="有效电平不足。请检查设备是否静音，以及曲线是否在变化。";return a;}
            a.Noise=Percentile(quiet,.9);
            a.Speech=Percentile(speech,.80);
            a.Peak=Percentile(speech,.98);
            if(a.Peak>-1.5)
            {a.Message="声音接近削波。请先降低输入增益，再按平常音量重测。";return a;}
            if(a.Noise < -100)
            {a.Message="未测到可靠的底噪，请检查静音、输入增益与 USB 连接。";return a;}
            if(a.Noise-Percentile(quiet,.35)>15)
            {a.Message="环境声变化较大。请在安静阶段避免碰键盘或移动麦克风，再测一次。";return a;}
            double separation=a.Speech-a.Noise;
            if(separation<10||a.Speech< -50||speech.Count(x=>x>a.Noise+7)<speech.Length*.18)
            {a.Message="人声与环境声太接近。请靠近麦克风说话，或减少周围噪声后再测。";return a;}
            double target=Math.Min(a.Speech-7,a.Noise+Math.Max(4,Math.Min(10,separation*.32)));
            target=Math.Max(-60,Math.Min(-12,target));
            if(target<a.Noise+3||target>a.Speech-6)
            {a.Message="没有足够空间设置安全的门限。请先检查摆位和输入增益。";return a;}
            a.Threshold=Math.Round(target*2)/2;
            a.Gap=Math.Round(Math.Max(1.5,Math.Min(5,(a.Threshold-a.Noise)*.65))*2)/2;
            a.Reduction=Math.Round(Math.Max(12,Math.Min(38,a.Noise+72)));
            a.Message=a.Peak>-5 ? "峰值较高，请给大声说话留一些余量。" :
                "建议关门时保留少量环境声，让停顿更自然。";
            a.Good=true;
            return a;
        }
    }
    internal static class MeterSource
    {
        public static int Select(State s,int preferred)
        {
            if(preferred==0&&s.On(Param.Comp))return 0;
            if(s.On(Param.Gate))return 1;
            if(s.On(Param.Comp))return 0;
            if(s.On(Param.Bright))return 2;
            if(s.On(Param.Bass))return 3;
            return 4;
        }
        public static string Label(int stage)
        {
            switch(stage)
            {
                case 1:return "噪声门";
                case 0:return "压缩器";
                case 2:return "高频激励";
                case 3:return "低频增强";
                case 4:return "Windows 峰值";
                default:return "等待设备";
            }
        }
    }
}