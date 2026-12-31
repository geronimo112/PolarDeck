using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        const string FileFilter="PolarDeck 预设 (*.desk)|*.desk";
        void ExportPreset(string file,string title)
        {
            var source=current;
            try
            {
                bool capture=BoomPage;
                var snapshot=capture?null:DeviceFiles.Read(file,source);
                var mic=capture?BoomFiles.Read(file,boom):null;
                var dialog=new SaveFileDialog{
                    Title="导出外设预设",Filter=FileFilter,AddExtension=true,DefaultExt=".desk",
                    OverwritePrompt=true,FileName=title+".desk"};
                if(dialog.ShowDialog(this)!=true||source!=current||overlay==null)return;
                // Export a canonical snapshot only, never the original file bytes.
                if(capture)BoomFiles.Export(mic,dialog.FileName);
                else DeviceFiles.Export(snapshot,dialog.FileName,true);
                Dismiss();HubMessage("预设已导出，设备设置保持不变。","Green");
            }
            catch(Exception ex){Dismiss();HubMessage("未能导出。"+ex.Message,"Orange");}
        }
        void ImportPreset()
        {
            var source=current;
            try
            {
                var dialog=new OpenFileDialog{Title="导入外设预设",Filter=FileFilter,CheckFileExists=true,Multiselect=false};
                if(dialog.ShowDialog(this)!=true||source!=current||overlay==null)return;
                var file=dialog.FileName;
                var title=Path.GetFileNameWithoutExtension(file);
                if(BoomPage)
                {
                    var before=boom.Copy();var preset=BoomFiles.Read(file,before);
                    string details="BlackShark V2 Pro 2023   ·   耳麦音效\n与当前耳麦设置有 "+BoomFiles.Differences(before,preset)+" 项差异。导入仅保存到本机。";
                    NamePreset("导入耳麦预设",title,details,"导入到本机",delegate(string name){BoomFiles.Import(file,before,preset,name);});
                    return;
                }
                var state=DeviceFiles.Read(file,source);DeviceSession.ValidatePreview(source,state);
                var desc=source.Profile.Title+(source.Kind==Peripheral.Razer?"":"    ·    "+source.SlotName)+
                    "\n与当前配置有 "+source.Differences(state)+" 项差异。导入仅保存到本机。";
                if(state.Programs.Count!=0)desc+="文件包含按键动作，使用前请确认来源。";
                NamePreset("导入预设",title,desc,"导入到本机",delegate(string name){
                    DeviceFiles.Import(file,source,state,name);
                });
            }
            catch(Exception ex)
            {
                ShowSheet("无法导入预设",U.V(U.Paragraph(BoomPage?"请使用从「耳麦音效」导出的预设。":"请使用相同设备型号和配置编号的 PolarDeck 文件。",14),
                    U.Above(U.Paragraph(ex.Message,13,"Orange"),7),
                    U.Above(U.Btn("返回预设与备份",delegate{Dismiss();OpenProductLibrary();}),17)),463);
            }
        }
        void RenamePreset(string file,string title)
        {
            bool capture=BoomPage;
            NamePreset("重命名预设",title,capture?"只修改本机预设的名称。":"只修改本机预设的名称，板载配置名保持不变。","重命名",
                delegate(string name){DeviceFiles.RenameSaved(file,name,current,capture);});
        }
        void NamePreset(string heading,string title,string hint,string button,Action<string> accept)
        {
            var source=current;
            var name=new TextBox{Text=title.Substring(0,Math.Min(32,title.Length)),FontSize=14,Height=38,
                MaxLength=32,Foreground=U.B("Ink"),CaretBrush=U.B("Blue"),Background=U.B("Inset"),
                BorderBrush=U.B("Rule"),VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(10,4,10,4)};
            var error=U.Paragraph("",12.5,"Red");AutomationProperties.SetName(name,"本机预设名称");
            Action confirm=delegate{
                if(source!=current||current==null||SavingChanges||hubReading||BlockControls){Dismiss();return;}
                try
                {
                    var label=name.Text.Trim();
                    if(label.Length<1||label.Length>32||label.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                        throw new IOException("请使用 1 到 32 个有效字符。");
                    accept(label);Dismiss();OpenProductLibrary();
                }
                catch(Exception ex){error.Text=ex.Message;}
            };
            name.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;confirm();}};
            var back=U.Btn("返回",delegate{Dismiss();OpenProductLibrary();});
            var bottom=U.H(U.Right(back,9),U.Btn(button,confirm,"Primary","White"));
            bottom.HorizontalAlignment=HorizontalAlignment.Right;
            ShowSheet(heading,U.V(U.Paragraph(hint),U.Above(name,12),U.Above(error,5),U.Above(bottom,10)),472);
            name.Focus();name.SelectAll();
        }
    }
    internal static partial class DeviceFiles
    {
        internal static void RenameSaved(string file,string name,DeviceSettings state,bool capture=false)
        {
            string folder=capture?BoomFiles.Folder(true):Folder(state,true);
            if(!String.Equals(Path.GetDirectoryName(file),folder,StringComparison.OrdinalIgnoreCase)||
                !String.Equals(Path.GetExtension(file),".desk",StringComparison.OrdinalIgnoreCase))
                throw new IOException("只能重命名当前设备的本机预设。");
            if(String.IsNullOrWhiteSpace(name)||name.Length>32||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new IOException("预设名称请使用 1 到 32 个有效字符。");
            string stem=Path.GetFileNameWithoutExtension(file);
            int sep=stem.IndexOf(' ');if(sep<=0)throw new IOException("预设文件名不完整。");
            var path=Path.Combine(folder,stem.Substring(0,sep+1)+name.Trim()+".desk");
            if(!String.Equals(file,path,StringComparison.Ordinal))File.Move(file,path);
        }
    }
}
