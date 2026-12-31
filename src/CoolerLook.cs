using System;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    // Purely visual. No model, USB endpoint or timing is selected by these
    // entries. The display's identity is checked independently on every send.
    internal sealed class CoolerLook
    {
        internal readonly string Key,Label;
        internal readonly int Group,Fans;
        internal readonly bool White;
        internal string Title{get{return "瓦尔基里 "+Label;}}
        CoolerLook(int group,string key,string model)
        {
            Group=group;Key=key;Fans=key.Contains("360")?3:2;
            White=key.EndsWith("W",StringComparison.Ordinal);
            Label=model+(White?" 白色款":" 黑色款");
        }
        internal static readonly CoolerLook[] All={
            new CoolerLook(0,"V360W","V360 LCD"),new CoolerLook(0,"V360B","V360 LCD"),
            new CoolerLook(0,"V240W","V240 LCD"),new CoolerLook(0,"V240B","V240 LCD"),
            new CoolerLook(1,"B360W","B360-GT"),new CoolerLook(1,"B360B","B360-GT"),
            new CoolerLook(1,"B240W","B240-GT"),new CoolerLook(1,"B240B","B240-GT"),
            new CoolerLook(2,"E360W","E360"),new CoolerLook(2,"S360B","SYN 360"),
            new CoolerLook(2,"S240W","SYN 240"),new CoolerLook(2,"S240B","SYN 240")
        };

        internal static string FileName(CoolerPanel panel)
        {
            return Path.Combine(DeviceFiles.Root,"Valkyrie-"+panel.Code+".look");
        }
        internal static CoolerLook Read(CoolerPanel panel,string binding)
        {
            try
            {
                var info=new FileInfo(FileName(panel));
                if(!info.Exists||info.Length>256||(info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
                var rows=File.ReadAllLines(info.FullName,Encoding.UTF8);
                if(rows.Length!=3||rows[0]!="POLARDECK-LOOK-1"||Convert.FromBase64String(rows[1]).Length!=32||
                    binding!=null&&binding!=rows[1])return null;
                return All.FirstOrDefault(x=>x.Key==rows[2]);
            }
            catch(Exception){return null;}
        }
        internal static void Save(CoolerPanel panel,string binding,CoolerLook look)
        {
            if(panel==null||String.IsNullOrEmpty(binding)||binding.Length!=44||Convert.FromBase64String(binding).Length!=32||
                look!=null&&!All.Contains(look))throw new InvalidDataException("请重新读取水冷屏。");
            var file=FileName(panel);
            if(look==null)
            {
                if(Read(panel,binding)!=null)File.Delete(file);
                return;
            }
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Directory.CreateDirectory(DeviceFiles.Root);
                File.WriteAllLines(temp,new[]{"POLARDECK-LOOK-1",binding,look.Key},Encoding.UTF8);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
