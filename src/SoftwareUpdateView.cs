using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CheckSoftwareUpdate()
        {
            if(ReleaseInfo.LocalTest)
            {
                ShowSheet("本地测试版",U.V(U.Paragraph("基于 "+ReleaseInfo.Version+"，独立保存测试设置。本版不检查、下载或安装软件更新。"),
                    U.Above(U.Paragraph("测试完毕按 Ctrl+Q 完全退出，即可重新使用原版。开启过本版开机自启时，请先在应用设置中关闭。",13,"Dim"),10)),436);
                return;
            }
            ShowSoftwareUpdate(SoftwareRelease.Check);
        }
        void ShowSoftwareUpdate(Func<CancellationToken,SoftwareRelease> lookup)
        {
            var icon=new Image{Source=Icon,Width=44,Height=44};
            var name=U.V(U.Text("PolarDeck",19,"Ink",true),U.Above(U.Text("v"+ReleaseInfo.Version+"    ·    "+
                ReleaseInfo.Edition+" x64",13,"Muted"),3));
            var channel=U.Box(U.Text(SoftwareRelease.Current.Preview?"公开测试通道":"正式通道",12,"Blue",true),"BlueWash",8,11,6);
            channel.VerticalAlignment=VerticalAlignment.Center;
            var result=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var actions=U.H();
            var error=U.Paragraph("",12,"Orange");error.Visibility=Visibility.Collapsed;
            Action<string> open=delegate(string address){
                try{Process.Start(new ProcessStartInfo(address){UseShellExecute=true});}
                catch(Exception)
                {
                    error.Text="无法打开浏览器。请访问 "+SoftwareRelease.Releases;
                    error.Visibility=Visibility.Visible;
                }
            };
            var project=U.Btn("GitHub 项目",delegate{open(SoftwareRelease.Project);},"Clear","Blue",SoftwareRelease.Project);
            project.HorizontalAlignment=HorizontalAlignment.Left;
            project.Padding=new Thickness(4,2,4,2);
            var mode=U.Segments(updateModes,prefs.UpdateMode,SetUpdateMode);
            AutomationProperties.SetName(mode,"软件更新方式");
            var tip=U.Paragraph("",12.5,"Muted");
            var content=U.V(U.Row(U.H(U.Right(icon,13),name),channel),U.Above(result,17),
                U.Above(error,6),U.Above(U.Row(project,actions),10),U.Rule(15),mode,U.Above(tip,9));
            ShowSheet("软件更新",content,516,CloseSoftwareSheet);

            Action<string,string,string,string> message=delegate(string glyph,string tone,string title,string caption){
                var label=U.Text(title,15,"Ink",true);
                var block=U.V(label,U.Above(U.Paragraph(caption,13,"Muted"),5));
                result.Content=U.Box(U.Row(block,U.Space(U.Icon(glyph,tone,22),12,0,1,0)),"Inset",13,16,15);
                AutomationProperties.SetName(result,title);
            };
            Action<string,Action,bool> action=delegate(string title,Action click,bool primary){
                var b=U.Btn(title,click,primary?"Primary":"Control",primary?"White":"Ink");
                if(actions.Children.Count>0)b.Margin=new Thickness(9,0,0,0);
                actions.Children.Add(b);
            };
            Action check=delegate{StartSoftwareCheck(lookup);};
            repaintSoftware=delegate{
                softwareProgress=null;error.Visibility=Visibility.Collapsed;
                actions.Children.Clear();
                tip.Text=prefs.UpdateMode==0?"仅在打开此窗口时检查。安装前会验证发布签名和文件哈希。":
                    prefs.UpdateMode==1?"每天在后台检查一次。发现新版时在首页提醒，由你决定何时更新。":
                    "每天检查并下载新版，完全退出时安装。关闭到托盘不会触发安装。";
                mode.IsEnabled=!interactiveDownload;
                var latest=softwareLatest;
                if(downloadingSoftware)
                {
                    var status=U.Text("",15,"Ink",true);
                    var track=U.Box(null,"Control",3,0,0);track.Height=6;
                    var fill=U.Box(null,"Blue",3,0,0);fill.Height=6;fill.HorizontalAlignment=HorizontalAlignment.Left;
                    var bar=new Grid();bar.Children.Add(track);bar.Children.Add(fill);
                    softwareProgress=delegate(int n){
                        status.Text=n<0?"正在验证发布签名…":n==100?"正在核对文件…":"正在下载更新    "+n+"%";
                        fill.Width=bar.ActualWidth*Math.Max(0,n)/100.0;
                        AutomationProperties.SetName(result,status.Text);
                    };
                    bar.SizeChanged+=delegate{fill.Width=bar.ActualWidth*Math.Max(0,downloadPercent)/100.0;};
                    softwareProgress(downloadPercent);
                    result.Content=U.Box(U.V(status,U.Above(bar,11),U.Above(U.Paragraph(interactiveDownload?
                        "验证通过后会自动安装并重启。关闭此窗口可取消。":"下载完成后，完全退出软件时自动安装。",12.5,"Muted"),9)),"Inset",13,16,14);
                    action("取消下载",delegate{CancelSoftwareCheck();PaintSoftware();},false);
                    return;
                }
                if(softwareStop!=null)
                {
                    message("refresh","Blue","正在检查新版本…","正在读取 GitHub 发布信息，不会上传设备信息或本机设置。");
                    action("取消",Dismiss,false);return;
                }
                if(latest==null)
                {
                    message("info","Orange","暂时无法检查更新","未能读取 GitHub 发布信息。请稍后重试，或在浏览器中查看发行版。");
                    action("查看发行版",delegate{open(SoftwareRelease.Releases);},false);
                    action("重新检查",check,true);
                }
                else if(NewVersion)
                {
                    bool ready=preparedUpdate!=null;
                    string note=!latest.Installable?"此版本暂缺匹配的更新包或发布签名，请稍后再试。":
                        ready?(prefs.UpdateMode==2?"更新已验证，完全退出时会自动安装。也可以立即安装并重启。":"更新已验证，现在可以安装并重启。"):
                        ReleaseInfo.Portable?"自动下载、校验并解压到当前目录，保留 Data 文件夹。":"自动下载并校验安装包，在原位置升级，保留个人设置。";
                    message(downloadProblem!=null?"info":ready?"check":"update",downloadProblem!=null?"Orange":ready?"Green":"Blue",
                        (downloadProblem!=null?"更新暂停":ready?"更新已就绪":"发现新版本")+"  v"+latest.Version,downloadProblem??note);
                    action("发布说明",delegate{open(latest.Page);},!latest.Installable);
                    if(latest.Installable)action(ready?"安装并重启":downloadProblem!=null?"重试更新":"更新并重启",delegate{DownloadSoftware(true);},true);
                }
                else
                {
                    bool same=latest.CompareTo(SoftwareRelease.Current)==0;
                    message("check","Green",same?"已是最新版本":"当前版本较新",
                        "GitHub 上的最新版本为 v"+latest.Version+"。"+(same?"无需更新。":"已保留当前版本。"));
                    action("发布说明",delegate{open(latest.Page);},false);
                    action("重新检查",check,false);
                }
            };
            if(preparedUpdate!=null||softwareStop!=null)PaintSoftware();
            else check();
        }
    }
}
