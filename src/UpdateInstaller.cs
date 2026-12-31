using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace NT1Desk
{
    // A private copy of the currently running program performs the swap.
    // The command line never supplies a path, executable name or download URL.
    internal static class UpdateInstaller
    {
        internal const string Flag="--apply-software-update";
        const string Prefix=".PolarDeck-Update-";
        const string Host="UpdateHost.exe",App="PolarDeck.exe";
        const string RegistryPath=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\PolarDeck";
        static readonly string Self=typeof(UpdateInstaller).Assembly.Location;
        static readonly string Folder=Path.GetDirectoryName(Self);

        static bool Same(string a,string b)
        {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static bool StageName(string name)
        {return name!=null&&Regex.IsMatch(name,@"\A\.PolarDeck-Update-[a-f0-9]{32}\z",RegexOptions.CultureInvariant);}
        static bool NormalFolder(string folder)
        {return Directory.Exists(folder)&&(File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0;}
        internal static bool Matches(string path,string version,string description)
        {
            var info=FileVersionInfo.GetVersionInfo(path);
            return info.ProductName==ReleaseInfo.Product&&info.CompanyName==ReleaseInfo.Developer&&
                info.ProductVersion==version&&(description==null||info.FileDescription==description);
        }
        // Installation is per user. The verified parent process determines
        // the directory; the registry can corroborate it, never redirect it.
        internal static bool RegisteredHome(string home,string registered,string uninstall,string binary)
        {
            if(String.IsNullOrEmpty(home)||home.Length<4||!Char.IsLetter(home[0])||home[1]!=':'||home[2]!='\\'||
               !Same(home,registered)||!Same(binary,ReleaseInfo.FileVersion))return false;
            var path=Path.Combine(home,"Uninstall.exe");
            return Same(uninstall,"\""+path+"\"")&&Same(Path.GetFullPath(home),home);
        }
        static void ValidateHome(string home)
        {
            string exe=Path.Combine(home,App);
            SignedUpdate.Require(NormalFolder(home)&&File.Exists(exe)&&(File.GetAttributes(exe)&FileAttributes.ReparsePoint)==0);
            SignedUpdate.Require(Matches(exe,ReleaseInfo.Version,ReleaseInfo.Product+" · "+ReleaseInfo.Edition));
            if(ReleaseInfo.Portable)return;
            SignedUpdate.Require(RegisteredHome(home,Registry.GetValue(RegistryPath,"InstallLocation",null) as string,
                Registry.GetValue(RegistryPath,"UninstallString",null) as string,
                Registry.GetValue(RegistryPath,"BinaryVersion",null) as string));
            for(var folder=Directory.GetParent(home);folder!=null;folder=folder.Parent)
                SignedUpdate.Require((folder.Attributes&FileAttributes.ReparsePoint)==0);
            var uninstaller=Path.Combine(home,"Uninstall.exe");
            SignedUpdate.Require(File.Exists(uninstaller)&&(File.GetAttributes(uninstaller)&FileAttributes.ReparsePoint)==0);
        }
        internal static bool CanUpdate()
        {
            try
            {
                if(!Same(Path.GetFileName(Self),App))return false;
                ValidateHome(Folder);
                return true;
            }
            catch(Exception){return false;}
        }
        static void WriteNew(string path,byte[] bytes)
        {
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                stream.Write(bytes,0,bytes.Length);
                stream.Flush(true);
            }
        }
        static string Signal(string stage)
        {return @"Local\PolarDeck.Update."+Path.GetFileName(stage).Substring(Prefix.Length);}
        static ProcessStartInfo StartInfo(string program,string args)
        {
            return new ProcessStartInfo(program,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(program)};
        }
        // Called only after WPF has accepted a real exit (never on hide to
        // tray), while the original process still owns the singleton mutex.
        internal static void Start(SignedUpdate update,bool restart)
        {
            SignedUpdate.Require(update.Release.Installable&&CanUpdate());
            string stage=Path.Combine(Folder,Prefix+Guid.NewGuid().ToString("N"));
            SignedUpdate.Require(!Directory.Exists(stage));
            Directory.CreateDirectory(stage);
            try
            {
                SignedUpdate.Require(NormalFolder(stage));
                WriteNew(Path.Combine(stage,"SHA256.txt"),update.Manifest);
                WriteNew(Path.Combine(stage,"SHA256.txt.sig"),update.Signature);
                WriteNew(Path.Combine(stage,update.Release.PackageName),update.Payload);
                string runner=Path.Combine(stage,Host);
                File.Copy(Self,runner,false);
                string args=Flag+" "+update.Release.Version+" "+Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)+
                    (restart?" restart":" exit");
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(stage)))
                using(var go=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(stage)+".go"))
                using(var worker=Process.Start(StartInfo(runner,args)))
                {
                    int tries=0;
                    while(!ready.WaitOne(100))
                        if(worker.HasExited||++tries>=200)throw new IOException("更新程序未能就绪。");
                    go.Set();
                }
            }
            catch
            {
                Clean(stage,update.Release);
                throw;
            }
        }
        static void VerifyParent(Process parent,string home,string stage)
        {
            string app=Path.Combine(home,App);
            SignedUpdate.Require(Same(parent.MainModule.FileName,app)&&Same(Self,Path.Combine(stage,Host)));
            ValidateHome(home);
            using(var old=File.OpenRead(app))
            using(var copy=File.OpenRead(Self))
                SignedUpdate.Require(SignedUpdate.Hash(old)==SignedUpdate.Hash(copy));
        }
        static void VerifyPackage(string stage,SoftwareRelease release,FileStream package)
        {
            string manifest=Path.Combine(stage,"SHA256.txt"),signature=manifest+".sig";
            SignedUpdate.Require(new FileInfo(manifest).Length<=SignedUpdate.MaxManifest&&
                new FileInfo(signature).Length==SignedUpdate.SignatureSize&&package.Length>0&&package.Length<=SignedUpdate.MaxPackage);
            string expected=SignedUpdate.ExpectedHash(release,File.ReadAllBytes(manifest),File.ReadAllBytes(signature));
            SignedUpdate.Require(expected==SignedUpdate.Hash(package));
            package.Position=0;
        }
        static void InstallPortable(FileStream package,string stage,string home,SoftwareRelease release)
        {
            PortableUpdate.Extract(package,stage);
            SignedUpdate.Require(Matches(Path.Combine(stage,App),release.Version,ReleaseInfo.Product+" · 绿色版"));
            bool first;
            using(var guard=new Mutex(true,ReleaseInfo.MutexName,out first))
            {
                SignedUpdate.Require(first);
                try
                {
                    ValidateHome(home);
                    PortableUpdate.Commit(home,stage);
                }
                finally {guard.ReleaseMutex();}
            }
        }
        static void InstallSetup(string path,string home,SoftwareRelease release)
        {
            SignedUpdate.Require(Matches(path,release.Version,null));
            ValidateHome(home);
            // The per-user NSIS installer owns the mutex and rolls its files
            // back if an upgrade is interrupted. Keep the verified EXE locked.
            using(var setup=Process.Start(StartInfo(path,"/S")))
            {
                setup.WaitForExit();
                SignedUpdate.Require(setup.ExitCode==0);
            }
            SignedUpdate.Require(Matches(Path.Combine(home,App),release.Version,ReleaseInfo.Product+" · 安装版"));
        }
        internal static int Run(string[] args)
        {
            bool handedOff=false,restart=false,success=false;
            SoftwareRelease release=null;
            string home=null;
            try
            {
                int id;
                if(args.Length!=4||args[0]!=Flag||!StageName(Path.GetFileName(Folder))||!NormalFolder(Folder)||
                    !Int32.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out id)||id<=0||
                    (args[3]!="restart"&&args[3]!="exit"))return 2;
                restart=args[3]=="restart";
                release=SoftwareRelease.Parse(args[1]);
                SignedUpdate.Require(release!=null&&release.CompareTo(SoftwareRelease.Current)>0&&
                    (SoftwareRelease.Current.Preview||!release.Preview));
                home=Directory.GetParent(Folder).FullName;
                using(var parent=Process.GetProcessById(id))
                using(var ready=EventWaitHandle.OpenExisting(Signal(Folder)))
                using(var go=EventWaitHandle.OpenExisting(Signal(Folder)+".go"))
                {
                    VerifyParent(parent,home,Folder);
                    string packagePath=Path.Combine(Folder,release.PackageName);
                    using(var package=new FileStream(packagePath,FileMode.Open,FileAccess.Read,FileShare.Read))
                    {
                        VerifyPackage(Folder,release,package);
                        ready.Set();
                        if(!go.WaitOne(25000)||!parent.WaitForExit(60000))return 3;
                        handedOff=true;
                        if(ReleaseInfo.Portable)InstallPortable(package,Folder,home,release);
                        else InstallSetup(packagePath,home,release);
                        success=true;
                    }
                }
            }
            catch(Exception){if(!handedOff)return 4;}
            if(!handedOff)return 5;
            Clean(Folder,release);
            if(!success)
            {
                bool recovery=PortableUpdate.Files.Any(file=>File.Exists(Path.Combine(Folder,file+".old")));
                MessageBox.Show(recovery?"更新未完成。旧文件已保留，请检查以下目录。\n"+Folder:
                    "升级未完成。请检查目录权限和文件占用，稍后重试。",ReleaseInfo.Product,MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            if(restart)
            {
                try
                {
                    string program=Path.Combine(home,App);
                    SignedUpdate.Require(Matches(program,success?release.Version:ReleaseInfo.Version,ReleaseInfo.Product+" · "+ReleaseInfo.Edition));
                    using(var opened=Process.Start(StartInfo(program,""))){}
                }
                catch(Exception)
                {
                    MessageBox.Show("无法重新打开 PolarDeck。请从原目录启动程序。",ReleaseInfo.Product,MessageBoxButton.OK,MessageBoxImage.Warning);
                    return 6;
                }
            }
            return success?0:1;
        }
        internal static void TryDelete(string path)
        {
            try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        static void Clean(string stage,SoftwareRelease release)
        {
            try
            {
                if(!NormalFolder(stage)||!StageName(Path.GetFileName(stage)))return;
                foreach(string name in PortableUpdate.Files)TryDelete(Path.Combine(stage,name));
                foreach(string name in new[]{"SHA256.txt","SHA256.txt.sig",release.PackageName,Host})TryDelete(Path.Combine(stage,name));
                Directory.Delete(stage,false);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // Windows locks the running helper. Only remove an otherwise empty
        // update directory containing this product's leftover helper.
        internal static void ClearOldHosts()
        {
            try
            {
                foreach(string path in Directory.EnumerateDirectories(Folder,Prefix+"*"))
                {
                    if(!StageName(Path.GetFileName(path))||!NormalFolder(path))continue;
                    string host=Path.Combine(path,Host);
                    if(!File.Exists(host)||Directory.GetFileSystemEntries(path).Length!=1||
                        (File.GetAttributes(host)&FileAttributes.ReparsePoint)!=0)continue;
                    var info=FileVersionInfo.GetVersionInfo(host);
                    if(info.ProductName!=ReleaseInfo.Product||info.CompanyName!=ReleaseInfo.Developer)continue;
                    TryDelete(host);
                    Directory.Delete(path,false);
                }
            }
            catch(Exception){/* A busy host can be removed on a later launch. */}
        }
    }
}
