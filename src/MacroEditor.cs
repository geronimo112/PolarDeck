using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace NT1Desk
{
    // Coordinates the recording surface only. No system hook, background
    // input, clipboard, simulated keypress or file is involved.
    internal sealed class MacroTape
    {
        readonly int limit;
        long previous;
        readonly HashSet<int> down=new HashSet<int>();
        internal readonly List<Stroke> Steps=new List<Stroke>();
        internal MacroTape(int capacity){limit=capacity;}
        internal bool Add(int code,bool press,long time)
        {
            if(code==0||down.Contains(code)==press)return false;
            // Always leave enough room to release every key.
            if(press&&Steps.Count+down.Count+2>limit)return false;
            if(press)down.Add(code);else down.Remove(code);
            if(Steps.Count!=0)Steps.Last().Delay=(int)Math.Min(65535,Math.Max(1,time-previous));
            Steps.Add(new Stroke(code,press?1:2,1));previous=time;
            return true;
        }
        internal void Finish(long time)
        {
            foreach(int code in down.ToArray().Reverse())Add(code,false,time);
        }
        internal static int FromKey(Key key)
        {
            if(key>=Key.A&&key<=Key.Z)return 4+(key-Key.A);
            if(key>=Key.D1&&key<=Key.D9)return 30+(key-Key.D1);
            if(key>=Key.F1&&key<=Key.F12)return 58+(key-Key.F1);
            if(key>=Key.F13&&key<=Key.F24)return 104+(key-Key.F13);
            if(key>=Key.NumPad1&&key<=Key.NumPad9)return 89+(key-Key.NumPad1);
            switch(key)
            {
                case Key.D0:return 39;
                case Key.Enter:return 40;
                case Key.Escape:return 41;
                case Key.Back:return 42;
                case Key.Tab:return 43;
                case Key.Space:return 44;
                case Key.OemMinus:return 45;
                case Key.OemPlus:return 46;
                case Key.OemOpenBrackets:return 47;
                case Key.OemCloseBrackets:return 48;
                case Key.OemPipe:return 49;
                case Key.OemSemicolon:return 51;
                case Key.OemQuotes:return 52;
                case Key.OemTilde:return 53;
                case Key.OemComma:return 54;
                case Key.OemPeriod:return 55;
                case Key.OemQuestion:return 56;
                case Key.CapsLock:return 57;
                case Key.PrintScreen:return 70;
                case Key.Scroll:return 71;
                case Key.Pause:return 72;
                case Key.Insert:return 73;
                case Key.Home:return 74;
                case Key.PageUp:return 75;
                case Key.Delete:return 76;
                case Key.End:return 77;
                case Key.PageDown:return 78;
                case Key.Right:return 79;
                case Key.Left:return 80;
                case Key.Down:return 81;
                case Key.Up:return 82;
                case Key.NumLock:return 83;
                case Key.Divide:return 84;
                case Key.Multiply:return 85;
                case Key.Subtract:return 86;
                case Key.Add:return 87;
                case Key.NumPad0:return 98;
                case Key.Decimal:return 99;
                case Key.Apps:return 101;
                case Key.LeftCtrl:return 224;
                case Key.LeftShift:return 225;
                case Key.LeftAlt:return 226;
                case Key.LWin:return 227;
                case Key.RightCtrl:return 228;
                case Key.RightShift:return 229;
                case Key.RightAlt:return 230;
                case Key.RWin:return 231;
                default:return 0;
            }
        }
    }
    internal sealed partial class Desk
    {
        Button recordingPad;
        Action endRecording;
        Action<KeyEventArgs,bool> recordInput;
        void EndMacroRecord(){if(endRecording!=null)endRecording();}
        void BeginMacroRecord(ContentControl host,int capacity,Action<IEnumerable<Stroke>> accept,Action cancel)
        {
            if(capacity<2||overlay==null||recordingPad!=null)return;
            var tape=new MacroTape(capacity);
            var timer=Stopwatch.StartNew();
            var info=U.Text("等待按键",14,"Ink",true);
            var latest=U.Text("",14,"Blue");
            var pad=U.Btn("停止录制   ·   Esc",EndMacroRecord,"Primary","White");
            recordingPad=pad;
            EventHandler deactivate=delegate{EndMacroRecord();};
            KeyboardFocusChangedEventHandler lose=delegate{EndMacroRecord();};
            endRecording=delegate{
                endRecording=null;recordInput=null;recordingPad=null;
                pad.LostKeyboardFocus-=lose;Deactivated-=deactivate;
                if(overlay==null)return;
                tape.Finish(timer.ElapsedMilliseconds);
                if(tape.Steps.Count>0)accept(tape.Steps);else cancel();
            };
            recordInput=delegate(KeyEventArgs e,bool press){
                if(!pad.IsKeyboardFocused||!IsActive||overlay==null){EndMacroRecord();return;}
                e.Handled=true;
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(key==Key.Escape){EndMacroRecord();return;}
                if(press&&e.IsRepeat)return;
                int code=MacroTape.FromKey(key);
                if(!tape.Add(code,press,timer.ElapsedMilliseconds))return;
                info.Text="已录制   "+tape.Steps.Count+" / "+capacity+"   个动作";
                latest.Text=String.Join("    ",tape.Steps.Skip(Math.Max(0,tape.Steps.Count-7)).Select(s=>CodeName(s.Key)+(s.State==1?" ↓":" ↑")));
                if(tape.Steps.Count>=capacity)EndMacroRecord();
            };
            Deactivated+=deactivate;pad.LostKeyboardFocus+=lose;
            host.Content=U.V(U.H(U.Right(U.Dot("Red",9),9),U.Text("正在录制按键",16,"Ink",true)),
                U.Above(U.Paragraph("只记录此窗口内的按键和时间。移开焦点或按 Esc 即停止，确认写入后才会保存到设备。"),9),
                U.Above(U.Box(U.V(info,U.Above(latest,13)),"Inset",12,15,22),20),U.Above(pad,22));
            host.UpdateLayout();
            if(!pad.Focus())pad.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                (Action)delegate{if(recordingPad==pad&&(!IsActive||!pad.Focus()))EndMacroRecord();});
        }
        void CaptureUp(object sender,KeyEventArgs e){if(recordInput!=null)recordInput(e,false);}
        void MacroEditor(StackPanel body,SuperKey item,Action paint,Action<int,Action<int>> pick,int[] page,
            Action<int,Action<IEnumerable<Stroke>>> record)
        {
            const int perPage=4;
            int count=item.Steps.Count;
            int last=Math.Max(0,(count-1)/perPage);
            page[0]=Bounded(page[0],0,last);
            body.Children.Add(U.Segments(SuperKey.TriggerNames,item.Trigger,delegate(int n){
                item.Trigger=n;if(n==0||n==2)item.Interval=1;if(n>=3)item.Repeat=1;paint();
            }));
            var trigger=U.H();
            if(item.Trigger<3)trigger.Children.Add(U.Right(RuleNumber("次数",item.Repeat,1,65535,n=>item.Repeat=n),20));
            if(item.Trigger==1||item.Trigger>=3)trigger.Children.Add(RuleNumber(item.Trigger==1?"触发延迟":"重复间隔",item.Interval,1,65535,n=>item.Interval=n));
            var add=Compact("＋ 添加动作",delegate{
                pick(0,delegate(int k){
                    item.Steps.Add(new Stroke(k,1,40));
                    item.Steps.Add(new Stroke(k,2,40));page[0]=(item.Steps.Count-1)/perPage;
                });
            });
            var capture=Compact("录制按键",delegate{
                record(80-count,delegate(IEnumerable<Stroke> tape){item.Steps.AddRange(tape);page[0]=(item.Steps.Count-1)/perPage;});
            },true);
            add.IsEnabled=capture.IsEnabled=count<=78;
            body.Children.Add(U.Above(U.Row(trigger,U.H(U.Right(add,7),capture)),11));
            var timeline=new MacroTimeline(item.Steps,item);
            var modes=DelayMode(item,paint,timeline.Reset);
            var fixedControls=U.H();
            if(item.Style==0&&count>0)
            {
                int gap=item.Steps[0].Delay;
                fixedControls.Children.Add(U.Right(RuleNumber("统一间隔",gap,0,65535,n=>gap=n),9));
                fixedControls.Children.Add(Compact("应用到全部",delegate{
                    foreach(var step in item.Steps)step.Delay=gap;
                    paint();
                }));
            }
            body.Children.Add(U.Above(U.Row(modes,fixedControls),9));
            if(count>0)body.Children.Add(U.Above(timeline,10));
            else body.Children.Add(U.Rule(10));
            if(count==0)
            {
                body.Children.Add(U.Box(U.Paragraph("每次添加一对按下和松开动作，或点击「录制按键」后在此窗口内实际输入。可以单独调整每个动作之后的间隔。"),"Inset",12,16,20));
                return;
            }
            ActionRows(body,item.Steps,paint,pick,page,item.Style==0,false,timeline);
        }
        void ActionRows(StackPanel body,List<Stroke> steps,Action paint,Action<int,Action<int>> pick,
            int[] page,bool changeDelay,bool mouse,MacroTimeline timeline)
        {
            const int perPage=4;
            int count=steps.Count,last=Math.Max(0,(count-1)/perPage);
            page[0]=Bounded(page[0],0,last);
            Action<int,int> move=delegate(int i,int j){
                var action=steps[i];steps.RemoveAt(i);steps.Insert(j,action);page[0]=j/perPage;paint();
            };
            for(int index=page[0]*perPage;index<Math.Min(count,(page[0]+1)*perPage);index++)
            {
                int i=index;var step=steps[i];
                var choose=StepButton(CodeName(step.Key),delegate{pick(step.Key,k=>step.Key=k);},true);
                choose.Width=104;
                var up=StepButton("↑",delegate{move(i,i-1);});
                var down=StepButton("↓",delegate{move(i,i+1);});
                up.IsEnabled=i>0;down.IsEnabled=i<count-1;up.Width=down.Width=35;
                FrameworkElement kind=mouse&&step.State==3?(FrameworkElement)U.Text("滚动",13,"Muted"):
                    U.Segments(new[]{"按下","松开"},step.State-1,delegate(int n){step.State=n+1;timeline.Reset();});
                kind.Width=114;
                var delay=RuleNumber("间隔",step.Delay,0,65535,delegate(int n){step.Delay=n;timeline.Reset();});
                delay.IsEnabled=changeDelay;
                var remove=Compact("移除",delegate{steps.RemoveAt(i);paint();});
                var row=U.Row(U.H(U.Right(U.Text((i+1).ToString("00"),12.5,"Muted"),9),U.Right(choose,11),
                    U.Right(kind,22),delay),U.H(up,U.Right(down,8),remove));
                row.Background=U.B("Clear");
                row.MouseEnter+=delegate{timeline.Select(i);row.Background=U.B("BlueWash");};
                row.MouseLeave+=delegate{row.Background=U.B("Clear");};
                row.GotKeyboardFocus+=delegate{timeline.Select(i);};
                body.Children.Add(U.Above(row,3));
            }
            body.MouseLeave+=delegate{timeline.Select(-1);};
            var prev=Compact("上一页",delegate{page[0]--;paint();});
            var next=Compact("下一页",delegate{page[0]++;paint();});
            prev.IsEnabled=page[0]>0;next.IsEnabled=page[0]<last;
            var clear=Compact("清空动作",delegate{steps.Clear();paint();});
            body.Children.Add(U.Above(U.Row(U.H(U.Right(prev,9),U.Right(U.Text((page[0]+1)+" / "+(last+1),12.5,"Dim"),9),next),clear),12));
        }
    }
}
