using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace NT1Desk
{
    internal static class PeripheralTests
    {
        static void Check(bool result,string message){Tests.Check(result,"hub "+message);}
        static void Reject<T>(Action body,string name) where T:Exception
        {
            try{body();}catch(T){Check(true,name);return;}
            throw new Exception("Missing rejection "+name);
        }
        static DeviceSettings ChangeMade(DeviceSettings s)
        {
            var t=s.Copy();
            for(int i=0;i<68;i++)
            {
                t["ap"+i]=220;t["release"+i]=210;t["down"+i]=13;t["up"+i]=11;
                t["rt"+i]=t["cont"+i]=1;t["dead"+i]=3;
            }
            t["mode"]=6;t["light7"]=18;t["speed7"]=2;t["nkro"]=0;t["map57"]=79;
            t["rgb33"]=0x725ef0;t["rgb67"]=0;t["bar"]=6;t["hue3"]=225;t["sat3"]=240;t["lum6"]=108;t["tempo6"]=3;
            return t;
        }
        static void Made()
        {
            Check(Made68.Crc(Encoding.ASCII.GetBytes("123456789"))==0x29b1,"CRC vector");
            Check(Made68.Names.Length==68&&Made68.Defaults.Length==68&&Made68.Names[17]=="W"&&Made68.Names[63]=="Fn","physical key table");
            var req=Made68.Report(10,0x83,new byte[2]);
            Check(req.Length==65&&BitConverter.ToString(req,0,11)=="00-0A-83-02-00-00-00-0F-1D-00-00","keyboard read frame");
            var wire=new SimMade();
            using(var h=new Made68(wire))
            {
                var a=h.Read();var b=ChangeMade(a);
                Check(a["ap17"]==100&&a["dead33"]==1&&a["ap0"]==150&&a["map63"]==-1&&a["light7"]==19,"keyboard decode");
                Check(wire.writes==0,"no writes on read");
                wire.OnWrite=delegate{Check(h.Backup!=null&&File.Exists(h.Backup),"backup before keyboard write");};
                Check(h.Apply(a,b).Same(b)&&wire.writes>14,"68-key AP, RT, dead zone, light, map batches");
                Check(wire.rt[14][2]==11&&wire.mode==6&&wire.nkro==0,"flags preserved");
                Check(wire.colors[33].SequenceEqual(new byte[]{0x72,0x5e,0xf0,8})&&wire.bar==6,"RGB tail and active mode");
                Check(h.Apply(b,a).Same(a)&&wire.rt[14][2]==8,"roundtrip");
                Check(wire.bar==0&&wire.bars[6][2]==200,"restore inactive mode while keeping top bar off");
                var broken=a.Copy();broken["map63"]=5;
                Reject<InvalidDataException>(()=>h.Apply(a,broken),"protect Fn");
                broken=a.Copy();broken["down4"]=0;Reject<InvalidDataException>(()=>h.Apply(a,broken),"RT bounds");
                broken=a.Copy();broken["ap1"]=121;Reject<InvalidDataException>(()=>h.Apply(a,broken),"AP step");
                broken=a.Copy();broken["rgb1"]=0x1000000;Reject<InvalidDataException>(()=>h.Apply(a,broken),"RGB bounds");
                broken=a.Copy();broken["lum10"]=249;Reject<InvalidDataException>(()=>h.Apply(a,broken),"bar brightness bounds");
                wire.corrupt=true;Reject<InvalidDataException>(()=>h.Read(),"CRC mismatch");
                wire.profile=1;Reject<InvalidDataException>(()=>h.Apply(a,b),"profile drift");
            }
            var probe=new SimMade();
            var check=new Made68(probe);var baseline=check.Read();
            check.Apply(baseline,ChangeMade(baseline));
            foreach(int n in Enumerable.Range(1,probe.writes))
            {
                var w=new SimMade{failOn=n};var device=new Made68(w);
                var a=device.Read();
                Reject<IOException>(()=>device.Apply(a,ChangeMade(a)),"keyboard fault "+n);
                Check(device.Read().Same(a),"keyboard rollback at "+n);
                Check(DeviceFiles.Read(device.Backup,a).Same(a),"keyboard backup usable");
            }
            var interrupted=new Made68(new SimMade{failOn=1});var off=interrupted.Read();var tweak=off.Copy();
            tweak["lum11"]=199;
            Reject<IOException>(()=>interrupted.Apply(off,tweak),"unexpected bar activation");
            Check(interrupted.Read().Same(off),"bar power restored on interruption");
            Console.WriteLine("PASS keyboard packets, 68-key edits, reserved keys, RGB, light bar and rollback at all "+probe.writes+" writes");
        }
        static DeviceSettings ChangeMouse(DeviceSettings a)
        {
            var b=a.Copy();
            b["count"]=5;b["stage"]=3;b["rate"]=2000;b["x0"]=42000;b["y0"]=30100;
            b["x2"]=10050;b["y3"]=10000;b["rgb1"]=0xaaff39;b["lod"]=7;
            b["angle"]=-13;b["rotate"]=1;b["sync"]=1;b["snap"]=1;b["ripple"]=1;
            b["sleep"]=b["peakDuration"]=30;b["peakTimer"]=1;b["power"]=1;b["button4"]=5;b["debounce"]=4;b["led"]=1;
            b["far"]=1;b["receiverLed"]=3;b["bhop"]=320;
            return b;
        }
        static void Mouse()
        {
            Check(BitConverter.ToString(Duckbill.Report(3,0,0,null))=="08-03-00-00-00-00-00-00-00-00-00-00-00-00-00-00-4A","mouse status request");
            var status= Duckbill.Report(10,0,1,new byte[]{0x45});
            Check(MouseStatus.Flags(status)==0x45&&MouseStatus.Flags(Duckbill.Report(4,0,1,new byte[]{1}))==0,"only mouse status events");
            status[16]^=1;
            Check(MouseStatus.Flags(status)==0&&MouseStatus.Flags(null)==0,"malformed mouse notification ignored");
            for(int dpi=10;dpi<=42000;dpi+=Duckbill.Step(dpi))
            {
                int packed=Duckbill.Encode(dpi);
                Check(Duckbill.Decode(packed&255,packed>>8)==dpi,"DPI "+dpi);
            }
            Check(Duckbill.Encode(1600)==159&&Duckbill.Encode(800)==79&&Duckbill.Encode(3200)==0x43f,"known sensor values");
            foreach(int n in new[]{0,9,15,10020,30050,42100})Reject<InvalidDataException>(()=>Duckbill.Encode(n),"DPI bounds");
            var wire=new SimMouse();
            using(var h=new Duckbill(wire))
            {
                wire.sleeping=true;Reject<SleepingMouse>(()=>h.Read(),"sleep");wire.sleeping=false;
                wire.wrongModel=true;Reject<InvalidDataException>(()=>h.Read(),"paired model");wire.wrongModel=false;
                wire.corrupt=true;Reject<InvalidDataException>(()=>h.Read(),"packet checksum");
                wire.storage[1]^=1;Reject<InvalidDataException>(()=>h.Read(),"field checksum");wire.storage[1]^=1;
                var before=wire.storage.ToArray();var a=h.Read();var b=ChangeMouse(a);
                Check(wire.writes==0&&a["x0"]==1600&&a["y1"]==800&&a["count"]==2&&a["rate"]==4000&&a["lod"]==4,"mouse decode");
                Check(a["button3"]==4&&a["button4"]==5&&a["button5"]==6,"mouse buttons");
                var bad=a.Copy();bad["stage"]=2;Reject<InvalidDataException>(()=>h.Apply(a,bad),"stage index");
                bad=a.Copy();bad["button0"]=0;Reject<InvalidDataException>(()=>h.Apply(a,bad),"primary button");
                wire.slot=1;Reject<InvalidDataException>(()=>h.Apply(a,b),"slot changed");wire.slot=0;
                bad=a.Copy();bad.Path="alternate";Reject<InvalidDataException>(()=>h.Apply(bad,b),"wrong path");
                bad=a.Copy();bad["angle"]=7;Reject<InvalidDataException>(()=>h.Apply(bad,b),"concurrent change");
                Check(wire.writes==0,"blocked all invalid writes");
                Check(h.Apply(a,b).Same(b),"mouse application");
                Check(wire.storage[6]==32&&wire.storage[8]==0&&wire.storage[187]==10&&wire.storage[189]==243&&wire.far==1&&wire.receiverLed==3,
                    "BHOP, receiver, reserved fields and signed angle");
                Check(h.Apply(b,a).Same(a)&&before.SequenceEqual(wire.storage),"mouse data restored");
            }
            var model=new SimMouse();var apply=new Duckbill(model);var baseMouse=apply.Read();
            apply.Apply(baseMouse,ChangeMouse(baseMouse));
            for(int i=1;i<=model.writes;i++)
            {
                var w=new SimMouse{failOn=i};var h=new Duckbill(w);var a=h.Read();var orig=w.storage.ToArray();
                Reject<IOException>(()=>h.Apply(a,ChangeMouse(a)),"mouse fault");
                Check(w.storage.SequenceEqual(orig)&&h.Read().Same(a),"mouse rollback "+i);
            }
            var lost=new SimMouse{permanent=true,failOn=2};var mouse=new Duckbill(lost);var baseline=mouse.Read();
            try{mouse.Apply(baseline,ChangeMouse(baseline));throw new Exception("missing unplug");}
            catch(IOException e){Check(e.Message.Contains("未能确认完整恢复")&&DeviceFiles.Read(mouse.Backup,baseline).Same(baseline),"unplug notice");}
            lost.offline=false;
            Check(mouse.Apply(mouse.Read(),baseline).Same(baseline),"recover from file after replug");
            Console.WriteLine("PASS ATK sensor steps, report and field checks, profile guards, disconnect and rollback");
        }
        static void Razer()
        {
            Check(BitConverter.ToString(BlackShark.Frame(0xe1,1),0,12)=="02-80-07-00-00-50-41-0E-00-02-E1-01","remote handshake");
            var bad=new SimShark{ready=false};using(var session=new BlackShark(bad))
            {
                Reject<IOException>(()=>session.Read(),"unresponsive receiver");
                Check(!bad.remote&&bad.writes==0,"remote closed on timeout");
                bad.ready=true;bad.wrongModel=true;Reject<InvalidDataException>(()=>session.Read(),"other paired headset");
            }
            var dev=new SimShark();
            using(var h=new BlackShark(dev))
            {
                var s=h.Read();
                Check(s.Battery==72&&s["level"]==4&&s["eq2"]==-128&&!dev.remote,"headset state");
                var invalid=s.Copy();invalid["eq2"]=5;
                Reject<InvalidDataException>(()=>h.Apply(s,invalid),"protect factory mode");
                invalid["preset"]=255;Reject<InvalidDataException>(()=>h.Apply(s,invalid),"confirm custom before band writes");
                var b=s.Copy();b["preset"]=255;
                var custom=h.Apply(s,b);
                Check(dev.eqWrites==0&&custom["eq8"]==0&&custom["preset"]==255,"selector and re-read");
                var t=custom.Copy();t["idle"]=30;t["side"]=1;t["level"]=3;t["dnd"]=1;t["eq0"]=-12;t["eq9"]=12;
                Check(h.Apply(custom,t).Same(t)&&dev.bands[0]==244&&dev.bands[9]==12&&dev.eqWrites==1,"signed bands and settings");
                Check(h.Apply(t,custom).Same(custom),"restore custom EQ");
                var esports=custom.Copy();esports["preset"]=0xfe;
                var picked=h.Apply(custom,esports);
                Check(picked["preset"]==0xfe&&dev.state[0x1d]==2&&picked["eq0"]==-128&&!dev.remote,"esports protected");
            }
            foreach(bool ignore in new[]{false,true})
            {
                var w=new SimShark{ignorePreset=ignore,ignoreGroup=!ignore};
                var h=new BlackShark(w);var start=h.Read();var target=start.Copy();target["preset"]=0xfa;
                Reject<IOException>(()=>h.Apply(start,target),"preset or group not confirmed "+ignore);
                Check(h.Read().Same(start)&&w.state[0x1d]==1&&w.eqWrites==0&&!w.remote,"restore both halves of preset "+ignore);
            }
            for(int i=1;i<=7;i++)
            {
                var w=new SimShark{failOn=i};w.state[0x13]=255;
                var h=new BlackShark(w);var a=h.Read();var b=a.Copy();b["eq0"]=1;b["level"]=5;b["dnd"]=1;
                Reject<IOException>(()=>h.Apply(a,b),"headset fault");
                Check(h.Read().Same(a)&&!w.remote,"headset rollback "+i);
            }
            for(int i=1;i<=2;i++)
            {
                var w=new SimShark{failOn=i};w.state[0x13]=255;w.bands[2]=4;
                var h=new BlackShark(w);var a=h.Read();var b=a.Copy();b["preset"]=7;
                for(int band=0;band<10;band++)b["eq"+band]=-128;
                Reject<IOException>(()=>h.Apply(a,b),"preset switch fault");
                Check(h.Read().Same(a)&&w.eqWrites==0&&!w.remote,"switch rollback without curve write "+i);
            }
            byte[] eventData=new byte[64];
            new byte[]{2,26,80,73,14,0,0,0,0,0,2,0,227,1,80,73,8,0,0,0,0,0,4,0,32,2,1,1}.CopyTo(eventData,0);
            Check(HeadsetEvent.Parse(eventData).Single().Id==32,"packed headset notification");
            eventData[1]=11;Check(!HeadsetEvent.Parse(eventData).Any(),"reject truncated event");
            var mixed=new SimShark{packed=true};
            mixed.state[0x13]=255;mixed.bands[7]=252;
            using(var h=new BlackShark(mixed))
            {
                var s=h.Read();
                Check(s.Battery==72&&s["eq7"]==-4&&!mixed.remote&&mixed.writes==0,"read after receiver status and battery event");
                var t=s.Copy();t["eq9"]=3;
                Check(h.Apply(s,t).Same(t)&&mixed.eqWrites==1,"verify EQ with packed replies");
                mixed.wrongModel=true;
                Reject<InvalidDataException>(()=>h.Read(),"packed replies still check model");
            }
            var frame=new byte[64];
            new byte[]{2,29,80,73,8,0,0,0,0,0,4,0,33,2,1,66,80,73,8,0,0,0,0,0,5,0,3,1,2,5,86}.CopyTo(frame,0);
            Check(HeadsetPacket.Reply(frame,3).SequenceEqual(new byte[]{5,86})&&HeadsetEvent.Parse(frame).Single().Value==66,"event and reply share report");
            Check(HeadsetPacket.Reply(frame,33)==null,"event does not satisfy a query");
            for(int len=0;len<=255;len++)
            {
                frame[1]=(byte)len;
                Check((HeadsetPacket.Reply(frame,3)!=null)==(len==29),"ignore padding and reject truncated reports");
            }
            frame[1]=29;
            foreach(int i in new[]{0,2,3,10,11,14,16,17,18,24,25,26,27,28})
            {
                byte old=frame[i];frame[i]=255;
                Check(HeadsetPacket.Reply(frame,3)==null,"invalid packed header at "+i);
                frame[i]=old;
            }
            Array.Copy(frame,16,frame,31,15);frame[1]+=15;
            Check(HeadsetPacket.Reply(frame,3)==null,"ignore ambiguous duplicate replies");
            foreach(var key in new[]{MediaKey.PlayPause,MediaKey.Next,MediaKey.Previous})
            {
                var pair=Media.Events(key);
                Check(pair.Length==2&&pair[0].Kind==1&&pair[0].Key==(ushort)key&&pair[1].Key==pair[0].Key&&pair[0].Flags==1&&pair[1].Flags==3,"media event pair");
            }
            Reject<ArgumentOutOfRangeException>(()=>Media.Events((MediaKey)0x41),"no arbitrary keys");
            Reject<InvalidOperationException>(()=>VolumePanel.Update(AudioTarget.Rode,"",.5,null),"no Rode through headset");
            Console.WriteLine("PASS headset link, EQ safety, timeout, rollback, microphone isolation and media commands");
        }
        static void Onboard()
        {
            foreach(bool isMouse in new[]{false,true})
            {
                SimWire wire=isMouse?(SimWire)new SimMouse():new SimMade();
                var device=isMouse?(DeviceSession)new Duckbill(wire):new Made68(wire);
                var first=device.Read();
                Check(device.SwitchSlot(first,0).Same(first)&&wire.writes==0,"skip active profile");
                Reject<InvalidDataException>(()=>device.SwitchSlot(first,4),"profile range");
                var second=device.SwitchSlot(first,2);
                Check(second.Slot==2&&wire.writes==1&&DeviceFiles.Read(device.Backup,first).Same(first),"switch confirms slot and backup");
                Reject<InvalidDataException>(()=>device.SwitchSlot(first,1),"stale profile blocked");
                Check(device.SwitchSlot(second,0).Same(first),"switch back");
                wire.failOn=3;
                Reject<IOException>(()=>device.SwitchSlot(first,1),"lost switch acknowledgement");
                Check(device.Read().Same(first)&&wire.writes==4,"recover original profile");
            }
            var shark=new BlackShark(new SimShark());
            Reject<InvalidDataException>(()=>shark.SwitchSlot(shark.Read(),1),"no headset profile switching");
            Console.WriteLine("PASS onboard profile verification, stale slot and recovery");
        }
        static void Presets()
        {
            var a=new Made68(new SimMade()).Read();
            var name=DeviceFiles.Save(a,"测试 键盘");
            Check(DeviceFiles.Read(name,a).Same(a)&&DeviceFiles.History(a,true).Contains(name),"preset round trip");
            Reject<IOException>(()=>DeviceFiles.Save(a,@"..\test"),"bad name");
            var other=new Duckbill(new SimMouse()).Read();
            foreach(var source in new[]{a,other,new BlackShark(new SimShark()).Read()})
            {
                string file=Path.Combine(DeviceFiles.Root,"movement-"+source.Kind+".desk");
                DeviceFiles.Export(source,file,false);
                Check(DeviceFiles.Read(file,source).Same(source)&&!File.ReadAllText(file).Contains(source.Path),"export only device settings");
                Reject<IOException>(()=>DeviceFiles.Export(source,file,false),"refuse unintended replace");
                DeviceFiles.Export(source,file,true);
                Reject<InvalidDataException>(()=>DeviceFiles.Export(source,file+".txt",false),"format extension");
                var seen=source.Copy();seen[seen.Values.Keys.First()]++;
                Reject<IOException>(()=>DeviceFiles.Import(file,source,seen,"旧的"),"import detects changed contents");
                var saved=DeviceFiles.Import(file,source,source,"副本");
                Check(DeviceFiles.Read(saved,source).Same(source),"import "+source.Kind);
                DeviceFiles.RenameSaved(saved,"新名称",source);
                var renamed=DeviceFiles.History(source,true).Single(p=>p.EndsWith(" 新名称.desk"));
                Check(!File.Exists(saved)&&DeviceFiles.Read(renamed,source).Same(source),"rename without writing hardware");
                Reject<IOException>(()=>DeviceFiles.RenameSaved(file,"无效",source),"reject outside folder");
                Reject<IOException>(()=>DeviceFiles.RenameSaved(renamed,@"..\wrong",source),"reject folder separator");
            }
            Reject<InvalidDataException>(()=>DeviceFiles.Read(name,other),"device mismatch");
            File.AppendAllText(name,"map4=9\n");
            Reject<InvalidDataException>(()=>DeviceFiles.Read(name,a),"duplicate fields");
            File.WriteAllLines(name,new[]{"DeviceDesk-1 MADE68ULTRA-GL 0"}.Concat(a.Values.Where(p=>!Made68.IsLightField(p.Key)).Select(p=>p.Key+"="+p.Value)));
            var now=a.Copy();now["rgb0"]=0;now["bar"]=6;now["tempo6"]=8;
            Check(DeviceFiles.Read(name,now).Same(now),"old draft keeps current RGB and bar");
            File.WriteAllText(name,"DeviceDesk-1 MADE68ULTRA-GL 0\nap5=50\n");
            Reject<InvalidDataException>(()=>DeviceFiles.Read(name,a),"truncated preset");
            File.WriteAllText(name,new string('x',65537));
            Reject<InvalidDataException>(()=>DeviceFiles.Read(name,a),"oversize");
            File.Delete(name);
        }
        internal static void Run()
        {
            var old=DeviceFiles.Root;
            string temp=Path.GetFullPath(Path.GetTempPath());
            string scratch=Path.Combine(temp,"DeviceDesk-Tests-"+Guid.NewGuid().ToString("N"));
            try
            {
                DeviceFiles.Scratch(scratch);
                Made();Mouse();Razer();Presets();Onboard();
                UpdateTests.Run();ModelTests.Run();ArchiveTests.Run();
                AdvancedTests.Run();MouseRulesTests.Run();
                Desk.TestHub();
            }
            finally
            {
                DeviceFiles.Scratch(old);
                if(Directory.Exists(scratch)&&Path.GetFullPath(scratch).StartsWith(temp,StringComparison.OrdinalIgnoreCase)&&
                    Path.GetFileName(scratch).StartsWith("DeviceDesk-Tests-",StringComparison.Ordinal))
                    Directory.Delete(scratch,true);
            }
        }
    }
}
