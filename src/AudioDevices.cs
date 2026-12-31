using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    internal sealed class SoundDevice
    {
        internal string Id,Name;
    }
    internal sealed class SoundList
    {
        internal readonly bool Capture;
        internal readonly SoundDevice[] Devices;
        // eConsole, eMultimedia, eCommunications. An absent role is represented by null.
        internal readonly string[] Defaults;
        internal SoundList(bool capture,SoundDevice[] devices,string[] defaults)
        {
            Capture=capture;Devices=devices;Defaults=defaults;
        }
        internal string NameOf(string id)
        {
            var device=Devices.FirstOrDefault(x=>x.Id==id);
            return device==null?"":device.Name;
        }
        internal bool Has(string id){return !String.IsNullOrEmpty(id)&&Devices.Any(x=>x.Id==id);}
        internal static void Select(SoundList expected,string id,bool chat,Func<SoundList> read,Action<string,int> apply)
        {
            if(expected==null||!expected.Has(id))throw new IOException("请选择当前可用的设备。");
            var roles=chat?new[]{2}:new[]{0,1};
            var before=read();
            if(before.Capture!=expected.Capture||!before.Has(id)||roles.Any(i=>before.Defaults[i]!=expected.Defaults[i]))
                throw new IOException("Windows 的声音设备已变化，请重新选择。");
            var touched=new List<int>();
            try
            {
                foreach(int role in roles)
                {
                    if(before.Defaults[role]==id)continue;
                    touched.Add(role);
                    apply(id,role);
                }
                var after=read();
                if(roles.Any(r=>after.Defaults[r]!=id))
                    throw new IOException("Windows 尚未确认默认设备。");
            }
            catch
            {
                // Only undo roles that we changed and that still point at this target.
                foreach(int r in touched.AsEnumerable().Reverse())try
                {
                    var now=read();
                    if(now.Defaults[r]==id&&now.Has(before.Defaults[r]))apply(before.Defaults[r],r);
                }
                catch{}
                throw;
            }
        }
    }

    internal sealed partial class Audio
    {
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface DeviceCollection
        {
            void GetCount(out uint count);
            void Item(uint index,out IDevice item);
        }
        // Windows does not expose a default setter on IMMDeviceEnumerator.
        // Use the Windows 10/11 PolicyConfig ABI, never write MMDevices registry data.
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class DefaultPolicy {}
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDefaultPolicy
        {
            void MixFormat();void DeviceFormat();void ResetFormat();void SetFormat();
            void GetPeriod();void SetPeriod();void GetMode();void SetMode();void ReadProperty();void WriteProperty();
            void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string endpoint,int role);
        }
        internal static SoundList Endpoints(bool capture)
        {
            int flow=capture?1:0;
            var manager=(IDevices)new Enumerator();
            DeviceCollection items=null;
            var defaults=new string[3];
            var devices=new List<SoundDevice>();
            try
            {
                manager.EnumAudioEndpoints(flow,1,out items);
                uint n;items.GetCount(out n);
                for(uint i=0;i<n;i++)
                {
                    IDevice dev=null;
                    try
                    {
                        items.Item(i,out dev);
                        string id;dev.GetId(out id);
                        string name=DisplayName(dev);
                        if(String.IsNullOrEmpty(id))continue;
                        if(String.IsNullOrWhiteSpace(name))name=(capture?"录音设备 ":"播放设备 ")+(i+1);
                        devices.Add(new SoundDevice{Id=id,Name=name});
                    }
                    catch(COMException){}
                    finally{if(dev!=null)Marshal.ReleaseComObject(dev);}
                }
                for(int r=0;r<3;r++)
                {
                    IDevice def=null;
                    try{manager.GetDefaultAudioEndpoint(flow,r,out def);def.GetId(out defaults[r]);}
                    catch(COMException){}
                    finally{if(def!=null)Marshal.ReleaseComObject(def);}
                }
            }
            finally
            {
                if(items!=null)Marshal.ReleaseComObject(items);
                Marshal.ReleaseComObject(manager);
            }
            return new SoundList(capture,devices.OrderByDescending(x=>x.Id==defaults[0]).ThenBy(x=>x.Name,
                StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray(),defaults);
        }
        internal static void SetDefault(SoundList expected,string id,bool chat)
        {
            object policy=null;
            try
            {
                policy=new DefaultPolicy();
                var client=(IDefaultPolicy)policy;
                SoundList.Select(expected,id,chat,()=>Endpoints(expected.Capture),client.SetDefaultEndpoint);
            }
            catch(COMException){throw new IOException("Windows 未能切换设备。可以在系统声音设置中检查。");}
            catch(InvalidCastException){throw new IOException("此系统需要在 Windows 声音设置中切换默认设备。");}
            finally{if(policy!=null)Marshal.ReleaseComObject(policy);}
        }
        internal static IDevice OutputById(string id)
        {
            if(String.IsNullOrEmpty(id))throw new IOException("没有可用的播放设备。");
            var manager=(IDevices)new Enumerator();
            IDevice device=null;
            try
            {
                manager.GetDevice(id,out device);
                uint state;device.GetState(out state);
                if(state!=1)throw new IOException("播放设备已断开。");
                return device;
            }
            catch{if(device!=null)Marshal.ReleaseComObject(device);throw;}
            finally{Marshal.ReleaseComObject(manager);}
        }
    }
}
