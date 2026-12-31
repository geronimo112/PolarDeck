using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace NT1Desk
{
    internal sealed class HidInfo
    {
        public string Path, ProductName, Maker;
        public int Vid,Pid,Version,Page,Usage,Input,Output,Feature;
        internal bool MouseChannel
        {
            get{return Vid==0x373b&&Page==0xff02&&Usage==2&&Input==17&&Output==17&&Feature==0;}
        }
        public override string ToString()
        {
            return String.Format("{0:X4}:{1:X4} v{2:X4} {3} / {4}  {5:X4}:{6:X4}  in={7} out={8} feature={9}",
                Vid,Pid,Version,Maker,ProductName,Page,Usage,Input,Output,Feature);
        }
    }

    internal sealed partial class Hid
    {
        [DllImport("hid.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool HidD_GetProductString(SafeFileHandle h,StringBuilder s,int length);
        [DllImport("hid.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern bool HidD_GetManufacturerString(SafeFileHandle h,StringBuilder s,int length);

        // Zero-access handles are sufficient for discovery. Do not read keystrokes, pointer
        // events or consumer keys. Data handles are opened only for a verified vendor TLC.
        static HidInfo Describe(SafeFileHandle h,string path)
        {
            var a=new Attributes();a.Size=(uint)Marshal.SizeOf(a);
            IntPtr pre;
            if(h.IsInvalid||!HidD_GetAttributes(h,ref a)||!HidD_GetPreparsedData(h,out pre))return null;
            try
            {
                Capabilities c;
                if(HidP_GetCaps(pre,out c)!=0x110000||c.Page<0xff00)return null;
                var item=new HidInfo{Path=path,
                    Vid=a.Vendor,Pid=a.Product,Version=a.Release,Page=c.Page,Usage=c.Usage,
                    Input=c.In,Output=c.Out,Feature=c.Feature};
                // Filter the receiver's keyboard, pointer and unrelated vendor
                // collections before asking the USB device for any strings.
                if(item.Vid==0x373b&&!item.MouseChannel)return null;
                string product=item.MouseChannel&&item.Pid==0x11d8?ReceiverName.Read(path):null;
                var value=new StringBuilder(128);
                if(product==null)
                {
                    if(HidD_GetProductString(h,value,256))product=value.ToString();
                    value.Clear();
                }
                item.ProductName=(product??"").Trim();
                item.Maker=HidD_GetManufacturerString(h,value,256)?value.ToString().Trim():"";
                return item;
            }
            finally{HidD_FreePreparsedData(pre);}
        }
        internal static List<HidInfo> Describe(int vendor,params int[] products)
        {
            var list=new List<HidInfo>();
            string prefix=String.Format(@"\\?\hid#vid_{0:x4}&pid_",vendor);
            var allowed=new HashSet<string>(products.Select(v=>prefix+v.ToString("x4")),StringComparer.OrdinalIgnoreCase);
            foreach(var p in Paths(prefix).Where(s=>s.Length>=prefix.Length+4&&allowed.Contains(s.Substring(0,prefix.Length+4))))
            using(var f=CreateFile(p,0,3,IntPtr.Zero,3,0,IntPtr.Zero))
            {
                var i=Describe(f,p);
                if(i!=null&&i.Vid==vendor&&products.Contains(i.Pid)&&i.Page>=0xFF00)list.Add(i);
            }
            return list;
        }
        internal static SafeFileHandle OpenData(HidInfo expected)
        {
            var h=CreateFile(expected.Path,0xC0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
            try
            {
                HidInfo actual=Describe(h,expected.Path);
                if(actual==null||actual.Page<0xFF00||actual.Vid!=expected.Vid||actual.Pid!=expected.Pid||
                    actual.Version!=expected.Version||actual.Page!=expected.Page||actual.Usage!=expected.Usage||
                    actual.Input!=expected.Input||actual.Output!=expected.Output||actual.Feature!=expected.Feature||
                    actual.ProductName!=expected.ProductName||actual.Maker!=expected.Maker)
                    throw new IOException("设备接口已改变或正被占用，请重新读取。");
                return h;
            }
            catch{h.Dispose();throw;}
        }
    }
}
