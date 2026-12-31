using System;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    // Capture processing is distinct from the receiver's playback banks and
    // from the Windows default device. Never include it in a HID preset.
    internal sealed class BoomSettings
    {
        internal const int Gate=0,Reduction=1,Clarity=2,Normalization=3,Highpass=4,Equalizer=5;
        internal static readonly int[] Minimum={-70,0,0,0,75};
        internal static readonly int[] Maximum={-20,100,100,100,400};
        internal static readonly string[] Labels={"语音门限","环境降噪","人声清晰度","音量标准化","高通滤波","耳麦均衡器"};
        internal static readonly string[] Bands={"125","250","500","750","1k","2k","3k","4k","5k","6k"};
        internal static readonly string[] Names={"默认","麦克风增强","广播","会议"};
        internal static int[] Curve(int index)
        {
            switch(index)
            {
                case 0:return new int[10];
                case 1:return new[]{0,2,3,4,5,5,5,4,3,1};
                case 2:return new[]{4,4,4,3,-2,-7,-4,-2,-3,-5};
                case 3:return new[]{-8,-7,-5,-3,-1,1,3,2,1,0};
                default:throw new ArgumentOutOfRangeException("index");
            }
        }
        internal int Preset
        {
            get{for(int i=0;i<Names.Length;i++)if(Gains.SequenceEqual(Curve(i)))return i;return -1;}
        }
        internal Guid Endpoint,Container;
        internal bool Bypassed;
        internal bool[] On=new bool[6];
        internal int[] Values=new int[5];
        internal int[] Gains=new int[10];

        internal BoomSettings Copy()
        {
            var result=(BoomSettings)MemberwiseClone();
            result.On=(bool[])On.Clone();result.Values=(int[])Values.Clone();result.Gains=(int[])Gains.Clone();
            return result;
        }
        internal void Validate()
        {
            if(Endpoint==Guid.Empty||Container==Guid.Empty||On==null||On.Length!=6||Values==null||Values.Length!=5||
                Gains==null||Gains.Length!=10||Gains.Any(g=>g< -12||g>12))
                throw new InvalidDataException("耳麦处理参数不完整，请重新读取。");
            for(int i=0;i<Values.Length;i++)
                if(Values[i]<Minimum[i]||Values[i]>Maximum[i])throw new InvalidDataException(Labels[i]+"超出支持范围，已停止调节。");
        }
        internal bool SameTarget(BoomSettings other)
        {
            return other!=null&&Endpoint==other.Endpoint&&Container==other.Container&&Bypassed==other.Bypassed;
        }
        internal bool Same(BoomSettings other)
        {
            return SameTarget(other)&&On.SequenceEqual(other.On)&&Values.SequenceEqual(other.Values)&&Gains.SequenceEqual(other.Gains);
        }
        // Fixed-size local pipe data. No paths, actions or function names are accepted.
        internal void Send(BinaryWriter w)
        {
            Validate();w.Write(Endpoint.ToByteArray());w.Write(Container.ToByteArray());w.Write(Bypassed);
            foreach(bool b in On)w.Write(b);
            foreach(int v in Values)w.Write(v);
            foreach(int g in Gains)w.Write(g);
        }
        internal static BoomSettings Receive(BinaryReader r)
        {
            var s=new BoomSettings{Endpoint=new Guid(r.ReadBytes(16)),Container=new Guid(r.ReadBytes(16)),Bypassed=r.ReadBoolean()};
            for(int i=0;i<s.On.Length;i++)s.On[i]=r.ReadBoolean();
            for(int i=0;i<s.Values.Length;i++)s.Values[i]=r.ReadInt32();
            for(int i=0;i<s.Gains.Length;i++)s.Gains[i]=r.ReadInt32();
            s.Validate();return s;
        }
        internal void Backup(){BoomFiles.Save(this);}
    }

    internal interface IBoomControl
    {
        BoomSettings Read();
        void Switch(int index,bool on);
        void Level(int index,int value);
        void Curve(int[] gains);
    }

    internal static class BoomTransaction
    {
        internal static BoomSettings Apply(IBoomControl source,BoomSettings expected,BoomSettings target,Action<BoomSettings> backup)
        {
            expected.Validate();target.Validate();
            var live=source.Read();live.Validate();
            if(!live.Same(expected)||!live.SameTarget(target))
                throw new IOException("耳麦或输入设置已变化，请核对重新读取的值。");
            if(live.Bypassed)throw new IOException("Windows 已关闭此耳麦的音频增强。");
            if(live.Same(target))return live;
            backup(live.Copy());
            try
            {
                Set(source,live,target);
                var actual=source.Read();actual.Validate();
                if(!actual.Same(target))throw new IOException("耳麦处理参数回读不一致。");
                return actual;
            }
            catch(Exception ex)
            {
                bool restored=false;
                try
                {
                    var seen=source.Read();seen.Validate();
                    if(live.SameTarget(seen))
                    {
                        // Undo only the exact changes we requested. Do not overwrite
                        // a different program's concurrent edits to unrelated fields.
                        var back=seen.Copy();
                        for(int i=0;i<back.On.Length;i++)
                            if(seen.On[i]==target.On[i])back.On[i]=live.On[i];
                        for(int i=0;i<back.Values.Length;i++)
                            if(seen.Values[i]==target.Values[i])back.Values[i]=live.Values[i];
                        if(seen.Gains.SequenceEqual(target.Gains))back.Gains=live.Gains;
                        Set(source,seen,back);
                        restored=source.Read().Same(live);
                    }
                }
                catch{}
                throw new IOException(restored?"耳麦更改未生效，已核对原设置。":"无法确认耳麦设置已完全恢复，请核对当前值。",ex);
            }
        }
        static void Set(IBoomControl source,BoomSettings from,BoomSettings to)
        {
            for(int i=0;i<from.On.Length;i++)if(from.On[i]&&!to.On[i])source.Switch(i,false);
            for(int i=0;i<from.Values.Length;i++)if(from.Values[i]!=to.Values[i])source.Level(i,to.Values[i]);
            if(!from.Gains.SequenceEqual(to.Gains))source.Curve(to.Gains);
            for(int i=0;i<from.On.Length;i++)if(!from.On[i]&&to.On[i])source.Switch(i,true);
        }
    }
}
