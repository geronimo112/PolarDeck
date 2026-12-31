using System;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle(NT1Desk.ReleaseInfo.Product+" · "+NT1Desk.ReleaseInfo.Edition)]
[assembly: AssemblyProduct(NT1Desk.ReleaseInfo.Product)]
[assembly: AssemblyCompany(NT1Desk.ReleaseInfo.Developer)]
[assembly: AssemblyCopyright(NT1Desk.ReleaseInfo.Copyright)]
[assembly: AssemblyVersion(NT1Desk.ReleaseInfo.FileVersion)]
[assembly: AssemblyFileVersion(NT1Desk.ReleaseInfo.FileVersion)]
[assembly: AssemblyInformationalVersion(NT1Desk.ReleaseInfo.Version)]
[assembly: AssemblyDescription("本地外设控制台 · " + NT1Desk.ReleaseInfo.Edition)]

namespace NT1Desk
{
    internal static class ReleaseInfo
    {
        internal const string Product="PolarDeck";
        internal const string Developer="n0rTh";
        internal const string Copyright="© 2026 "+Developer;
        // The existing installer reads the first string literal in source.
#if !LOCAL_TEST
        internal static readonly bool LocalTest=false;
        internal const string DisplayVersion="1.0 Public Beta 6";
#else
        internal static readonly bool LocalTest=true;
        internal const string DisplayVersion="本地测试 · 水冷屏";
#endif
        internal const string Version="1.0.0-beta.6";
        internal const string FileVersion="1.0.0.6";
#if LOCAL_TEST
        internal const string Edition="本地测试版";
        internal static readonly bool Portable=true;
#elif PORTABLE
        internal const string Edition="绿色版";
        internal static readonly bool Portable=true;
#else
        internal const string Edition="安装版";
        internal static readonly bool Portable=false;
#endif
        internal const string Caption=Product+"  ·  外设控制台";
        // The public release shares a single HID owner with the pre-release builds.
        internal const string MutexName=@"Local\DeviceDesk.Native.2";
        internal const string LegacyCaption="Device Desk  ·  外设控制台";
    }

    internal static class AppPaths
    {
        // Keep both existing subdirectory names. No automatic migration or profile writes.
        internal static readonly string DataRoot=Resolve(ReleaseInfo.Portable,
            Path.GetDirectoryName(typeof(AppPaths).Assembly.Location),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),ReleaseInfo.LocalTest);
        internal static readonly string Devices=Path.Combine(DataRoot,"DeviceDesk");
        internal static readonly string Microphone=Path.Combine(DataRoot,"NT1Desk");
        internal static string Resolve(bool portable,string executableDirectory,string localData,bool localTest=false)
        {
            string root=portable?executableDirectory:localData;
            if(String.IsNullOrWhiteSpace(root)||!Path.IsPathRooted(root))throw new IOException("无法确定数据文件夹。");
            return portable?Path.Combine(root,localTest?"TestData":"Data"):root;
        }
        internal static void CheckWritable(string folder)
        {
            Directory.CreateDirectory(folder);
            string probe=Path.Combine(folder,".polardeck-"+Guid.NewGuid().ToString("N")+".tmp");
            using(var output=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,
                FileShare.None,4096,FileOptions.DeleteOnClose))output.WriteByte(0);
        }
        internal static void Prepare()
        {
            if(!ReleaseInfo.Portable)return;
            try{CheckWritable(Devices);CheckWritable(Microphone);}
            catch(Exception ex)
            {
                if(!(ex is IOException||ex is UnauthorizedAccessException||ex is System.Security.SecurityException))throw;
                if(ReleaseInfo.LocalTest)throw new IOException("本地测试版无法写入程序旁的 TestData 文件夹。请将测试程序移到可写目录。");
                throw new IOException("绿色版无法写入程序旁的 Data 文件夹。请将压缩包完整解压到可写的文件夹，再打开 PolarDeck。");
            }
        }
    }
}
