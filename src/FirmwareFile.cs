using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace NT1Desk
{
    // Export only. A model match, length check and local hash do not authenticate
    // a firmware image. PolarDeck never extracts, launches or flashes the file.
    internal static class FirmwareFile
    {
        const int Limit=8*1024*1024;
        internal static bool Available(ReleaseItem item)
        {
            if(item==null||item.Offline||item.Status!=ReleaseStatus.New||!ReleaseItem.Numeric(item.Local)||
               !ReleaseItem.Numeric(item.Remote)||ReleaseItem.Compare(item.Local,item.Remote)>=0)return false;
            if(item.Id==ReleaseKind.Made68)
            {
                if(!DeviceModel.Keyboards.Contains(item.Model))return false;
                string model=Regex.Escape(item.Model.Firmware);
                return ReleaseSources.FileAllowed(item.PackageUrl,"cdnhivedesktop.melgeek.cn",
                    @"(?i)\A/(?:official/)?Firmware/"+model+"/"+model+"_v"+Regex.Escape(item.Remote)+@"\.zip\z");
            }
            return DeviceModel.Mice.Contains(item.Model)&&(item.Id==ReleaseKind.Duckbill||item.Id==ReleaseKind.Receiver)&&
                ReleaseSources.FileAllowed(item.PackageUrl,"bpcdn.atkgear.com",@"\A/hub-cloud/file/[a-zA-Z0-9_-]{10,100}\.bin\z");
        }
        internal static string FileName(ReleaseItem item)
        {
            string stem=item.Id==ReleaseKind.Made68?item.Model.Firmware:item.Id==ReleaseKind.Duckbill?
                item.Model.Id+"-"+item.Model.Pid.ToString("X4"):"ATK-8K-11D8";
            return stem+"-v"+item.Remote+(item.Id==ReleaseKind.Made68?".zip":".bin");
        }
        static void Check(bool ok)
        {
            if(!ok)throw new InvalidDataException("固件包的型号、版本或格式不匹配，未保存文件。");
        }
        internal static void Validate(ReleaseItem row,byte[] data)
        {
            Check(Available(row)&&data!=null&&data.Length>=256&&data.Length<=Limit);
            if(row.Id==ReleaseKind.Made68)
            {
                using(var memory=new MemoryStream(data,false))
                using(var package=new ZipArchive(memory,ZipArchiveMode.Read))
                {
                    Check(package.Entries.Count>0&&package.Entries.Count<=40);
                    long total=0;bool binary=false;
                    foreach(var entry in package.Entries)
                    {
                        var name=entry.FullName;
                        Check(name.Length>0&&name.Length<300&&!name.StartsWith("/")&&name.IndexOfAny(new[]{':','\\'})<0&&
                            !name.Split('/').Contains("..")&&!name.Any(Char.IsControl));
                        if(entry.Name.Length==0)continue;
                        total+=entry.Length;Check(total>=0&&total<=32*1024*1024);
                        string ext=Path.GetExtension(entry.Name).ToLowerInvariant();
                        Check(new[]{".bin",".sig",".dat",".txt",".json",".hex"}.Contains(ext));
                        binary|=(ext==".bin"||ext==".hex")&&entry.Length>=2048;
                    }
                    Check(binary);
                }
            }
            else
            {
                // COMpx NRF54H20 USB package. Offsets belong to the container,
                // never interpreted as device commands.
                Check(data.Length>8192&&data[2]==0x55&&data[3]==0x55&&BitConverter.ToUInt32(data,4)==720&&
                    BitConverter.ToUInt32(data,8)==data.Length-8192&&Encoding.ASCII.GetString(data,23,17)=="ComUsbUpgradeFile"&&
                    Encoding.ASCII.GetString(data,87,8)=="NRF54H20");
                var id="vid_373b&pid_"+(row.Id==ReleaseKind.Receiver?"11d8":row.Model.Pid.ToString("x4"))+"&mi_02";
                Check(String.Equals(id,Encoding.ASCII.GetString(data,151,id.Length),StringComparison.OrdinalIgnoreCase));
                var version=Duckbill.VersionString(new[]{data[17],data[16]});
                Check(ReleaseItem.Numeric(version)&&ReleaseItem.Compare(version,row.Remote)==0);
            }
        }
        internal static byte[] Download(ReleaseItem row,ReleaseSources.Lookup fetch)
        {
            Check(Available(row));
            var fresh=row.Clone();ReleaseSources.CheckRelease(fresh,fetch);
            Check(Available(fresh)&&fresh.Remote==row.Remote&&new Uri(fresh.PackageUrl).AbsolutePath==new Uri(row.PackageUrl).AbsolutePath);
            var data=fetch(fresh.PackageUrl,null,Limit);
            Validate(fresh,data);return data;
        }
        internal static string Digest(byte[] data)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }
        internal static void Save(ReleaseItem row,string path,byte[] data)
        {
            Validate(row,data);
            if(!String.Equals(Path.GetExtension(path),Path.GetExtension(FileName(row)),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请保留固件的原始扩展名。");
            if(File.Exists(path))throw new IOException("文件已存在，请另选文件名。");
            var temp=Path.Combine(Path.GetDirectoryName(path),"PolarDeck-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(data,0,data.Length);stream.Flush(true);}
                Check(new FileInfo(temp).Length==data.Length&&Digest(File.ReadAllBytes(temp))==Digest(data));
                File.Move(temp,path);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }

    internal sealed partial class Desk
    {
        CancellationTokenSource packageStop;
        void StopFirmwareFile()
        {
            var stop=packageStop;packageStop=null;
            if(stop!=null)stop.Cancel();
        }
        void SaveFirmwareFile(ReleaseItem row)
        {
            if(!catalogOpen||packageStop!=null||!FirmwareFile.Available(row))return;
            Dismiss();
            var stop=packageStop=new CancellationTokenSource();
            var token=stop.Token;
            var title=row.Title+"   "+row.Remote;
            var detail=U.Paragraph("正在核对更新清单并下载固件包…");
            var actions=U.H(U.Btn("取消",Dismiss));actions.HorizontalAlignment=HorizontalAlignment.Right;
            var content=U.V(detail,U.Above(actions,17));
            ShowSheet(title,content,565,StopFirmwareFile);
            Task.Run(delegate{
                byte[] data=null;string digest=null,error=null;
                try
                {
                    data=FirmwareFile.Download(row,(url,body,limit)=>ReleaseSources.Fetch(url,body,limit,token));
                    digest=FirmwareFile.Digest(data);
                }
                catch(WebException ex)
                {
                    using(var resp=ex.Response as HttpWebResponse)
                        error=resp!=null?"服务器返回 HTTP "+(int)resp.StatusCode+"。请重新检查版本，再下载。":"无法获取固件包，请检查网络。";
                }
                catch(Exception){error="固件包的型号、版本或文件结构无法确认。请重新检查版本。";}
                PostDevice(delegate{
                    bool visible=packageStop==stop&&!token.IsCancellationRequested&&catalogOpen&&overlay!=null;
                    if(packageStop==stop)packageStop=null;
                    stop.Dispose();
                    if(!visible)return;
                    actions.Children.Clear();
                    actions.Children.Add(U.Btn("关闭",Dismiss));
                    if(error!=null){detail.Text=error;detail.Foreground=U.B("Orange");return;}
                    detail.Text=FirmwareFile.FileName(row)+"   ·   "+(data.Length/1024.0).ToString("0.#")+" KB\n已核对清单和文件结构。只保存文件，不执行或刷写。";
                    var hash=new TextBox{Text=digest,FontSize=12,IsReadOnly=true,Foreground=U.B("Muted"),Background=U.B("Inset"),
                        BorderThickness=new Thickness(0),Padding=new Thickness(6,5,6,5),TextWrapping=TextWrapping.Wrap};
                    content.Children.Insert(1,U.Above(U.V(U.Text("本地 SHA-256 校验值",12,"Dim"),U.Above(hash,4)),14));
                    var save=U.Btn("另存为…",delegate{
                        string file=FirmwareFile.FileName(row);string ext=Path.GetExtension(file);
                        var dialog=new SaveFileDialog{FileName=file,Title="保存固件包",Filter="固件包 (*"+ext+")|*"+ext,
                            AddExtension=true,DefaultExt=ext,OverwritePrompt=false};
                        try
                        {
                            if(dialog.ShowDialog(this)!=true)return;
                            FirmwareFile.Save(row,dialog.FileName,data);detail.Text="固件包已保存。设备没有被改动。";
                            detail.Foreground=U.B("Green");
                        }
                        catch(IOException ex){detail.Text=ex.Message;detail.Foreground=U.B("Orange");}
                        catch(Exception){detail.Text="文件未保存。请选择其他文件夹。";detail.Foreground=U.B("Orange");}
                    },"Primary","White");
                    actions.Children.Add(U.Space(save,10,0,0,0));
                });
            });
        }
    }
}
