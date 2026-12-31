using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NT1Desk;

// Local unit tests. No HID or audio devices are opened.
internal static class Tests
{
    static int count;
    internal static void Check(bool ok,string label)
    {
        count++;if(!ok)throw new Exception("FAILED "+label);
    }
    internal static void Near(double v,double expected,double tolerance,string label)
    { Check(Math.Abs(v-expected)<=tolerance,label+" expected "+expected+" got "+v); }
    static void Reject<T>(Action a,string label) where T:Exception
    {
        try{a();}catch(T){count++;return;}
        throw new Exception("Expected a rejection: "+label);
    }
    static void Codecs()
    {
        Check(Codec.Keys.Length==20,"DSP count");
        foreach(var p in Codec.Keys)
        {
            var d=Codec.Def(p);
            foreach(var value in new[]{d.Min,d.Max})
            {
                var raw=Codec.Encode(p,value);
                Codec.Validate(p,raw);
                Near(Codec.Decode(p,raw),value,Math.Max(.1,d.Step),p+" endpoint");
            }
            for(int n=0;n<=255;n++)
            {
                double v=d.At(n/255.0);
                var b=Codec.Encode(p,v);
                Codec.Validate(p,b);
                double x=Codec.Decode(p,b);
                Check(Codec.Encode(p,d.Clamp(x)).SequenceEqual(b),"roundtrip "+p+" "+n);
                Check(d.Fraction(x)>=-1e-7&&d.Fraction(x)<=1.0000001,"range "+p);
            }
            Reject<InvalidDataException>(delegate{Codec.Encode(p,d.Max+1);},"large "+p);
            Reject<InvalidDataException>(delegate{Codec.Encode(p,d.Min-1);},"small "+p);
            Reject<InvalidDataException>(delegate{Codec.Encode(p,double.NaN);},"NaN "+p);
            Reject<InvalidDataException>(delegate{Codec.Validate(p,new byte[0]);},"short "+p);
            Reject<InvalidDataException>(delegate{Codec.Validate(p,new byte[d.Size+1]);},"long "+p);
        }
        Reject<InvalidDataException>(delegate{Codec.Validate(Param.Hold,BitConverter.GetBytes(int.MaxValue));},"malformed hold");
        Reject<InvalidDataException>(delegate{Codec.Validate(Param.Threshold,new byte[4]);},"silent threshold");
        Reject<InvalidDataException>(delegate{Codec.Validate(Param.Tone,new byte[9]);},"mixed coefficients");
        Reject<InvalidDataException>(delegate{Codec.Validate(Param.CompThreshold,BitConverter.GetBytes(3));},"unknown LUT");
        Reject<InvalidDataException>(delegate{Codec.Validate(Param.Gate,new byte[]{2});},"gate boolean");
        var fixedGate=new State();
        fixedGate.Set(Param.Threshold,new byte[]{0xA6,0x38,0x40,0x01});
        fixedGate.Set(Param.Attack,new byte[]{0x92,0x94,0x71,0});
        Near(fixedGate[Param.Threshold],-40.2,.02,"read measured threshold");
        Near(fixedGate[Param.Attack],30,.08,"read measured attack");
        Console.WriteLine("PASS hardware encoding, bounds and malformed messages");
    }
    static void Presets()
    {
        var first=new Setup(State.Natural(),36);
        first.Dsp[Param.CompThreshold]=-48;
        var text=Profiles.Serialize(first);
        Check(Profiles.Parse(text).Changes(first)==0,"profile roundtrip");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("0054","5555"));},"wrong device");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("0114","0115"));},"wrong version");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("Gain=36","Gain=60.2"));},"gain");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("Gain=36","Gain=NaN"));},"non-numeric");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text+"Extra=01");},"unknown field");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("Filter=00","Filter=FF"));},"filter");
        Reject<InvalidDataException>(delegate{Profiles.Parse(text.Replace("Filter=00","Filter=Z0"));},"hex");
        foreach(string s in new[]{"../attempt","  ","CON","COM4.output","LPT9","x.","a:b","a\\b","Test?"})
            Reject<InvalidDataException>(delegate{Profiles.NewPath(s);},"filename "+s);
        var file=Path.Combine(Path.GetTempPath(),"NT1-tests-"+Guid.NewGuid().ToString("N")+".nt1");
        try
        {
            for(int i=0;i<PresetFactory.Names.Length;i++)
            {
                var p=PresetFactory.Make(i,first);
                Profiles.Save(file,p);
                Check(Profiles.Load(file).Changes(p)==0,"saved "+i);
                Near(p.Gain,36,0,"keeps gain "+i);
                if(i==0)
                {
                    Near(p.Dsp[Param.Threshold],-34,.01,"game threshold");
                    Near(p.Dsp[Param.Attack],6,.001,"game attack");
                    Near(p.Dsp[Param.Ratio],2,.01,"game ratio");
                    Near(p.Dsp[Param.Makeup],0,0,"no boost");
                }
                if(i==1)Check(p.Dsp.EqualsAt(first.Dsp,Param.CompThreshold),"inactive controls retained");
                if(i==4)Check(!p.Dsp.On(Param.Gate)&&!p.Dsp.On(Param.Comp)&&!p.Dsp.On(Param.Bass)&&!p.Dsp.On(Param.Bright)&&!p.Dsp.On(Param.Filter),"dry");
            }
            File.WriteAllBytes(file,new byte[4097]);
            Reject<InvalidDataException>(delegate{Profiles.Load(file);},"oversize");
        }
        finally{if(File.Exists(file))File.Delete(file);}
        Check(text==Profiles.Serialize(first),"templates do not edit source");
        var q=first.Dsp.Copy();
        Quick.Apply(q,2,70,true);
        Near(q[Param.Threshold],-38,.001,"Punch threshold");Near(q[Param.Attenuation],9.1,.001,"Punch attenuation");
        Check(q.Changes(first.Dsp)==3,"gate only Punch");
        Quick.Apply(q,2,70,false);
        Near(q[Param.CompThreshold],-25.2,.12,"Punch comp threshold");Near(q[Param.Makeup],2.1,.02,"Punch makeup");
        Check(q.Changes(first.Dsp)==6,"linked Punch");
        Quick.Apply(q,0,70,false);Quick.Apply(q,1,74,false);
        Near(q[Param.Drive],160*100.0/255,.001,"Depth truncation");Near(q[Param.Mix],169*100.0/255,.001,"Sparkle truncation");
        Check(q.Raw(Param.Drive)[4]==160&&q.Raw(Param.Mix)[4]==169,"NT1 factory mix indexes");
        Check(Math.Abs(q[Param.Makeup]-59*9.0/255)<.0001,"original makeup truncates to 59");
        Reject<ArgumentOutOfRangeException>(delegate{Quick.Apply(q,-1,2,false);},"invalid macro");
        Console.WriteLine("PASS profiles, 5 presets, gain preservation and simple controls");
    }
    static void OriginalMode()
    {
        var baseState=State.Natural();
        baseState[Param.Filter]=2;
        baseState[Param.BassFreq]=143;
        baseState[Param.Tone]=4120;
        baseState[Param.CompAttack]=6.5;
        baseState[Param.Attack]=19;
        var untouched=baseState.Copy();
        for(int p=0;p<=100;p++)
        {
            var s=baseState.Copy();
            for(int i=0;i<3;i++)Quick.Apply(s,i,p,false,true);
            Near(s[Param.Threshold],-45+p/10.0,.00001,"Punch opening "+p);
            Near(s[Param.Attenuation],.13*p,.00001,"Punch attenuation "+p);
            Near(s[Param.CompThreshold],-14-.16*p,60.0/255+.00001,"compressor quantization "+p);
            Near(s[Param.Makeup],.03*p,9.0/255+.00001,"makeup quantization "+p);
            Near(s[Param.Drive],.9*p,100.0/255+.00001,"depth quantization "+p);
            Near(s[Param.Mix],.9*p,100.0/255+.00001,"sparkle quantization "+p);
            Near(s[Param.Tone],3500,4400.0/255,"reset exciter frequency");
            Near(s[Param.BassFreq],90,252.0/255,"reset bass frequency");
            Near(s[Param.Attack],30,.0002,"reset gate attack");
            Near(s[Param.Hold],50,.002,"reset hold");
            Near(s[Param.Release],200,.002,"reset gate release");
            Near(s[Param.Hysteresis],2.4,.00001,"reset gap");
            Near(s[Param.CompAttack],.7,.02,"compressor attack");
            Near(s[Param.CompRelease],21,.34,"compressor release");
            Near(s[Param.Ratio],2,.012,"compressor ratio");
            Check(s.On(Param.Bass)&&s.On(Param.Bright)&&s.On(Param.Gate)&&s.On(Param.Comp),"enables four");
            Check(s.EqualsAt(baseState,Param.Filter),"no HPF changes");
            var gate=baseState.Copy();
            Quick.Apply(gate,2,p,true,true);
            foreach(var k in Codec.Keys)if(Codec.Def(k).Group!=1)Check(gate.EqualsAt(baseState,k),"protected "+k);
            var simple=baseState.Copy();
            Quick.Apply(simple,2,p,false,false);
            foreach(var k in new[]{Param.CompAttack,Param.CompRelease,Param.Ratio,Param.Attack,Param.Hold,Param.Release,Param.Hysteresis})
                Check(simple.EqualsAt(baseState,k),"linked only "+k);
        }
        var nominal=baseState.Copy();
        for(int i=0;i<3;i++)Quick.Apply(nominal,i,Quick.StartingPositions[i],false,true);
        Check(nominal.Raw(Param.Ratio)[0]==42&&nominal.Raw(Param.BassFreq)[0]==30&&nominal.Raw(Param.Tone)[8]==168,"factory positions");
        Check(Codec.Hex(nominal.Raw(Param.CompAttack))=="A3305C00","reference attack");
        Check(Codec.Hex(nominal.Raw(Param.CompRelease))=="F0930400","reference release");
        Check(!Quick.Reference(Param.Filter).HasValue,"no invented HPF mark");
        Check(untouched.Changes(baseState)==0,"original profile untouched");
        Check(Quick.Goal(1,25)=="3.25"&&Quick.Goal(2,70)=="−25.2","comparison text");
        Console.WriteLine("PASS all 101 original macro positions, reset scope, single-module scope and truncation");
        foreach(var k in Codec.Keys)
        {
            var v=Quick.Reference(k);
            if(v.HasValue)Console.WriteLine("REF {0} {1:0.####} -> {2:0.######} {3}",k,v.Value,nominal[k],Codec.Hex(nominal.Raw(k)));
        }
    }
    sealed class Port : IPort
    {
        internal State current;
        internal int failAt;
        internal bool beforeWrite;
        internal List<Param> order=new List<Param>();
        public byte[] Read(Param k){return (byte[])current.Raw(k).Clone();}
        public void Write(Param k,byte[] b)
        {
            order.Add(k);
            if(beforeWrite&&order.Count==failAt)throw new IOException("test timeout");
            current.Set(k,b);
            if(order.Count==failAt)throw new IOException("lost reply");
        }
        public Sample Meter(int stage){throw new InvalidOperationException();}
        public void Dispose(){}
    }
    static void Rollback()
    {
        var basis=new Setup(State.Natural(),35);
        basis.Dsp[Param.Bass]=1;
        var target=PresetFactory.Make(0,basis);
        var f=new Port{current=basis.Dsp.Copy()};
        Transaction.Apply(f,basis.Dsp,target.Dsp);
        Check(f.current.Changes(target.Dsp)==0,"verified transaction");
        Check(f.order[0]==Param.Bass&&f.order.Last()==Param.Comp,"disable controls first, enable last");
        int countChanged=f.order.Count;
        foreach(bool fault in new[]{true,false})
        for(int i=1;i<=countChanged;i++)
        {
            f=new Port{current=basis.Dsp.Copy(),failAt=i,beforeWrite=fault};
            Reject<IOException>(delegate{Transaction.Apply(f,basis.Dsp,target.Dsp);},"fault "+i);
            Check(f.current.Changes(basis.Dsp)==0,"restored step "+i);
        }
        f=new Port{current=basis.Dsp.Copy()};
        f.current[Param.Threshold]=-33;
        Reject<InvalidOperationException>(delegate{Transaction.Apply(f,basis.Dsp,target.Dsp);},"other app");
        Check(f.order.Count==0,"no write after preflight mismatch");
        Console.WriteLine("PASS transaction order, preflight and {0} injected write failures",countChanged*2);
    }
    internal static double[] Speech(double level,int n)
    {
        return Enumerable.Range(0,n).Select(i=>level-5*Math.Abs(Math.Sin(i*.47))-14*Math.Pow(.5+.5*Math.Cos(i*.31),3)).ToArray();
    }
    internal static EndpointInfo Info()
    { return new EndpointInfo{Rate=48000,Bits=24,Channels=1,Min=0,Max=60,Step=1,Gain=36,HardwareVolume=true}; }
    static void Metering()
    {
        foreach(bool speech in new[]{true,false})
        {
            double last=-1;
            for(int i=0;i<=1080;i++)
            {
                var db=-i*.1;
                double t=LevelScale.Fraction(db,speech);
                Check(t>last&&t<=1.000001,"level mapping monotone");
                Near(LevelScale.Decibels(t,speech),db,.0001,"graph inverse");
                last=t;
            }
        }
        var range=LevelScale.Fraction(-18,true)-LevelScale.Fraction(-12,true);
        Check(range>=.14,"reference band enlarged");
        var h=new History();
        foreach(var p in new[]{new Sample(0,-3,-4,0,1),new Sample(1,-28,-72,0,1),new Sample(2,-16,-22,0,1),
            new Sample(3,-20,-30,0,1)})h.Add(p);
        Near(VoiceRange.Peak(h.Series),-3,0,"peak 3s");
        h.Add(new Sample(3.05,-25,-35,0,1));
        Near(VoiceRange.Peak(h.Series),-16,0,"peak expires");
        Check(VoiceRange.Message(-16)=="合适"&&VoiceRange.Message(-.8)=="接近上限"&&VoiceRange.Message(-60)=="","voice hints");
        h.Add(new Sample(3.1,-20,-21,0,0));Check(h.Series.Count==1,"change meter source");
        h.Add(new Sample(6,-4,-4,0,0));Check(h.Series.Count==1,"stale gap reset");
        var s=State.Natural();Check(MeterSource.Select(s,1)==4,"windows fallback");
        s[Param.Bass]=1;Check(MeterSource.Select(s,1)==3,"bass fallback");
        s[Param.Bright]=1;Check(MeterSource.Select(s,1)==2,"exciter fallback");
        s[Param.Comp]=1;Check(MeterSource.Select(s,1)==0,"compressor fallback");
        s[Param.Gate]=1;Check(MeterSource.Select(s,1)==1&&MeterSource.Select(s,0)==0,"metering priority");
        var quiet=Enumerable.Range(0,95).Select(i=>-58+Math.Sin(.4*i)*2).ToArray();
        var my=Speech(-14,120);
        var other=Speech(-39,120);
        var adv=Advice.Measure(quiet,my);
        Check(adv.Good&&adv.Threshold>adv.Noise&&adv.Threshold<adv.Speech,"quiet gate");
        Check(!Advice.Measure(my,my).Good,"overlap");
        var game=RoomGate.Compare(other,my);
        Check(game.Good,"sufficient margin "+game.Message);
        Check(game.Threshold-game.Gap>=other.Max()+1.9&&game.Threshold<=game.Speech-3.5,"open and close safety");
        var basis=s.Copy();game.Use(s);
        foreach(var p in Codec.Keys.Where(x=>Codec.Def(x).Group!=1))Check(s.EqualsAt(basis,p),"gate only "+p);
        Check(!RoomGate.Compare(Speech(-19,120),my).Good,"nearby overlap");
        Check(!RoomGate.Compare(quiet,my).Good,"no voice");
        Check(!RoomGate.Compare(new double[120],my).Good,"stale sensor");
        Check(!RoomGate.Compare(Speech(-40,8),my).Good,"too few");
        my[2]=-.1;
        Check(!RoomGate.Compare(other,my).Good,"clip");
        my[2]=double.NaN;
        Check(!RoomGate.Compare(other,my).Good,"invalid samples");
        Console.WriteLine("PASS both scales, reference span {0:P1}, short peak, fallback, voice separation and refusal cases",range);
    }
    [STAThread] public static int Main()
    {
        try
        {
            ReleaseTests.CheckRelease();
            SoftwareReleaseTests.Run();
            UpdateInstallTests.Run();
            using(new TestStorage())return RunIsolated();
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
    static int RunIsolated()
    {
        try
        {
            Codecs();Presets();OriginalMode();Rollback();Metering();
            var app=new Application();
            U.Theme(false);
            var engine=new Simulated();
            var desk=new Desk(engine,new Preferences());
            desk.CheckUi(engine);
            var meter=new Simulated();
            new Desk(meter,new Preferences()).CheckGraphInput(meter);
            var interactions=new Simulated();
            new Desk(interactions,new Preferences()).CheckInteractions(interactions);
            Desk.TestDesktop();
            CoolerTests.Run();
            CoolerPanelTests.Run();
            CoolerMediaTests.Run();
            Desk.TestLogin();
            PeripheralTests.Run();
            TooltipTests.NativePopups();
            app.Shutdown();
            Console.WriteLine("PASS {0} assertions. No hardware access.",count);return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
}

namespace NT1Desk
{
    internal sealed class Simulated : IEngine
    {
        public int Preferred{get;set;}
        public int Interval{get;set;}
        public bool Sleeping{get;set;}
        public bool Listen{get;set;}
        internal int writes,starts,parks,disposals;
        public event Action<Session> Connected;
        public event Action<string> Offline;
        public event Action<Sample> Meter;
        public event Action<EndpointInfo> Endpoint;
        public void Start(){starts++;Refresh();}
        public void Park(){parks++;Sleeping=true;}
        public void Refresh()
        {
            var s=State.Natural();s[Param.Gate]=1;
            Connected(new Session{Current=new Setup(s,36),Info=Tests.Info(),Identity="simulation",Simple=new[]{70,74,70,1}});
        }
        public void Disconnect(){Offline("USB 断开测试");}
        public void Fire(Sample x){Meter(x);}
        public void Mute(bool muted,Action<string> done)
        {var info=Tests.Info();info.Muted=muted;Endpoint(info);done(null);}
        public void Apply(Setup b,Setup d,Action<Setup,string> done)
        {writes++;done(d.Copy(),null);}
        public void Dispose(){disposals++;}
    }
    internal sealed partial class Desk
    {
        void LayoutAt(int width,int height)
        {
            Width=width;Height=height;
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            Dispatcher.Invoke(DispatcherPriority.Render,(Action)delegate{});
            Tests.Check(scroll.ExtentWidth<=scroll.ViewportWidth+1,"horizontal size "+page);
        }
        void Feed(Simulated device,double max)
        {
            var levels=Tests.Speech(max,163);
            for(int i=0;i<levels.Length&&calibrating;i++)
                device.Fire(new Sample(phaseStart+i*.045,levels[i],levels[i],0,1));
        }
        internal void CheckUi(Simulated device)
        {
            LayoutAt(904,610);
            Tests.Check(!apply.IsEnabled&&!calibrate.IsEnabled,"offline write guard");
            device.Start();
            Tests.Check(online&&!Dirty&&device.Listen,"startup");
            foreach(var n in new[]{false,true})
            {
                prefs.Dark=n;U.Theme(n);BuildShell();
                foreach(Page p in Enum.GetValues(typeof(Page)))
                {
                    Navigate(p,true);LayoutAt(904,610);LayoutAt(1076,804);
                    TooltipTests.CheckPage(root,p);
                    Tests.Check(device.Listen==(p==Page.Gate||p==Page.Compressor||p==Page.Main),"poll only charts "+p);
                }
            }
            foreach(var key in Codec.Keys)
            {
                var hint=Hint.For(key);var def=Codec.Def(key);
                var panel=hint.Content(Hint.Mark(def,Quick.Reference(key)));
                panel.Measure(new Size(314,Double.PositiveInfinity));
                Tests.Check(panel.DesiredSize.Width<=314&&panel.DesiredSize.Height<360&&hint.Meaning.Length>=10&&hint.Effect.Length>=8,"complete tip "+key);
                var owner=new Button();hint.Attach(owner,Hint.Mark(def,Quick.Reference(key)));
                var tool=(ToolTip)owner.ToolTip;
                var lazy=(Decorator)tool.Content;
                Tests.Check(lazy.Child==null,"lazy content "+key);
                lazy.Measure(new Size(314,Double.PositiveInfinity));lazy.Arrange(new Rect(lazy.DesiredSize));
                Tests.Check(lazy.Child!=null&&lazy.DesiredSize.Height>=80&&lazy.DesiredSize.Height<360,"tooltip bounds "+key);
            }
            Navigate(Page.Simple,true);
            PunchGuide();LayoutAt(904,610);Tests.Check(overlay!=null,"Punch guide");Dismiss();
            GainGuide();LayoutAt(904,610);Tests.Check(overlay!=null,"gain guide");Dismiss();
            var gainRestore=draft.Copy();gainRestore.Gain+=2;
            PreviewSheet("本地恢复",gainRestore,true,true);LayoutAt(904,610);Tests.Check(!Dirty,"recovery preview no writes");Dismiss();
            var temporary=PresetFactory.Make(0,draft);PreviewSheet("同室近讲",temporary,false);Dismiss();
            Tests.Check(!Dirty&&device.writes==0,"no automatic writes when loading recommendations");
            SimplePreview(-1);LayoutAt(904,610);Dismiss();
            Tests.Check(device.writes==0&&!Dirty,"simple preview is read-only");
            Navigate(Page.Main,true);PreviewLight();
            Tests.Check(Dirty&&apply.IsEnabled&&device.writes==0,"draft only");
            ShowDiff();LayoutAt(904,610);Tests.Check(overlay!=null&&!device.Listen,"pause in sheet");Dismiss();
            CommitDraft();Tests.Check(!Dirty&&device.writes==1&&original.Dsp.On(Param.Comp),"apply");
            Recall(false);Tests.Check(!original.Dsp.On(Param.Comp)&&device.writes==2,"undo");
            Recall(true);Tests.Check(original.Dsp.On(Param.Comp)&&device.writes==3,"redo");
            draft.Gain=47;Edit(true);CommitDraft();
            Tests.Check(overlay!=null&&device.writes==3,"large gain confirmation");Dismiss();Discard();
            Navigate(Page.Gate,true);StartGameCalibration();LayoutAt(904,610);
            Tests.Check(calibrationPanel!=null&&!device.Listen,"room setup");
            BeginMeasure(false);Tests.Check(calibrating&&device.Listen,"other speaker");
            Feed(device,-39);Tests.Check(!calibrating&&phase==0&&quietLevels.Count>100,"first complete");
            BeginMeasure(true);Feed(device,-14);LayoutAt(904,610);
            Tests.Check(calibrationPanel!=null&&calibrationPanel.Children.Count>=5&&!Dirty&&device.writes==3,"second complete no write");
            Dismiss();
            StartCalibration();BeginMeasure(false);Feed(device,-40);
            device.Mute(true,delegate(string e){});
            Tests.Check(calibrationPanel==null&&overlay==null,"mute between phases");
            device.Mute(false,delegate(string e){});
            StartCalibration();BeginMeasure(false);device.Disconnect();
            Tests.Check(!online&&!calibrating&&calWatch==null&&overlay==null,"disconnect during reading");
            device.Refresh();PreviewLight();device.Disconnect();device.Refresh();
            Tests.Check(online&&Dirty,"unsaved edits survive reconnection");
            Discard();Tests.Check(!Dirty,"discard");
            prefs.Live=true;PreviewLight();
            Tests.Check(!livePending&&deferLive&&device.writes==3,"preset not auto applied");
            Discard();draft.Gain++;Edit(true);
            Tests.Check(livePending,"single value live");
            StartCalibration();Tests.Check(calibrationPanel==null,"gain draft guard");
            Discard();CancelLive();
            noticeTimer.Stop();
            Console.WriteLine("PASS all pages, two themes, compact layout, manual apply, undo, redo, gain warning, meter wizard and reconnect");
        }
    }
}
