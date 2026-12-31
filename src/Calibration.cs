using System;
using System.Collections.Generic;
using System.Linq;

namespace NT1Desk
{
    // In-memory hardware peak readings only. These are estimates, not a voice detector or a loudness meter.
    internal sealed class SpeechLevel
    {
        internal double Normal, Soft, Peak, Highest;
        internal static string Analyse(IList<double> readings,int min,out SpeechLevel level)
        {
            level=null;
            if(readings==null||readings.Count<min||readings.Any(x=>!(x>=-120&&x<=.1)))
                return "采样不足。请保持窗口打开，检查 USB 连接后再测。";
            var sorted=readings.OrderBy(x=>x).ToArray();
            double high=sorted[sorted.Length-1];
            if(high>=-.5)return "电平接近上限，无法估算真实峰值。先将输入增益降低约 6 dB 并应用，再测一次。";
            var usual=Advice.Percentile(sorted,.86);
            if(usual< -54||sorted.Distinct().Count()<9||Advice.Percentile(sorted,.92)-Advice.Percentile(sorted,.25)<3.5)
                return "没有测到足够清晰的说话起伏。请用自然语气连续说几句，确认金点朝向嘴。";
            if(high>Advice.Percentile(sorted,.95)+12)
                return "测到了孤立的突发声。尽量避开碰麦、拍桌或喷麦，再说一次。";
            // Short block maxima suppress syllable gaps. Discard long pauses before estimating soft syllables.
            var blocks=new List<double>();
            for(int i=0;i+2<readings.Count;i+=3)
            {
                double x=Math.Max(readings[i],Math.Max(readings[i+1],readings[i+2]));
                if(x>=usual-16)blocks.Add(x);
            }
            if(blocks.Count<Math.Max(8,readings.Count/7))return "说话时间偏短，请多说两句，尽量包含一句较轻的话。";
            blocks.Sort();
            level=new SpeechLevel{Normal=usual,Soft=Advice.Percentile(blocks.ToArray(),.20),
                Peak=Advice.Percentile(sorted,.99),Highest=high};
            return null;
        }
    }

    internal static class RoomGate
    {
        public static Advice Compare(IList<double> partner,IList<double> owner)
        {
            var a=new Advice{Shared=true};
            SpeechLevel neighbour,voice;
            var issue=SpeechLevel.Analyse(partner,64,out neighbour);
            if(issue!=null){a.Message="同伴这段没有测清。"+issue;return a;}
            issue=SpeechLevel.Analyse(owner,64,out voice);
            if(issue!=null){a.Message="你的声音没有测清。"+issue;return a;}
            a.Noise=neighbour.Highest;a.Speech=voice.Soft;a.Peak=voice.Highest;
            // Keep even the largest observed competing peak below the closing threshold.
            a.Gap=3;a.Reduction=50;
            a.Threshold=Math.Ceiling(Math.Max(-60,Math.Max(a.Noise+5,voice.Normal-25))*2)/2;
            if(a.Threshold> -8||a.Threshold>a.Speech-3.5||a.Threshold-a.Gap<a.Noise+1.9)
            {
                a.Message="两段声音太接近，抬高门限容易漏字。把麦克风移到嘴角斜下方，金点朝嘴、背面尽量朝同伴。调高增益也会放大他的声音。";
                return a;
            }
            a.Message="建议让同伴单独说话时保持关门，给你的轻声留些余量。两个人同时说话时仍会收进他的声音。";
            a.Good=true;
            return a;
        }
    }

    // The target is an optional visual reference for peak levels, never an automatic gain control.
    internal static class VoiceRange
    {
        public const double Lower=-18,Upper=-12,Headroom=-6,NearClip=-1,Window=3;
        public static double Peak(List<Sample> samples)
        {
            if(samples.Count==0)return -120;
            var peak=-120.0;
            double start=samples[samples.Count-1].Time-Window;
            for(int i=samples.Count-1;i>=0&&samples[i].Time>=start;i--)
            {
                peak=Math.Max(peak,samples[i].Input);
                if(samples[i].StartsSegment)break;
            }
            return peak;
        }
        public static string Message(double db)
        {
            if(db<=-119)return "等待输入";
            if(db>=NearClip)return "接近上限";
            if(db>=Headroom)return "偏高";
            if(db>=Lower&&db<=Upper)return "合适";
            if(db>Upper)return "略高";
            if(db>=-32)return "较轻";
            return "";
        }
        public static string Color(double db)
        {
            return db>=NearClip?"Red":db>=Headroom?"Orange":db>=Lower&&db<=Upper?"Green":"Muted";
        }
    }
}
