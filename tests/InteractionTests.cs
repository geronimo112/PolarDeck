using System;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static void VerifyLevels()
        {
            var tone=Codec.Def(Param.Tone);
            double entry;
            Tests.Check(tone.TryInput("3500",out entry)&&entry==3500,"nominal tone entry");
            for(int i=0;i<256;i++)
            {
                var raw=Codec.Encode(Param.Tone,600+i*4400.0/255);
                var actual=Codec.Decode(Param.Tone,raw);
                double shown=tone.Readout(actual);
                Tests.Check(shown%10==0&&Math.Abs(shown-actual)<=5.00001,"tone edit grid");
                Tests.Check(Codec.Encode(Param.Tone,shown).SequenceEqual(raw),"tone bytes survive display and re-entry");
            }
            var reference=Codec.Original(Param.Tone,3500);
            Tests.Check(tone.Display(Codec.Decode(Param.Tone,reference))=="3500 Hz","tone default caption");
            foreach(Param p in new[]{Param.Threshold,Param.CompThreshold})
            {
                var def=Codec.Def(p);
                foreach(var v in new[]{"38","-38","−38","－38"," 38 "})
                {
                    Tests.Check(def.TryInput(v,out entry)&&Math.Abs(entry+38)<1e-6,"signed entry "+v);
                    var b=Codec.Encode(p,entry);
                    Tests.Check(def.Display(Codec.Decode(p,b))=="-38 dB","threshold caption");
                }
                foreach(var v in new[]{"",null,"61","-61","+-38","--38","NaN","-Infinity","38 dB","+38"})
                    Tests.Check(!def.TryInput(v,out entry),"bad input "+v);
                Tests.Check(def.TryInput("12,3",out entry)&&Math.Abs(entry+12.3)<1e-6,"decimal separator");
                Tests.Check(def.TryInput("0",out entry)==(p==Param.CompThreshold),"zero endpoint");
                Tests.Check(def.TryInput("60",out entry)&&entry==-60,"lowest threshold");
            }
            var gain=new Definition(5,0,0,"输入增益","dB",0,60,1,"");
            Tests.Check(gain.TryInput("38",out entry)&&entry==38&&!gain.TryInput("-38",out entry),"gain independent of threshold sign");
            Tests.Check(!Codec.Def(Param.Makeup).TryInput("-3",out entry),"makeup sign guard");
            Tests.Check(Codec.Def(Param.Attenuation).TryInput("38",out entry)&&entry==38,"attenuation remains positive");
            Console.WriteLine("PASS tone display and raw round trip at 256 indices, signed and unsigned threshold entry");
        }
        static void VerifyScales()
        {
            double minGap=999,minLabel=999;
            int layouts=0;
            foreach(var main in new[]{false,true})
            for(int t=10;t<=600;t+=5)
            for(int gap=10;gap<=80;gap+=2)
            {
                double open=-t/10.0,diff=gap/10.0;
                var axis=new GateScale(open,diff,main);
                double height=main?231:191;
                if(!axis.Contains(open,diff))throw new Exception("gate window "+open+" "+diff);
                double room=height*(axis.Fraction(open-diff)-axis.Fraction(open));
                minGap=Math.Min(minGap,room);
                if(room<6||diff>=2.4&&room<15)throw new Exception("insufficient gap "+room);
                for(int i=1;i<axis.Ticks.Length;i++)
                {
                    double pixels=height*(axis.Fraction(axis.Ticks[i])-axis.Fraction(axis.Ticks[i-1]));
                    if(pixels<14)throw new Exception("colliding ticks at "+open+" "+diff+" "+pixels);
                    minLabel=Math.Min(minLabel,pixels);
                }
                double last=-1;
                for(int i=0;i<=216;i++)
                {
                    double db=-i*.5;
                    double f=axis.Fraction(db);
                    if(!(f>last&&f<=1.00001&&Math.Abs(axis.Decibels(f)-db)<1e-8))
                        throw new Exception("non-invertible axis "+db);
                    last=f;
                }
                layouts++;
            }
            Tests.Check(layouts>8500,"scale test coverage");
            Console.WriteLine("PASS {0} gate ranges, invertible 0 to -108, minimum 1 dB gap {1:F1} DIP, ticks {2:F1} DIP",layouts,minGap,minLabel);
        }
        static void EnterValue(Knob control,string text)
        {
            var items=TooltipTests.Elements(control).ToArray();
            var button=items.OfType<Button>().Single();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var field=items.OfType<TextBox>().Single();
            field.Text=text;
            typeof(Knob).GetMethod("Commit",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(control,null);
            Tests.Check(field.Visibility==Visibility.Collapsed,"editor accepted "+text);
        }
        internal void CheckInteractions(Simulated device)
        {
            VerifyLevels();VerifyScales();
            device.Start();Navigate(Page.Tone,true);LayoutAt(1076,804);
            var body=pageBody;
            var tone=knobs.Single(k=>TooltipTests.Elements(k).OfType<TextBlock>().Any(t=>t.Text=="激励频率"));
            EnterValue(tone,"3500");
            Tests.Check(TooltipTests.Elements(tone).OfType<Button>().Single().Content.ToString()=="3500 Hz","real field reads 3500");
            var bytes=draft.Dsp.Raw(Param.Tone);
            var btn=TooltipTests.Elements(tone).OfType<Button>().Single();
            btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var field=TooltipTests.Elements(tone).OfType<TextBox>().Single();
            Tests.Check(field.Text=="3500","tone reopens on displayed frequency");
            field.Text="32";
            for(int n=0;n<8;n++)
            {
                var q=Tests.Info();q.Gain=38+n%2;q.Muted=n%2==0;
                OnEndpoint(q);root.UpdateLayout();
                Tests.Check(!device.Listen&&chart==null&&ReferenceEquals(body,pageBody),"tone survives endpoint changes");
                Tests.Check(field.Text=="32"&&field.Visibility==Visibility.Visible&&draft.Dsp.Raw(Param.Tone).SequenceEqual(bytes),"in-progress edit retained");
            }
            device.Disconnect();
            Tests.Check(!online&&!apply.IsEnabled&&ReferenceEquals(body,pageBody),"disconnect blocks writes without replacing controls");
            device.Refresh();
            Tests.Check(online&&ReferenceEquals(body,pageBody)&&device.writes==0&&Dirty,"reconnect preserves tone draft");
            Discard();
            foreach(Page p in new[]{Page.Gate,Page.Main,Page.Compressor})
            {
                Navigate(p,true);LayoutAt(1076,804);
                string name=p==Page.Compressor?"压缩阈值":"开门阈值";
                EnterValue(knobs.Single(k=>TooltipTests.Elements(k).OfType<TextBlock>().Any(t=>t.Text==name)),"38");
                Tests.Check(Dirty&&Math.Abs(chart.Threshold+38)<.13&&device.writes==0,"unsigned field on "+p);
                var previous=chart;
                device.Fire(new Sample(0,-11,-20,0,chart.Stage));root.UpdateLayout();
                var first=ChartPixels(chart);
                var scale=chart.GateAxis;
                Tests.Check(scale!=null,"default focus");
                chart.GateFocus=false;chart.AnchorGate(false);chart.InvalidateVisual();root.UpdateLayout();
                Tests.Check(chart.GateAxis==null&&history.Series.Count==1&&!first.SequenceEqual(ChartPixels(chart)),"range toggle preserves samples");
                chart.GateFocus=true;chart.AnchorGate(false);chart.InvalidateVisual();root.UpdateLayout();
                scale=chart.GateAxis;
                chart.Threshold=-58;chart.AnchorGate(true);
                Tests.Check(ReferenceEquals(scale,chart.GateAxis),"axis fixed while dragging");
                chart.AnchorGate(false);
                Tests.Check(!ReferenceEquals(scale,chart.GateAxis),"axis follows on release");
                for(int db=1;db<=60;db++)Tests.Near(chart.Value(chart.Y(-db)),-db,.0001,"drag accuracy");
                Sync();
                int stage=chart.Stage;
                device.Fire(new Sample(.05,-3,-25,0,stage));
                var q=Tests.Info();q.Gain=37;OnEndpoint(q);
                Tests.Check(ReferenceEquals(chart,previous)&&history.BetweenSegments&&!chart.Muted,"gain starts segment");
                Tests.Check(Dirty&&device.writes==0,"gain notification retains draft");
                device.Fire(new Sample(.15,-23,-25,0,stage));
                Tests.Check(history.Series.Count==3&&history.Series.Last().StartsSegment&&VoiceRange.Peak(history.Series)==-23,"fresh peak and separate history");
                device.Fire(new Sample(.17,-4,-10,0,3));
                Tests.Check(history.Series.Count==3,"stale stage ignored");
                q=q.Copy();q.Muted=true;OnEndpoint(q);device.Fire(new Sample(.2,-5,-10,0,stage));
                Tests.Check(ReferenceEquals(previous,chart)&&chart.Muted&&history.Series.Count==3,"muted data ignored");
                device.Disconnect();Tests.Check(!apply.IsEnabled&&!device.Listen&&!chart.Online,"immediate disconnect guard");
                device.Refresh();Tests.Check(ReferenceEquals(previous,chart)&&online&&device.Listen,"same device restores in place");
                device.Fire(new Sample(.4,-30,-31,0,stage));
                Tests.Check(history.Series.Last().StartsSegment,"no line across a connection gap");
                Discard();
            }
            var oldPlot=chart;
            var other=Tests.Info();other.Rate=44100;OnEndpoint(other);
            Tests.Check(chart!=oldPlot&&!chart.ShowThreshold&&chart.Stage==4,"format change still rebuilds safely");
            OnEndpoint(Tests.Info());Navigate(Page.Simple,true);LayoutAt(904,610);
            gateOnly=true;PunchGuide();LayoutAt(904,610);Dismiss();
            gateOnly=false;
            foreach(var a in TooltipTests.Elements(root).OfType<TextBlock>())
                Tests.Check(!a.Text.Contains("原版")&&!a.Text.Contains("Connect"),"plain language");
            Tests.Check(device.writes==0,"interaction tests are hardware-free");
            noticeTimer.Stop();CancelLive();
            Console.WriteLine("PASS live editors, pause-safe endpoint updates, drag anchors, format changes, tone reconnection and drafts");
        }
    }
}
