using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace NT1Desk
{
    // Optional, per-user copy of a control library already present on this PC.
    // No driver package, DLL search path, registry edits or automatic downloads.
    internal static class BoomModule
    {
        internal const string Name="ThxV3Native_v1.1.42.1.dll";
        internal static string Installed
        {
            get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Razer\RazerAppEngine\User Data\Apps\Common\thxv3common",Name);}
        }
        internal static string Local
        {get{return Path.Combine(DeviceFiles.Root,"Components","Capture0555",Name);}}
        internal static FileStream Open(string path)
        {
            var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            try
            {
                if(!BoomNative.Verified(file))throw new InvalidDataException("本机耳麦控制组件版本未验证，已跳过加载。");
                file.Position=0;
                return file;
            }
            catch{file.Dispose();throw;}
        }
        internal static bool Available(string path)
        {
            try{using(Open(path))return true;}
            catch(IOException){return false;}
            catch(InvalidDataException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        internal static FileStream OpenForUse()
        {
            if(File.Exists(Local))
            {
                try{return Open(Local);}
                catch(InvalidDataException){if(!File.Exists(Installed))throw;}
                catch(IOException){if(!File.Exists(Installed))throw;}
                catch(UnauthorizedAccessException){if(!File.Exists(Installed))throw;}
            }
            if(!File.Exists(Installed))throw new IOException("本机没有匹配的耳麦控制组件。");
            return Open(Installed);
        }
        internal static void Keep()
        {
            string to=Local;
            using(var library=Open(Installed))
            {
                if(File.Exists(to))throw new IOException("该路径已有文件，未覆盖。");
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                string temp=to+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var outFile=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {library.CopyTo(outFile);outFile.Flush(true);}
                    using(Open(temp)){}
                    File.Move(temp,to);
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }
        internal static void Remove()
        {
            string local=Local;
            using(Open(local)){}
            File.Delete(local);
        }
    }

    internal sealed partial class Desk
    {
        void BoomModuleDialog()
        {
            if(!BoomPage||readingBoom||SavingChanges||hubReading||overlay!=null)return;
            bool exists=File.Exists(BoomModule.Local);
            bool saved=exists&&BoomModule.Available(BoomModule.Local);
            bool installed=BoomModule.Available(BoomModule.Installed);
            string status=saved?"已保留本机副本":exists?"本机副本未通过校验":installed?"使用已安装的控制文件":"未找到匹配的控制文件";
            string detail=saved?"读取和调节耳麦时优先使用副本。移除副本后，仍可使用电脑上原有的匹配文件。":
                exists?"已有文件与支持的版本不符。为保护文件，不会覆盖它。":
                installed?"可在 PolarDeck 数据目录保留本机控制文件。此后无需打开雷云界面。请勿随软件分发此副本。":
                "只支持这台电脑上已有的 1.1.42.1 版控制文件。系统音量、硬件监听和播放均衡器可独立使用。";
            var action=U.Btn(saved?"移除副本":"保留本机副本",delegate{
                Action apply=delegate{
                    try
                    {
                        if(saved)BoomModule.Remove();else BoomModule.Keep();
                        Dismiss();
                        if(boom==null){ClearBoom();LoadBoom();FillBoomPanel();}
                        HubMessage(saved?"已移除本机副本。":"已保留并校验耳麦控制文件。","Green");
                    }
                    catch(Exception e){Dismiss();HubMessage("无法更改本机副本。"+FriendlyError(e),"Orange");}
                };
                if(saved)Confirm("移除耳麦控制文件副本？","只移除 PolarDeck 保留的副本。原文件、耳麦设置和预设保持不变。","移除",apply);
                else apply();
            },saved?"Control":"Primary",saved?"Ink":"White");
            action.IsEnabled=saved||!exists&&installed;
            var box=U.V(Heading(status,"BlackShark V2 Pro 2023    ·    麦克风输入"),U.Above(U.Paragraph(detail,14),13),
                U.Above(U.Paragraph("耳麦音效仍需要 Windows 里的雷蛇麦克风处理组件。保留副本只复制控制文件，不会安装驱动或启用虚拟环绕声。",13,"Muted"),11),
                U.Above(U.Paragraph(ReleaseInfo.Portable?@"Data\DeviceDesk\Components\Capture0555":@"%LOCALAPPDATA%\DeviceDesk\Components\Capture0555",12,"Dim"),12),
                U.Above(DialogActions(action),18));
            ShowSheet("耳麦控制组件",box,502);
        }
    }
}
