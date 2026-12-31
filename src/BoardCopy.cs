using System;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    [Flags] internal enum BoardGroups { None=0,Performance=1,Keys=2,Lights=4,Rules=8,Common=7,All=15 }

    internal abstract partial class DeviceSession
    {
        internal static DeviceSettings SaveToDevice(DeviceSettings source,int slot,BoardGroups parts)
        {using(var session=Open(source.Kind,source.Path))return session.SaveToBoard(source,slot,parts);}
        internal static DeviceSettings TransferSettings(DeviceSettings source,DeviceSettings target,BoardGroups parts)
        {
            Require(source.Model==target.Model&&source.Kind==target.Kind&&source.Kind!=Peripheral.Razer&&source.Kind!=Peripheral.Rode,
                "当前设备不支持此操作。");
            Require(parts!=0&&(parts&~BoardGroups.All)==0,"请选择要复制的设置。");
            var next=target.Copy();
            bool perf=(parts&BoardGroups.Performance)!=0,keys=(parts&BoardGroups.Keys)!=0,lights=(parts&BoardGroups.Lights)!=0;
            if(source.Kind==Peripheral.MelGeek)
            {
                if(perf)
                {
                    Require(source.SwitchTypes.SequenceEqual(target.SwitchTypes),"两个配置的轴体不同，请单独复制其他项目。");
                    for(int i=0;i<Made68.Count;i++)
                        foreach(var field in new[]{"ap","release","up","down","dead","rt","cont","adaptive","preference","extreme"})
                            next[field+i]=source[field+i];
                    next["split"]=source["split"];
                }
                if(keys)
                {
                    bool rules=(parts&BoardGroups.Rules)!=0;
                    if(rules)
                    {
                        next.Programs.Clear();
                        foreach(var entry in source.Programs)next.Programs.Add(entry.Key,entry.Value);
                        foreach(var pair in KeyPair.All(source))pair.Store(next);
                    }
                    for(int layer=0;layer<4;layer++)
                    for(int i=0;i<Made68.Count;i++)
                    {
                        int from=Made68.Binding(source,layer,i),to=Made68.Binding(target,layer,i);
                        if(Made68.Reserved(layer,i,from)||Made68.Reserved(layer,i,to))continue;
                        if(!rules&&(Made68.ProgramCode(from)||Made68.ProgramCode(to)))continue;
                        if(Made68.AllowedBinding(source,from)&&Made68.AllowedBinding(target,to))
                            next[Made68.MapField(target,layer,i)]=from;
                    }
                }
                else Require((parts&BoardGroups.Rules)==0,"复制超级键需要同时复制按键层。");
                if(lights)
                {
                    next["mode"]=source["mode"];
                    foreach(var p in source.Values)if(Made68.IsLightField(p.Key)||p.Key.StartsWith("light",StringComparison.Ordinal)||
                        p.Key.StartsWith("speed",StringComparison.Ordinal))next[p.Key]=p.Value;
                }
            }
            else
            {
                if(perf)
                {
                    foreach(string field in Duckbill.Options.Concat(new[]{"count","stage","angle","rotate","lod","rate","bhop"}))
                        if(field!="moveDark"||source.Profile.DpiLight)next[field]=source[field];
                    for(int i=0;i<6;i++){next["x"+i]=source["x"+i];next["y"+i]=source["y"+i];}
                }
                if(keys)for(int i=0;i<6;i++)
                {
                    int code=source["button"+i];
                    if(!Duckbill.CanRemap(source,i)||!Duckbill.CanRemap(target,i))continue;
                    // Do not overwrite or silently redirect a macro in another configuration.
                    if(code==Duckbill.Macro||target["button"+i]==Duckbill.Macro)continue;
                    var shortcut=code==Duckbill.Shortcut?MouseScript.Parse("S"+i,source.Programs["S"+i]):null;
                    Duckbill.Assign(next,i,code,source["arg"+i],source["repeat"+i],shortcut);
                }
                if(lights&&source.Profile.DpiLight)
                {
                    foreach(string field in new[]{"led","effect","speed","brightness"})next[field]=source[field];
                    for(int i=0;i<6;i++)next["rgb"+i]=source["rgb"+i];
                }
            }
            ValidatePreview(target,next);
            return next;
        }
        internal DeviceSettings SaveToBoard(DeviceSettings baseline,int slot,BoardGroups parts)
        {
            // A normal edit is already persistent. Checking the current bank
            // must never push a stale host copy, even after a reconnect.
            if(slot==baseline.Slot)return SwitchSlot(baseline,slot);
            Require(parts!=0&&(parts&~BoardGroups.All)==0,"请选择要复制的设置。");
            var target=SwitchSlot(baseline,slot);
            Exception failure=null;
            try
            {
                var next=TransferSettings(baseline,target,parts);
                var saved=Apply(target,next);
                Require(saved.Same(next),"未能确认目标配置。");
            }
            catch(Exception error){failure=error;}
            DeviceSettings result;
            try
            {
                Require(CheckedSlot()==slot,"板载配置已在别处切换。");
                ChooseSlot(baseline.Slot);
                for(int i=0;i<4&&CheckedSlot()==slot;i++)Wire.Pause(120);
                result=Read();
                Require(baseline.Same(result),"原配置读回内容有变化。");
            }
            catch(Exception e)
            {
                throw new IOException((failure==null?"目标配置已写入。":failure.Message)+" 未能确认返回原配置，请检查当前板载编号。"+e.Message,e);
            }
            if(failure!=null)throw new IOException("复制未完成，已返回原配置。"+failure.Message,failure);
            return result;
        }
    }
}
