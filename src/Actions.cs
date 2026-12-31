using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static bool RequiresNewControls(EndpointInfo a,EndpointInfo b)
        {
            return a==null||b==null||a.Rate!=b.Rate||a.Bits!=b.Bits||a.Channels!=b.Channels||
                a.Min!=b.Min||a.Max!=b.Max||a.Step!=b.Step;
        }
        void UpdateDeviceView(bool rebuild)
        {
            if(rebuild){Rebuild(false);return;}
            Sync();UpdatePolling();
        }
        void OnConnected(Session s)
        {
            if(closing||inTray||!MicActive)return;
            busy=false;
            bool same=identity==s.Identity&&identity!=null;
            bool rebuild=!same||RequiresNewControls(info,s.Info);
            bool regained=!online&&same;
            if(calibrationPanel!=null||!same&&identity!=null&&overlay!=null)Dismiss();
            bool keep=same&&Dirty;
            if(!same||original.Changes(s.Current)!=0){past.Clear();future.Clear();}
            // Rebase only explicit edits. An unrelated tone draft must not undo
            // a gain, filter or dynamics change made while the device was away.
            var next=s.Current.Copy();
            if(keep)
            {
                if(Math.Abs(draft.Gain-original.Gain)>.01)next.Gain=draft.Gain;
                foreach(var key in Codec.Keys)
                    if(!draft.Dsp.EqualsAt(original.Dsp,key))next.Dsp.Set(key,draft.Dsp.Raw(key));
            }
            identity=s.Identity;online=true;info=s.Info;original=s.Current.Copy();
            draft=next;
            // The simple sliders can have edits before there is a DSP draft.
            // Keep those local positions on return to the same microphone.
            if(!same||!keep&&simple.SequenceEqual(remembered))simple=(int[])s.Simple.Clone();
            remembered=(int[])s.Simple.Clone();
            notice=null;
            if(rebuild){history.Clear();paused=false;}
            else if(!paused)history.Separate();
            UpdateDeviceView(rebuild||regained&&page==Page.Device);
            if(keep)Tell("已重连。保留了未应用的草稿，请检查改动。","Orange");
        }
        void OnOffline(string message)
        {
            if(closing||inTray||!MicActive)return;
            CancelLive();
            if(overlay!=null&&calibrationPanel!=null)Dismiss();
            offlineReason=message;online=false;busy=false;
            if(noticeColor!="Red")notice=null;
            if(!paused)history.Separate();
            UpdateDeviceView(info==null||page==Page.Device);
        }
        void OnEndpoint(EndpointInfo ep)
        {
            if(closing||inTray||!MicActive)return;
            bool rebuild=RequiresNewControls(info,ep);
            bool changed=rebuild||ep.Muted!=info.Muted;
            if(info!=null && Math.Abs(ep.Gain-original.Gain)>.01)
            {
                if(Math.Abs(draft.Gain-original.Gain)<.01)draft.Gain=ep.Gain;
                original.Gain=ep.Gain;
                past.Clear();future.Clear();changed=true;
            }
            info=ep;
            if(!changed){SyncBottom();return;}
            CancelLive();deferLive=Dirty;
            if(overlay!=null&&calibrationPanel!=null){Dismiss();Tell("输入状态已变化，请重新测量","Orange");}
            if(rebuild){history.Clear();paused=false;}
            else if(!paused)history.Separate();
            // A gain or mute notification has nothing to change in tone controls. Preserve
            // the user's focused field, caret, scroll position and in-progress slider drag.
            if(!rebuild&&chart==null){SyncBottom();UpdatePolling();return;}
            UpdateDeviceView(rebuild);
        }
        void UpdatePolling()
        {
            engine.Preferred=page==Page.Compressor&&!calibrating?0:1;
            engine.Interval=calibrating?42:new[]{100,50,33}[prefs.Rate];
            engine.Listen=MicActive&&!inTray&&WindowState!=WindowState.Minimized && (calibrating||overlay==null&&chart!=null&&!paused&&online);
        }
        void Receive(Sample sample)
        {
            if(!MicActive||!online||closing||inTray||info.Muted||WindowState==WindowState.Minimized)return;
            if(calibrating){CalibrationSample(sample);return;}
            if(paused||chart==null||overlay!=null||sample.Stage!=chart.Stage)return;
            history.Add(sample);
            if(meterView!=null)meterView(sample);
        }
        void CancelLive()
        {
            liveTimer.Stop();livePending=false;
        }
        void Edit(bool fromControl)
        {
            notice=null;
            bool manualDraft=Dirty && !livePending && deferLive;
            if(fromControl&&prefs.Live&&!manualDraft&&CanChange&&info.Compatible&&Dirty)
            {
                livePending=true;
                ArmLive();
            }
            else if(!Dirty){CancelLive();deferLive=false;}
            Sync();
        }
        bool deferLive;
        void ArmLive()
        {
            if(!livePending)return;
            liveTimer.Stop();
            if(!(chart!=null&&chart.Dragging)&&!knobs.Any(k=>k.Dragging))liveTimer.Start();
        }
        void Preview(Setup s,string label,bool goHome=false)
        {
            CancelLive();deferLive=true;draft=s.Copy();
            if(goHome)Navigate(Page.Main,true);else Sync();
            Tell(label+(Dirty?"，待应用":"，与当前一致"),Dirty?"Blue":"Green");
        }
        void Discard()
        {
            CancelLive();deferLive=false;draft=original.Copy();simple=(int[])remembered.Clone();
            notice=null;Sync();
        }
        void Refresh()
        {
            if(busy)return;
            Action run=delegate{Discard();busy=true;SyncBottom();engine.Refresh();};
            if(Dirty)Confirm("重新读取设备？","这会放弃尚未应用的设置。已保存的预设不会受到影响。","重新读取",run);
            else run();
        }
        void CommitDraft()
        {
            if(!CanChange||!Dirty||overlay!=null)return;
            if(!info.Compatible&&draft.Dsp.Changes(original.Dsp)>0){Tell("请先选择 48 kHz、24 位","Orange");return;}
            CancelLive();
            if(draft.Gain>original.Gain+6)
            {
                deferLive=true;
                Confirm("输入增益将明显提高",String.Format("增益会从 {0:0} dB 调至 {1:0} dB。请先降低监听音量，避免声音过响。",original.Gain,draft.Gain),
                    "确认应用",delegate{Write(draft.Copy(),0);});
            }
            else Write(draft.Copy(),0);
        }
        void Recall(bool forward)
        {
            if(!CanChange||Dirty||overlay!=null)return;
            var stack=forward?future:past;
            if(stack.Count==0)return;
            var target=stack.Peek().Copy();
            Action go=delegate{Write(target,forward?1:-1);};
            if(target.Gain>original.Gain+6)
                Confirm("恢复较高的增益？","将恢复到 "+target.Gain+" dB。请先降低监听音量。","恢复",go);
            else go();
        }
        void Write(Setup value,int direction)
        {
            if(!CanChange)return;
            CancelLive();var previous=original.Copy();busy=true;SyncBottom();
            engine.Apply(previous,value,delegate(Setup result,string error)
            {
                if(closing)return;
                busy=false;deferLive=error!=null;
                if(error!=null){Tell(error,"Red");return;}
                if(direction==0){past.Push(previous);future.Clear();}
                else if(direction<0){past.Pop();future.Push(previous);}
                else {future.Pop();past.Push(previous);}
                original=result.Copy();draft=result.Copy();info.Gain=(float)result.Gain;
                int stage=info.Compatible?MeterSource.Select(original.Dsp,page==Page.Compressor?0:1):4;
                if(stage!=history.Stage)history.Clear();
                else if(Math.Abs(previous.Gain-result.Gain)>.01)history.Separate();
                paused=false;
                UpdateDeviceView(page==Page.Presets);
                Tell(direction==0?"已应用":direction<0?"已撤销，设备设置已恢复":"已重做","Green");
            });
        }
        void ToggleMute()
        {
            if(!CanChange)return;
            CancelLive();deferLive=Dirty;
            busy=true;SyncBottom();
            engine.Mute(!info.Muted,delegate(string error){
                if(closing)return;
                busy=false;
                Tell(error??(info.Muted?"Windows 录音端点已静音":"Windows 录音端点已取消静音"),error!=null?"Red":"Green");
            });
        }
        void Shortcut(object sender,KeyEventArgs e)
        {
            if(DuringKeyAdjustment(e))return;
            if(recordInput!=null){recordInput(e,true);return;}
            if(!MicActive&&TravelKey(e))return;
            if(e.Key==Key.Q&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;RequestExit();return;}
            if(e.Key==Key.Escape&&overlay!=null){Dismiss();e.Handled=true;return;}
            if(!MicActive){HubShortcut(e);return;}
            if(integrated&&overlay==null&&e.Key==Key.Escape&&!(e.OriginalSource is TextBox)){ReturnToDevices();e.Handled=true;return;}
            if(overlay!=null||busy||e.OriginalSource is TextBox)return;
            if(e.Key==Key.F5){Refresh();e.Handled=true;return;}
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            switch(e.Key)
            {
                case Key.Z: if(Dirty)Discard();else Recall(false);break;
                case Key.Y:Recall(true);break;
                case Key.S:if(info!=null)SaveCurrent();break;
                case Key.Enter:CommitDraft();break;
                case Key.R:Refresh();break;
                default:
                    if(e.Key>=Key.D1&&e.Key<=Key.D7)Navigate((Page)(e.Key-Key.D1),true);
                    else return;
                    break;
            }
            e.Handled=true;
        }
        void ClosingDesk(object sender,CancelEventArgs e)
        {
            if(allowClose)return;
            if(!MicActive&&SavingChanges)
            {
                e.Cancel=true;
                bool exiting=exitRequested;
                WaitForSave(delegate{if(exiting)RequestExit();else Close();});
                return;
            }
            if(busy){e.Cancel=true;Tell("请等待设备确认后再关闭","Orange");return;}
            if(prefs.Resident&&!exitRequested)
            {
                e.Cancel=true;
                ParkDesk();
                return;
            }
            if(overlay!=null)Dismiss();
            if(MicActive&&Dirty)
            {
                e.Cancel=true;
                // WPF forbids Show() until this cancelled Closing event has returned.
                if(inTray||WindowState==WindowState.Minimized)QueueDesktop(ConfirmExit);
                else ConfirmExit();
            }
        }
        void ConfirmExit()
        {
            if(inTray||WindowState==WindowState.Minimized)ShowDesk();
            Confirm("有尚未应用的修改","退出会丢弃这份草稿，设备保留上次应用的设置。","放弃并退出",delegate{allowClose=true;Close();});
        }
        void ShowSheet(string title,FrameworkElement contents,int width=470,Action onClose=null)
        {
            if(overlay!=null)Dismiss();
            previousFocus=Keyboard.FocusedElement;
            CancelLive();deferLive=Dirty;
            var x=U.IconBtn("close","返回",Dismiss,"Control","Muted",15);
            var head=U.Row(U.Right(U.Text(title,20,"Ink",true),12),x);
            var scroller=new ScrollViewer{Content=contents,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                MaxHeight=565,Padding=new Thickness(0,0,9,0),Focusable=false};
            // Constrain the content on every resize, keeping the title and
            // close button visible even if the sheet was opened maximized.
            var rows=HubRows(-1,0);
            Put(rows,U.Right(head,9),0);Put(rows,U.Above(scroller,18),1);
            var panel=U.Box(rows,"Surface",21,0,0);
            panel.Padding=new Thickness(24,23,15,23);
            // Shadow the backing shape only. Applying an Effect to the whole
            // dialog rasterizes its text and focus cues at fractional scales.
            var sheet=new Grid{Width=width,Margin=new Thickness(0,44,0,44),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            sheet.Children.Add(new Border{Background=panel.Background,CornerRadius=panel.CornerRadius,
                Effect=U.Shadow(30,.22),IsHitTestVisible=false});
            sheet.Children.Add(panel);
            KeyboardNavigation.SetTabNavigation(panel,KeyboardNavigationMode.Cycle);
            overlay=U.Box(sheet,"#66101B2D",0,0,0);
            EndTravel(false);
            root.Children.Add(overlay);shell.IsEnabled=false;onDismiss=onClose;
            SyncLights();
            if(hubHost!=null)hubHost.IsEnabled=false;
            x.Focus();UpdatePolling();
        }
        void Dismiss()
        {
            if(overlay==null)return;
            root.Children.Remove(overlay);overlay=null;shell.IsEnabled=true;
            SyncTravel();
            if(hubHost!=null)hubHost.IsEnabled=true;
            var close=onDismiss;onDismiss=null;
            if(close!=null)close();
            UpdatePolling();
            if(previousFocus!=null)Keyboard.Focus(previousFocus);
            previousFocus=null;
        }
        void Confirm(string title,string explanation,string action,Action accept)
        {
            var ok=U.Btn(action,delegate{Dismiss();accept();},"Primary","White");
            ShowSheet(title,U.V(U.Paragraph(explanation,14),U.Above(DialogActions(ok),22)),424);
        }
        StackPanel DialogActions(Button go,string back="取消")
        {
            var a=U.H(U.Right(U.Btn(back,Dismiss),9),go);a.HorizontalAlignment=HorizontalAlignment.Right;return a;
        }
        static string DisplayNameFor(Param p)
        {
            var d=Codec.Def(p);
            return d.Index==0||p==Param.Filter ? d.Label : new[]{"压缩器","噪声门","高频","低频"}[d.Group]+" · "+d.Label;
        }
        FrameworkElement Differences(Setup from,Setup to)
        {
            var v=new StackPanel();
            if(from.Gain!=to.Gain) v.Children.Add(Difference("输入增益",from.Gain+" dB",to.Gain+" dB"));
            foreach(var p in Codec.Keys)
            {
                if(from.Dsp.EqualsAt(to.Dsp,p))continue;
                var d=Codec.Def(p);
                string a=d.Display(from.Dsp[p]),b=d.Display(to.Dsp[p]);
                if(a==b&&d.Unit!="开关"&&d.Unit!="滤波")
                {
                    a=from.Dsp[p].ToString("0.###")+" "+d.Unit;
                    b=to.Dsp[p].ToString("0.###")+" "+d.Unit;
                }
                v.Children.Add(Difference(DisplayNameFor(p),a,b));
            }
            if(v.Children.Count==0)v.Children.Add(U.Text("与设备当前设置一致",14,"Dim"));
            return v;
        }
        FrameworkElement Difference(string name,string from,string to)
        {
            var right=U.Text(to,13.5,"Blue",true);right.Width=106;right.TextAlignment=TextAlignment.Right;
            var left=U.Text(from,13.5,"Muted");left.Width=104;left.TextAlignment=TextAlignment.Right;
            return U.Space(U.Row(U.Text(name,13.5),U.H(U.Right(left,14),U.Icon("arrow","Dim",15),right)),0,5,5,5);
        }
        void ShowDiff()
        {
            if(!Dirty)return;
            var b=U.ActionBtn("check","应用更改",delegate{Dismiss();CommitDraft();},true);
            b.IsEnabled=CanChange&&apply.IsEnabled;
            ShowSheet("确认参数变化",U.V(U.Paragraph("左侧为麦克风当前值，右侧为待应用值。"),U.Rule(11),
                Differences(original,draft),U.Rule(11),DialogActions(b,"返回调整")),514);
        }
        void SoundSettings()
        {
            try{Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true});}
            catch(Exception){Tell("请打开 Windows 设置中的“系统 → 声音”","Orange");}
        }
    }
}
