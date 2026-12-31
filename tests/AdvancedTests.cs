using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace NT1Desk
{
    internal sealed class BankedWire:IDeviceWire
    {
        internal readonly SimMade[] Banks=Enumerable.Range(0,4).Select(n=>new SimMade{profile=(byte)n}).ToArray();
        internal int Selected,Swaps;
        byte[] response;
        public string Path{get{return "simulated-device";}}
        public void Dispose(){}
        public void Pause(int ms){}
        public void Send(byte[] f)
        {
            if(f[1]==1&&f[2]==0x94){Selected=f[9];Swaps++;return;}
            var w=Banks[Selected];w.Send(f);response=w.reply;
        }
        public byte[] Wait(Predicate<byte[]> condition,int timeout)
        {return response!=null&&condition(response)?response:null;}
    }

    internal static class AdvancedTests
    {
        static void Check(bool yes,string title){Tests.Check(yes,"advanced "+title);}
        static void Fails(Action test,string reason)
        {
            try{test();}catch(Exception ex){
                if(!(ex is InvalidDataException||ex is IOException||ex is InvalidOperationException))throw;
                Check(true,reason);return;
            }
            throw new Exception("Missing rejection "+reason);
        }
        static void Types()
        {
            for(int fail=0;fail<=6;fail++)
            {
                var wire=new SimMade{failOn=fail};
                var dev=new Made68(wire);
                var a=dev.Read();int[] keys=Enumerable.Range(0,68).ToArray();
                Check(wire.writes==0&&a.SupportedSwitches.Length==23&&a.SupportedSwitches.Contains(17),"read-only switch discovery");
                if(fail!=0)
                {
                    Fails(()=>dev.ChangeSwitch(a,keys,26),"simulated lost switch ack "+fail);
                    Check(a.Same(dev.Read()),"switch blocks recovered "+fail);
                    continue;
                }
                Fails(()=>dev.ChangeSwitch(a,keys,1),"unknown switch");
                Fails(()=>dev.ChangeSwitch(a,new[]{68},3),"invalid index");
                dev.ChangeSwitch(a,new[]{0,5},17);
                Check(wire.writes==0,"no flush or writes when unchanged");
                var b=dev.ChangeSwitch(a,keys,26);
                Check(wire.writes==6&&b.SwitchTypes.All(i=>i==26),"13 per packet, partial final block");
                var path=dev.Backup;
                Check(File.ReadAllLines(path)[1].StartsWith("@switches=17,17,")&&DeviceFiles.Read(path,a).Same(a),"types in backup");
                Fails(()=>DeviceFiles.Read(path,b),"different physical switches");
                Fails(()=>dev.ChangeSwitch(a,keys,3),"stale type read");
                Check(dev.ChangeSwitch(b,keys,17).Same(a),"type restore");
                var subset=dev.ChangeSwitch(a,new[]{25,2,25},21);
                Check(subset.SwitchTypes.Count(x=>x==21)==2&&subset.SwitchTypes[25]==21&&a.SwitchTypes[2]==17,"dedup and copy");
            }
        }
        static void Motion()
        {
            var a=new Made68(new SimMade()).Read();
            var m=new SwitchMotion(a,17);
            m.Advance(99);Check(!m.Pressed&&m.Next==100,"before actuation");
            m.Advance(100);Check(m.Pressed&&m.Armed,"actuation");
            m.Advance(220);m.Advance(211);Check(m.Pressed&&m.Next==210,"release follows deepest");
            m.Advance(210);Check(!m.Pressed&&m.Armed&&m.Next==220,"dynamic release");
            m.Advance(131);Check(!m.Pressed&&m.Next==141,"dynamic reset");
            m.Advance(141);Check(m.Pressed,"second press");
            m.Advance(70);Check(!m.Pressed&&!m.Armed&&m.Next==100,"ordinary RT returns to AP");
            a["cont17"]=1;
            m=new SwitchMotion(a,17);
            m.Advance(290);m.Advance(70);Check(m.Armed&&!m.Pressed&&m.Next==80,"CRT remains above AP");
            m.Advance(80);Check(m.Pressed,"CRT second actuation");
            m.Advance(0);Check(!m.Pressed&&!m.Armed&&m.Next==100,"CRT full reset");
            m=new SwitchMotion(a,5);
            m.Advance(150);m.Advance(141);Check(m.Pressed&&m.Next==140,"normal hysteresis");
            m.Advance(140);Check(!m.Pressed,"normal release");
            Check(Made68.DepthHundredths(45,330)==330&&Made68.DepthHundredths(1,330)==0&&Made68.DepthHundredths(250,330)==330,"depth clamp");
            var feed=new MagneticFeed(false);
            feed.Select(new[]{17,31},a);
            foreach(byte level in new byte[]{0,25,45,40,5})
                Check(feed.Receive(Made68.Report(8,9,new byte[]{17,level,1,2,31,34,3,4,64,35,0,0})),"sensor frame");
            feed.Select(new[]{17,31},a);
            var travel=feed.MotionAt(17);
            Check(!travel.Pressed&&travel.Armed&&feed.MotionAt(31).Pressed&&feed.MotionAt(64)==null,"two live switches retain independent RT states");
            feed.Receive(Made68.Report(8,9,new byte[]{17,7,1,2}));
            Check(feed.MotionAt(17).Pressed&&!travel.Pressed,"sub-frame reversals retained");
            var values=new byte[68];var adc=new int[68];feed.Snapshot(values,adc,null);
            Check(values[64]==0&&values[17]==7&&adc[17]==0,"only selected levels no background ADC");
            feed.Select(new[]{31},a);feed.Snapshot(values,adc,null);
            Check(values[17]==0&&feed.MotionAt(17)==null,"deselected state destroyed");
            var bad=Made68.Report(8,9,new byte[]{31,12,13,14});bad[7]^=1;
            Check(!feed.Receive(bad)&&!feed.Receive(Made68.Report(8,9,new byte[5])),"bad report ignored");
            feed.Forget();Check(feed.MotionAt(31)==null,"no retained travel");
            var cal=new MagneticFeed(true);cal.Select(Enumerable.Range(0,68).ToArray());
            var mask=Made68.Report(8,11,new byte[]{1,0,0,0,0,0,0,128,8});
            Check(!cal.Receive(mask)&&!cal.CanSave,"unsolicited calibration ignored");
            cal.Calibrating=true;cal.Since=Clock.Now;
            Check(!cal.CanSave&&cal.Receive(mask)&&!cal.CanSave,"hands off before calibrating");
            cal.Since-=3;
            var done=new bool[68];cal.Receive(Made68.Report(8,9,new byte[]{67,20,48,9}));
            Check(cal.Snapshot(values,adc,done)==3&&done[0]&&done[63]&&done[67]&&cal.CanSave&&adc[67]==2352,"mask, final key and ADC");
            for(int action=0;action<4;action++)
            {
                var w=new SimMade();var dev=new Made68(w);var original=dev.Read();
                var request=new MagneticFeed(true);
                w.OnWrite=delegate{
                    if(w.writes==1){request.Begin=true;if(action==0)request.Stop=true;}
                    if(w.writes==2&&w.calState==1)request.Stop=true;
                };
                if(action>1)w.failOn=action-1;
                if(action>1)Fails(()=>dev.Watch(request,original),"lost monitoring ack");
                else dev.Watch(request,original);
                Check(w.report==0&&w.calState==0&&request.RestoreProblem==null&&original.Same(dev.Read()),"report and calibration exit "+action);
            }
        }
        static void Lamps()
        {
            var device=new Made68(new SimMade());var initial=device.Read();var s=initial.Copy();
            Check(MadeLayout.Lights.Distinct().Count()==68&&MadeLayout.Switches.Length==68,"physical switch and lamp count");
            for(int i=0;i<68;i++)
            {
                var led=MadeLayout.Lights[i];var stem=MadeLayout.Switches[i];
                Check(MadeLayout.At(led)==i&&MadeLayout.At(stem)==i&&led.Y>stem.Y&&led.X==stem.X,"lamp placement "+i);
            }
            Check(MadeLayout.Units(61)==6.25&&MadeLayout.At(new Point(2,2))<0,"space and margin");
            int[] keys=new int[68],bar=new int[36];var preview=new SwitchLights();
            for(int m=0;m<11;m++)
            {
                s["mode"]=m;s["bar"]=m+1;s["light"+m]=60;
                preview.Render(s,false,1.11,keys,bar);
                Check(keys.Concat(bar).All(x=>x>=0&&x<=0xffffff),"valid preview "+m);
            }
            s["mode"]=0;s["bar"]=0;preview.Render(s,false,0,keys,bar);
            Check(keys.Concat(bar).All(x=>x==0),"lights off");
            s["rgb17"]=0xf0ad25;preview.Render(s,true,0,keys,bar);
            Check(keys[17]==0xf0ad25&&keys[18]==0xffffff,"palette without effect");
            s["mode"]=6;s["rising6"]=1;preview.Strike(17,1);preview.Render(s,false,1,keys,bar);
            Check(keys[17]==0xf0ad25&&keys.Count(k=>k!=0)==1,"focus strike");
            preview.Clear();preview.Render(s,false,1,keys,bar);
            Check(keys.All(x=>x==0),"stop animation");
            s=initial.Copy();s["random3"]=s["random6"]=s["rising5"]=1;s["split"]=1;s["autoCal"]=0;
            s["extreme17"]=1;s["adaptive17"]=1;s["preference31"]=2;
            var saved=device.Apply(initial,s);
            Check(saved.Same(s)&&device.Apply(saved,initial).Same(initial),"LED, adaptive RT, independent RT, calibration bit");
        }
        static void Themes()
        {
            var wire=new SimMade();var keyboard=new Made68(wire);var original=keyboard.Read();
            var all=LightingTheme.Library;
            Check(all.Length==12&&all.Select(t=>t.Name).Distinct().Count()==12,"12 themes");
            foreach(var theme in all)
            {
                var next=original.Copy();
                theme.Apply(next,false);
                Check(next["bar"]==original["bar"]&&theme.Matches(next),"do not change bar by default");
                Check(next.Values.All(p=>p.Value==original[p.Key]||p.Key=="mode"||p.Key.StartsWith("rgb")||
                    p.Key.StartsWith("random")||p.Key.StartsWith("rising")||p.Key.StartsWith("light")),"light fields only");
                theme.Apply(next,true);
                var saved=keyboard.Apply(original,next);
                Check(saved.Same(next)&&saved["bar"]==theme.Strip&&saved.SlotNames.SequenceEqual(original.SlotNames),"theme and bar roundtrip");
                Check(wire.colors[33][3]==8&&keyboard.Apply(saved,original).Same(original),"reserved RGB byte and undo");
            }
            var lime=all.First(t=>t.Name=="碳纤青柠");
            Check(lime.Colors[0]==lime.Colors[42]&&lime.Colors[0]!=lime.Colors[41]&&lime.Colors[17]!=lime.Colors[16],"green accents");
            var locations=new[]{46,47,50,51,52};
            var rgb=LightingTheme.Gradient(locations,0,0x0000ff,0xff0000);
            Check(rgb[0]==0x0000ff&&rgb[4]==0xff0000&&rgb[1]==0x2a00d4,"physical spacing");
            Check(LightingTheme.Gradient(locations,1,0xa0b0c0,0x000011).All(v=>v==0xa0b0c0),"zero span");
            foreach(int direction in Enumerable.Range(0,4))
            {
                var palette=LightingTheme.Gradient(LightingTheme.AllKeys,direction,0x112233,0x3366aa,0x7788ff);
                Check(palette.Contains(0x112233)&&palette.Contains(0x7788ff)&&palette.Distinct().Count()>=5,"gradient directions");
            }
            int[] lost={1,18,43,68,69,70};
            foreach(int fail in lost)
            {
                var w=new SimMade{failOn=fail};var dev=new Made68(w);var a=dev.Read();var b=a.Copy();
                lime.Apply(b,true);
                Fails(()=>dev.Apply(a,b),"interrupted theme "+fail);
                Check(dev.Read().Same(a)&&w.colors[33][3]==8,"theme restored "+fail);
            }
        }
        static DeviceSettings Programmed(DeviceSettings a)
        {
            var b=a.Copy();
            var dks=new SuperKey(0,0){First=40,Second=290,Name="测试",Min=5,Max=10};
            dks.Steps.Add(new Stroke(4,129));dks.Steps.Add(new Stroke(225,12));
            b.Programs.Add(dks.Id,dks.Text());
            foreach(int style in new[]{0,2,4,5,6})
            {
                var item=new SuperKey(1,style){Name="动作"+style,Style=style};
                if(style==4||style==5)item.First=300;
                if(style==6){item.First=20;item.Second=150;item.Third=300;}
                for(int j=0;j<item.Capacity;j++)item.Steps.Add(new Stroke(10+j));
                b.Programs.Add(item.Id,item.Text());
            }
            var macro=new SuperKey(2,7){Name="长宏",Repeat=2,Trigger=1,Interval=40,Min=3,Max=6};
            for(int i=0;i<40;i++){macro.Steps.Add(new Stroke(4,1,100+i));macro.Steps.Add(new Stroke(4,2,50));}
            b.Programs.Add(macro.Id,macro.Text());
            b["map22"]=Made68.ProgramUsage(0,0);b["fn1.16"]=Made68.ProgramUsage(1,4);b["fn2.30"]=Made68.ProgramUsage(2,7);
            b["fn3.17"]=Made68.Usage(2,0xcd);b["fn3.14"]=0x130000;b["fn3.13"]=0;
            new KeyPair(3,2){A=31,B=33,Mode=3,Bottom=1}.Store(b);
            new KeyPair(5,0){A=17,B=32}.Store(b);
            new KeyPair(4,1){A=26,B=78}.Store(b);
            return b;
        }
        static void Programs()
        {
            var w=new SimMade();var dev=new Made68(w);var a=dev.Read();var b=Programmed(a);
            var result=dev.Apply(a,b);int writes=w.writes;
            Check(result.Same(b)&&writes>=18&&result.Programs.Count==7,"80 events, DKS, SOCD, RS, END, five advanced kinds, four layers");
            string path=DeviceFiles.Save(result);
            Check(DeviceFiles.Read(path,a).Same(result),"super-key file round trip");
            var bad=result.Copy();bad.Programs.Remove("A4");
            Fails(()=>dev.Apply(result,bad),"unbind before removal");
            bad=result.Copy();new KeyPair(4,2){A=31,B=4}.Store(bad);
            Fails(()=>dev.Apply(result,bad),"conflicting pair");
            bad=result.Copy();bad["fn3.11"]=Made68.ProgramUsage(2,0);
            Fails(()=>dev.Apply(result,bad),"dangling macro");
            var copy=SuperKey.Parse("M7",b.Programs["M7"]);copy.Steps.RemoveAt(79);
            Fails(copy.CheckForWrite,"release required");
            var tape=new MacroTape(4);tape.Add(4,true,20);tape.Add(4,true,23);tape.Add(5,true,25);
            Check(!tape.Add(6,true,26),"room to release keys");tape.Finish(60);
            Check(tape.Steps.Count==4&&tape.Steps.First().Delay==5&&tape.Steps.Last().State==2&&MacroTape.FromKey(Key.RightShift)==229,"record with key-up");
            Check(dev.Apply(result,a).Same(a),"super-key recovery");
            for(int n=1;n<=writes;n++)
            {
                var wire=new SimMade{failOn=n};var session=new Made68(wire);
                Fails(()=>session.Apply(a,b),"lost rule ack "+n);
                Check(session.Read().Same(a),"rollback including macro fragment "+n);
            }
        }
        static void Banks()
        {
            var wire=new BankedWire();
            var device=new Made68(wire);var a=device.Read();
            var b=Programmed(a);b["ap17"]=200;b["release17"]=190;b["rgb17"]=0x22ff00;
            var programmed=device.Apply(a,b);
            Check(device.SaveToBoard(programmed,0,BoardGroups.All).Same(b)&&wire.Swaps==0,"verify only");
            var dest=new Made68(wire.Banks[1]);var original=dest.Read();
            var partial=DeviceSession.TransferSettings(b,original,BoardGroups.Common);
            Check(partial.Programs.Count==0&&partial["fn3.17"]==b["fn3.17"]&&partial["map22"]==a["map22"],"preserve macro slots by default");
            Check(device.SaveToBoard(programmed,1,BoardGroups.Common).Same(b)&&wire.Swaps==2&&dest.Read().Same(partial),"save copy and return");
            var expected=DeviceSession.TransferSettings(b,original,BoardGroups.All);
            Check(device.SaveToBoard(programmed,1,BoardGroups.All).Same(b)&&dest.Read().Same(expected)&&wire.Selected==0,"copy with rules");
            wire.Banks[2].failOn=2;
            var second=new Made68(wire.Banks[2]);var prior=second.Read();
            Fails(()=>device.SaveToBoard(programmed,2,BoardGroups.All),"interrupted board copy");
            Check(wire.Selected==0&&device.Read().Same(b)&&second.Read().Same(prior),"both profiles restored after error");
            wire.Banks[0].nkro=0;
            int swaps=wire.Swaps;
            Fails(()=>device.SaveToBoard(programmed,1,BoardGroups.All),"conflicting configuration");
            Check(wire.Swaps==swaps,"no swap on stale baseline");
        }
        static void Names()
        {
            var wire=new SimMade();
            var keyboard=new Made68(wire);
            wire.names[2]="Onboard Profile Z";
            var a=keyboard.Read();
            Check(a.SlotName=="板载配置 1"&&BoardNames.Title(a,2)=="Onboard Profile Z","exact default localization only");
            foreach(string value in new[]{"","  ","A/B","\n","中文名称有七字","a⭐b","\0","123456789012345678901"})
                Fails(()=>BoardNames.Rename(keyboard,a,1,value),"invalid label");
            Check(wire.writes==0,"invalid label never sent");
            var b=BoardNames.Rename(keyboard,a,3,"中文配置 9");
            Check(wire.writes==1&&wire.profile==0&&b.Same(a)&&b.SlotNames[3]=="中文配置 9"&&
                File.ReadAllLines(keyboard.Backup+".names").SequenceEqual(a.SlotNames),"rename inactive, preserve active and back up raw names");
            Fails(()=>BoardNames.Rename(keyboard,a,2,"stale"),"stale names");
            BoardNames.Rename(keyboard,b,3,b.SlotNames[3]);
            Check(wire.writes==1,"no-op rename");
            wire.failOn=2;
            Fails(()=>BoardNames.Rename(keyboard,b,0,"abcdefghijklmnopqrst"),"lost name ack");
            Check(keyboard.Read().SlotNames.SequenceEqual(b.SlotNames)&&wire.writes==3,"name rollback");
            wire.failOn=4;wire.OnWrite=delegate{wire.names[0]="Other user";};
            Fails(()=>BoardNames.Rename(keyboard,b,0,"next"),"concurrent label");
            Check(wire.names[0]=="Other user"&&wire.writes==4,"never overwrite external rename");
            var mouseWire=new SimMouse();var mouse=new Duckbill(mouseWire);var initial=mouse.Read();
            var changed=BoardNames.Rename(mouse,initial,0,"游戏 (1)");
            Check(changed.SlotName=="游戏 (1)"&&mouse.Read().SlotName==changed.SlotName&&mouseWire.writes==0,"mouse alias local only");
            Check(BoardNames.Rename(mouse,changed,0,initial.SlotName).SlotName==initial.SlotName&&mouseWire.writes==0,"restore mouse label");
        }
        internal static void Run()
        {
            Types();Motion();Lamps();Themes();Programs();Banks();Names();
            Console.WriteLine("PASS switches, independent travel, calibration cancellation, physical lamps, advanced keys and independent banks with interruption recovery");
        }
    }
}
