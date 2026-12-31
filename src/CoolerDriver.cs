using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace NT1Desk
{
    // Fingerprints of the WHCP-signed MS USB Display 1.0.0.0 x64 package.
    // No driver files are distributed with PolarDeck. This is strictly local.
    internal static class CoolerDriver
    {
        internal const string Inf="msusbdisplay.inf";
        static readonly string[] Names={Inf,"MSUSBDisplay.cat",@"amd64\libusb0.dll",@"amd64\libusb0.sys",@"x86\libusb0_x86.dll"};
        static readonly string[] Checks={
            "695A5E743412C734C1F9F8B96BA70EA2ACAF47B76DD135895052C4F2CAB25027",
            "288F332A83F61639A1B12CDCCF18D84AA254DD5B05BD974F7B9E6E376155BCB5",
            "36E5053D19280E0BCB977EE6EC79AFC8F4C319892E58901AA5A18ECCD3D64694",
            "E5DD2ECF86C5ADCEA239A47C1C0F90CD0CFBBD4B886CC72B1610308388B4DFF5",
            "79965DB39D72C16B33F63F3EDB38755E8C8FA677DA7284D1817D741E650BC850"
        };
        static string SystemFile(string relative){return Path.Combine(Environment.SystemDirectory,relative);}
        internal static string BackupFolder{get{return Path.Combine(DeviceFiles.Root,"Drivers","MSUSBDisplay");}}
        static bool Verified(string file,int index)
        {
            try
            {
                var info=new FileInfo(file);
                if(!info.Exists||info.Length>256*1024||(info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                using(var input=File.OpenRead(file))
                using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(input)).Replace("-","")==Checks[index];
            }
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        internal static bool Installed()
        {
            return Environment.Is64BitProcess&&Verified(SystemFile("libusb0.dll"),2)&&Verified(SystemFile(@"drivers\libusb0.sys"),3);
        }
        internal static bool LocalPath(string file)
        {
            if(String.IsNullOrWhiteSpace(file)||file.Length<4||file[1]!=':'||file[2]!='\\'||file.IndexOf(':',2)>=0||
                file.IndexOfAny(new[]{'"','*','?','\r','\n'})>=0)return false;
            try
            {
                string full=Path.GetFullPath(file);
                if(!String.Equals(file,full,StringComparison.OrdinalIgnoreCase)||
                    new DriveInfo(full.Substring(0,3)).DriveType!=DriveType.Fixed)return false;
                if(File.Exists(full)&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)return false;
                for(var parent=new DirectoryInfo(Path.GetDirectoryName(full));parent!=null;parent=parent.Parent)
                    if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                return true;
            }
            catch(Exception){return false;}
        }
        internal static bool CheckBackup(string directory)
        {
            if(String.IsNullOrWhiteSpace(directory)||!LocalPath(Path.Combine(directory,Inf)))return false;
            for(int i=0;i<Names.Length;i++)
            {
                string path=Path.Combine(directory,Names[i]);
                if(!LocalPath(path)||!Verified(path,i))return false;
            }
            return true;
        }
        static string Store()
        {
            foreach(var folder in Directory.GetDirectories(SystemFile(@"DriverStore\FileRepository"),"msusbdisplay.inf_amd64_*"))
                if(CheckBackup(folder))return folder;
            return null;
        }
        internal static void SaveBackup()
        {
            string folder=BackupFolder;
            if(CheckBackup(folder))return;
            var source=Store();
            if(source==null)throw new IOException("Windows 驱动库中没有此版本的完整驱动，无法备份。");
            if(Directory.Exists(folder))throw new IOException("备份目录已有其他文件，未覆盖。请先检查数据目录。");
            string staging=folder+"-"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            try
            {
                foreach(string name in Names)
                {
                    string dest=Path.Combine(staging,name);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if(!LocalPath(dest))throw new IOException("请将数据目录放在本机磁盘。");
                    File.Copy(Path.Combine(source,name),dest,false);
                }
                if(!CheckBackup(staging))throw new IOException("备份校验失败，请检查文件夹权限。");
                Directory.Move(staging,folder);
            }
            finally
            {
                if(Directory.Exists(staging))
                {
                    foreach(string name in Names)
                    {
                        string f=Path.Combine(staging,name);
                        if(File.Exists(f)&&LocalPath(f))File.Delete(f);
                    }
                    foreach(string name in new[]{"amd64","x86",""})
                    {
                        string dir=Path.Combine(staging,name);
                        if(Directory.Exists(dir))Directory.Delete(dir,false);
                    }
                }
            }
        }
        internal static ProcessStartInfo RestoreCommand(string file)
        {
            if(!LocalPath(file)||!String.Equals(Inf,Path.GetFileName(file),StringComparison.OrdinalIgnoreCase)||
                !CheckBackup(Path.GetDirectoryName(file)))
                throw new InvalidDataException("请选择本机原始备份中的 msusbdisplay.inf。请保留两个子文件夹和签名目录文件。");
            return new ProcessStartInfo(SystemFile("pnputil.exe"),"/add-driver \""+file+"\" /install"){
                UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
        }
        // Called only by the explicit confirmation action. PnPUtil also checks
        // the catalog and the device match. Never force a driver or restart.
        internal static int Restore(string file)
        {
            using(var process=Process.Start(RestoreCommand(file)))
            {
                if(process==null)throw new IOException("Windows 无法启动驱动安装程序。");
                process.WaitForExit();return process.ExitCode;
            }
        }
    }
}
