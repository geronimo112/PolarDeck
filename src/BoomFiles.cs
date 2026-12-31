using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace NT1Desk
{
    // Local capture profiles deliberately exclude volume, mute, sidetone and
    // every playback field. Only the current, verified input supplies the IDs.
    internal static class BoomFiles
    {
        const string Format="DeviceDesk.BlackShark-0555.Capture";
        const int MaxBytes=4096;
        internal static string Folder(bool saved)
        {return Path.Combine(DeviceFiles.Root,saved?"Presets":"Backups","BlackShark-0555","capture");}
        internal static string[] History(bool saved)
        {
            string folder=Folder(saved);
            if(!Directory.Exists(folder))return new string[0];
            return Directory.GetFiles(folder,saved?"*.desk":"*.json").OrderByDescending(p=>Path.GetFileName(p),StringComparer.Ordinal).ToArray();
        }
        static void Require(bool ok)
        {
            if(!ok)throw new InvalidDataException("请选择 BlackShark V2 Pro 2023 的耳麦音效预设。");
        }
        static T[] ArrayOf<T>(object value,int count)
        {
            var items=value as object[];
            Require(items!=null&&items.Length==count&&items.All(x=>x is T));
            return items.Cast<T>().ToArray();
        }
        internal static BoomSettings Read(string file,BoomSettings basis)
        {
            basis.Validate();
            var copy=basis.Copy();
            byte[] bytes;
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(stream))
            {
                Require(stream.Length>0&&stream.Length<=MaxBytes);
                bytes=reader.ReadBytes((int)stream.Length);
            }
            var json=new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=5};
            var data=json.DeserializeObject(new UTF8Encoding(false,true).GetString(bytes)) as Dictionary<string,object>;
            Require(data!=null&&data.ContainsKey("version")&&Object.Equals(data["version"],1));
            bool legacy=!data.ContainsKey("format")&&String.Equals(Path.GetDirectoryName(file),Folder(false),StringComparison.OrdinalIgnoreCase)
                &&Path.GetExtension(file)==".json";
            Require(legacy||data.ContainsKey("format")&&Object.Equals(data["format"],Format));
            string[] keys={"gate","noiseReduction","clarity","normalization","highpass"};
            Require(data.Count==(legacy?8:9)&&data.ContainsKey("enabled")&&data.ContainsKey("eq")&&
                keys.All(k=>data.ContainsKey(k)&&data[k] is int));
            copy.Values=keys.Select(k=>(int)data[k]).ToArray();
            copy.On=ArrayOf<bool>(data["enabled"],6);
            copy.Gains=ArrayOf<int>(data["eq"],10);
            copy.Validate();return copy;
        }
        internal static int Differences(BoomSettings a,BoomSettings b)
        {
            return a.Values.Where((v,i)=>v!=b.Values[i]).Count()+a.On.Where((v,i)=>v!=b.On[i]).Count()+
                a.Gains.Where((v,i)=>v!=b.Gains[i]).Count();
        }
        internal static string Save(BoomSettings s,string title=null)
        {
            s.Validate();
            string stem=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture);
            if(title!=null)
            {
                title=title.Trim();
                if(title.Length<1||title.Length>32||title.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                    throw new IOException("预设名称请使用 1 到 32 个有效字符。");
                stem+=" "+title;
            }
            string folder=Folder(title!=null);
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,stem+(title==null?".json":".desk"));
            Write(s,file,false);return file;
        }
        internal static void Export(BoomSettings state,string file)
        {
            Require(String.Equals(Path.GetExtension(file),".desk",StringComparison.OrdinalIgnoreCase));
            Write(state,file,true);
        }
        internal static void Import(string file,BoomSettings basis,BoomSettings preview,string title)
        {
            Require(String.Equals(Path.GetExtension(file),".desk",StringComparison.OrdinalIgnoreCase));
            var now=Read(file,basis);
            if(!preview.Same(now))throw new IOException("文件内容已改变，请重新选择。");
            Save(now,title);
        }
        static void Write(BoomSettings s,string file,bool replace)
        {
            s.Validate();
            var json=new JavaScriptSerializer();
            var data=json.Serialize(new{format=Format,version=1,gate=s.Values[0],noiseReduction=s.Values[1],clarity=s.Values[2],
                normalization=s.Values[3],highpass=s.Values[4],enabled=s.On,eq=s.Gains});
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] raw=Encoding.UTF8.GetBytes(data);
                    stream.Write(raw,0,raw.Length);stream.Flush(true);
                }
                if(!Read(tmp,s).Same(s))throw new IOException("耳麦预设校验失败。");
                if(replace&&File.Exists(file))File.Replace(tmp,file,null);
                else File.Move(tmp,file);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
