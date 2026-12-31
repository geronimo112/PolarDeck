using System;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CoolerDriverDialog()
        {
            bool installed=CoolerDriver.Installed(),backup=CoolerDriver.CheckBackup(CoolerDriver.BackupFolder);
            var state=U.Text(installed?"系统文件已验证":"未找到匹配的系统文件",13,installed?"Green":"Orange",true);
            var save=U.Btn(backup?"打开备份":"备份驱动",delegate{
                if(backup){OpenHubFolder(CoolerDriver.BackupFolder);return;}
                try
                {
                    CoolerDriver.SaveBackup();
                    CoolerDriverDialog();
                }
                catch(Exception e){Dismiss();HubMessage(FriendlyError(e),"Orange");}
            });
            save.IsEnabled=backup||!driverBusy;
            var restore=U.Btn("选择备份…",ChooseDriverBackup,"BlueWash","Blue");
            restore.IsEnabled=coolerPlayer==null&&!driverBusy&&!hubReading&&active==Peripheral.MythCool;
            var note=U.Paragraph("PolarDeck 直接控制水冷屏。可以退出或卸载 Myth.Cool 应用，请保留 Windows 的 MS USB Display 驱动。");
            var identity=U.Row(U.Text("MS USB Display   ·   1.0.0.0",14,"Ink",true),state);
            var content=U.V(identity,U.Above(note,14),U.Rule(),
                Setting("本机备份",backup?"已核对 5 个文件。将整个文件夹一起保留。":"从 Windows 驱动库另存一份到外设数据目录。",save),
                U.Rule(),Setting("恢复 USB 驱动",coolerPlayer!=null?"先停止显示。":"仅在驱动缺失时使用。选择原始备份中的 msusbdisplay.inf。",restore),
                U.Above(U.Paragraph("只支持 345F / 9132 的视频接口 MI_03。恢复时需确认 Windows 管理员提示。",12.5,"Dim"),15));
            ShowSheet("水冷屏 USB 驱动",content,524);
        }
        void ChooseDriverBackup()
        {
            if(coolerPlayer!=null||driverBusy||hubReading||active!=Peripheral.MythCool)return;
            var pick=new OpenFileDialog{Title="选择 MS USB Display 的原始备份",Filter="MS USB Display|msusbdisplay.inf",
                CheckFileExists=true,Multiselect=false,RestoreDirectory=true};
            if(CoolerDriver.CheckBackup(CoolerDriver.BackupFolder))pick.InitialDirectory=CoolerDriver.BackupFolder;
            if(pick.ShowDialog(this)!=true)return;
            var file=pick.FileName;
            try{CoolerDriver.RestoreCommand(file);}
            catch(Exception e){Dismiss();HubMessage(FriendlyError(e),"Orange");return;}
            Confirm("恢复水冷屏驱动？","已经核对备份。Windows 将为匹配的 MS USB Display 视频接口安装驱动 1.0.0.0。此操作需要管理员权限，不会自动重启。","继续安装",delegate{
                if(coolerPlayer!=null||driverBusy||hubReading||active!=Peripheral.MythCool)return;
                CancelCoolerRestore();
                string path=activePath;driverBusy=true;coolerIdentity=null;hubNotice="";UpdateHubFooter();
                Task.Run(delegate{
                    int code=-1;string error=null;
                    try{code=CoolerDriver.Restore(file);}
                    catch(System.ComponentModel.Win32Exception e){error=e.NativeErrorCode==1223?"已取消驱动恢复。":"无法启动 Windows 驱动安装程序。";}
                    catch(Exception e){error=FriendlyError(e);}
                    PostDevice(delegate{
                        driverBusy=false;
                        if(closing||active!=Peripheral.MythCool||activePath!=path)return;
                        if(error==null&&code==0)ReadCooler();
                        else HubMessage(error??(code==3010?"驱动安装后需要重启 Windows。":"恢复未完成，Windows 返回代码 "+code+"。"),"Orange");
                    });
                });
            });
        }
    }
}
