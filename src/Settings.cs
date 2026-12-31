using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        FrameworkElement Setting(string title,string details,FrameworkElement action)
        {
            action.VerticalAlignment=VerticalAlignment.Center;
            return U.Row(U.Right(U.V(U.Text(title,14,"Ink"),U.Above(U.Paragraph(details,12.5,"Dim"),4)),16),action);
        }
        void DevicePage(StackPanel body)
        {
            var format=info==null?"未读取":info.Format;
            var range=info==null?"—":String.Format("{0:0} 至 {1:0} dB，步进 {2:0.#} dB",info.Min,info.Max,info.Step);
            var found=U.Text(online?"已连接":"未连接",13,online?"Green":"Orange",true);
            var title=U.Row(U.Label("mic",ModelName),found);
            var devices=U.Card(U.V(title,U.Rule(12),
                Setting("Windows 默认录音格式",format+"    ·    机内处理需要 48 kHz、24 位",U.Btn("声音设置",SoundSettings)),
                U.Rule(12),Setting("USB 设备",online?"版本标识 0114    ·    "+range:offlineReason,U.Btn("重新读取",Refresh))));
            body.Children.Add(devices);
            var appearance=U.Segments(new[]{"浅色","深色"},prefs.Dark?1:0,delegate(int n){
                prefs.Dark=n==1;SavePrefs();U.Theme(prefs.Dark);BuildShell();});
            appearance.Width=184;
            var rate=U.Segments(new[]{"节能","均衡","流畅"},prefs.Rate,delegate(int n){prefs.Rate=n;UpdatePolling();SavePrefs();});
            rate.Width=230;
            var live=U.Switch("实时应用单项调节",prefs.Live,delegate(bool v){
                prefs.Live=v;CancelLive();deferLive=Dirty;SavePrefs();SyncBottom();
            });
            var resident=U.Switch("后台常驻",prefs.Resident,SetResident);
            var options=U.Card(U.V(U.Label("gear","应用偏好","Purple","PurpleWash"),U.Rule(12),
                Setting("外观","选择调音面板的配色。",appearance),
                U.Rule(12),Setting("后台常驻","关窗后保留在系统托盘。单击图标打开，右键可退出。",resident),
                U.Rule(12),Setting("曲线刷新","每秒 10、20 或 30 次。最小化或收进托盘时暂停。",rate),
                U.Rule(12),Setting("实时应用单项调节","松开滑杆后写入设备。预设、联动和门限测量仍需手动确认。",live)));
            body.Children.Add(U.Above(options,30));
            var help=U.Card(U.V(U.Row(U.Text(Program.VersionText,15,"Ink",true),
                U.H(U.Right(U.Btn("读懂电平",GainGuide),8),U.Right(U.Btn("快捷键",KeysGuide),8),U.Btn("本机数据",OpenFolder))),
                U.Above(U.Paragraph(ReleaseInfo.Portable?"已应用的音效在退出后仍然生效。预设保存在程序旁的 Data 文件夹。":"已应用的音效在退出后仍然生效。预设只保存在这台电脑上。",12.5,"Dim"),10)));
            body.Children.Add(U.Above(help,31));
        }
        void GainGuide()
        {
            var infoBox=U.V(
                U.Text("先看灰线的峰值",15,"Ink",true),
                U.Above(U.Paragraph("保持平常的姿势说几句话。让较响的几个字碰到绿色区域即可，不需要每个字都在里面。停顿时的电平再低也正常。",13.5),6),
                U.Rule(13),
                U.Text("手动调输入增益",15,"Ink",true),
                U.Above(U.Paragraph("正常说话以 −18 至 −12 dBFS 为起点。大声提醒时尽量留在 −6 以下。每次调 1 至 2 dB，应用后再说一句。数字越接近 0，声音越大。",13.5),6),
                U.Rule(13),
                U.Text("突然喊话太响怎么办？",15,"Ink",true),
                U.Above(U.Paragraph("可以试试轻压缩，它会压低较响的部分。调高增益会同时放大同伴的声音。要减少串音，先调整朝向和噪声门。",13.5),6),
                U.Rule(13),
                U.Paragraph("灰线是处理前的输入，蓝线是处理后的输出。门限视图方便细调开关差值。调输入增益时，切到全幅看绿色区域。所有声音都会计入 3 秒峰值。",12.5,"Dim"));
            ShowSheet("如何调到合适的音量",infoBox,490);
        }
        void KeysGuide()
        {
            var v=new StackPanel();
            var keylist=new[]{"Ctrl + 1 … 7","Ctrl + S","Ctrl + Enter","Ctrl + Z","Ctrl + Y","F5","↑  ↓   /   ←  →","Shift + 方向键","Esc","Ctrl + Q"};
            var text=new[]{"切换页面","保存预设","应用更改","放弃草稿或撤销应用","重做","重新读取设备","微调选中的滑杆","滑杆大步调整，门限线精调","关闭当前对话框","退出 PolarDeck"};
            for(int i=0;i<keylist.Length;i++)
            {
                v.Children.Add(U.Row(U.Text(text[i]),U.Box(U.Text(keylist[i],13,"Blue",true),"Inset",6,8,3)));
                if(i+1<keylist.Length)v.Children.Add(U.Rule(8));
            }
            ShowSheet("键盘快捷键",v);
        }

        bool calibrating;
        int phase;
        int calibrationStage;
        double phaseStart,calibrationLast;
        List<double> quietLevels,talkLevels;
        StackPanel calibrationPanel;
        TextBlock calReading,calTimer;
        Border calProgress;
        Grid calTrack;
        DispatcherTimer calWatch;
        void StartGameCalibration(){BeginCalibration(true);}
        void StartCalibration(){BeginCalibration(true);}
        bool gaming;
        void StopMeasuring()
        {
            calibrating=false;
            if(calWatch!=null){calWatch.Stop();calWatch=null;}
            UpdatePolling();
        }
        void BeginCalibration(bool sharedRoom)
        {
            if(!CanChange||info==null||info.Muted||!info.Compatible)return;
            gaming=sharedRoom;
            if(Math.Abs(draft.Gain-original.Gain)>.01)
            {
                Tell("先应用或放弃输入增益的改动，再测门限","Orange");return;
            }
            calibrationStage=MeterSource.Select(original.Dsp,1);
            if(calibrationStage==4)
            {
                ShowSheet("需要麦克风的电平",U.V(U.Paragraph("机内处理已全部关闭，Windows 的峰值不适合测门限。请先启用噪声门并应用，然后再测量。"),
                    U.Above(U.Btn("打开噪声门",delegate{Dismiss();Navigate(Page.Gate,true);},"Primary","White"),20)));
                return;
            }
            quietLevels=new List<double>();talkLevels=new List<double>();
            calibrationPanel=new StackPanel();
            ShowSheet("测量噪声门阈值",calibrationPanel,506,delegate{
                StopMeasuring();phase=0;
                quietLevels=null;talkLevels=null;calibrationPanel=null;
            });
            CalIntro();
        }
        void CalIntro()
        {
            phase=0;StopMeasuring();
            quietLevels.Clear();talkLevels.Clear();
            var box=calibrationPanel;
            box.Children.Clear();
            var modes=U.Segments(new[]{"两人同室","普通环境"},gaming?0:1,delegate(int n){gaming=n==0;CalIntro();});
            box.Children.Add(modes);
            box.Children.Add(U.Above(U.Paragraph(gaming?
                "保持平时说话的姿势。麦克风可以放在嘴角斜下方，金点朝嘴，背面尽量朝同伴。":
                "保持平时说话的姿势和距离，测量期间请不要调节增益。",14),16));
            var step1=U.Row(U.Text(gaming?"1    同伴说话，你保持安静":"1    保持安静，测量底噪",14,"Ink",true),U.Text(gaming?"6 秒":"4 秒",14,"Dim"));
            var step2=U.Row(U.Text(gaming?"2    你说话，同伴保持安静":"2    按平时的音量讲话",14,"Ink",true),U.Text("6 秒",14,"Dim"));
            box.Children.Add(U.Above(U.Box(U.V(step1,U.Rule(13),step2),"Inset",11,16,15),16));
            box.Children.Add(U.Above(U.Paragraph("只读"+MeterSource.Label(calibrationStage)+"前的电平数值，不录音。建议仅涉及噪声门，不改增益、压缩器或音色。",12.5,"Dim"),14));
            box.Children.Add(U.Above(DialogActions(U.Btn(gaming?"开始测同伴":"开始测底噪",delegate{BeginMeasure(false);},"Primary","White")),19));
        }
        void BeginMeasure(bool talk)
        {
            if(!CanChange||info==null||info.Muted||!info.Compatible||calibrationPanel==null){Dismiss();return;}
            StopMeasuring();
            (talk?talkLevels:quietLevels).Clear();
            phase=talk?2:1;calibrating=true;
            var box=calibrationPanel;box.Children.Clear();
            string heading=talk?"请你正常说话":gaming?"请同伴说话":"保持安静";
            box.Children.Add(U.Text(phase+" / 2    "+heading,17,"Ink",true));
            box.Children.Add(U.Above(U.Paragraph(talk?
                "“窗外的雨已经停了。我们去散个步，回来再喝杯茶。” 最后一句可以轻一点。":
                gaming?"请同伴用平时的音量连续说几句，包含他稍大声的提醒。这一段你先别说话。":
                "先别说话，尽量别碰键盘或麦克风。",14),10));
            calReading=U.Text("准备中",21,"Ink",true);
            calTimer=U.Text("",15,"Muted");
            calProgress=new Border{Background=U.B("Blue"),CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Left,Width=0};
            calTrack=new Grid{Height=7};
            calTrack.Children.Add(U.Box(null,"Control",5,0,0));calTrack.Children.Add(calProgress);
            box.Children.Add(U.Above(U.Row(calReading,calTimer),22));
            box.Children.Add(U.Above(calTrack,14));
            box.Children.Add(U.Above(U.Btn("停止测量",CalIntro),22));
            phaseStart=calibrationLast=Clock.Now;
            calWatch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
            calWatch.Tick+=delegate{
                if(calibrating&&Clock.Now-calibrationLast>1.8)CalFailed("电平中断。请检查麦克风和 USB 连接。");
            };
            calWatch.Start();
            UpdatePolling();
        }
        void CalibrationSample(Sample x)
        {
            if(!calibrating||calibrationPanel==null||x.Stage!=calibrationStage||x.Time<phaseStart)return;
            if(x.Time-calibrationLast>1.8){CalFailed("电平中断，请保持窗口打开后重测。");return;}
            calibrationLast=x.Time;
            double elapsed=x.Time-phaseStart-.55;
            double seconds=phase==1&&!gaming?4:6;
            // Leave time after the button click to let pending peaks decay.
            if(elapsed<0)return;
            (phase==1?quietLevels:talkLevels).Add(x.Input);
            calTimer.Text=Math.Max(0,seconds-elapsed).ToString("0.0")+" 秒";
            calReading.Text=Db(x.Input)+" dBFS";
            calProgress.Width=Math.Min(1,elapsed/seconds)*calTrack.ActualWidth;
            if(elapsed<seconds)return;
            StopMeasuring();
            var box=calibrationPanel;box.Children.Clear();
            if(phase==1)
            {
                phase=0;
                if(quietLevels.Count<45||quietLevels.Distinct().Count()<5){CalFailed("电平变化不足。请确认曲线正在变化。");return;}
                if(gaming)
                {
                    SpeechLevel first;
                    var issue=SpeechLevel.Analyse(quietLevels,64,out first);
                    if(issue!=null){CalFailed("没有测清同伴的声音。"+issue);return;}
                }
                box.Children.Add(U.Text(gaming?"同伴测量完成":"底噪测量完成",16,"Ink",true));
                box.Children.Add(U.Above(U.Paragraph((gaming?"请同伴先保持安静。":"")+"接下来用平时说话的音量连续说 6 秒，最后一句稍微放轻。",14),13));
                box.Children.Add(U.Above(DialogActions(U.Btn("开始测我",delegate{BeginMeasure(true);},"Primary","White")),22));
            }
            else CalResult(gaming?RoomGate.Compare(quietLevels,talkLevels):Advice.Measure(quietLevels,talkLevels));
        }
        void CalFailed(string why)
        {
            if(calibrationPanel==null)return;
            phase=0;StopMeasuring();
            calibrationPanel.Children.Clear();
            calibrationPanel.Children.Add(U.Text("暂时无法推荐门限",16,"Ink",true));
            calibrationPanel.Children.Add(U.Above(U.Paragraph(why,14),14));
            calibrationPanel.Children.Add(U.Above(DialogActions(U.Btn("重新测量",CalIntro,"Primary","White")),20));
        }
        void CalResult(Advice result)
        {
            if(!result.Good){CalFailed(result.Message);return;}
            phase=0;
            var proposal=draft.Copy();result.Use(proposal.Dsp);
            var box=calibrationPanel;box.Children.Clear();
            var stats=U.Cols(25,U.V(U.Text(gaming?"同伴最高峰值":"环境底噪",12.5,"Dim"),U.Text(Db(result.Noise)+" dBFS",19,"Ink",true)),
                U.V(U.Text(gaming?"我的较轻音节（估计）":"正常人声",12.5,"Dim"),U.Text(Db(result.Speech)+" dBFS",19,"Ink",true)));
            box.Children.Add(stats);
            box.Children.Add(U.Above(U.Paragraph(result.Message),13));
            box.Children.Add(U.Rule(12));
            box.Children.Add(U.Text("建议开门  "+Db(result.Threshold)+" dB      关门  "+Db(result.Threshold-result.Gap)+" dB",14,"Ink",true));
            box.Children.Add(U.Above(Differences(draft,proposal),9));
            var okay=U.Btn("载入面板",delegate{Dismiss();Preview(proposal,"噪声门建议");Navigate(Page.Gate,true);},"Primary","White");
            okay.IsEnabled=proposal.Changes(draft)>0;
            var cmds=U.Row(U.Btn("重新测量",CalIntro,"Clear","Blue"),DialogActions(okay));
            box.Children.Add(U.Above(cmds,16));
        }
    }
}
