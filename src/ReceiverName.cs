using System;
using System.Runtime.InteropServices;
using System.Text;

namespace NT1Desk
{
    // An ATK 8K receiver can take five seconds to fail a USB product-string
    // request even when the mouse and its vendor reports are working. Resolve
    // the *current HID interface* to its USB parent rather than choosing a
    // device by VID/PID alone. Only use the bus-reported, non-localized name.
    internal static class ReceiverName
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Key
        {
            internal Guid Format;
            internal uint Id;
            internal Key(string format,uint id){Format=new Guid(format);Id=id;}
        }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int CM_Get_Device_Interface_PropertyW(string path,ref Key key,out uint type,[Out] byte[] data,ref uint size,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int CM_Locate_DevNodeW(out uint node,string id,uint flags);
        [DllImport("cfgmgr32.dll",ExactSpelling=true)]
        static extern int CM_Get_Parent(out uint parent,uint node,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int CM_Get_Device_IDW(uint node,StringBuilder id,uint characters,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int CM_Get_DevNode_PropertyW(uint node,ref Key key,out uint type,[Out] byte[] data,ref uint size,uint flags);

        internal static string Property(byte[] data,uint size,uint type)
        {
            const uint StringType=0x12;
            if(type!=StringType||size<4||size>data.Length||(size&1)!=0||data[size-1]!=0||data[size-2]!=0)return null;
            var value=Encoding.Unicode.GetString(data,0,(int)size-2);
            return String.IsNullOrWhiteSpace(value)||value.IndexOf('\0')>=0?null:value;
        }
        internal static string Read(string path)
        {
            var instance=new Key("78c34fc8-104a-4aca-9ea4-524d52996e57",256);
            var description=new Key("540b947e-8b40-45bc-a8a2-6a0b894cbda2",4);
            var bytes=new byte[1024];uint size=(uint)bytes.Length,type,node,parent;
            if(CM_Get_Device_Interface_PropertyW(path,ref instance,out type,bytes,ref size,0)!=0)return null;
            string hid=Property(bytes,size,type);
            if(hid==null||!hid.StartsWith(@"HID\VID_373B&PID_11D8&",StringComparison.OrdinalIgnoreCase)||
               CM_Locate_DevNodeW(out node,hid,0)!=0||CM_Get_Parent(out parent,node,0)!=0)return null;
            var usb=new StringBuilder(260);
            if(CM_Get_Device_IDW(parent,usb,(uint)usb.Capacity,0)!=0||
               !usb.ToString().StartsWith(@"USB\VID_373B&PID_11D8&MI_01\",StringComparison.OrdinalIgnoreCase))return null;
            size=(uint)bytes.Length;
            if(CM_Get_DevNode_PropertyW(parent,ref description,out type,bytes,ref size,0)!=0)return null;
            return Property(bytes,size,type);
        }
    }
}
