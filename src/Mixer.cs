using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        public Setup CurrentDraft {get{return draft.Copy();}}
        Knob Field(Param key,string color="Blue",bool inline=false)
        {
            var k=new Knob(Codec.Def(key),delegate{return draft.Dsp[key];},
                delegate(double v){if(draft.Dsp.ChangeIfDifferent(key,v))Edit(true);},
                delegate{return !draft.Dsp.EqualsAt(original.Dsp,key);},EndField,color,inline,Quick.Reference(key));
            knobs.Add(k);
            return k;
        }
        void EndField()
        {
            if(chart!=null&&chart.GateFocus&&!chart.Dragging)
            {
                chart.AnchorGate(false);chart.InvalidateVisual();
            }
            ArmLive();
        }
        Knob Gain()
        {
            var d=new Definition(5,0,0,"输入增益","dB",info.Min,info.Max,info.Step,
                "调整这支麦克风的 Windows 硬件增益。留出余量，避免大声说话时达到 0 dB。");
            var k=new Knob(d,delegate{return draft.Gain;},delegate(double v){if(Math.Abs(draft.Gain-v)>.01){draft.Gain=v;Edit(true);}},
                delegate{return Math.Abs(draft.Gain-original.Gain)>.01;},ArmLive,"Blue",true);
            knobs.Add(k);
            return k;
        }
        ToggleButton Switch(Param key)
        {
            var s=U.Switch(Codec.Def(key).Label,draft.Dsp.On(key),delegate(bool v){draft.Dsp[key]=v?1:0;Edit(true);});
            Hint.For(key).Attach(s);
            updates.Add(delegate{s.IsChecked=draft.Dsp.On(key);});
            return s;
        }
        FrameworkElement HPF(string title="高通滤波")
        {
            var caption=U.Text(title,14,"Ink");Hint.For(Param.Filter).Attach(caption);
            Action<int> sync;
            var b=U.Segments(new[]{"关闭","75 Hz","150 Hz"},(int)draft.Dsp[Param.Filter],
                delegate(int i){draft.Dsp[Param.Filter]=i;Edit(true);},out sync);
            b.Width=228;Hint.For(Param.Filter).Attach(b);
            updates.Add(delegate{sync((int)draft.Dsp[Param.Filter]);caption.Foreground=U.B(draft.Dsp.EqualsAt(original.Dsp,Param.Filter)?"Ink":"Blue");});
            return U.Row(caption,b);
        }
        static string Db(double v){return v<=-119 ? "−∞" : v.ToString("0.0").Replace('-','−');}
        FrameworkElement MonitorCard(bool comp,bool full=false)
        {
            var key=comp?Param.CompThreshold:Param.Threshold;
            var enable=comp?Param.Comp:Param.Gate;
            bool guide=page==Page.Main;
            var c=chart=new LevelPlot{Data=history,Seconds=prefs.Seconds,Height=guide?268:full?228:232,Comp=comp,Paused=paused,Guide=guide,GateFocus=prefs.GateFocus};
            c.Change=delegate(double v){if(draft.Dsp.ChangeIfDifferent(key,v))Edit(true);};
            c.EndDrag=ArmLive;
            var title=U.Text(comp?"动态电平":"输入电平",14.5,"Ink",true);
            var state=U.Text("",12,"Green",true);
            var badge=U.Box(state,"Clear",0,0,0);
            var a=U.Text("—",14,"Ink",true);var b=U.Text("—",14,"Ink",true);
            a.Width=49;b.Width=49;
            var beforeLabel=U.Text("处理前",12,"Muted");
            var afterLabel=U.Text("处理后",12,"Muted");
            var dbPost=U.H(U.Right(U.Dot("PlotOut",8),6),U.Right(afterLabel,7),b);
            var legends=U.H(U.Right(U.Dot("PlotIn",8),6),U.Right(beforeLabel,7),a,U.Space(dbPost,6,0,2,0),U.Text("dBFS",11,"Dim"));
            var span=U.Segments(new[]{"12 秒","24 秒"},prefs.Seconds==12?0:1,delegate(int i){
                c.Seconds=prefs.Seconds=i==0?12:24;SavePrefs();c.InvalidateVisual();});
            span.Width=105;
            var zoom=U.Segments(new[]{"门限","全幅"},info.Compatible&&prefs.GateFocus?0:1,delegate(int i){
                c.GateFocus=prefs.GateFocus=i==0;c.AnchorGate(false);c.InvalidateVisual();SavePrefs();});
            zoom.Width=92;zoom.IsEnabled=info.Compatible;
            zoom.ToolTip=comp?"门限视图放大压缩阈值附近的声音。全幅显示整体电平。":"门限视图放大开门和关门之间的区域。全幅显示整体电平。";
            Button freeze=null;
            freeze=U.IconBtn(paused?"play":"pause",paused?"继续曲线":"暂停曲线",delegate{
                paused=!paused;
                if(!paused)history.Clear();
                Sync();
                c.InvalidateVisual();UpdatePolling();
            },"Clear","Muted",16);
            var header=U.Row(U.H(U.Right(title,10),badge),U.H(U.Right(legends,10),U.Right(zoom,8),U.Right(span,5),freeze));
            var hint=U.Text("",12,"Dim");
            var peakText=U.Text("近 3 秒峰值     — dBFS",12.5,"Muted",true);
            var help=U.IconBtn("info","如何手动调节输入增益",GainGuide,"Clear","Dim",14);
            help.Width=25;help.Height=help.MinHeight=18;
            var guideRow=U.Row(U.H(U.Right(U.Dot("TargetKey",8),7),U.Right(U.Text("说话峰值  −18 至 −12 dBFS",12.5,"Muted"),19),
                U.Text("大声尽量低于 −6 dBFS",12.5,"Dim"),help),peakText);
            guideRow.ToolTip="调节输入增益时，切到全幅看灰线的峰值。停顿和轻声低于绿色区域很正常。\n近 3 秒也会计入键盘或同伴的声音。修改增益后点应用，再看实际电平。";
            Action updatePeak=delegate{
                double peak=online&&!info.Muted&&!history.BetweenSegments?VoiceRange.Peak(history.Series):-120;
                string msg=VoiceRange.Message(peak);
                if(peak<=-119)msg="";
                if(!online)msg="离线";else if(info.Muted)msg="已静音";else if(paused)msg="已暂停";
                else if(Math.Abs(original.Gain-draft.Gain)>.01)msg="增益待应用";
                string label=peak<=-119?"—":Db(peak);
                peakText.Text=(msg==""?"":msg+"    ")+"近 3 秒峰值   "+label+" dBFS";
                peakText.Foreground=U.B(VoiceRange.Color(peak));
            };
            var source=U.Text("",12,"Dim");
            double last=-1,lastActive=-1;
            int stage=-1;
            Action update=delegate{
                c.Active=draft.Dsp.On(enable);
                c.Pending=!original.Dsp.EqualsAt(draft.Dsp,key)||!original.Dsp.EqualsAt(draft.Dsp,enable)
                    ||!comp&&!original.Dsp.EqualsAt(draft.Dsp,Param.Hysteresis);
                c.Online=online;c.Muted=info.Muted;
                if(c.Paused!=paused)
                {
                    c.Paused=paused;
                    freeze.Content=U.Icon(paused?"play":"pause","Muted",16);
                    freeze.ToolTip=paused?"继续曲线":"暂停曲线";
                    AutomationProperties.SetName(freeze,freeze.ToolTip.ToString());
                }
                c.Threshold=draft.Dsp[key];c.Gap=draft.Dsp[Param.Hysteresis];
                int next=info.Compatible?MeterSource.Select(original.Dsp,comp?0:1):4;
                if(next!=stage)
                {
                    stage=next;c.Stage=stage;lastActive=-1;
                    if(history.Stage!=stage)history.Clear();
                    source.Text=stage==4?"Windows 峰值":MeterSource.Label(stage)+"前后";
                    dbPost.Visibility=stage==4?Visibility.Collapsed:Visibility.Visible;
                    string prefix=stage==1?"门":stage==0?"压缩":stage==2?"激励":"增强";
                    beforeLabel.Text=stage==4?"系统峰值":prefix+"前";
                    afterLabel.Text=prefix+"后";
                    legends.ToolTip=source.Text+"的峰值。设备返回的两条曲线仅反映所标处理环节。";
                    a.Text=b.Text="—";
                }
                c.ShowThreshold=info.Compatible;
                c.AnchorGate(knobs.Any(k=>k.Dragging));
                if(guide)updatePeak();
                bool off=!original.Dsp.On(enable);
                if(!online||info.Muted||off||history.Series.Count==0||history.BetweenSegments||stage!=1||comp)
                    state.Text=info.Muted?"已静音":!online?"离线":off?(comp?"压缩器关闭":"噪声门关闭"):comp?"压缩开启":"噪声门";
                state.Foreground=U.B(off||!online||info.Muted||state.Text=="门已关"?"Dim":"Green");
                badge.Background=U.B("Clear");
                c.EmptyText=null;
                hint.Text=stage==4?"仅显示系统提供的峰值，空闲时可能无信号":
                    comp?"拖动实线调整压缩阈值":String.Format("开门 {0:0.0} dB　 关门 {1:0.0} dB　 差值 {2:0.0} dB",c.Threshold,c.Threshold-c.Gap,c.Gap);
                if(c.Pending)hint.Text="门限线为预览，曲线仍来自麦克风当前设置";
                if(!c.Active)hint.Text=(comp?"压缩器":"噪声门")+"已关闭，灰线仅供调整";
                if(info.Muted)hint.Text="已暂停刷新，取消静音后继续";
                if(!online||info.Muted||history.BetweenSegments||history.Series.Count==0)
                {
                    a.Text=b.Text="—";last=lastActive=-1;
                }
                c.InvalidateVisual();
            };
            updates.Add(update);
            meterView=delegate(Sample p)
            {
                if(p.Stage!=stage)return;
                if(p.Input>-119)lastActive=p.Time;
                if(p.Time-last>=.125)
                {
                    a.Text=Db(p.Input);b.Text=Db(p.Output);
                    if(guide)updatePeak();
                    if(stage==1&&!comp)
                    {
                        bool closed=(p.Auxiliary<-47&&p.Input-p.Output>1);
                        state.Text=closed?"门已关":p.Auxiliary>-1?"门已开":"过渡中";
                        state.Foreground=U.B(closed?"Dim":"Green");
                        badge.Background=U.B("Clear");
                    }
                    c.EmptyText=stage==4 && (lastActive<0||p.Time-lastActive>1.5)?"当前无系统电平，打开语音应用或启用噪声门":null;
                    last=p.Time;
                }
                c.InvalidateVisual();
            };
            if(guide)title.ToolTip="灰线和蓝线是当前机内处理环节的输入与输出，未计入语音应用内部处理。可拖动开门阈值。";
            return U.Card(U.V(header,U.Above(c,11),U.Above(guide?guideRow:U.Row(hint,source),5)),20,16);
        }
        void PreviewLight()
        {
            var s=draft.Copy();
            Quick.LightCompression(s.Dsp);
            Preview(s,"轻压缩");
        }
        FrameworkElement CompressorBar()
        {
            var line=U.Text("",12.5,"Dim");
            var button=U.Btn("轻压缩",PreviewLight,"Control","Ink","只压低突然变大的声音，不抬高整体音量");
            var more=U.Btn("详细设置…",delegate{Navigate(Page.Compressor,true);},"Clear","Blue","查看压缩参数和响应曲线");
            var label=U.H(U.Right(U.Text("压缩器",15,"Ink",true),12),Switch(Param.Comp),U.Space(line,18,0,0,0));
            updates.Add(delegate{
                var s=draft.Dsp.Copy();Quick.LightCompression(s);
                bool light=s.Changes(draft.Dsp)==0;
                button.IsEnabled=!light;button.Content=light?"已选轻压缩":"轻压缩";
                line.Text=light?"大声时柔和压低，平时保持自然":draft.Dsp.On(Param.Comp)?
                    String.Format("阈值 {0:0.#} dB   ·   {1:0.##}∶1",Codec.Def(Param.CompThreshold).Readout(draft.Dsp[Param.CompThreshold]),draft.Dsp[Param.Ratio]):"让突然的喊话更柔和";
            });
            return U.Row(label,U.H(U.Right(button,6),more));
        }
        void Overview(StackPanel body)
        {
            body.Children.Add(MonitorCard(false));
            body.Children.Add(U.Rule(11));
            var m=U.Switch("立即静音 Windows 录音端点",info.Muted,delegate(bool v){ToggleMute();});
            updates.Add(delegate{m.IsChecked=info.Muted;m.IsEnabled=CanChange;});
            var mute=U.H(U.Right(U.Text("静音",14),12),m);
            var gain=Gain();
            body.Children.Add(U.Row(U.Right(gain,29),mute));
            body.Children.Add(U.Above(HPF(),7));
            body.Children.Add(U.Rule(10));
            var more=U.Btn("详细设置…",delegate{Navigate(Page.Gate,true);},"Clear","Blue","单独设置噪声门的速度和开关差值");
            var head=U.Row(U.H(U.Right(U.Text("噪声门",15,"Ink",true),12),Switch(Param.Gate)),more);
            body.Children.Add(head);
            body.Children.Add(U.Above(Field(Param.Threshold,"Blue",true),7));
            body.Children.Add(U.Above(Field(Param.Attenuation,"Blue",true),2));
            body.Children.Add(U.Rule(11));
            body.Children.Add(CompressorBar());
        }
        void GatePage(StackPanel body)
        {
            body.Children.Add(MonitorCard(false,true));
            Action<int> selectMode;
            var modes=U.Segments(new[]{"轻柔","平衡","强力"},-1,delegate(int i)
            {
                var s=draft.Copy();Quick.GateProfile(s.Dsp,i);
                Preview(s,"已调整衰减与开关速度，保留开门阈值");
            },out selectMode);
            updates.Add(delegate{
                int current=-1;
                for(int i=0;i<3;i++){var s=draft.Dsp.Copy();Quick.GateProfile(s,i);if(s.Changes(draft.Dsp)==0)current=i;}
                selectMode(current);
            });
            modes.Width=194;
            modes.ToolTip="只调整噪声门，保留你的开门阈值和其他音色设置";
            var a=U.V(U.Row(U.Label("gate","门限与衰减","Green","GreenWash"),Switch(Param.Gate)),
                 U.Above(Field(Param.Threshold),15),U.Above(Field(Param.Hysteresis),9),U.Above(Field(Param.Attenuation),9));
            var b=U.V(U.Row(U.Text("响应与力度",15,"Ink",true),modes),
                 U.Above(Field(Param.Attack),13),U.Above(Field(Param.Hold),9),U.Above(Field(Param.Release),9));
            body.Children.Add(U.Rule(10));
            body.Children.Add(U.Cols(38,U.Card(a),U.Card(b)));
            body.Children.Add(U.Above(U.Paragraph("字头不清楚可以降低开门阈值，尾音被切掉就加长保持时间。有同伴在身边时，可以分开测量两个人的声音。",12.5,"Dim"),13));
            var game=U.Btn("同室近讲",delegate{
                var s=draft.Copy();Quick.GamingGate(s.Dsp,-34,3);
                Preview(s,"同室近讲，只调噪声门");
            },"Control","Ink","只调整噪声门，不改动增益和音色");
            body.Children.Add(U.Above(U.Row(U.Text("只调整噪声门",13,"Muted"),game),10));
        }
        void CompressorPage(StackPanel body)
        {
            body.Children.Add(MonitorCard(true));
            var curve=new Curve{Height=88};
            updates.Add(delegate{
                curve.Threshold=draft.Dsp[Param.CompThreshold];curve.Ratio=draft.Dsp[Param.Ratio];curve.Makeup=draft.Dsp[Param.Makeup];
                curve.Enabled=draft.Dsp.On(Param.Comp);curve.InvalidateVisual();
            });
            var left=U.Card(U.V(U.Row(U.Label("comp","动态控制","Purple","PurpleWash"),Switch(Param.Comp)),
                U.Above(Field(Param.CompThreshold,"Purple"),16),U.Above(Field(Param.Ratio,"Purple"),11),U.Above(Field(Param.Makeup,"Purple"),11)));
            var right=U.Card(U.V(U.Row(U.Text("响应时间",16,"Ink",true),U.Text("压缩曲线示意",12,"Dim")),
                U.Above(curve,12),U.Above(Field(Param.CompAttack),10),U.Above(Field(Param.CompRelease),6)));
            body.Children.Add(U.Rule(11));
            body.Children.Add(U.Cols(38,left,right));
            var help=U.Paragraph("说话时可以先试轻压缩。声音超过阈值 6 dB 时，按 2∶1 计算会压低约 3 dB。补偿会同时抬高底噪，建议先用 0 dB。",12.5,"Dim");
            body.Children.Add(U.Above(U.Row(U.Right(help,18),U.Btn("使用轻压缩",PreviewLight)),16));
        }
        void TonePage(StackPanel body)
        {
            body.Children.Add(U.Text("高通滤波",15,"Ink",true));
            body.Children.Add(U.Above(U.Paragraph("减少空调、脚步和桌面传来的低频轰鸣。75 Hz 适合近距离说话，150 Hz 会让声音更薄。",13,"Dim"),6));
            body.Children.Add(U.Above(HPF("截止频率"),15));
            body.Children.Add(U.Rule(21));
            body.Children.Add(TonePanel(true));
            body.Children.Add(U.Rule(21));
            body.Children.Add(TonePanel(false));
        }
        FrameworkElement TonePanel(bool low)
        {
            Param sw=low?Param.Bass:Param.Bright;
            Param amount=low?Param.Drive:Param.Mix, freq=low?Param.BassFreq:Param.Tone;
            string note=low?"让人声更饱满。近距离说话时如果声音发闷，可以减小增强量。":
                "让吐字更清晰。如果齿音太明显，可以减小混合量。";
            return U.V(U.H(U.Right(U.Text(Codec.Def(sw).Label,15,"Ink",true),12),Switch(sw)),
                U.Above(U.Paragraph(note,13,"Dim"),4),U.Above(Field(amount,"Blue",true),12),U.Above(Field(freq,"Blue",true),5));
        }
    }
}
