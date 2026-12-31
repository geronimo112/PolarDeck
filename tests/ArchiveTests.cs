using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace NT1Desk
{
    internal static class ArchiveTests
    {
        static void Check(bool value,string label){Tests.Check(value,"archive "+label);}
        static void Fail(Action action,string label)
        {
            try{action();}
            catch(IOException){Check(true,label);return;}
            catch(InvalidDataException){Check(true,label);return;}
            throw new Exception("Unexpected archive acceptance "+label);
        }
        internal static void Run()
        {
            foreach(bool keyboard in new[]{true,false})
            for(byte slot=0;slot<4;slot++)
            {
                var kb=new SimMade{profile=slot,mode=(byte)(slot+1)};
                kb.names[2]="游戏";
                var m=new SimMouse{slot=slot};
                SimWire transport=keyboard?(SimWire)kb:m;
                DeviceSession session=keyboard?(DeviceSession)new Made68(kb):new Duckbill(m);
                var original=session.Read();
                // Model independent banks instead of mirroring the current values.
                transport.OnWrite=delegate{
                    if(keyboard)kb.mode=(byte)(kb.profile+1);
                    else m.far=(byte)(m.slot%2);
                };
                if(!keyboard){m.far=(byte)(slot%2);original=session.Read();}
                int visits=0;
                var result=session.ArchiveAll(original,i=>visits++);
                Check(result.Same(original)&&visits==3&&transport.writes==4&&kb.resetRequests==0,"selection only, original verified");
                Check(Directory.Exists(session.Backup),"archive folder exists");
                for(int i=0;i<4;i++)
                {
                    var basis=new DeviceSettings(original.Kind,original.Model,i);
                    var matches=DeviceFiles.Archived(basis);
                    Check(matches.Length>0&&DeviceFiles.History(basis,false).Contains(matches.Last()),"bundle appears for position "+i);
                    if(keyboard)kb.profile=(byte)i;else m.slot=(byte)i;
                    transport.OnWrite();
                    var state=session.Read();
                    var path=matches.OrderBy(f=>f,StringComparer.Ordinal).Last();
                    Check(DeviceFiles.Read(path,state).Same(state),"correct position data "+i);
                    if(i!=slot)Fail(()=>DeviceFiles.Read(path,original),"position isolation");
                }
            }
            for(int fail=1;fail<=5;fail++)
            {
                var w=new SimMade{allowReset=true,failOn=fail};
                var h=new Made68(w);var original=h.Read();
                Fail(()=>h.ArchiveAndReset(original,null),"lost reply "+fail);
                Check(w.resetRequests==(fail==5?1:0)&&w.profile==0,"reset never retried, no reset on incomplete snapshot "+fail);
            }
            var changed=new SimMade{profile=1};var board=new Made68(changed);var before=board.Read();
            changed.calState=1;Fail(()=>board.ArchiveAndReset(before,null),"active calibration");
            changed.calState=0;changed.names[0]="名称变化";Fail(()=>board.ArchiveAndReset(before,null),"changed slot labels");
            Check(changed.writes==0,"no switch or reset during external change");
            var reset=new SimMade{profile=2,allowReset=true};
            var kbSafe=new Made68(reset);
            reset.OnWrite=delegate{
                if(reset.resetRequests!=0)
                    for(int i=0;i<4;i++)
                        Check(DeviceFiles.Archived(new DeviceSettings(Peripheral.MelGeek,DeviceModel.Pro.Id,i)).Length==1,"backup completed first");
            };
            reset.Profile=DeviceModel.Pro;
            kbSafe.ArchiveAndReset(kbSafe.Read(),null);
            Check(reset.resetRequests==1&&reset.writes==5&&reset.profile==2,"single request after returning to original");
            var change=new SimMouse();var mouse=new Duckbill(change);var stateMouse=mouse.Read();
            change.OnWrite=delegate{change.mid=25;};
            Fail(()=>mouse.ArchiveAll(stateMouse),"interrupt on re-pair");
            Check(change.writes==1,"no restoration to a different paired mouse");
            Console.WriteLine("PASS four-slot archives, position identity, original bank restoration and isolated simulated keyboard reset");
        }
    }

    internal sealed partial class Desk
    {
        void CheckArchiveConfirmation()
        {
            tab=11;DrawHub();ArchiveDialog(true);LayoutAt(904,610);
            var items=TooltipTests.Elements(overlay).ToArray();
            var go=items.OfType<Button>().Single(b=>b.Content as string=="备份并重置键盘");
            var phrase=items.OfType<TextBox>().Single();
            AssertHub(!go.IsEnabled&&!go.IsDefault,"no implicit destructive action");
            phrase.Text="重";AssertHub(!go.IsEnabled,"partial phrase rejected");
            phrase.Text="重置";AssertHub(go.IsEnabled&&!hubWriting,"phrase enables confirmation but sends nothing");
            Dismiss();AssertHub(!hubWriting&&!HubDirty,"cancel leaves device alone");
        }
    }
}
