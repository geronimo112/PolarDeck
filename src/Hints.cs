using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    // Reference marks are original NT1 VoxLab targets. The listening suggestions below are starting points.
    internal sealed class Hint
    {
        public readonly string Title,Meaning,Try,Effect;
        Hint(string title,string meaning,string trial,string effect)
        {Title=title;Meaning=meaning;Try=trial;Effect=effect;}

        public static Hint For(Definition d)
        {
            if(d.Group==5)return new Hint("输入增益",
                "控制麦克风送出的信号大小。人声和周围的声音会一起变大或变小。",
                "正常说话时，较响的字可以落在 −18 至 −12 dBFS。每次调 1 至 2 dB，应用后再看峰值。",
                "大声时尽量低于 −6 dBFS。接近 0 容易失真，声音已经失真时，后面的压缩器很难补救。");
            if(d.Group==9)
            {
                if(d.Index==0)return new Hint("厚度","开启低频增强，让声音更饱满。每加 10 格，增强量增加 9 个百分点。",
                    "近讲时可以从 10 到 25 试起，声音偏薄再慢慢增加。","太多会突出低沉的气流和桌面震动，让字句听起来发闷。");
                if(d.Index==1)return new Hint("亮度","开启高频激励，让发音和口型的细节更明显。每加 10 格，混合量增加 9 个百分点。",
                    "希望稍微清晰一点，可以从 10 到 25 试起。","调高会同时突出齿音和口水声。听到刺耳的“丝”声时往回调。");
                return new Hint("力度","同时调节噪声门与压缩器。每加 10 格，开门阈值升 1 dB，关门衰减增加 1.3 dB。",
                    "同样的 10 格还会让压缩阈值降低 1.6 dB，补偿增加 0.3 dB。想比较差别，可以先试 30 和 70。",
                    "调高后停顿更静、音量更平。过高容易漏掉轻声。关闭联动后，只调整噪声门。");
            }
            foreach(Param key in Codec.Keys)if(Object.ReferenceEquals(Codec.Def(key),d))return For(key);
            return new Hint(d.Label,d.Tip,"","");
        }
        public static Hint For(Param key)
        {
            switch(key)
            {
                case Param.Gate:return new Hint("噪声门","说话时打开，停顿时把较小的声音压低。它根据音量判断，无法识别说话的人。",
                    "先让开门阈值高于环境声，同时低于自己的轻声。衰减可以从 15 至 25 dB 试起。",
                    "门槛太高会漏字，太低会被旁边的声音触发。两个人同时讲话时，它无法单独滤除其中一人。");
                case Param.Threshold:return new Hint("噪声门 · 开门阈值","声音超过这个值才开门。−35 dB 比 −40 dB 高，开门更难。",
                    "先找出不想收进来的声音的峰值，在它上方留约 3 至 6 dB。比如干扰最高到 −40，可以试 −36 dB。",
                    "轻声开不了门就降低 1 至 2 dB。若两种声音差不多大，先调整麦克风位置。");
                case Param.Hysteresis:return new Hint("噪声门 · 开关差值","关门线比开门线低多少。例如开门 −38 dB、差值 3 dB，声音降到 −41 dB 以下才准备关门。",
                    "可以先试 2 至 4 dB。音量在门限附近起伏时，适当加大能减少反复开关。",
                    "差值太大，周围的声音可能一直高于关门线，让门迟迟关不上。");
                case Param.Attenuation:return new Hint("噪声门 · 关门衰减","门完全关上时降低的音量。衰减 20 dB，会把 −50 dBFS 的底噪压到约 −70 dBFS。",
                    "想保留自然的房间声可以试 10 至 20 dB，想让停顿明显安静可以试 35 至 50 dB。",
                    "太大会听出明显的静音切换。若干扰声已经把门打开，继续加大衰减没有用。");
                case Param.Attack:return new Hint("噪声门 · 启动时间","声音过线后，门从压低状态恢复到正常音量需要多久。1 ms 是千分之一秒。",
                    "短促的发音可试 3 至 10 ms。想让开头柔和一些，可试 15 至 30 ms。",
                    "太慢容易吞掉第一个字，太快会让背景声突然冒出来。字头还是缺失时也要检查开门阈值。");
                case Param.Hold:return new Hint("噪声门 · 保持时间","低于关门线之后，继续把门完全打开多久。和后面的渐弱时间分开计算。",
                    "连续说话可试 100 至 200 ms。希望短暂停顿就安静，可以试 50 至 100 ms。",
                    "太短容易在字与字之间关门，太长会让停顿后的环境声多留一会儿。");
                case Param.Release:return new Hint("噪声门 · 释放时间","保持结束后，背景声从正常音量逐渐降到所设衰减量需要多久。",
                    "自然的句尾可以试 150 至 300 ms。想收得干净一些，可试 80 至 150 ms。",
                    "太快会切掉尾音，太慢会拖着底噪。先听一句话的末尾，再小幅调整。");
                case Param.Comp:return new Hint("压缩器","降低较响的片段，减小轻声和大声之间的差距。它本身不会分离人声和背景声。",
                    "先试轻压缩，压缩比约 2∶1，补偿 0 dB。用相同音量比较开启和关闭。",
                    "原本音量就平稳可以关闭。压得太多容易显得扁平，补偿过多还会抬高底噪。");
                case Param.CompThreshold:return new Hint("压缩器 · 压缩阈值","从多大的声音开始压缩。数值越低，例如从 −18 调到 −24 dB，越多音节会受到影响。",
                    "平常峰值约 −15 dBFS 时，只想收住大声可从 −15 至 −12 dB 试起。想稍微平稳些可以试 −18 至 −22 dB。",
                    "阈值过低会一直压着声音。听起来不够自然时，先提高 2 至 3 dB 再比较。");
                case Param.Ratio:return new Hint("压缩器 · 压缩比","只压缩超过阈值的部分。假设持续超过 6 dB，2∶1 会压低 3 dB，3∶1 会压低 4 dB。",
                    "想保留自然起伏可试 1.5∶1 至 2∶1。音量忽大忽小可试 2.5∶1 至 3∶1。",
                    "比值越高，较响的字越平。过高容易失去语气变化。低于压缩阈值时，提高比值影响很小。");
                case Param.CompAttack:return new Hint("压缩器 · 启动时间","声音超过压缩阈值后，多快开始压低。它控制的是响声的开头。",
                    "0.5 至 2 ms 可以较快压住突发声。3 至 6 ms 会多保留一点字头的力度。",
                    "太快可能让发音失去冲劲，太慢则会放过尖峰。输入已经过载时要先降低增益。");
                case Param.CompRelease:return new Hint("压缩器 · 释放时间","声音变轻后，压缩器多快恢复原来的增益。",
                    "说话可从 80 至 150 ms 试起。20 至 50 ms 恢复较快，适合短促的起伏。",
                    "太快会听出音量一涨一落，太慢会连带压低下一个轻声。");
                case Param.Makeup:return new Hint("压缩器 · 补偿增益","把压缩后的整体音量再抬高，较轻的字和背景声也会一起变响。",
                    "先设为 0 dB。比较开关压缩器前后的音量，确实偏轻时每次加 0.5 至 1 dB。",
                    "补偿过多会让底噪更显眼，还可能使峰值接近 0 dBFS。它与麦克风输入增益是两项设置。");
                case Param.Bass:return new Hint("低频增强","让偏薄的人声多一点厚度。",
                    "近距离说话通常已有不少低频。可以先关闭作对照，再试 10% 至 20% 的增强量。",
                    "过多会让声音发闷。低频轰鸣明显时，先检查高通和摆位。");
                case Param.Drive:return new Hint("低频增强 · 增强量","决定低频增强得有多明显。",
                    "近讲可以先试 10% 至 20%。声音较薄时，逐次增加 5 个百分点。",
                    "过多会放大低沉的气流声，掩盖发音细节。觉得浑浊就往回调。");
                case Param.BassFreq:return new Hint("低频增强 · 增强频率","选择低频增强主要作用的位置。频率越低，听感越偏低沉。",
                    "80 至 110 Hz 可增加低沉感。120 至 160 Hz 更容易听出人声厚度的变化。",
                    "调得太高，部分声音可能发闷。若没有明显变化，也要检查高通是否削掉了这个频段。");
                case Param.Bright:return new Hint("高频激励","增强人声细节，让发音听起来更明亮。",
                    "先从 10% 至 20% 的混合量试起，再用同一句话比较开关前后。",
                    "过多容易突出齿音、呼吸声和键盘声。声音已经清楚时可以关掉。");
                case Param.Mix:return new Hint("高频激励 · 混合量","控制处理后的高频细节混入多少。",
                    "希望稍微清晰一些，可以从 10% 至 20% 开始，每次增加 5 个百分点。",
                    "“丝、是、细”等字明显刺耳时，先减小混合量，再考虑改变激励频率。");
                case Param.Tone:return new Hint("高频激励 · 激励频率","调整激励主要从哪个频段开始突出细节。",
                    "可以先试 3000 至 4000 Hz。向低处调会影响更多发音细节，向高处调更偏向明亮感。",
                    "太低容易显得生硬，太高可能让齿音更明显。小幅移动并听同一句话更容易比较。");
                case Param.Filter:return new Hint("高通滤波","保留较高的频率，减弱低频震动、空调和气流声。",
                    "人声可先试 75 Hz。桌面震动明显可以比较 150 Hz，想保留完整低频可关闭。",
                    "截止频率越高，人声越容易变薄。它无法消除旁边的说话声。");
            }
            throw new ArgumentOutOfRangeException("key");
        }
        public static string Mark(Definition d,double? target)
        {
            if(!target.HasValue)return null;
            string unit=String.IsNullOrEmpty(d.Unit)?"":d.Unit=="∶1"||d.Unit=="%"?d.Unit:" "+d.Unit;
            return "默认值  "+target.Value.ToString("0.##",CultureInfo.InvariantCulture)+unit;
        }
        public FrameworkElement Content(string mark)
        {
            var body=U.V(U.Text(Title,14,"Ink",true),U.Above(U.Paragraph(Meaning,13,"Ink"),6),
                U.Above(U.Paragraph(Try,13,"Muted"),8),U.Above(U.Paragraph(Effect,13,"Muted"),8));
            if(mark!=null){body.Children.Add(U.Rule(9));body.Children.Add(U.Text(mark,12.5,"Blue",true));}
            body.Width=296;
            return body;
        }
        public void Attach(FrameworkElement owner,string mark=null)
        {
            string help=Meaning+" "+Try+" "+Effect+(mark!=null?" "+mark:"");
            AutomationProperties.SetHelpText(owner,help);
            ToolTipService.SetShowDuration(owner,30000);
            ToolTipService.SetInitialShowDelay(owner,450);
            ToolTipService.SetBetweenShowDelay(owner,180);
            owner.ToolTip=new ToolTip{Content=new LazyBody(this,mark)};
        }
        sealed class LazyBody : Decorator
        {
            readonly Hint hint;
            readonly string mark;
            internal LazyBody(Hint hint,string mark){this.hint=hint;this.mark=mark;}
            protected override Size MeasureOverride(Size size)
            {
                if(Child==null)Child=hint.Content(mark);
                return base.MeasureOverride(size);
            }
        }
    }
}
