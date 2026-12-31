using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void RefuseCaptureFile(Action action,string test)
        {
            try{action();}
            catch(InvalidDataException){AssertHub(true,test);return;}
            catch(IOException){AssertHub(true,test);return;}
            catch(ArgumentException){AssertHub(true,test);return;}
            throw new Exception("Unexpected capture file acceptance "+test);
        }
        void CheckCaptureLibrary(FakeBoom mic,SimShark wire)
        {
            int writes=wire.writes;
            var start=boom.Copy();int before=mic.writes;
            var saved=start.Copy();saved.Gains[2]=6;
            var preset=BoomFiles.Save(saved,"测试耳麦");
            var raw=File.ReadAllText(preset);
            AssertHub(!raw.Contains(start.Container.ToString())&&!raw.Contains(start.Endpoint.ToString())&&!raw.Contains("preset")&&
                !raw.Contains("level")&&BoomFiles.Read(preset,start).Same(saved)&&BoomFiles.Differences(start,saved)==1,
                "microphone presets omit endpoint identifiers and playback data");
            var another=start.Copy();another.Container=Guid.NewGuid();another.Endpoint=Guid.NewGuid();
            var other=BoomFiles.Read(preset,another);
            AssertHub(other.SameTarget(another)&&other.Gains[2]==6&&!other.Same(saved),"capture file cannot select a device");
            start.Backup();
            AssertHub(BoomFiles.Read(BoomFiles.History(false).First(),saved).Same(start),"capture backup readback");
            DeviceFiles.RenameSaved(preset,"重命名耳麦",current,true);
            preset=BoomFiles.History(true).First();
            AssertHub(preset.EndsWith("重命名耳麦.desk")&&BoomFiles.Read(preset,start).Same(saved),"capture rename");
            RefuseCaptureFile(()=>DeviceFiles.Read(preset,current),"playback library refuses input files");
            RefuseCaptureFile(()=>DeviceFiles.RenameSaved(preset,"错误",current),"ignore mixed rename");
            var file=Path.Combine(DeviceFiles.Root,"capture-roundtrip.desk");
            BoomFiles.Export(saved,file);BoomFiles.Import(file,start,saved,"导入耳麦");
            AssertHub(BoomFiles.History(true).Any(f=>f.EndsWith(" 导入耳麦.desk"))&&BoomFiles.Read(file,start).Same(saved),
                "capture import/export roundtrip");
            BoomFiles.Export(start,file);
            RefuseCaptureFile(()=>BoomFiles.Import(file,start,saved,"测试"),"refuse changes after preview");
            foreach(var invalid in new[]{raw.Replace("0555","0556"),raw.Replace("\"gate\":-60","\"gate\":42"),
                raw.Replace("true","1"),raw.Replace("\"eq\":[","\"eq\":[1,"),raw.Replace("\"eq\":[","\"eq\":[128,"),
                new string('0',4097),"{}"})
            {
                File.WriteAllText(file,invalid);
                RefuseCaptureFile(()=>BoomFiles.Read(file,start),"invalid local microphone preset");
            }
            SaveProduct();LayoutAt(904,610);
            AssertHub(overlay!=null&&TooltipTests.Elements(overlay).OfType<TextBlock>().Any(t=>t.Text=="保存耳麦预设"),"capture save dialog");
            Dismiss();OpenProductLibrary();LayoutAt(904,610);
            AssertHub(overlay!=null&&TooltipTests.Elements(overlay).OfType<TextBlock>().Any(t=>t.Text=="耳麦预设与备份"),"capture library reachable");
            Dismiss();ProductLibrary(false);LayoutAt(904,610);
            AssertHub(overlay!=null&&TooltipTests.Elements(overlay).OfType<Button>().Any(b=>b.Content as string=="恢复"),"restore from capture backup");
            Dismiss();
            AssertHub(!HubDirty&&mic.writes==before&&wire.writes==writes,"browsing and importing never apply");
            UseBoomPreset(saved);
            PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Same(saved)&&wire.writes==writes&&mic.writes==before+1,"applying mic profile touches only changed EQ");
            UndoProduct();PumpUntil(()=>!SavingChanges);
            AssertHub(boom.Same(start)&&wire.writes==writes&&mic.writes==before+2,"undo capture preset");
            Console.WriteLine("PASS independent microphone presets, typed restore, preview conflict, invalid files and undo");
        }
    }
}
