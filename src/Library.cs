using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        bool startOriginal=true;
        void SimplePage(StackPanel body)
        {
            var head=U.Segments(new[]{"默认参数","保留微调"},startOriginal?0:1,delegate(int i){startOriginal=i==0;Sync();});
            head.Width=193;head.HorizontalAlignment=HorizontalAlignment.Left;
            head.ToolTip="默认参数会重设所选效果的细节。保留微调会沿用当前的频率、时间、开关差值和压缩比。";
            var reset=U.Btn("恢复默认值",delegate{simple=(int[])Quick.StartingPositions.Clone();Sync();},"Clear","Blue","恢复三个滑杆的默认值");
            body.Children.Add(U.Row(head,reset));
            var labels=new[]{"厚度","亮度","力度"};
            var tips=new[]{"增加低频，让声音更饱满。","突出高频，让吐字更清晰。","减轻停顿时的背景声，让音量更平稳。"};
            for(int j=0;j<3;j++)
            {
                int i=j;
                body.Children.Add(U.Rule(19));
                var def=new Definition(9,i,1,labels[i],"",0,100,1,tips[i]);
                var k=new Knob(def,delegate{return simple[i];},delegate(double v){int n=(int)Math.Round(v);if(n!=simple[i]){simple[i]=n;Sync();}},
                    delegate{return simple[i]!=Quick.StartingPositions[i];},delegate{},"Blue",true,Quick.StartingPositions[i]);
                knobs.Add(k);
                var btn=U.Btn("预览",delegate{SimplePreview(i);},"Control","Ink","只看"+labels[i]+"的改动");
                btn.VerticalAlignment=VerticalAlignment.Center;
                body.Children.Add(U.Row(U.Right(k,21),btn));
                var line=U.Text(tips[i],13,"Dim");
                if(i==2)updates.Add(delegate{line.Text=gateOnly?"减轻停顿时的背景声。":tips[2];});
                body.Children.Add(U.Space(line,108,3,0,0));
            }
            var mode=U.Switch("联动压缩器",!gateOnly,delegate(bool yes){gateOnly=!yes;Sync();});
            body.Children.Add(U.Space(U.H(U.Right(U.Text("联动压缩器",13,"Muted"),11),mode),108,14,0,0));
            body.Children.Add(U.Rule(19));
            var all=U.Btn("预览全部",delegate{SimplePreview(-1);},"Primary","White");
            var details=U.Btn("查看参数…",PunchGuide,"Clear","Blue");
            body.Children.Add(U.Row(U.H(details),all));
        }
        void PunchGuide()
        {
            var panel=new StackPanel();
            var fields=new[]{"开门阈值","关门衰减量","压缩阈值","补偿增益"};
            int position=simple[2];
            var cols=new[]{0,position,100};
            var dynamicColumn=new TextBlock[4];
            var head=U.Text("",13,"Blue",true);
            head.TextAlignment=TextAlignment.Right;
            var label=U.Text("",13,"Muted");
            var after=U.Paragraph("",13,"Muted");
            Action update=delegate{
                double p=position/100.0;
                head.Text=position.ToString();
                label.Text="力度  "+position;
                for(int i=0;i<(gateOnly?2:4);i++)dynamicColumn[i].Text=Quick.Goal(i,position);
                double gate=(13-3)*p;
                double outSignal=-13-5*p;
                after.Text=gateOnly?"关闭联动后，力度只改变噪声门。":String.Format("压缩比为 2∶1 时，持续的 −12 dBFS 声音处理后约为 {0:0.##} dBFS。关门后，轻微的背景声约降低 {1:0.##} dB。",outSignal,gate);
            };
            var slider=new Rail{Value=position/100.0,ReferencePosition=.70};
            AutomationProperties.SetName(slider,"力度预览");
            slider.ValueChanged+=delegate{position=(int)Math.Round(slider.Value*100);update();};
            slider.Nudge=delegate(int n){slider.Value=Math.Max(0,Math.Min(100,position+n))/100.0;};
            var values=Quick.Explanations(simple);
            panel.Children.Add(U.Text(values[0]+"      ·      "+values[1],13,"Muted"));
            panel.Children.Add(U.Rule(12));
            panel.Children.Add(U.Row(label,U.Text("单位 dB",12.5,"Dim")));
            panel.Children.Add(U.Above(slider,3));
            Func<string,TextBlock> right=delegate(string s){var t=U.Text(s,13,"Muted");t.TextAlignment=TextAlignment.Right;return t;};
            panel.Children.Add(U.Above(U.Cols(10,U.Text("联动项",13,"Dim"),right("0"),head,right("100")),11));
            for(int i=0;i<(gateOnly?2:fields.Length);i++)
            {
                panel.Children.Add(U.Rule(7));
                dynamicColumn[i]=right("");dynamicColumn[i].Foreground=U.B("Blue");dynamicColumn[i].FontWeight=FontWeights.SemiBold;
                panel.Children.Add(U.Cols(10,U.Text(fields[i],13),right(Quick.Goal(i,cols[0])),dynamicColumn[i],right(Quick.Goal(i,cols[2]))));
            }
            panel.Children.Add(U.Above(after,15));
            panel.Children.Add(U.Above(U.Text("默认参数",14,"Ink",true),18));
            panel.Children.Add(U.Above(U.Paragraph("噪声门    启动 30 ms，保持 50 ms，释放 200 ms，差值 2.4 dB。\n压缩器    压缩比 2∶1，启动 0.7 ms，释放 21 ms。\n音色        低频增强 90 Hz，高频激励 3500 Hz。",13,"Muted"),7));
            update();ShowSheet("参数详情",panel,536);
        }
        void SimplePreview(int n)
        {
            var candidate=draft.Copy();
            for(int i=0;i<3;i++)if(n==i||n<0)Quick.Apply(candidate.Dsp,i,simple[i],gateOnly,startOriginal);
            PreviewSheet(n<0?"预览全部":new[]{"厚度","亮度","力度"}[n],candidate,false);
        }
        void PreviewSheet(string name,Setup candidate,bool custom,bool restore=false)
        {
            var s=candidate.Copy();
            if(custom&&!restore)s.Gain=draft.Gain;
            var host=new Border();
            var btn=U.ActionBtn("check","载入面板",delegate{Dismiss();Preview(s,name,true);},true);
            Action refreshDiff=delegate{
                host.Child=Differences(original,s);
                btn.IsEnabled=s.Changes(draft)>0;
                btn.ToolTip=btn.IsEnabled?"回到实时调音页面，确认后再应用":"与面板中的设置一致";
            };
            var box=U.V(U.Paragraph("载入后可以继续微调。点“应用”才会写入麦克风。以下是与设备当前设置的差异。",13,"Muted"));
            if(custom&&Math.Abs(candidate.Gain-draft.Gain)>.01)
            {
                var toggle=U.Switch("同时载入预设增益",restore,delegate(bool yes){
                    s.Gain=yes?candidate.Gain:draft.Gain;refreshDiff();});
                box.Children.Add(U.Above(U.Row(U.Text("同时载入增益 "+candidate.Gain+" dB",13.5,"Ink",true),toggle),10));
            }
            refreshDiff();box.Children.Add(U.Rule(12));
            var diffScroll=new ScrollViewer{Content=host,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(170,Math.Min(340,(ActualHeight>0?ActualHeight:Height)-430))};
            box.Children.Add(diffScroll);box.Children.Add(U.Rule(12));
            box.Children.Add(DialogActions(btn,"返回"));
            ShowSheet(name,box,530);
        }
        void SaveCurrent()
        {
            if(info==null)return;
            var input=new TextBox{FontSize=15,FontFamily=U.Typeface,Height=38,MaxLength=45,Foreground=U.B("Ink"),
                CaretBrush=U.B("Blue"),Background=U.B("Inset"),BorderBrush=U.B("Rule"),Padding=new Thickness(9,4,9,4),
                VerticalContentAlignment=VerticalAlignment.Center,Text="我的调音 "+DateTime.Now.ToString("MMdd-HHmm")};
            AutomationProperties.SetName(input,"预设名称");
            var problem=U.Text("",12,"Red");
            Action confirm=delegate{
                try
                {
                    string path=Profiles.NewPath(input.Text);
                    Profiles.Save(path,draft);
                    Dismiss();if(page==Page.Presets)Rebuild(false);
                    Tell("已保存到我的预设","Green");
                }
                catch(Exception ex){problem.Text=ex.Message;problem.ToolTip=ex.Message;}
            };
            input.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;confirm();}};
            var export=U.Btn("另存为文件…",delegate{ExportProfile(draft,"我的调音");},"Clear","Blue");
            var ok=U.Btn("保存",confirm,"Primary","White");
            var text=U.Paragraph("保存全部机内处理和输入增益。可以按坐姿命名，例如“坐直”或“靠椅背”。静音状态不会保存。"+(Dirty?" 本次包含尚未应用的修改。":""));
            var box=U.V(text,U.Above(input,13),U.Above(problem,5),U.Above(U.Row(export,DialogActions(ok)),12));
            ShowSheet("保存为预设",box,452);
            Dispatcher.BeginInvoke(new Action(delegate{if(input.IsVisible){input.Focus();input.SelectAll();}}));
        }
        void ExportProfile(Setup setup,string name)
        {
            var dialog=new SaveFileDialog{Title="导出 NT1 预设",Filter="PolarDeck 预设 (*.nt1)|*.nt1",AddExtension=true,DefaultExt=".nt1",
                OverwritePrompt=true,FileName=name+".nt1"};
            if(dialog.ShowDialog(this)!=true)return;
            try {Profiles.Save(dialog.FileName,setup);Dismiss();Tell("预设已导出","Green");}
            catch(Exception ex){Dismiss();Tell(ex.Message,"Red");}
        }
        void ImportProfile()
        {
            var dialog=new OpenFileDialog{Title="选择 NT1 预设",Filter="PolarDeck 预设 (*.nt1)|*.nt1",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true)return;
            try
            {
                var s=Profiles.Load(dialog.FileName);
                string name=Path.GetFileNameWithoutExtension(dialog.FileName);
                if(name.Length>39)name=name.Substring(0,39);
                string proposed=name;
                for(int n=2;File.Exists(Path.Combine(Profiles.Presets,proposed+".nt1"));n++)proposed=name+" "+n;
                Profiles.Save(Profiles.NewPath(proposed),s);Rebuild(false);
                Tell("已导入“"+proposed+"”，未改变设备","Green");
            }
            catch(Exception ex){Tell("导入失败，"+ex.Message,"Red");}
        }
        void ProfileAction(string path,bool export,bool restore=false)
        {
            try
            {
                var setup=Profiles.Load(path);
                string name=Path.GetFileNameWithoutExtension(path);
                if(export)ExportProfile(setup,name);
                else PreviewSheet(name,setup,true,restore);
            }
            catch(Exception ex){Tell(ex.Message,"Red");}
        }
        void ArchivePreset(string path)
        {
            Confirm("移出预设库？","“"+Path.GetFileNameWithoutExtension(path)+"”会移到本机归档文件夹，可通过导入再次使用。","移出",delegate{
                try
                {
                    string archive=Path.Combine(Profiles.Home,"Archive");
                    Directory.CreateDirectory(archive);
                    var dest=Path.Combine(archive,DateTime.Now.ToString("yyyyMMdd-HHmmss-")+Path.GetFileName(path));
                    File.Move(path,dest);Rebuild(false);Tell("已移至本机归档","Green");
                }
                catch(Exception ex){Tell(ex.Message,"Red");}
            });
        }
        FrameworkElement StoredRow(string path,bool backup)
        {
            string name=Path.GetFileNameWithoutExtension(path);
            var label=U.Text(name,14,"Ink",true);label.ToolTip=path;
            var btn=U.Btn(backup?"恢复预览":"预览",delegate{ProfileAction(path,false,backup);},"BlueWash","Blue");
            btn.IsEnabled=info!=null;
            var actions=U.H(backup?null:U.IconBtn("trash","移出预设库",delegate{ArchivePreset(path);}),
                U.Right(U.IconBtn("export","导出文件",delegate{ProfileAction(path,true);}),8),btn);
            return U.Row(U.V(label,U.Above(U.Text(File.GetLastWriteTime(path).ToString("yyyy-MM-dd   HH:mm"),12,"Dim"),3)),actions);
        }
        void PresetsPage(StackPanel body)
        {
            body.Children.Add(U.Text("推荐",15,"Ink",true));
            for(int i=0;i<PresetFactory.Names.Length;i++)
            {
                int index=i;
                var preview=U.Btn("预览",delegate{PreviewSheet(PresetFactory.Names[index],PresetFactory.Make(index,draft),false);},"Control","Ink");
                preview.IsEnabled=info!=null;
                AutomationProperties.SetName(preview,"预览"+PresetFactory.Names[i]);
                var title=U.Text(PresetFactory.Names[i],14,"Ink",true);
                var desc=U.Text(PresetFactory.Captions[i],12.5,"Dim");
                var actions=U.H();
                if(i==0)
                {
                    var game=U.Btn("测量门限…",StartGameCalibration,"Clear","Blue");
                    game.IsEnabled=CanChange&&info.Compatible&&!info.Muted;
                    actions.Children.Add(U.Right(game,10));
                }
                actions.Children.Add(preview);
                body.Children.Add(U.Above(U.Row(U.V(title,U.Above(desc,3)),actions),i==0?15:12));
                body.Children.Add(U.Space(U.Rule(0),0,11,0,0));
            }
            var files=U.V(U.Row(U.Text("我的预设",16,"Ink",true),U.H(
                U.Right(U.IconBtn("folder","打开本机预设目录",delegate{OpenLocal(Profiles.Presets);}),8),U.ActionBtn("load","导入",ImportProfile))));
            try
            {
                string[] items=Profiles.Files(Profiles.Presets);
                if(items.Length==0)files.Children.Add(U.Above(U.Paragraph("可以按坐姿保存不同预设。载入时可选择要不要同时恢复增益。",13,"Dim"),12));
                foreach(string p in items){files.Children.Add(U.Rule(11));files.Children.Add(StoredRow(p,false));}
                body.Children.Add(U.Above(U.Card(files),16));
                var recovery=U.V(U.Label("clock","恢复备份","Orange","OrangeWash"));
                string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"本机初始设置.nt1");
                var paths=Profiles.Files(Profiles.Recovery).ToList();
                if(File.Exists(local))paths.Add(local);
                if(paths.Count==0)recovery.Children.Add(U.Above(U.Paragraph("第一次写入前和最近一次写入前，软件均会自动保留原设置。",13,"Dim"),11));
                foreach(string p in paths){recovery.Children.Add(U.Rule(10));recovery.Children.Add(StoredRow(p,true));}
                body.Children.Add(U.Above(U.Card(recovery),16));
            }
            catch(Exception ex){body.Children.Add(U.Above(U.Paragraph("预设目录暂不可用，"+ex.Message,13,"Red"),14));}
        }
        void OpenFolder(){OpenLocal(Profiles.Home);}
        void OpenLocal(string folder)
        {
            try{Directory.CreateDirectory(folder);Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});}
            catch(Exception ex){Tell(ex.Message,"Red");}
        }
    }
}
