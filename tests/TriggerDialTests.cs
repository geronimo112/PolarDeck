using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Diagnostics;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        TravelDistance FindDistance(string key)
        {
            return TooltipTests.Elements(productScroll).OfType<TravelDistance>().Single(d=>d.Field==key);
        }
        static Point KnobPoint(SwitchView dial)
        {var r=dial.Handle;return new Point(r.Left+12,r.Top+14);}

        void CheckDialInteractions()
        {
            var wire=new SimMade();
            var device=new Made68(wire);
            var oldSend=sendToDevice;
            var oldRead=readAfterFailure;
            sendToDevice=(baseline,after)=>device.ApplySelection(baseline,after);
            readAfterFailure=kind=>device.Read();
            var oldStarted=started;
            started=true;
            active=Peripheral.MelGeek;tab=1;current=device.Read();edit=current.Copy();
            var untouched=current.Copy();ResetKeySelection();DrawHub();
            foreach(var size in new[]{new Size(904,610),new Size(1076,804),new Size(1310,960)})
            {
                LayoutAt((int)size.Width,(int)size.Height);
                var dial=switchView;
                var knob=KnobPoint(dial);
                AssertHub(dial.Handle.Right<dial.ActualWidth&&dial.Handle.Width>=91&&
                    dial.Handle.Height>=27&&dial.Limit==330,"AP handle fits "+size);
                AssertHub(!dial.CanStart(new Point(dial.ActualWidth*.18,dial.ActualHeight*.5))&&
                    dial.CanStart(knob),"real switch itself cannot simulate a press");
                AssertHub(dial.BeginGesture(knob),"start at AP tag");
                for(int n=10;n<=330;n+=10)
                {
                    dial.GestureAt(new Point(knob.X,dial.Level(n)));
                    AssertHub(dial.Showing==n&&dial.Motion.Depth==0&&dial.Handle.Top>=0&&
                        dial.Handle.Bottom<=dial.ActualHeight&&travelCaption.Text.Contains(Millimetres(n)),"AP step "+n);
                    AssertHub(untouched.Same(edit)&&!sendChanges.IsEnabled&&wire.writes==0,"pure preview "+n);
                }
                dial.GestureAt(new Point(-300,-800));
                AssertHub(dial.Showing==10&&strokeHint.Text.Contains("0.00"),"AP hard minimum");
                dial.GestureAt(new Point(800,1300));
                AssertHub(dial.Showing==330&&strokeHint.Text.Contains("3.20"),"AP hard maximum");
                StopKeyAdjustment();
                AssertHub(!dial.Sliding&&dial.Showing==100&&adjustingKey==null&&wire.writes==0&&
                    tab==1&&values[17].Text=="0.10"&&!travelCaption.Text.Contains("预览"),"cancel restores previous key labels");
            }
            LayoutAt(1076,804);
            var view=switchView;
            var start=KnobPoint(view);
            view.BeginGesture(start);
            view.GestureAt(new Point(start.X,view.Level(170)));
            var feedTest=new MagneticFeed(false);
            feedTest.Select(Movement,edit);
            feedTest.Receive(Made68.Report(8,9,new byte[]{31,42,0,0}));
            PaintSelectedMotion(feedTest);
            AssertHub(sampleKey==31&&view.Motion.Depth==Made68.DepthHundredths(42,view.Motion.Max)&&view.Showing==170&&
                travelCaption.Text.Contains("1.70")&&travelCaption.Text.Contains("实按"),"live input remains independent during drag");
            feedTest.Forget();
            var watch=Stopwatch.StartNew();
            PumpUntil(()=>watch.ElapsedMilliseconds>145);
            AssertHub(untouched.Same(edit)&&!SavingChanges&&wire.writes==0&&values[31].Text=="1.7","a long drag cannot queue the timer");
            view.CompleteGesture(true);
            AssertHub(hubWriting&&adjustingKey==null,"one transaction on release");
            PumpUntil(()=>!SavingChanges);
            AssertHub(wire.writes==1&&device.Read().Same(current)&&Movement.All(i=>current["ap"+i]==170&&current["release"+i]==160)
                &&current["ap34"]==150,"one verified batch for WASD only");
            UndoProduct();PumpUntil(()=>!SavingChanges);
            AssertHub(wire.writes==2&&current.Same(untouched),"undo one drag");
            LayoutAt(1076,804);
            view=switchView;
            AssertHub(view.BeginGesture(new Point(view.ScaleX-10,view.Level(110))),"tick click");
            view.CompleteGesture(true);PumpUntil(()=>!SavingChanges);
            AssertHub(current["ap17"]==110&&wire.writes==3,"one tick below current point");
            var stationary=KnobPoint(view);
            view.BeginGesture(stationary);view.CompleteGesture(true);
            LayoutAt(1076,804);
            AssertHub(overlay!=null&&wire.writes==3,"click opens exact input without writing");
            var text=TooltipTests.Elements(overlay).OfType<TextBox>().Single();
            var confirm=TooltipTests.Elements(overlay).OfType<Button>().Single(b=>b.Content as string=="确定");
            text.Text="0.11";confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertHub(overlay!=null&&wire.writes==3,"reject unsupported 0.01 AP increments");
            text.Text="1.00";confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(()=>!SavingChanges);
            AssertHub(overlay==null&&wire.writes==4&&current.Same(untouched),"exact AP entry");
            var dz=FindDistance("dead");
            dz.BeginGesture(new Point(0,0),true);
            for(int i=0;i<=10;i++)
            {
                dz.GestureAt(new Point((i-1)*4,0));
                AssertHub(dz.Showing==i&&view.DeadPreview==i&&wire.writes==4,"dead-zone detent "+i);
            }
            dz.GestureAt(new Point(12,0));dz.CompleteGesture(true);
            PumpUntil(()=>!SavingChanges);
            AssertHub(current["dead17"]==4&&current["dead31"]==4&&wire.writes==5&&view.DeadPreview==null,"dead-zone commit");
            var rt=FindDistance("down");
            rt.BeginGesture(new Point(0,0),true);
            rt.GestureAt(new Point(4,0));
            AssertHub(view.DownPreview==11&&view.UpPreview==11&&edit["down17"]==10,"joined RT preview");
            rt.CompleteGesture(true);PumpUntil(()=>!SavingChanges);
            AssertHub(current["up17"]==11&&current["down17"]==11&&wire.writes==6,"joined RT commit");
            edit["split"]=1;DeviceEdited();FinishAdjustment();PumpUntil(()=>!SavingChanges);BuildKeyEditor();LayoutAt(1076,804);
            var release=FindDistance("up");
            int count=wire.writes;
            release.BeginGesture(new Point(1,1),true);
            for(int i=1;i<=240;i++)
            {
                release.GestureAt(new Point(1+(i-11)*4,1));
                AssertHub(release.Showing==i&&switchView.UpPreview==i&&!switchView.DownPreview.HasValue&&wire.writes==count,
                    "split RT stop "+i);
            }
            release.GestureAt(new Point(-3,1));release.CompleteGesture(true);PumpUntil(()=>!SavingChanges);
            AssertHub(current["up17"]==10&&current["down17"]==11&&wire.writes==count+1,"split release only");
            var before=current.Copy();
            view=switchView;view.BeginGesture(KnobPoint(view));view.GestureAt(new Point(0,900));
            PickKeys(new[]{17,34});LayoutAt(1076,804);
            view.CompleteGesture(true);
            AssertHub(!view.Sliding&&adjustingKey==null&&current.Same(before)&&edit.Same(before)&&
                switchView.Mixed&&!view.Allowed,"changed selection invalidates pending drag");
            var mixed=switchView;var hit=KnobPoint(mixed);
            mixed.BeginGesture(hit);mixed.GestureAt(new Point(hit.X,hit.Y+10));mixed.CancelGesture();
            AssertHub(mixed.Mixed&&edit.Same(before)&&!SavingChanges,"mixed values preserved on cancel");
            mixed.BeginGesture(hit);mixed.GestureAt(new Point(hit.X,hit.Y+10));
            hubMissing=true;mixed.CompleteGesture(true);hubMissing=false;UpdateHubFooter();
            AssertHub(edit.Same(before)&&!SavingChanges&&wire.writes==count+1,"disconnect before release discards preview");
            edit["max34"]=283;BuildKeyEditor();LayoutAt(1076,804);
            mixed=switchView;AssertHub(mixed.BeginGesture(KnobPoint(mixed)),"shorter stroke permits manual adjustment");
            mixed.GestureAt(new Point(900,900));
            AssertHub(mixed.Showing==280&&mixed.Limit==280,"shortest selected stroke, snapped down");
            mixed.CancelGesture();
            edit["adaptive17"]=1;BuildKeyEditor();LayoutAt(1076,804);
            var locked=switchView;
            AssertHub(!locked.BeginGesture(KnobPoint(locked))&&!FindDistance("dead").Allowed,"adaptive mode protects both controls");
            locked.Nudge(1);AssertHub(edit["ap17"]==100,"keyboard nudge obeys adaptive mode");
            edit=current.Copy();ResetKeySelection();tab=0;DrawHub();LayoutAt(1076,804);
            view=switchView;
            wire.failOn=wire.writes+1;
            view.BeginGesture(KnobPoint(view));view.GestureAt(new Point(900,900));view.CompleteGesture(true);
            PumpUntil(()=>!SavingChanges);
            AssertHub(hubColor=="Red"&&edit.Same(before)&&device.Read().Same(before)&&
                adjustingKey==null&&!sendChanges.IsEnabled,"failed drag never replays");
            started=oldStarted;sendToDevice=oldSend;readAfterFailure=oldRead;
            current=untouched;edit=untouched.Copy();lastApplied=null;hubNotice="";tab=0;ResetKeySelection();DrawHub();
            Console.WriteLine("PASS direct AP ruler, physical tracking, snap, numeric entry, DZ, joined and split RT, cancellation and rollback");
        }
    }
}
