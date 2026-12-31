using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Reflection;

namespace NT1Desk
{
    internal static class ModelTests
    {
        static void Check(bool ok,string detail){Tests.Check(ok,"model "+detail);}
        static void Reject(Action action,string detail)
        {
            try{action();}
            catch(InvalidDataException){Check(true,detail);return;}
            throw new Exception("Unexpected model acceptance "+detail);
        }
        static void Keyboard(DeviceModel model,string name)
        {
            var info=new HidInfo{Vid=0x416,Pid=0x110,Version=0x101,Page=0xff60,Usage=0x61,
                Input=65,Output=65,Maker="MelGeek",ProductName=name};
            Check(DeviceWire.Match(Peripheral.MelGeek,info)&&DeviceModel.Descriptor(Peripheral.MelGeek,info)==model,"HIVE name "+name);
            info.Pid=0x114;
            Check(!DeviceWire.Match(Peripheral.MelGeek,info),"reject low profile keyboard "+name);
            var wire=new SimMade{Profile=model};
            var board=new Made68(wire);
            var a=board.Read();
            Check(a.Profile==model&&wire.writes==0&&a.SwitchTypes.Length==68&&a.SlotNames.Length==4,"68-key snapshot "+name);
            var b=a.Copy();b["down17"]=b["up17"]=11;b["rgb12"]=0x556677;
            var changed=board.Apply(a,b);
            Check(changed.Same(b)&&board.Apply(changed,a).Same(a),"settings and reversal "+name);
            wire.keyCount=67;Reject(()=>board.Read(),"foreign layout "+name);
            wire.keyCount=68;wire.protocol=2;Reject(()=>board.Read(),"foreign protocol "+name);
            var row=new ReleaseItem(model.Kind,ReleaseKind.Made68,"keyboard",model){Local="1.8.3",Hardware="1.0.1",Build="2026010100000000"};
            Check(ReleaseSources.MakeHiveRequest(row).Contains("\"name\":\""+model.Firmware+"\""),"HIVE identifier "+name);
            row.Remote="1.8.5";row.Status=ReleaseStatus.New;
            row.PackageUrl="https://cdnhivedesktop.melgeek.cn/official/Firmware/"+Uri.EscapeDataString(model.Firmware)+"/"+
                Uri.EscapeDataString(model.Firmware.ToLowerInvariant())+"_v1.8.5.zip";
            Check(FirmwareFile.Available(row),"matching keyboard package "+name);
            row.PackageUrl="https://cdnhivedesktop.melgeek.cn/official/Firmware/MADE84PRO/made84pro_v1.8.5.zip";
            Check(!FirmwareFile.Available(row),"reject other keyboard package "+name);
        }
        static void Mouse(DeviceModel model,bool direct)
        {
            var wire=new SimMouse{direct=direct,pid=model.Pid,mid=(byte)model.Mid,expected=model};
            if(direct)
            {
                var hid=new HidInfo{Path=wire.Path,ProductName=model.Title,Pid=model.Pid,Vid=0x373b,
                    Page=0xff02,Usage=2,Input=17,Output=17,Version=0x300};
                Check(DeviceWire.Match(Peripheral.Atk,hid)&&DeviceModel.Wired(wire.Path)==model,"wired identity "+model.Id);
                hid.ProductName+=" SE";Check(!DeviceWire.Match(Peripheral.Atk,hid),"different product "+model.Id);
            }
            var mouse=new Duckbill(wire);
            var original=(byte[])wire.storage.Clone();
            var a=mouse.Read();var b=a.Copy();
            Check(a.Profile==model&&a.WiredMouse==direct&&wire.writes==0,"mouse snapshot "+model.Id);
            Check(Duckbill.CanRemap(a,5)==model.BottomButton,"button count "+model.Id);
            b["x0"]=b["y0"]=1610;b["debounce"]=2;
            Duckbill.Assign(b,4,2);
            if(model.BottomButton)Duckbill.Assign(b,5,4);
            else
            {
                var bad=b.Copy();bad["button5"]=2;
                Reject(()=>mouse.Apply(a,bad),"missing sixth button "+model.Id);
            }
            if(model.DpiLight)b["rgb1"]=0x030201;
            else
            {
                var bad=b.Copy();bad["rgb1"]=0x030201;
                Reject(()=>mouse.Apply(a,bad),"absent indicator "+model.Id);
                bad=b.Copy();bad["moveDark"]=1;
                Reject(()=>mouse.Apply(a,bad),"absent motion lighting "+model.Id);
            }
            if(!direct)b["far"]=1;
            Check(wire.writes==0,"unsupported options never sent "+model.Id);
            var c=mouse.Apply(a,b);
            Check(c.Same(b)&&mouse.Apply(c,a).Same(a)&&wire.storage.SequenceEqual(original),"roundtrip "+model.Id);
            int before=wire.writes;
            wire.mid=(byte)(model.Mid==2?25:2);
            Reject(()=>mouse.Apply(a,b),"repaired mouse "+model.Id);
            var replacement=new Duckbill(wire);
            Reject(()=>replacement.Apply(a,b),"reopened different model "+model.Id);
            Check(wire.writes==before,"re-pair never writes "+model.Id);
            wire.mid=(byte)model.Mid;wire.cid=4;
            Reject(()=>mouse.Read(),"unknown supplier "+model.Id);
            if(!direct)return;

            var row=new ReleaseItem(Peripheral.Atk,ReleaseKind.Duckbill,"mouse",model){Local="2.00"};
            string endpoint=null;
            ReleaseSources.CheckRelease(row,delegate(string url,string json,int limit){
                endpoint=url;return Encoding.UTF8.GetBytes("{\"statusCode\":200,\"data\":{}}");
            });
            Check(endpoint=="https://api-hub-cloud.atk.pro/firmware/14139/"+model.Pid+"/"+model.Firmware&&
                row.Status==ReleaseStatus.Unlisted&&!FirmwareFile.Available(row),"exact model feed and empty response "+model.Id);
        }
        static void Interrupted(bool macro,bool changeProfile,bool duringRecovery)
        {
            var wire=new SimMouse();
            var mouse=new Duckbill(wire);
            var before=mouse.Read();var target=before.Copy();
            target["x0"]=target["y0"]=1500;target["debounce"]=4;target["sync"]=1;target["far"]=1;
            if(macro)target.Programs["M3"]=MouseScript.Parse("M3","4,1,20;4,2,50;5,1,15;5,2,1").Text();
            if(duringRecovery)wire.failOn=2;
            int stop=duringRecovery?3:1;
            wire.OnWrite=delegate{
                if(wire.writes!=stop)return;
                if(changeProfile)wire.slot=1;else wire.mid=25;
            };
            bool refused=false;
            try{mouse.Apply(before,target);}
            catch(IOException e){refused=e.Message.Contains("未能确认完整恢复");}
            Check(refused&&wire.writes==stop,"stop on slot or identity change, including while restoring "+macro+changeProfile+duringRecovery);
        }
        static void Catalog()
        {
            // Cross-check against the Hub table separately from the SimMouse transport.
            int[] pid={4518,4656,4621,4556,4579,4592,4581,4619};
            int[] mid={2,25,23,4,7,13,9,22};
            string[] channel={"duckbill","duckbill","ghost","duckbill","f1","f1","x1","x1"};
            string[] titles={"Duckbill Ultra","Duckbill EXTREME","Ghost EXTREME","ZERO EX","F1 EXTREME 2.0",
                "F1 LEVIATAN 2.0","X1 EXTREME 2.0","X1 EXTREME GT"};
            for(int i=0;i<mid.Length;i++)
            {
                var product=DeviceModel.Pair(1,mid[i]);
                Check(product!=null&&product.Pid==pid[i]&&product.Title=="ATK "+titles[i]&&product.Firmware==channel[i]
                    &&product.BottomButton==(i<3)&&product.DpiLight==(i<3||i>=6),"catalog row "+mid[i]);
            }
            Check(DeviceModel.Pair(1,30)==null,"conflicting public identifiers are not accepted");
            Check(DeviceModel.FromKeyboardName("made68ultra+gl")==DeviceModel.GL&&DeviceModel.GL.Title!=DeviceModel.UltraPlus.Title,"GL identity with and without a space");
        }
        internal static void Run()
        {
            Catalog();
            foreach(bool script in new[]{false,true})
                foreach(bool slot in new[]{false,true})
                    foreach(bool recovery in new[]{false,true})Interrupted(script,slot,recovery);
            Check(DeviceModel.All.Select(x=>x.Id).Distinct().Count()==DeviceModel.All.Length,"unique profiles");
            foreach(var m in DeviceModel.All)
            {
                using(var art=Assembly.GetExecutingAssembly().GetManifestResourceStream(m.Art))
                    Check(art!=null&&art.Length>4000,"embedded art "+m.Id);
            }
            Keyboard(DeviceModel.GL,"MADE68ULTRA+ GL");
            Keyboard(DeviceModel.Pro,"MADE68PROZG");
            Keyboard(DeviceModel.ProPlus,"MADE68PRO+ PL");
            Keyboard(DeviceModel.Ultra,"MADE68ULTRA");
            Keyboard(DeviceModel.UltraPlus,"MADE68ULTRA+ BL");
            foreach(var name in new[]{"MADE68AIR","MADE68ULTRA V2","MADE68PRO+ UNKNOWN","MADE84PRO","MADE68P2","MADE68PRO-DFU",""})
                Check(DeviceModel.FromKeyboardName(name)==null,"unsupported name "+name);
            foreach(var m in DeviceModel.Mice){Mouse(m,true);Mouse(m,false);}
            Check(DeviceModel.Pair(1,3)==null&&DeviceModel.Pair(1,42)==null&&DeviceModel.Pair(0,2)==null,"unverified mouse IDs");

            var history=new KnownProducts(Path.Combine(DeviceFiles.Root,"more-devices.txt"));
            var devices=DeviceModel.All.Select(m=>new Attached{Kind=m.Kind,Model=m,Ready=true,Recognized=true}).ToList();
            history.Observe(devices);
            history=new KnownProducts(Path.Combine(DeviceFiles.Root,"more-devices.txt"));
            Check(history.OnlyMouse==null&&history.Cards(new List<Attached>(),null).Count()==devices.Count,"separate history per model");
            var chosen=devices.Where(x=>x.Model==DeviceModel.Pro||x.Model==DeviceModel.Duck).ToList();
            Check(history.Cards(chosen,null).Count()==devices.Count&&history.Cards(chosen,null).Count(i=>!i.Remembered)==2,"live replaces matching history");
            history.Forget(DeviceModel.ProPlus);
            Check(history.Cards(chosen,null).Count()==devices.Count-1&&history.Cards(chosen,null).Any(x=>x.Model==DeviceModel.Pro),"forget one product only");
            var one=DeviceModel.Mice.First(m=>m.Mid==9);
            var session=new Duckbill(new SimMouse{mid=9});
            var x1=session.Read();var baseline=new Duckbill(new SimMouse()).Read();
            var renamed=BoardNames.Rename(session,x1,0,"X1 测试");
            Check(renamed.SlotName=="X1 测试"&&BoardNames.ReadMouseLabels(one)[0]=="X1 测试"&&
                BoardNames.ReadMouseLabels(DeviceModel.Duck).SequenceEqual(baseline.SlotNames),"local slot names isolated");
            var file=DeviceFiles.Save(renamed,"X1 测试");
            Reject(()=>DeviceFiles.Read(file,baseline),"different mouse cannot use another model's preset");
            Check(DeviceFiles.History(baseline,true).All(f=>f!=file),"separate mouse preset libraries");
            var otherBoard=new Made68(new SimMade{Profile=DeviceModel.Pro}).Read();
            var originalBoard=new Made68(new SimMade{Profile=DeviceModel.GL}).Read();
            var swapped=new SimMade{Profile=DeviceModel.Pro};var switchedBoard=new Made68(swapped);
            var monitor=new MagneticFeed(false);
            Reject(()=>switchedBoard.Watch(monitor,originalBoard),"never start a sensor stream after same-port model change");
            Reject(()=>switchedBoard.ChangeSwitch(originalBoard,new[]{3},17),"never change switch after model change");
            Check(swapped.writes==0,"no side effects on another model");
            file=DeviceFiles.Save(otherBoard,"Pro 测试");
            Reject(()=>DeviceFiles.Read(file,originalBoard),"foreign keyboard preset");
            Check(DeviceFiles.History(originalBoard,true).All(f=>f!=file),"separate keyboard preset libraries");
            var both=new List<Attached>{
                new Attached{Kind=Peripheral.Atk,Model=one,Ready=true,Receiver="receiver"},
                new Attached{Kind=Peripheral.Atk,Model=one,Ready=true,Receiver=new SimMouse{direct=true,pid=one.Pid}.Path},
                new Attached{Kind=Peripheral.Atk,Model=DeviceModel.Duck,Ready=true,Receiver="different"}};
            Attached.MergeTransports(both);
            Check(both.Count==2&&both.Single(d=>d.Model==one).ReceiverPath=="receiver","deduplicate matching cable and receiver only");
            var waiting=new Attached{Kind=Peripheral.Atk,Receiver="unidentified",State="等待鼠标唤醒"};
            var unconfirmed=new List<Attached>{both.Single(m=>m.Model==one),waiting};
            unconfirmed[0].ReceiverPresent=false;unconfirmed[0].ReceiverPath=null;
            Attached.MergeTransports(unconfirmed);
            Check(unconfirmed.Count==2&&!unconfirmed[0].ReceiverPresent&&waiting.ReceiverOnly,"never infer a match from the number of transports");
            Console.WriteLine("PASS complete 68-key layout gates, 8 ATK model pairs on both transports, per-model capabilities, isolation, reversal, art, history and firmware lookup");
        }
    }
}
