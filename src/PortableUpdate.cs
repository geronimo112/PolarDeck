using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace NT1Desk
{
    internal static class PortableUpdate
    {
        // Exactly the three files in a published ZIP. The executable is the
        // last commit, so an earlier error leaves the old application intact.
        internal static readonly string[] Files={"使用指南.txt","THIRD-PARTY.txt","PolarDeck.exe"};
        internal static void Extract(Stream payload,string stage)
        {
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read,true))
            {
                SignedUpdate.Require(zip.Entries.Count==Files.Length);
                foreach(string name in Files)
                {
                    // Do not use entry paths to build destinations.
                    var entry=zip.Entries.FirstOrDefault(e=>e.FullName==name);
                    SignedUpdate.Require(entry!=null&&entry.Length>0&&
                        entry.Length<=(name=="PolarDeck.exe"?SignedUpdate.MaxPackage:2*1024*1024));
                }
                foreach(string name in Files)
                {
                    var entry=zip.GetEntry(name);
                    using(var input=entry.Open())
                    using(var output=new FileStream(Path.Combine(stage,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        int n;long written=0;
                        var buffer=new byte[65536];
                        while((n=input.Read(buffer,0,buffer.Length))!=0)
                        {
                            written+=n;
                            SignedUpdate.Require(written<=entry.Length);
                            output.Write(buffer,0,n);
                        }
                        SignedUpdate.Require(written==entry.Length);
                        output.Flush(true);
                    }
                }
            }
        }
        internal static void Commit(string home,string stage)
        {
            var done=new Stack<string>();
            foreach(string name in Files)
            {
                string dest=Path.Combine(home,name);
                SignedUpdate.Require(!Directory.Exists(dest)&&!File.Exists(Path.Combine(stage,name+".old")));
                if(File.Exists(dest))SignedUpdate.Require((File.GetAttributes(dest)&FileAttributes.ReparsePoint)==0);
            }
            try
            {
                foreach(string name in Files)
                {
                    string dest=Path.Combine(home,name),src=Path.Combine(stage,name),backup=src+".old";
                    if(File.Exists(dest))File.Replace(src,dest,backup);
                    else File.Move(src,dest);
                    done.Push(name);
                }
            }
            catch
            {
                bool restored=true;
                while(done.Count>0)
                {
                    string name=done.Pop(),dest=Path.Combine(home,name),backup=Path.Combine(stage,name+".old");
                    try
                    {
                        if(File.Exists(backup))File.Replace(backup,dest,null);
                        else File.Delete(dest);
                    }
                    catch(Exception){restored=false;}
                }
                // Never remove recovery copies if an external lock also
                // prevents rollback. The worker reports the recovery folder.
                if(!restored)throw new IOException("部分旧文件已保留在更新目录。");
                throw;
            }
            foreach(string name in Files)UpdateInstaller.TryDelete(Path.Combine(stage,name+".old"));
        }
    }
}
