using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

namespace NT1Desk
{
    internal sealed class Setup
    {
        public State Dsp;
        public double Gain;
        public Setup(State dsp,double gain){Dsp=dsp;Gain=gain;}
        public Setup Copy(){return new Setup(Dsp.Copy(),Gain);}
        public int Changes(Setup other) { return Dsp.Changes(other.Dsp)+(Math.Abs(Gain-other.Gain)>.01 ? 1:0); }
        public static Setup Read(IPort h,Audio audio) {return new Setup(State.Read(h), audio.Read().Gain);}
    }

    internal static partial class Profiles
    {
        public static string Home{get;private set;}
        static Profiles(){Home=AppPaths.Microphone;}
        public static string Presets { get {return Path.Combine(Home,"Presets");} }
        public static string Recovery { get {return Path.Combine(Home,"Recovery");} }
        const string Header="NT1Desk.v1|19F7:0054|0114";
        public static string Serialize(Setup s)
        {
            if(!(s.Gain>=0&&s.Gain<=60&&s.Gain==Math.Round(s.Gain)))throw new InvalidDataException("无效的增益");
            var b=new StringBuilder();
            b.AppendLine(Header);
            b.AppendLine("Gain="+s.Gain.ToString("R",CultureInfo.InvariantCulture));
            foreach(var p in Codec.Keys)
            {
                Codec.Validate(p,s.Dsp.Raw(p));
                b.AppendLine(p.ToString()+"="+Codec.Hex(s.Dsp.Raw(p)));
            }
            return b.ToString();
        }
        public static void Save(string path,Setup s)
        {
            string folder=Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            string tmp=Path.Combine(folder,"."+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] data=Encoding.UTF8.GetBytes(Serialize(s));
                    fs.Write(data,0,data.Length);
                    fs.Flush(true);
                }
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
        public static Setup Load(string path)
        {
            using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new StreamReader(fs,new UTF8Encoding(false,true)))
            {
                if(fs.Length>4096)throw new InvalidDataException("预设文件过大");
                return Parse(reader.ReadToEnd());
            }
        }
        public static Setup Parse(string text)
        {
            var a=text.Replace("\r","").TrimEnd('\n').Split('\n');
            if(a.Length!=Codec.Keys.Length+2||a[0]!=Header||!a[1].StartsWith("Gain=",StringComparison.Ordinal))
                throw new InvalidDataException("预设与 NT1 5th 不兼容");
            double g;
            if(!Double.TryParse(a[1].Substring(5),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out g)
                || !(g>=0&&g<=60) || g!=Math.Round(g)) throw new InvalidDataException("无效的增益");
            var s=new State();
            foreach(Param p in Codec.Keys)
            {
                var d=Codec.Def(p);
                var line=a[2+(int)p];
                string start=p.ToString()+"=";
                if(!line.StartsWith(start,StringComparison.Ordinal)||line.Length!=start.Length+2*d.Size)
                    throw new InvalidDataException("预设内容不完整");
                byte[] b=new byte[d.Size];
                for(int i=0;i<b.Length;i++)
                    if(!byte.TryParse(line.Substring(start.Length+i*2,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out b[i]))
                        throw new InvalidDataException("预设格式错误");
                s.Set(p,b);
            }
            return new Setup(s,g);
        }
        public static string[] Files(string dir)
        {
            if(!Directory.Exists(dir)) return new string[0];
            return Directory.GetFiles(dir,"*.nt1").OrderByDescending(x=>File.GetLastWriteTimeUtc(x)).ToArray();
        }
        public static string NewPath(string name)
        {
            name=name.Trim();
            if(name.Length==0||name.Length>45||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")
              || System.Text.RegularExpressions.Regex.IsMatch(name.Split('.')[0].TrimEnd().ToUpperInvariant(),@"^(?:CON|AUX|NUL|PRN|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³])$"))
                throw new InvalidDataException("名称须为 1 到 45 个有效字符");
            string path=Path.Combine(Presets,name+".nt1");
            if(File.Exists(path)) throw new IOException("已有同名预设，请换一个名字");
            return path;
        }
    }

