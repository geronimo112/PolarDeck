using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;

namespace NT1Desk
{
    internal enum Param
    {
        Gate, Threshold, Attack, Hold, Release, Attenuation, Hysteresis,
        Comp, CompThreshold, Ratio, CompAttack, CompRelease, Makeup,
        Bright, Mix, Tone, Bass, Drive, BassFreq, Filter
    }
    internal sealed class Definition
    {
        public readonly int Group, Index, Size;
        public readonly string Label, Unit, Tip;
        public readonly double Min, Max, Step;
        public readonly bool Log;
        public Definition(int group,int index,int size,string name,string unit,double min,double max,double step,string tip,bool log=false)
        {
            Group=group;Index=index;Size=size;Label=name;Unit=unit;
            Min=min;Max=max;Step=step;Tip=tip;Log=log;
        }
        public double Clamp(double v) { return Math.Min(Max, Math.Max(Min,v)); }
        public double Snap(double v) { return Clamp(Min + Math.Round((Clamp(v)-Min)/Step,MidpointRounding.AwayFromZero)*Step); }
        public double Fraction(double v) { v=Clamp(v);return Log ? Math.Log(v/Min)/Math.Log(Max/Min) : (v-Min)/(Max-Min); }
        public double At(double f) { return Snap(Log ? Min*Math.Pow(Max/Min,f) : Min+(Max-Min)*f); }
        // Present values on their editing grid. Stored coefficients and comparisons
        // always stay byte-exact, including when a device profile is reloaded.
        public double Readout(double value)
        {
            if(Group==2&&Index==2)return Snap(value);
            if(Group==0&&Index==1)
            {
                double whole=Math.Round(value);
                if(Codec.Index(-whole/60)==Codec.Index(-value/60))return whole;
            }
            return value;
        }
        public bool TryInput(string text,out double value)
        {
            value=0;
            if(String.IsNullOrWhiteSpace(text))return false;
            string token=text.Trim().Replace('−','-').Replace('－','-').Replace(',','.');
            double number;
            if(!Double.TryParse(token,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,out number))return false;
            // Only nonpositive threshold fields accept an unsigned magnitude.
            if(Min<0&&Max<=0&&number>0&&!token.StartsWith("+",StringComparison.Ordinal))number=-number;
            if(!(number>=Min&&number<=Max))return false;
            value=Snap(number);
            return true;
        }
        public string Display(double value)
        {
            value=Readout(value);
            if (Unit=="开关") return value>=0.5 ? "开启" : "关闭";
            if (Unit=="滤波") return value<0.5 ? "关闭" : value<1.5 ? "75 Hz" : "150 Hz";
            var format = Unit=="Hz" || Unit=="%" || (Unit=="ms" && value>=100) ? "0" : Unit=="∶1" || Step<0.1 ? "0.##" : "0.#";
            return value.ToString(format,CultureInfo.InvariantCulture)+(Unit=="∶1" ? "" : " ")+Unit;
        }
    }
    internal static class Codec
    {
        public static readonly Param[] Keys=(Param[])Enum.GetValues(typeof(Param));
        static readonly Definition[] defs = {
            new Definition(1,0,1,"噪声门","开关",0,1,1,"在说话间隙自动降低底噪。不会消除人声中重叠的噪声。"),
            new Definition(1,1,4,"开门阈值","dB",-60,-1,.1,"声音超过这条线就会开门。小声说话被切掉时，往下调。"),
            new Definition(1,2,4,"启动时间","ms",.1,1000,.1,"开门的快慢。字头不清晰时缩短，突然爆音时加长。",true),
            new Definition(1,3,4,"保持时间","ms",50,2000,1,"低于关门线后再等多久。短暂停顿时断断续续就加长。",true),
            new Definition(1,4,4,"释放时间","ms",50,2000,1,"关门时声音淡出的时间。加长能保留更自然的尾音。",true),
            new Definition(1,5,4,"关门衰减","dB",0,100,.5,"关门后降低多少音量。数值越大越安静，过大可能听出忽大忽小。"),
            new Definition(1,6,4,"开关差值","dB",1,8,.1,"关门阈值比开门阈值低多少。加大差值能减少反复开关。"),
            new Definition(0,0,1,"压缩器","开关",0,1,1,"压低过响的片段，让音量更平稳。"),
            new Definition(0,1,4,"压缩阈值","dB",-60,0,.1,"超过阈值的部分会被压缩。数值越低，越容易触发。"),
            new Definition(0,2,1,"压缩比","∶1",1.5,4.5,.05,"例如 2∶1 时，超过阈值的 6 dB 会被压缩到约 3 dB。"),
            new Definition(0,3,4,"启动时间","ms",.1,10,.01,"压缩器多久开始起作用。短一些可以控制突发峰值。",true),
            new Definition(0,4,4,"释放时间","ms",5,200,.1,"信号变小后恢复原增益的时间。",true),
            new Definition(0,5,4,"补偿增益","dB",0,9,.1,"压缩后整体提升的音量。过高可能削波，也会放大底噪。"),
            new Definition(2,0,1,"高频激励","开关",0,1,1,"增加高频细节。齿音明显时降低混合量。"),
            new Definition(2,1,5,"混合量","%",0,100,1,"调节高频激励与原始人声的混合比例。"),
            new Definition(2,2,9,"激励频率","Hz",600,5000,10,"频率较低时突出清晰度，较高时强调空气感。"),
            new Definition(3,0,1,"低频增强","开关",0,1,1,"让人声更厚实。近距离讲话时可以少加。"),
            new Definition(3,1,5,"增强量","%",0,100,1,"增加低频饱满度。声音发闷时往下调。"),
            new Definition(3,2,1,"增强频率","Hz",60,312,1,"设置低频增强的作用频段。"),
            new Definition(4,1,1,"高通滤波","滤波",0,2,1,"衰减桌面震动、空调和低频轰鸣。75 Hz 更自然，150 Hz 削减更多低频。")
        };
        static readonly Dictionary<string,int[]> table=new Dictionary<string,int[]>();
        static Codec()
        {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("tables.txt")))
            {
                string l;
                while ((l=reader.ReadLine())!=null)
                {
                    var t=l.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                    if (t.Length!=257) throw new InvalidDataException("参数表损坏");
                    table.Add(t[0],t.Skip(1).Select(x=>Int32.Parse(x,CultureInfo.InvariantCulture)).ToArray());
                }
            }
        }
        const double Q=2147483648.0;
        public static Definition Def(Param p)
        {
            if ((uint)p>=defs.Length) throw new InvalidDataException("未知调节项");
            return defs[(int)p];
        }
        internal static int Index(double f) { return Math.Max(0,Math.Min(255,(int)Math.Round(f*255,MidpointRounding.AwayFromZero))); }
        static int EncodeQ(double v) { return (int)Math.Min(Int32.MaxValue, Math.Max(1, Math.Round(Q*v))); }
        static double Db(int raw) { return 20*Math.Log10(raw/Q); }
        static int Lookup(string key,int raw)
        {
            int i=Array.IndexOf(table[key],raw);
            if(i<0) throw new InvalidDataException("设备系数不在当前版本的参数表中");
            return i;
        }
        static byte[] WithIndex(string key,int idx,string second)
        {
            byte[] a=new byte[second==null ? 5 : 9];
            BitConverter.GetBytes(table[key][idx]).CopyTo(a,0);
            if(second!=null) BitConverter.GetBytes(table[second][idx]).CopyTo(a,4);
            a[a.Length-1]=(byte)idx;
            return a;
        }
        // Inverse of a one-pole smoothing coefficient with five time constants.
        static double AttackCoefficient(double ms)
        {
            double d=2*Math.Pow(Math.Sin(5.0/(96*ms)),2);
            return Math.Sqrt(d*(2+d))-d;
        }
        static double AttackMs(double a)
        {
            return 5.0/(96*Math.Asin(Math.Min(1,a/(2*Math.Sqrt(1-a)))));
        }
        public static byte[] Encode(Param p,double value)
        {
            Definition d=Def(p);
            if (Double.IsNaN(value)||Double.IsInfinity(value)||value<d.Min-1e-7||value>d.Max+1e-7)
                throw new InvalidDataException(d.Label+"超出范围");
            double v=d.Clamp(value);
            int raw;
            switch(p)
            {
                case Param.Threshold: raw=EncodeQ(Math.Pow(10,v/20));break;
                case Param.Attack: raw=EncodeQ(AttackCoefficient(v));break;
                case Param.Hold:case Param.Release:raw=EncodeQ(1.0/(48*v));break;
                case Param.Attenuation:case Param.Hysteresis:raw=EncodeQ(Math.Pow(10,-v/20));break;
                case Param.CompThreshold:raw=table["CompThreshold"][Index(-v/60)];break;
                case Param.CompAttack:raw=table["CompAttack"][Index(d.Fraction(v))];break;
                case Param.CompRelease:raw=table["CompRelease"][Index(d.Fraction(v))];break;
                case Param.Makeup:raw=table["CompGain"][Index(v/9)];break;
                case Param.Ratio:case Param.BassFreq: return new[]{(byte)Index(d.Fraction(v))};
                case Param.Drive:case Param.Mix:return WithIndex("AEMix",Index(v/100),null);
                case Param.Tone:return WithIndex("AETune_a",Index(d.Fraction(v)),"AETune_b");
                default:
                    if (v!=Math.Round(v)) throw new InvalidDataException("开关取值不正确");
                    return new[]{(byte)v};
            }
            return BitConverter.GetBytes(raw);
        }
        // Connect 1.3.49 converts normalized floats to table indices by truncating toward zero.
        // This is intentionally specific to original-mode macros. Manual dials use the nearest valid step.
        static int OriginalIndex(float fraction)
        {
            return Math.Max(0,Math.Min(255,(int)(fraction*255f)));
        }
        internal static byte[] Original(Param key,float v)
        {
            var d=Def(key);
            if(!(v>=d.Min&&v<=d.Max))throw new InvalidDataException("参数超出范围");
            switch(key)
            {
                case Param.Drive:case Param.Mix:return WithIndex("AEMix",OriginalIndex(v/100f),null);
                case Param.Tone:return WithIndex("AETune_a",OriginalIndex((v-600f)/4400f),"AETune_b");
                case Param.BassFreq:return new[]{(byte)OriginalIndex((v-60f)/252f)};
                case Param.CompThreshold:return BitConverter.GetBytes(table["CompThreshold"][OriginalIndex(1f-(v+60f)/60f)]);
                case Param.Ratio:return new[]{(byte)OriginalIndex((v-1.5f)/3f)};
                case Param.CompAttack:return BitConverter.GetBytes(table["CompAttack"][OriginalIndex((float)Math.Log(v/.1f)/(float)Math.Log(100f))]);
                case Param.CompRelease:return BitConverter.GetBytes(table["CompRelease"][OriginalIndex((float)Math.Log(v/5f)/(float)Math.Log(40f))]);
                case Param.Makeup:return BitConverter.GetBytes(table["CompGain"][OriginalIndex(v/9f)]);
                case Param.Attack:
                    return OriginalQ((float)AttackCoefficient((double)(v/1000f)*1000));
                case Param.Hold:case Param.Release:
                    return OriginalQ(1f/((v/1000f)*48000f));
                case Param.Threshold:case Param.Attenuation:case Param.Hysteresis:
                    return OriginalQ((float)Math.Pow(10f,(key==Param.Threshold?v:-v)/20f));
                default:return Encode(key,v);
            }
        }
        static byte[] OriginalQ(float amplitude)
        {
            return BitConverter.GetBytes(amplitude>=1?Int32.MaxValue:(int)(amplitude*2147483648f));
        }
        public static double Decode(Param p,byte[] a)
        {
            var d=Def(p);
            if(a==null || a.Length!=d.Size) throw new InvalidDataException(d.Label+"数据长度不正确");
            int raw=a.Length==1 ? a[0] : BitConverter.ToInt32(a,0);
            switch(p)
            {
                case Param.Threshold:return Db(raw);
                case Param.Attack:return AttackMs(raw/Q);
                case Param.Hold:case Param.Release:return Q/(48.0*raw);
                case Param.Attenuation:case Param.Hysteresis:return -Db(raw);
                case Param.CompThreshold:return -60.0*Lookup("CompThreshold",raw)/255;
                case Param.Ratio:return 1.5+3.0*raw/255;
                case Param.CompAttack:return .1*Math.Pow(100,Lookup("CompAttack",raw)/255.0);
                case Param.CompRelease:return 5*Math.Pow(40,Lookup("CompRelease",raw)/255.0);
                case Param.Makeup:return 9.0*Lookup("CompGain",raw)/255;
                case Param.Drive:case Param.Mix:return 100.0*a[4]/255;
                case Param.Tone:return 600+4400.0*a[8]/255;
                case Param.BassFreq:return 60+252.0*raw/255;
                default:return raw;
            }
        }
        public static void Validate(Param p,byte[] a)
        {
            Definition d=Def(p);
            double v=Decode(p,a);
            if(Double.IsNaN(v)||Double.IsInfinity(v)||v<d.Min-.002||v>d.Max+(d.Unit=="ms"?.08:.002))
                throw new InvalidDataException(d.Label+"不在支持的范围内");
            if (a.Length>4 && !Encode(p,d.Clamp(v)).SequenceEqual(a))
                throw new InvalidDataException(d.Label+"的参数与索引不一致");
        }
        public static string Hex(byte[] data) { return BitConverter.ToString(data).Replace("-",""); }
    }

    // Values are compared and restored as exact hardware bytes, not rounded display units.
    internal sealed class State
    {
        readonly byte[][] fields=new byte[Codec.Keys.Length][];
        public byte[] Raw(Param p) { return fields[(int)p]; }
        public void Set(Param p,byte[] data)
        {
            Codec.Validate(p,data);
            fields[(int)p]=(byte[])data.Clone();
        }
        public double this[Param p]
        {
            get { return Codec.Decode(p,Raw(p)); }
            set { Set(p,Codec.Encode(p,value)); }
        }
        // A rail can receive many pointer positions for the same device step.
        public bool ChangeIfDifferent(Param p,double value)
        {
            var encoded=Codec.Encode(p,value);
            if(Raw(p).SequenceEqual(encoded))return false;
            Set(p,encoded);
            return true;
        }
        public bool On(Param p) { return this[p]>=.5; }
        public bool EqualsAt(State other,Param p) { return other!=null && Raw(p).SequenceEqual(other.Raw(p)); }
        public int Changes(State other) { return Codec.Keys.Count(p=>!EqualsAt(other,p)); }
        public State Copy()
        {
            State s=new State();
            for(int i=0;i<fields.Length;i++) s.fields[i]=fields[i];
            return s;
        }
        public static State Read(IPort port)
        {
            var s=new State();
            foreach(Param p in Codec.Keys) s.Set(p,port.Read(p));
            return s;
        }
        public static State Natural()
        {
            var s=new State();
            double[] values={0,-45,12,160,240,22,4,0,-24,2,3,90,1,0,18,3400,0,15,90,0};
            foreach(Param p in Codec.Keys) s[p]=values[(int)p];
            return s;
        }
    }
}