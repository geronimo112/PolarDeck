using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace NT1Desk
{
    // Only typed setting values go into a preset. Device paths and transport packets
    // are never accepted from a file. Model-specific raw fields stay in the live session.
    internal sealed class DeviceSettings
    {
        internal readonly Peripheral Kind;
        internal readonly string Model;
        internal DeviceModel Profile{get{return DeviceModel.Find(Kind,Model);}}
        internal readonly int Slot;
        internal string SlotName;
        internal string[] SlotNames;
        internal int[] ReportedBands;
        internal int ReportedPreset=-1;
        internal int[] SwitchTypes,SupportedSwitches;
        internal int Battery=-1;
        internal bool Charging;
        internal bool? PhysicalMute;
        internal string Path;
        internal string Firmware,Hardware,ReleaseDate;
        internal bool WiredMouse{get{return Kind==Peripheral.Atk&&DeviceWire.DirectMouse(Path);}}
        internal string Notice;
        internal readonly SortedDictionary<string,int> Values=new SortedDictionary<string,int>(StringComparer.Ordinal);
        // Canonical, typed super-key descriptions, keyed by the onboard slot.
        internal readonly SortedDictionary<string,string> Programs=new SortedDictionary<string,string>(StringComparer.Ordinal);
        internal DeviceSettings(Peripheral kind,string model,int slot)
        { Kind=kind; Model=model; Slot=slot; SlotName="板载配置 "+(slot+1); }
        internal int this[string id]
        {
            get{int value;if(!Values.TryGetValue(id,out value))throw new InvalidDataException("未读取到该项设置。");return value;}
            set{Values[id]=value;}
        }
        internal bool Has(string id){return Values.ContainsKey(id);}
        internal DeviceSettings Copy()
        {
            var d=new DeviceSettings(Kind,Model,Slot){SlotName=SlotName,SlotNames=SlotNames==null?null:(string[])SlotNames.Clone(),Battery=Battery,Charging=Charging,PhysicalMute=PhysicalMute,Path=Path,Firmware=Firmware,Notice=Notice};
            if(ReportedBands!=null){d.ReportedBands=(int[])ReportedBands.Clone();d.ReportedPreset=ReportedPreset;}
            d.Hardware=Hardware;d.ReleaseDate=ReleaseDate;
            if(SwitchTypes!=null)d.SwitchTypes=(int[])SwitchTypes.Clone();
            if(SupportedSwitches!=null)d.SupportedSwitches=(int[])SupportedSwitches.Clone();
            foreach(var p in Values)d[p.Key]=p.Value;
            foreach(var p in Programs)d.Programs[p.Key]=p.Value;
            return d;
        }
        internal bool Compatible(DeviceSettings d)
        {return d!=null&&Kind==d.Kind&&Model==d.Model&&Slot==d.Slot&&Values.Keys.SequenceEqual(d.Values.Keys)
            &&(SwitchTypes==null?d.SwitchTypes==null:d.SwitchTypes!=null&&SwitchTypes.SequenceEqual(d.SwitchTypes));}
        internal bool Same(DeviceSettings d)
        {return Compatible(d)&&Values.SequenceEqual(d.Values)&&Programs.SequenceEqual(d.Programs);}
        internal int Differences(DeviceSettings d)
        {return Values.Count(p=>!d.Has(p.Key)||d[p.Key]!=p.Value)+Programs.Keys.Union(d.Programs.Keys)
            .Count(k=>!Programs.ContainsKey(k)||!d.Programs.ContainsKey(k)||Programs[k]!=d.Programs[k]);}
        internal void MergePrograms(DeviceSettings from,DeviceSettings to)
        {
            foreach(string key in from.Programs.Keys.Union(to.Programs.Keys).ToArray())
            {
                string next,prior;from.Programs.TryGetValue(key,out prior);to.Programs.TryGetValue(key,out next);
                if(prior==next)continue;
                if(next==null)Programs.Remove(key);else Programs[key]=next;
            }
        }
    }

    internal static partial class DeviceFiles
    {
        internal static string Root{get;private set;}
        static DeviceFiles(){Root=AppPaths.Devices;}
        internal static string Folder(DeviceSettings s,bool saved)
        {
            return Path.Combine(Root,saved?"Presets":"Backups",s.Model,"profile-"+(s.Slot+1));
        }
        internal static string[] History(DeviceSettings s,bool saved)
        {
            string dir=Folder(s,saved);
            var individual=Directory.Exists(dir)?Directory.GetFiles(dir,"*.desk"):new string[0];
            return (saved?individual:individual.Concat(Archived(s))).OrderByDescending(p=>Path.GetFileName(p),StringComparer.Ordinal).ToArray();
        }
        internal static string Save(DeviceSettings s,string title=null)
        {
            string folder=Folder(s,title!=null);
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture));
            if(title!=null)
            {
                title=title.Trim();
                if(title.Length==0||title.Length>32||title.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new IOException("预设名称请使用 1 到 32 个有效字符。");
                file+=" "+title;
            }
            file+=".desk";
            return WriteFile(s,file,false);
        }
        internal static string Export(DeviceSettings s,string file,bool overwrite)
        {
            if(!String.Equals(Path.GetExtension(file),".desk",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请使用 .desk 预设文件扩展名。");
            return WriteFile(s,file,overwrite);
        }
        internal static string Import(string file,DeviceSettings basis,DeviceSettings seen,string title)
        {
            if(!String.Equals(Path.GetExtension(file),".desk",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请选择 .desk 预设文件。");
            if(String.IsNullOrWhiteSpace(title))throw new IOException("请输入预设名称。");
            var state=Read(file,basis);DeviceSession.ValidatePreview(basis,state);
            if(!state.Same(seen))throw new IOException("文件内容已改变，请重新选择。");
            return Save(state,title);
        }
        static string WriteFile(DeviceSettings s,string file,bool replace)
        {
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                {
                    writer.WriteLine((s.Kind==Peripheral.MelGeek?"DeviceDesk-4 ":s.Kind==Peripheral.Atk?"DeviceDesk-3 ":"DeviceDesk-1 ")+s.Model+" "+s.Slot.ToString(CultureInfo.InvariantCulture));
                    if(s.Kind==Peripheral.MelGeek)
                        writer.WriteLine("@switches="+string.Join(",",s.SwitchTypes.Select(v=>v.ToString(CultureInfo.InvariantCulture))));
                    foreach(var p in s.Values)writer.WriteLine(p.Key+"="+p.Value.ToString(CultureInfo.InvariantCulture));
                    if(s.Kind==Peripheral.MelGeek||s.Kind==Peripheral.Atk)
                    {
                        writer.WriteLine("@count="+s.Programs.Count);
                        foreach(var p in s.Programs)writer.WriteLine("@"+p.Key+"="+p.Value);
                    }
                    writer.Flush();
                    stream.Flush(true);
                }
                if(!Read(tmp,s).Same(s))throw new IOException("本地备份校验失败。");
                if(replace&&File.Exists(file))File.Replace(tmp,file,null);
                else File.Move(tmp,file);
                return file;
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal static DeviceSettings Read(string file,DeviceSettings basis)
        {
            if(new FileInfo(file).Length>65536)throw new InvalidDataException("预设文件过大。");
            var d=basis.Copy();d.Values.Clear();
            using(var reader=new StreamReader(file))
            {
                string identity=basis.Model+" "+basis.Slot.ToString(CultureInfo.InvariantCulture);
                string header=reader.ReadLine();
                bool legacy=basis.Kind==Peripheral.MelGeek&&header=="DeviceDesk-1 "+identity;
                bool prior=basis.Kind==Peripheral.MelGeek&&header=="DeviceDesk-2 "+identity;
                bool third=basis.Kind==Peripheral.MelGeek&&header=="DeviceDesk-3 "+identity;
                bool oldMouse=basis.Kind==Peripheral.Atk&&header=="DeviceDesk-1 "+identity;
                bool secondMouse=basis.Kind==Peripheral.Atk&&header=="DeviceDesk-2 "+identity;
                bool mousePrograms=basis.Kind==Peripheral.Atk&&header=="DeviceDesk-3 "+identity;
                if(!oldMouse&&!secondMouse&&!mousePrograms&&!legacy&&!prior&&!third&&header!=(basis.Kind==Peripheral.MelGeek?"DeviceDesk-4 ":"DeviceDesk-1 ")+identity)
                    throw new InvalidDataException("预设与当前设备或配置编号不匹配。");
                if(basis.Kind==Peripheral.MelGeek&&!legacy&&!prior&&!third)
                {
                    // Switch models describe physical parts. Never flash them from a preset.
                    string expectedTypes="@switches="+string.Join(",",basis.SwitchTypes.Select(v=>v.ToString(CultureInfo.InvariantCulture)));
                    if(reader.ReadLine()!=expectedTypes)throw new InvalidDataException("备份中的轴体与当前键盘不同，请确认实际安装的轴体。");
                }
                // Initial hardware-check backups predate key colors and the light bar.
                // Keep those settings unchanged when restoring one of these backups.
                if(legacy)foreach(var p in basis.Values)if(Made68.IsLightField(p.Key))d[p.Key]=p.Value;
                int expected=-1;
                bool hasPrograms=basis.Kind==Peripheral.MelGeek&&!legacy&&!prior||mousePrograms;
                if(hasPrograms)d.Programs.Clear();
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    if(hasPrograms&&line.StartsWith("@",StringComparison.Ordinal))
                    {
                        int separator=line.IndexOf('=');
                        if(separator<2)throw new InvalidDataException("预设中的超级键格式有误。");
                        string id=line.Substring(1,separator-1),data=line.Substring(separator+1);
                        if(id=="count"&&expected==-1&&int.TryParse(data,out expected)&&expected>=0&&expected<=32)continue;
                        if(expected<0||expected>32||d.Programs.ContainsKey(id))
                            throw new InvalidDataException("超级键配置损坏。");
                        if(mousePrograms)
                        {
                            MouseScript.Empty(id);
                            if(data!=MouseScript.Unknown)MouseScript.Parse(id,data);
                        }
                        else if(SuperKey.Parse(id,data).Text()!=data)throw new InvalidDataException("超级键配置损坏。");
                        d.Programs.Add(id,data);continue;
                    }
                    string[] fields=line.Split('=');
                    int n;
                    if(fields.Length!=2||d.Has(fields[0])||!basis.Has(fields[0])||
                        !int.TryParse(fields[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n))
                        throw new InvalidDataException("这份预设包含无法识别的值。");
                    d[fields[0]]=n;
                }
                if(hasPrograms&&expected!=d.Programs.Count)throw new InvalidDataException("超级键列表不完整。");
                if(oldMouse)foreach(string name in new[]{"bhop","receiverLed","far"})if(!d.Has(name))d[name]=basis[name];
                if(oldMouse||secondMouse)Duckbill.CompleteLegacy(d,basis);
                if(basis.Kind==Peripheral.Atk)
                    foreach(string field in new[]{"far","receiverLed"})
                        if(d.Has(field)&&(basis.WiredMouse||d[field]==-1))d[field]=basis[field];
                if(legacy||prior||third)foreach(var p in basis.Values)
                    if(!d.Has(p.Key)&&(third?Made68.ExtraLightField(p.Key):Made68.NewField(p.Key))||
                        !third&&p.Key.StartsWith("map",StringComparison.Ordinal)&&d.Has(p.Key)&&d[p.Key]==-1)
                        d[p.Key]=p.Value;
            }
            if(!d.Compatible(basis))throw new InvalidDataException("预设不完整，或设备支持的设置已改变。");
            return d;
        }
    }

    // The write path always reopens the physical interface, checks its identity and
    // active profile, makes a durable backup, then writes and reads back the changes.
    internal abstract partial class DeviceSession : IDisposable
    {
        protected readonly IDeviceWire Wire;
        protected DeviceSession(IDeviceWire wire){Wire=wire;}
        internal static DeviceSession Open(Peripheral kind,string path=null)
        {
            switch(kind)
            {
                case Peripheral.MelGeek:return new Made68(new DeviceWire(kind,false,path));
                case Peripheral.Atk:return new Duckbill(new DeviceWire(kind,false,path));
                case Peripheral.Razer:return new BlackShark(new DeviceWire(kind,false,path));
                default:throw new ArgumentOutOfRangeException("kind");
            }
        }
        public virtual void Dispose(){if(Wire!=null)Wire.Dispose();}
        internal static void ValidatePreview(DeviceSettings a,DeviceSettings b)
        {
            DeviceSession check;
            switch(a.Kind)
            {
                case Peripheral.MelGeek:check=new Made68(null);break;
                case Peripheral.Atk:check=new Duckbill(null);break;
                case Peripheral.Razer:check=new BlackShark(null);break;
                default:throw new InvalidDataException("不支持此预设。");
            }
            using(check)
            {
                if(SavedCurve(a,b))
                {
                    var selected=a.Copy();selected["preset"]=BlackShark.Custom;
                    check.Validate(a,selected);
                    check.Validate(selected,b);
                }
                else check.Validate(a,b);
            }
        }
        internal virtual void Expect(DeviceSettings state)
        {
            Require(String.Equals(Wire.Path,state.Path,StringComparison.OrdinalIgnoreCase),"USB 接口已改变，请重新读取。");
            var wire=Wire as IProfiledWire;
            if(wire!=null&&wire.Profile!=null)
                Require(wire.Profile==state.Profile,"设备型号已改变，请重新读取。");
        }
        internal static DeviceSettings ReadExpected(DeviceSettings state)
        {
            using(var session=Open(state.Kind,state.Path))
            {
                session.Expect(state);
                return session.Read();
            }
        }
        internal abstract DeviceSettings Read();
        internal abstract void Validate(DeviceSettings old,DeviceSettings next);
        protected abstract void Write(DeviceSettings old,DeviceSettings next);
        protected virtual void BeforeRecovery(){}
        protected virtual void RecoverRelated(DeviceSettings before,DeviceSettings target,DeviceSettings actual,DeviceSettings recovery){}
        protected virtual bool Verified(DeviceSettings before,DeviceSettings target,DeviceSettings result)
        {return target.Same(result);}
        protected internal string Backup {get;protected set;}
        protected static void Require(bool condition,string message)
        {if(!condition)throw new InvalidDataException(message);}
        protected static void Range(int value,int min,int max,string name)
        {Require(value>=min&&value<=max,name+"超出设备支持的范围。");}
        protected static bool Changed(DeviceSettings a,DeviceSettings b,params string[] keys)
        {return keys.Any(k=>a[k]!=b[k]);}
        internal static DeviceSettings ReadDevice(Peripheral kind)
        {return ReadDevice(kind,null);}
        internal static DeviceSettings ReadDevice(Peripheral kind,string path)
        {using(var session=Open(kind,path))return session.Read();}
        internal static DeviceSettings ApplyDevice(DeviceSettings baseline,DeviceSettings draft)
        {using(var session=Open(baseline.Kind,baseline.Path))return session.ApplySelection(baseline,draft);}
        static bool SavedCurve(DeviceSettings baseline,DeviceSettings target)
        {
            return baseline.Kind==Peripheral.Razer&&baseline.Compatible(target)&&baseline["preset"]!=BlackShark.Custom&&
                target["preset"]==BlackShark.Custom&&BlackShark.CurveChanged(baseline,target);
        }
        internal DeviceSettings ApplySelection(DeviceSettings baseline,DeviceSettings target)
        {
            if(!SavedCurve(baseline,target))return Apply(baseline,target);
            ValidatePreview(baseline,target);
            // A saved curve may be sent only after the selector has been read back in
            // custom mode. The previous curve gets its own verified recovery point.
            var select=baseline.Copy();select["preset"]=BlackShark.Custom;
            var actual=Apply(baseline,select);
            try{return Apply(actual,target);}
            catch(Exception ex)
            {
                try
                {
                    var live=Read();
                    Require(live.Same(actual),"耳机设置已变化。");
                    var restored=Apply(live,baseline);
                    Require(restored.Same(baseline),"音效未恢复。");
                }
                catch{throw new IOException("未能确认完整恢复，请检查耳机连接并重新读取。"+ex.Message,ex);}
                throw new IOException("没有载入曲线，已恢复原音效。"+ex.Message,ex);
            }
        }
        internal DeviceSettings Apply(DeviceSettings baseline,DeviceSettings draft)
        {
            Backup=null;
            Require(baseline.Compatible(draft),"设备或配置已改变，请重新读取。");
            Expect(baseline);
            var live=Read();
            Require(live.Same(baseline),"设备设置已在别处更改，请重新读取后再应用。");
            if(live.Same(draft))return live;
            Validate(live,draft);
            Backup=DeviceFiles.Save(live);
            try
            {
                Write(live,draft);
                var result=Read();
                Require(Verified(live,draft,result),"读回的设置与目标值不一致。");
                return result;
            }
            catch(Exception original)
            {
                string reason;
                try
                {
                    BeforeRecovery();
                    var current=Read();
                    Require(live.Compatible(current),"配置已切换。");
                    var recovery=current.Copy();
                    recovery.MergePrograms(draft,live);
                    foreach(var p in live.Values)
                    {
                        if(draft[p.Key]!=p.Value)recovery[p.Key]=p.Value;
                    }
                    RecoverRelated(live,draft,current,recovery);
                    if(!current.Same(recovery))
                    {
                        Validate(current,recovery);
                        Write(current,recovery);
                    }
                    Require(Read().Same(live),"恢复后的校验未通过。");
                    reason="已恢复并核对应用前的设置。";
                }
                catch(Exception e)
                {reason="未能确认完整恢复（"+e.Message+"）。备份已保存在本机，请重新读取后从备份恢复。";}
                throw new IOException(original.Message+" "+reason,original);
            }
        }
    }
}