    internal static class PresetFactory
    {
        public static readonly string[] Names={"同室近讲","自然人声","清晰通话","温暖播客","原声录音"};
        public static readonly string[] Captions={"近讲，减少同伴串音，用轻压缩收住大声喊话","轻微降低底噪，保留呼吸与尾音","缩小音量起伏，减少停顿时的杂音","轻压缩，略微增强低频与高频","关闭机内音效，保留各项细调数值"};
        // The templates never change Windows mute or device gain.
        public static Setup Make(int i,Setup existing)
        {
            if(i<0||i>=Names.Length) throw new ArgumentOutOfRangeException();
            if(i==0)
            {
                var game=existing.Copy();
                Quick.GamingGate(game.Dsp,-34,3);
                game.Dsp[Param.Filter]=1;
                Quick.LightCompression(game.Dsp);
                game.Dsp[Param.Bright]=0;
                game.Dsp[Param.Bass]=0;
                return game;
            }
            if(i==4)
            {
                var dry=existing.Copy();
                foreach(var p in new[]{Param.Gate,Param.Comp,Param.Bright,Param.Bass,Param.Filter})dry.Dsp[p]=0;
                return dry;
            }
            var s=existing.Dsp.Copy();
            s[Param.Gate]=1;s[Param.Filter]=1;
            s[Param.Threshold]=i==2?-40:i==3?-46:-49;
            s[Param.Attack]=i==2?6:12;
            s[Param.Hold]=i==2?155:220;
            s[Param.Release]=i==2?190:310;
            s[Param.Attenuation]=i==2?36:i==3?22:14;
            s[Param.Hysteresis]=i==2?5:4;
            s[Param.Comp]=i==1?0:1;
            s[Param.Bright]=i==1?0:1;
            s[Param.Bass]=i==3?1:0;
            if(i==2||i==3)
            {
                s[Param.CompThreshold]=i==2?-22:-20;
                s[Param.Ratio]=i==2?2.6:2;s[Param.Makeup]=i==2?1.5:1;
                s[Param.CompAttack]=3;s[Param.CompRelease]=90;
                s[Param.Mix]=i==2?23:15;s[Param.Tone]=3400;
            }
            if(i==3){s[Param.Drive]=20;s[Param.BassFreq]=90;}
            return new Setup(s,existing.Gain);
        }
    }

    // Partial writes are compensated in reverse order. Muting is never changed by a preset.
    internal static class Transaction
    {
        public static void Apply(IPort port, State before, State desired)
        {
            var changed=Codec.Keys.Where(p=>!before.EqualsAt(desired,p))
                .OrderBy(p=>Codec.Def(p).Unit=="开关" ? (desired.On(p) ? 2:0) : 1).ToList();
            var touched=new List<Param>();
            foreach(Param p in changed)
            {
                Codec.Validate(p,desired.Raw(p));
                if(!before.Raw(p).SequenceEqual(port.Read(p)))
                    throw new InvalidOperationException("设备参数已被其他应用更改，请重新读取");
            }
            try
            {
                foreach(Param p in changed)
                {
                    touched.Add(p);
                    port.Write(p,desired.Raw(p));
                    if(!desired.Raw(p).SequenceEqual(port.Read(p)))
                        throw new IOException(Codec.Def(p).Label+"写入后读回不一致");
                }
            }
            catch(Exception ex)
            {
                bool restored=true;
                touched.Reverse();
                foreach(Param p in touched)
                {
                    try
                    {
                        var actual=port.Read(p);
                        if(actual.SequenceEqual(before.Raw(p))) continue;
                        if(!actual.SequenceEqual(desired.Raw(p))) {restored=false;continue;}
                        port.Write(p,before.Raw(p));
                        if(!before.Raw(p).SequenceEqual(port.Read(p))) restored=false;
                    }
                    catch {restored=false;}
                }
                throw new IOException(ex.Message+(restored?"，本次改动已撤回":"，未能确认完全恢复，请检查备份"),ex);
            }
        }
        public static Setup Apply(Hid h,Audio a,Setup before,Setup desired,string recovery)
        {
            if(Hid.OtherEditor()) throw new IOException("请先退出其他 RØDE 调音软件");
            var info=a.Read();
            if(before.Dsp.Changes(desired.Dsp)>0&&!info.Compatible) throw new IOException("请先在 Windows 中选择 48 kHz、24 位");
            if(Math.Abs(info.Gain-before.Gain)>.01) throw new IOException("增益已变化，请先重新读取");
            if(desired.Gain<info.Min||desired.Gain>info.Max||double.IsNaN(desired.Gain))
                throw new IOException("增益超出麦克风范围");
            if(before.Changes(desired)==0)return before.Copy();
            var actual=Setup.Read(h,a);
            if(actual.Changes(before)!=0) throw new IOException("设备参数已变化，请重新读取后再应用");
            Profiles.Save(recovery,actual);
            Apply(h,before.Dsp,desired.Dsp);
            bool gainAttempted=false;
            try
            {
                if(Math.Abs(desired.Gain-before.Gain)>.01)
                {
                    if(Math.Abs(a.Read().Gain-before.Gain)>.01)throw new IOException("增益被其他应用更改");
                    gainAttempted=true;
                    a.SetGain(desired.Gain);
                }
                var check=Setup.Read(h,a);
                if(check.Changes(desired)!=0) throw new IOException("写入后设备状态发生变化");
                return check;
            }
            catch(Exception ex)
            {
                bool ok=true;
                try
                {
                    if(gainAttempted && Math.Abs(a.Read().Gain-desired.Gain)<.01) a.SetGain(before.Gain);
                }
                catch {ok=false;}
                try
                {
                    Apply(h,desired.Dsp,before.Dsp);
                    if(Setup.Read(h,a).Changes(before)!=0)ok=false;
                }
                catch {ok=false;}
                throw new IOException(ex.Message+(ok?"，已恢复":"，请检查恢复备份"),ex);
            }
        }
    }
}
