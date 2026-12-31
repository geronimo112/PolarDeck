using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void ArchiveDialog(bool reset)
        {
            if(!CanSelectBoard||reset&&active!=Peripheral.MelGeek)return;
            var source=current;
            var note=U.Paragraph("将依次切换并读取 4 个板载位置，再返回「"+source.SlotName+"」。期间请勿操作设备或拔线。",14);
            var content=U.V(Heading(source.Profile.Title),U.Above(note,9));
            var input=EditorText("","输入重置以确认",8,140);
            var go=U.Btn(reset?"备份并重置键盘":"备份全部配置",delegate{
                if(reset&&input.Text!="重置")return;
                Dismiss();
                if(current==source&&CanSelectBoard&&HubLive)RunArchive(reset);
            },reset?"Red":"Primary","White");
            content.Children.Add(U.Above(U.Paragraph("各位置可在「预设与备份 → 自动备份」中单独恢复。备份只包含能读取的设置，配置名称另存为文本。",13,"Muted"),11));
            if(reset)
            {
                content.Children.Add(U.Rule(15));
                content.Children.Add(U.Paragraph("恢复出厂设置会清除键盘自定义内容。校准数据、未识别的功能等无法从备份还原。只有四份备份全部校验通过后，才会发送一次重置请求。",13,"Red"));
                go.IsEnabled=false;
                input.TextChanged+=delegate{go.IsEnabled=input.Text=="重置";};
                content.Children.Add(U.Above(U.Row(U.Text("输入「重置」确认清空键盘设置",13,"Ink",true),input),14));
            }
            content.Children.Add(U.Above(DialogActions(go),18));
            ShowSheet(reset?"恢复键盘出厂设置":"备份全部板载配置",content,498);
        }
        void RunArchive(bool reset)
        {
            if(!HubLive||!CanSelectBoard||reset&&active!=Peripheral.MelGeek)return;
            var source=current.Copy();
            EndTravel(false);sendChanges.Stop();
            int task=++job;
            hubWriting=exclusiveSave=true;
            HubMessage("正在核对板载配置…","Blue");
            Task.Run(delegate{
                DeviceSettings restored=null;string problem=null,folder=null;bool sent=false;
                Action<int> progress=i=>PostDevice(delegate{
                    if(task==job&&hubWriting)HubMessage("正在备份位置 "+(i+1)+"「"+BoardNames.Title(source,i)+"」…","Blue");
                });
                try
                {
                    lock(deviceGate)using(var session=DeviceSession.Open(source.Kind,source.Path))
                    {
                        if(reset){((Made68)session).ArchiveAndReset(source,progress);sent=true;}
                        else restored=session.ArchiveAll(source,progress);
                        folder=session.Backup;
                    }
                }
                catch(Exception e){problem=FriendlyError(e);}
                PostDevice(delegate{
                    if(task!=job||closing)return;
                    hubWriting=exclusiveSave=false;
                    if(restored!=null)
                    {
                        current=restored;edit=current.Copy();DrawHub(true);
                        HubMessage("已备份 4 个板载位置，已回到「"+current.SlotName+"」。","Green");
                    }
                    else
                    {
                        // A reset may re-enumerate under a different USB path.
                        // Neither a failed switch nor a sent reset authorizes replay.
                        lastApplied=current=edit=null;
                        readError=sent?"已发送重置请求。等待键盘重新连接，再按 F5 核对。":problem;
                        DrawHub();HubMessage(readError,sent?"Blue":"Orange");
                        pendingScan=true;
                    }
                    if(afterSaving==null&&!inTray&&overlay==null&&folder!=null)
                    {
                        var show=U.Btn("打开备份文件夹",delegate{
                            try{System.Diagnostics.Process.Start(folder);}
                            catch(Exception){Dismiss();HubMessage("请从应用设置打开本机数据文件夹。","Orange");}
                        },"Control","Ink");
                        var done=U.Btn("完成",Dismiss,"Primary","White");
                        string result=sent?readError:"已返回「"+source.SlotName+"」并核对原值。切换到任一位置后，可在「预设与备份 → 自动备份」里查看对应记录。";
                        ShowSheet("已备份 4 个板载位置",U.V(U.Paragraph(result,14),U.Above(U.Row(show,done),17)),462);
                    }
                    ResumeAfterSave();
                });
            });
        }
    }
}
