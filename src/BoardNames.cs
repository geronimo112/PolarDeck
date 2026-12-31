using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NT1Desk
{
    internal static class BoardNames
    {
        internal const int Limit=20;
        static string AliasPath(DeviceModel model)
        {
            if(model==null||model.Kind!=Peripheral.Atk)throw new InvalidDataException("未识别鼠标型号。");
            return Path.Combine(DeviceFiles.Root,model==DeviceModel.Duck?"duckbill-labels.txt":model.Id+"-labels.txt");
        }
        internal static string Default(int n){return "Onboard Profile "+(n+1);}
        internal static string Title(DeviceSettings state,int n)
        {
            string label=state.SlotNames==null||n<0||n>=state.SlotNames.Length?null:state.SlotNames[n];
            if(String.IsNullOrWhiteSpace(label)||state.Kind==Peripheral.MelGeek&&label==Default(n))return "板载配置 "+(n+1);
            return label;
        }
        internal static string Error(string name)
        {
            if(String.IsNullOrWhiteSpace(name))return "请输入名称。";
            if(Encoding.UTF8.GetByteCount(name)>Limit)return "名称不能超过 20 个 UTF-8 字节。";
            if(name!=name.Trim()||!Regex.IsMatch(name,@"\A[\p{L}\p{N}\p{M}\p{Zs}()\-]+\z"))
                return "可用中英文、数字、空格、括号和短横线。";
            return null;
        }
        internal static string[] ReadMouseLabels(DeviceModel model=null)
        {
            string labelsPath=AliasPath(model??DeviceModel.Duck);
            try
            {
                if(File.Exists(labelsPath)&&new FileInfo(labelsPath).Length<=512)
                {
                    var labels=File.ReadAllLines(labelsPath,Encoding.UTF8);
                    if(labels.Length==4&&labels.All(x=>Error(x)==null))return labels;
                }
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
            return Enumerable.Range(1,4).Select(i=>"板载配置 "+i).ToArray();
        }
        internal static DeviceSettings Rename(DeviceSettings source,int slot,string name)
        {
            using(var session=DeviceSession.Open(source.Kind,source.Path))return Rename(session,source,slot,name);
        }
        internal static DeviceSettings Rename(DeviceSession session,DeviceSettings source,int slot,string name)
        {
            if(slot<0||slot>=4||source.SlotNames==null||source.SlotNames.Length!=4)
                throw new InvalidDataException("板载配置编号无效。");
            string error=Error(name);
            if(error!=null)throw new InvalidDataException(error);
            session.Expect(source);
            var before=session.Read();
            if(!before.Same(source)||!String.Equals(before.Path,source.Path,StringComparison.OrdinalIgnoreCase)||
                !before.SlotNames.SequenceEqual(source.SlotNames))
                throw new InvalidDataException("设备或配置名称已变化，请重新读取。");
            if(name==before.SlotNames[slot])return before;
            var next=(string[])before.SlotNames.Clone();next[slot]=name;
            if(source.Kind==Peripheral.MelGeek)
                return ((Made68)session).RenameSlot(before,slot,next);
            if(source.Kind!=Peripheral.Atk)throw new InvalidDataException("设备不支持板载配置。");
            // This receiver exposes the active index only. An alias never goes to the mouse.
            Directory.CreateDirectory(DeviceFiles.Root);
            string labelsPath=AliasPath(source.Profile);
            string temp=labelsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllLines(temp,next,new UTF8Encoding(false));
                if(!ReadMouseLabels(source.Profile).SequenceEqual(before.SlotNames))throw new IOException("名称已变化，请重新读取。");
                if(File.Exists(labelsPath))File.Replace(temp,labelsPath,null);
                else File.Move(temp,labelsPath);
                before.SlotNames=ReadMouseLabels(source.Profile);
                if(!before.SlotNames.SequenceEqual(next))throw new IOException("无法确认本机名称，请重新读取。");
                before.SlotName=Title(before,before.Slot);
                return before;
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }

    internal sealed partial class Made68
    {
        string ReadName(int index)
        {
            byte[] data=Get(1,0x97,BoardNames.Limit,(byte)index);
            return Encoding.UTF8.GetString(data).TrimEnd('\0').Replace('\0','\uFFFD');
        }
        void SetName(int index,string value)
        {
            Set(1,0x98,new[]{(byte)index}.Concat(Encoding.UTF8.GetBytes(value)).ToArray());
            Wire.Pause(50);
        }
        internal DeviceSettings RenameSlot(DeviceSettings before,int slot,string[] expected)
        {
            string old=before.SlotNames[slot],name=expected[slot];
            Require(BoardNames.Error(name)==null&&old.Length>0&&!old.Contains("\uFFFD")&&!old.Any(Char.IsControl),
                "原名称格式未知，无法安全恢复，已保留原名。");
            Require(before["report"]==0&&ReportMode()==0&&CalibrationState()!=1,"请先退出校准或行程监测。");
            Backup=DeviceFiles.Save(before);
            File.WriteAllLines(Backup+".names",before.SlotNames,new UTF8Encoding(false));
            Require(Slot()==before.Slot&&ReadName(slot)==old,"配置或名称已变化，请重新读取。");
            try
            {
                SetName(slot,name);
                var actual=Read();
                Require(actual.Same(before)&&actual.SlotNames.SequenceEqual(expected),"键盘未确认配置名称。");
                return actual;
            }
            catch(Exception error)
            {
                string note;
                try
                {
                    // Never replace another editor's newer value with the old one.
                    if(ReadName(slot)==name)SetName(slot,old);
                    Require(ReadName(slot)==old,"原名称尚未恢复。");
                    note="已确认原名称。";
                }
                catch{note="未能确认完整恢复，请检查板载名称。原名称已备份。";}
                throw new IOException(error.Message+" "+note,error);
            }
        }
    }
}
