using System;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    internal static class MouseRulesTests
    {
        static void Check(bool ok,string why){Tests.Check(ok,"ATK "+why);}
        static void Reject(Action action,string why)
        {
            try{action();}
            catch(Exception ex)
            {
                if(!(ex is InvalidDataException||ex is IOException))throw;
                Check(true,why);return;
            }
            throw new Exception("expected rejection "+why);
        }
        static void Angles()
        {
            for(int deg=-29;deg<30;deg+=2)
            {
                var track=new AngleSamples();
                double slope=Math.Tan(deg*Math.PI/180);
                for(int i=0;i<52;i++)track.Add(11,11*slope);
                Check(!track.Valid,"single stroke");
                for(int i=0;i<52;i++)track.Add(-11,-11*slope);
                track.Add(300,900);track.Add(0,0);
                Check(track.Valid&&track.Progress==100&&track.Correction(0)==-deg,"correction "+deg);
            }
            var cross=new AngleSamples();
            for(int i=0;i<100;i++){cross.Add(-9,9);cross.Add(9,9);}
            Check(!cross.Valid,"unreliable angle");
        }
        static MouseScript Many()
        {
            var script=new MouseScript(false,11);
            for(int i=0;i<35;i++)
            {
                script.Steps.Add(new Stroke(4+i,1,17+i));
                script.Steps.Add(new Stroke(4+i,2,2200+i));
            }
            return script;
        }
        static DeviceSettings Target(DeviceSettings a)
        {
            var next=a.Copy();
            var script=Many();
            next.Programs.Add(script.Id,script.Text());
            Duckbill.Assign(next,5,Duckbill.Macro,script.Slot,254);
            Duckbill.Assign(next,2,Duckbill.Shortcut,0,0,MouseScript.Shortcut(2,6,224,225));
            Duckbill.Assign(next,3,Duckbill.Fire,41,3);
            Duckbill.Assign(next,1,1);
            Duckbill.Assign(next,0,2);
            return next;
        }
        static void Scripts()
        {
            var all=Enumerable.Range(4,112).Where(k=>MouseScript.CanUse(k,false)).Concat(Enumerable.Range(224,8))
                .Concat(Made68.MediaKeys.Keys.Concat(MouseScript.ExtraMedia.Keys).Select(k=>Made68.Usage(2,k)))
                .Concat(MouseScript.MouseCodes).Concat(MouseScript.WheelCodes);
            foreach(int k in all)
            {
                var script=new MouseScript(false,1);
                if(MouseScript.WheelCodes.Contains(k))script.Steps.Add(new Stroke(k,3,153));
                else{script.Steps.Add(new Stroke(k,1,0));script.Steps.Add(new Stroke(k,2,65535));}
                var bytes=script.Encode();var result=MouseScript.Empty(script.Id);result.Decode(bytes);
                Check(script.Text()==result.Text()&&Duckbill.Check(bytes,0,bytes.Length)==0,"codec "+k);
                bytes[2]^=1;Reject(()=>result.Decode(bytes),"invalid checksum");
                if(!MouseScript.CanUse(k,true))continue;
                var chord=MouseScript.Shortcut(2,k);
                result=MouseScript.Empty(chord.Id);result.Decode(chord.Encode());
                Check(chord.Text()==result.Text(),"shortcut "+k);
            }
            foreach(string id in new[]{"M12","M03","M-1","S6","S11","H1","X","1"})Reject(()=>MouseScript.Empty(id),"bad action ID");
            Reject(()=>MouseScript.Shortcut(0,4,224,224),"duplicate modifiers");
            Reject(()=>MouseScript.Shortcut(1,4,224,225,226),"too many modifiers");
            Reject(()=>MouseScript.Shortcut(1,224,224),"same key twice");
            Reject(()=>MouseScript.Parse("M1","4,2,3"),"up without down");
            Reject(()=>MouseScript.Parse("M1","4,1,3"),"missing up");
            Reject(()=>MouseScript.Parse("M1","4,1,3;4,2,65536"),"invalid delay");
            var full=Many();Check(full.Events==70&&full.Encode().Length==352,"70 action maximum");
            full.Steps.Add(new Stroke(MouseScript.WheelCodes[1],3,42));Reject(()=>full.Encode(),"macro overflow");
        }
        static void Bindings()
        {
            var wire=new SimMouse();var mouse=new Duckbill(wire);var a=mouse.Read();
            var b=a.Copy();
            Duckbill.Assign(b,0,2);Reject(()=>mouse.Apply(a,b),"require left button");
            for(int n=0;n<Duckbill.Actions.Length;n++)
            {
                b=a.Copy();Duckbill.Assign(b,3,n);
                var saved=mouse.Apply(a,b);
                Check(saved.Same(b),"button action "+n);
                Check(mouse.Apply(saved,a).Same(a),"restore "+n);
            }
            b=a.Copy();Duckbill.Assign(b,4,Duckbill.Fire,2,1);Reject(()=>mouse.Apply(a,b),"minimum fire interval");
            Duckbill.Assign(b,4,Duckbill.Fire,55,4);Reject(()=>mouse.Apply(a,b),"maximum fire repeats");
            Duckbill.Assign(b,4,Duckbill.Macro,1,1);Reject(()=>mouse.Apply(a,b),"empty macro");
            var next=Target(a);string path=DeviceFiles.Save(next);
            Check(DeviceFiles.Read(path,a).Same(next),"preset with 70 actions and shortcut");
            var dest=DeviceSession.TransferSettings(next,a,BoardGroups.Keys);
            Check(dest["button5"]==a["button5"]&&dest.Programs.Count==1&&dest.Programs["S2"]==next.Programs["S2"]&&
                dest["repeat3"]==3&&dest["button0"]==2&&dest["button1"]==1,"copy settings without redirecting macro");
            wire.writes=0;
            var after=mouse.Apply(a,next);
            Check(after.Same(next)&&wire.writes>35,"long transaction");
            int required=wire.writes;
            var remove=after.Copy();remove.Programs.Remove("M11");Reject(()=>mouse.Apply(after,remove),"bound deletion");
            var old=after;
            foreach(int n in new[]{1,4,252,253,254,255})
            {
                var test=old.Copy();Duckbill.Assign(test,5,Duckbill.Macro,11,n);old=mouse.Apply(old,test);
                Check(old.Same(test),"repeat mode "+n);
            }
            Check(mouse.Apply(old,a).Same(a),"clear macro, shortcut and bindings");
            for(int fail=1;fail<=required;fail++)
            {
                var interrupted=new SimMouse{failOn=fail};var session=new Duckbill(interrupted);
                byte[] before=(byte[])interrupted.storage.Clone();
                Reject(()=>session.Apply(a,next),"lost reply "+fail);
                Check(interrupted.storage.SequenceEqual(before)&&session.Read().Same(a),"full byte recovery "+fail);
            }
            var unknown=new SimMouse();var other=new Duckbill(unknown);
            unknown.storage[799]=199;
            var basis=other.Read();Check(basis.Programs["M0"]==MouseScript.Unknown,"unrecognized slot");
            var clear=basis.Copy();clear.Programs.Clear();
            Reject(()=>other.Apply(basis,clear),"reserved macro preserved");
            Check(unknown.writes==0,"no overwrite");
        }
        static void Wired()
        {
            var realName="ATK Duckbill Ultra";
            var a=new SimMouse{direct=true};
            var usb=new HidInfo{Path=a.Path,Pid=0x11a6,Vid=0x373b,Page=0xff02,Usage=2,Feature=0,Input=17,Output=17,Version=0x300,ProductName=realName};
            var receiver=new HidInfo{Path="receiver",Pid=0x11d8,Vid=0x373b,Page=0xff02,Usage=2,Feature=0,Input=17,Output=17,Version=0x301,
                ProductName="Wireless mouse 8k dongle-H",Maker="compx"};
            var both=new[]{receiver,usb};
            Check(DeviceWire.Candidates(Peripheral.Atk,both).Single()==usb,"wired precedence");
            Check(DeviceWire.Candidates(Peripheral.Atk,both,true).Single()==receiver,"explicit receiver version only");
            Check(DeviceWire.Candidates(Peripheral.Atk,new[]{usb,usb,receiver}).Length==2,"ambiguous cables");
            usb.ProductName="ATK Duckbill Elite";Check(!DeviceWire.Match(Peripheral.Atk,usb),"wrong model");
            usb.ProductName=realName;usb.Page=0xff04;Check(!DeviceWire.Match(Peripheral.Atk,usb),"not a settings collection");
            var mouse=new Duckbill(a);var baseline=mouse.Read();var raw=(byte[])a.storage.Clone();
            Check(baseline.WiredMouse&&baseline.Hardware==null&&baseline["far"]==-1&&baseline["receiverLed"]==-1,"no wireless fields");
            Reject(()=>mouse.ReceiverVersion(),"no receiver on cable");
            var change=baseline.Copy();change["receiverLed"]=0;
            Reject(()=>mouse.Apply(baseline,change),"no wireless commands on wire");
            Check(a.writes==0,"no writes for invalid field");
            change=baseline.Copy();change["x0"]+=10;
            var result=mouse.Apply(baseline,change);Check(result.Same(change),"wired read/write");
            Check(mouse.Apply(result,baseline).Same(baseline)&&a.storage.SequenceEqual(raw),"wired undo");
            var rf=new Duckbill(new SimMouse());var wireless=rf.Read();
            Reject(()=>rf.Apply(baseline,change),"never apply across transports");
            var cablePreset=DeviceFiles.Save(baseline);var receiverPreset=DeviceFiles.Save(wireless);
            Check(DeviceFiles.Read(cablePreset,wireless).Same(wireless),"cable does not clear receiver settings");
            Check(DeviceFiles.Read(receiverPreset,baseline).Same(baseline),"receiver settings do not enter cable");
            a.wrongModel=true;Reject(()=>mouse.Read(),"require cid and mid on wired device");
        }
        internal static void Run()
        {
            Angles();Scripts();Bindings();Wired();
            Console.WriteLine("PASS ATK angle, shortcut, macro, regular and fire actions, reserved data and byte-for-byte rollback at each write");
        }
    }
}
