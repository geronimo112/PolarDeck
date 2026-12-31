using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    internal static partial class DeviceFiles
    {
        internal static string ArchiveFolder(DeviceSettings state)
        {return Path.Combine(Root,"Backups",state.Model,"sets");}

        internal static string[] Archived(DeviceSettings state)
        {
            string root=ArchiveFolder(state);
            if(!Directory.Exists(root))return new string[0];
            string suffix="-"+(state.Slot+1)+".desk";
            // A bundle only enters the library after all four files are verified.
            return Directory.GetFiles(root,"*"+suffix).Where(p=>File.Exists(p.Substring(0,p.Length-suffix.Length)+".txt")).ToArray();
        }
        internal static string Archive(DeviceSettings[] banks,DeviceSettings original)
        {
            string root=ArchiveFolder(original);
            Directory.CreateDirectory(root);
            string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture);
            string prefix=Path.Combine(root,stamp);
            string[] files=new string[4];
            var names=new StringBuilder(original.Profile.Title);
            names.AppendLine().AppendLine("备份时使用的位置  "+(original.Slot+1));
            for(int i=0;i<4;i++)
            {
                var state=banks[i];
                if(state==null||state.Slot!=i||state.Profile!=original.Profile||state.Path!=original.Path)
                    throw new IOException("板载配置未完整读取。");
                files[i]=WriteFile(state,prefix+"-"+(i+1)+".desk",false);
                string label=new string(state.SlotNames[i].Where(c=>!Char.IsControl(c)).ToArray());
                names.AppendLine((i+1)+"   "+label);
            }
            for(int i=0;i<4;i++)
                if(!Read(files[i],banks[i]).Same(banks[i]))throw new IOException("整组备份校验失败。");
            using(var stream=new FileStream(prefix+".txt",FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                byte[] content=Encoding.UTF8.GetBytes(names.ToString());
                stream.Write(content,0,content.Length);stream.Flush(true);
            }
            return root;
        }
    }

    internal abstract partial class DeviceSession
    {
        protected virtual void CheckArchiveReady(DeviceSettings state){}
        void MoveForRead(int from,int to)
        {
            Require(CheckedSlot()==from,"设备已切换板载位置，请重新读取。");
            ChooseSlot(to);
            for(int attempt=0;attempt<4;attempt++)
            {
                int live=CheckedSlot();
                if(live==to)return;
                Require(live==from,"检测到外部切换。");
                Wire.Pause(130);
            }
            throw new IOException("设备未确认切换板载位置。");
        }
        static bool SameOriginal(DeviceSettings a,DeviceSettings b)
        {
            return a.Same(b)&&a.Path==b.Path&&a.SlotNames!=null&&b.SlotNames!=null&&a.SlotNames.SequenceEqual(b.SlotNames);
        }
        internal DeviceSettings ArchiveAll(DeviceSettings source,Action<int> progress=null)
        {
            Require(source.Profile!=null&&(source.Kind==Peripheral.MelGeek||source.Kind==Peripheral.Atk)&&
                source.SlotNames!=null&&source.SlotNames.Length==4,"此设备无法整组备份。");
            Backup=null;Expect(source);
            var original=Read();
            Require(SameOriginal(original,source),"设备或配置已更改，先重新读取。");
            CheckArchiveReady(original);
            Directory.CreateDirectory(DeviceFiles.ArchiveFolder(source));
            var slots=new DeviceSettings[4];slots[original.Slot]=original;
            int from=original.Slot,requested=from;
            Exception failure=null;
            try
            {
                for(int i=0;i<4;i++)
                {
                    if(i==original.Slot)continue;
                    if(progress!=null)progress(i);
                    requested=i;
                    MoveForRead(from,i);from=i;
                    var state=Read();
                    Require(state.Profile==original.Profile&&state.Path==original.Path&&state.Slot==i&&
                        state.SlotNames.SequenceEqual(original.SlotNames),"读取期间型号或板载信息已改变。");
                    CheckArchiveReady(state);
                    slots[i]=state;
                }
            }
            catch(Exception e){failure=e;}
            DeviceSettings restored;
            try
            {
                // A lost reply may follow an actual switch. Never revert an
                // unrelated selection or write a single setting to any bank.
                int actual=CheckedSlot();
                if(actual!=original.Slot)
                {
                    Require(actual==from||actual==requested,"检测到其他程序切换板载位置。");
                    MoveForRead(actual,original.Slot);
                }
                restored=Read();
                Require(SameOriginal(restored,original),"原板载配置的内容已改变。");
                CheckArchiveReady(restored);
            }
            catch(Exception e)
            {
                throw new IOException("无法确认返回「"+original.SlotName+"」，请核对当前板载位置。"+e.Message,e);
            }
            if(failure!=null)throw new IOException("整组备份中止，已返回「"+original.SlotName+"」。"+failure.Message,failure);
            Backup=DeviceFiles.Archive(slots,original);
            return restored;
        }
    }

    internal sealed partial class Made68
    {
        protected override void CheckArchiveReady(DeviceSettings state)
        {
            Require(state["report"]==0&&ReportMode()==0&&CalibrationState()!=1,"请先退出行程监测和校准。");
        }
        // Only an explicit confirmation in the keyboard's device page reaches
        // this command. Never retry it, including after a disconnect or timeout.
        internal void ArchiveAndReset(DeviceSettings source,Action<int> progress)
        {
            Require(source.Kind==Peripheral.MelGeek&&DeviceModel.Keyboards.Contains(source.Profile),"无法确认键盘型号。");
            var restored=ArchiveAll(source,progress);
            Expect(restored);
            var live=Read();
            Require(restored.Same(live)&&restored.SlotNames.SequenceEqual(live.SlotNames)&&CheckedSlot()==source.Slot,
                "备份后配置发生变化，已停止重置。");
            CheckArchiveReady(live);
            try{Wire.Send(Report(1,0x82,new byte[0]));}
            catch(Exception e){throw new IOException("重置请求的结果未知。请先检查键盘和备份，切勿重复发送。",e);}
        }
    }
}
