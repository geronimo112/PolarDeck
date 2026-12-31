using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    // Only supported models are retained. No serial numbers, USB paths or
    // setting values are needed to show a disconnected product.
    internal sealed class KnownProducts
    {
        internal static readonly Peripheral[] Order={Peripheral.MelGeek,Peripheral.Atk,Peripheral.Razer,Peripheral.Rode,Peripheral.MythCool};
        readonly HashSet<DeviceModel> seen=new HashSet<DeviceModel>();
        readonly string file;
        internal KnownProducts(string storage=null)
        {
            file=storage;
            if(file==null)return;
            try
            {
                if(!File.Exists(file)||new FileInfo(file).Length>1024)return;
                var lines=File.ReadAllLines(file);
                foreach(var kind in Order)if(lines.Contains(kind.ToString()))seen.Add(DeviceModel.Default(kind));
                foreach(var model in DeviceModel.All)if(lines.Contains(model.Id))seen.Add(model);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal bool Has(Peripheral kind){return seen.Any(m=>m.Kind==kind);}
        internal DeviceModel OnlyMouse{get{var mice=seen.Where(m=>m.Kind==Peripheral.Atk).ToArray();return mice.Length==1?mice[0]:null;}}
        internal void Observe(IEnumerable<Attached> actual)
        {
            bool update=false;
            foreach(var item in actual)
            {
                if(item.Remembered||!Order.Contains(item.Kind))continue;
                if((item.Kind==Peripheral.Atk||item.Kind==Peripheral.MythCool)&&!item.Recognized)continue;
                if(item.Profile.Kind==item.Kind)update|=seen.Add(item.Profile);
            }
            if(update)Persist();
        }
        internal void Forget(Peripheral kind){Forget(DeviceModel.Default(kind));}
        internal void Forget(DeviceModel model)
        {
            if(seen.Remove(model))Persist();
        }
        internal IEnumerable<Attached> Cards(List<Attached> actual,Peripheral? filter)
        {
            foreach(var kind in Order)
            {
                if(filter.HasValue&&kind!=filter.Value)continue;
                var live=actual.Where(x=>x.Kind==kind).ToArray();
                foreach(var device in live)yield return device;
                foreach(var model in DeviceModel.All.Where(x=>x.Kind==kind&&seen.Contains(x)))
                {
                    if(live.Any(x=>x.Profile==model&&(kind!=Peripheral.Atk||x.Ready||x.Recognized||x.WiredMouse)))continue;
                    yield return new Attached{Kind=kind,Model=model,Recognized=true,Remembered=true,State="未连接",
                        Look=kind==Peripheral.MythCool?CoolerLook.Read(model.Panel,null):null};
                }
            }
        }
        void Persist()
        {
            if(file==null)return;
            string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(temporary,DeviceModel.All.Where(m=>seen.Contains(m)).Select(m=>m==DeviceModel.Default(m.Kind)?m.Kind.ToString():m.Id));
                if(File.Exists(file))File.Replace(temporary,file,null);else File.Move(temporary,file);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
            finally
            {
                try{if(File.Exists(temporary))File.Delete(temporary);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    internal sealed partial class Desk
    {
        KnownProducts known=new KnownProducts();
        Peripheral? galleryFilter;
        internal void RememberProducts()
        {
            known=new KnownProducts(Path.Combine(DeviceFiles.Root,"known-devices.txt"));
        }
        void ForgetProduct(DeviceModel model)
        {
            if(attached.Any(i=>i.Profile==model&&(i.Kind!=Peripheral.Atk||i.Ready||i.Recognized||i.WiredMouse)))return;
            Confirm("移除未连接的设备？","从首页移除 "+model.Title+"。本机预设和备份都会保留，下次连接时会自动识别。","移除",delegate{
                if(!attached.Any(i=>i.Profile==model&&(i.Kind!=Peripheral.Atk||i.Ready||i.Recognized||i.WiredMouse)))known.Forget(model);
                DrawHub();
            });
        }
    }
}
