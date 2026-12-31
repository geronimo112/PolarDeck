using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace NT1Desk
{
    internal abstract partial class DeviceSession
    {
        protected virtual int CheckedSlot(){throw new NotSupportedException();}
        protected virtual void ChooseSlot(int index){throw new NotSupportedException();}
        internal static DeviceSettings SwitchDevice(DeviceSettings baseline,int slot)
        {using(var session=Open(baseline.Kind,baseline.Path))return session.SwitchSlot(baseline,slot);}
        internal DeviceSettings SwitchSlot(DeviceSettings baseline,int slot)
        {
            Backup=null;
            Require(baseline.Kind==Peripheral.MelGeek||baseline.Kind==Peripheral.Atk,"此设备不支持切换配置。");
            Range(slot,0,3,"板载配置");
            Expect(baseline);
            var live=Read();
            Require(live.Same(baseline),"当前配置已变化，请重新读取。");
            if(slot==live.Slot)return live;
            Backup=DeviceFiles.Save(live);
            Require(CheckedSlot()==live.Slot,"当前配置已变化，请重新读取。");
            try
            {
                ChooseSlot(slot);
                for(int i=0;i<4;i++)
                {
                    int actual=CheckedSlot();
                    if(actual==slot)
                    {
                        var next=Read();
                        Require(next.Slot==slot&&next.Model==live.Model,"读取期间切换了设备配置。");
                        return next;
                    }
                    Require(actual==live.Slot,"设备已在别处切换配置。");
                    Wire.Pause(130);
                }
                throw new IOException("设备没有确认新的配置。");
            }
            catch(Exception error)
            {
                string status;
                try
                {
                    int now=CheckedSlot();
                    if(now==slot)ChooseSlot(live.Slot);
                    Require(CheckedSlot()==live.Slot&&Read().Same(live),"无法确认当前配置。");
                    status="已确认设备使用切换前的配置。";
                }
                catch{status="请重新读取并检查当前配置。切换前的设置已备份。";}
                throw new IOException(error.Message+" "+status,error);
            }
        }
    }

    // Keep four names visible even when compact or using a longer custom label.
    internal sealed class DeviceHeadline : Panel
    {
        bool twoLines;
        protected override Size MeasureOverride(Size available)
        {
            foreach(UIElement element in Children)element.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            var a=Children[0].DesiredSize;var b=Children[1].DesiredSize;
            var c=Children.Count==3?Children[2].DesiredSize:new Size();
            double wanted=a.Width+b.Width+c.Width+30;
            twoLines=Children.Count==3&&available.Width<wanted;
            if(twoLines)Children[2].Measure(new Size(Math.Max(0,available.Width-10),Double.PositiveInfinity));
            double height=Math.Max(a.Height,b.Height);
            return new Size(Double.IsInfinity(available.Width)?wanted:available.Width,twoLines?height+c.Height+10:Math.Max(height,c.Height));
        }
        protected override Size ArrangeOverride(Size size)
        {
            var a=Children[0].DesiredSize;var b=Children[1].DesiredSize;
            double h=twoLines?Math.Max(a.Height,b.Height):size.Height;
            Children[0].Arrange(new Rect(0,0,a.Width,h));
            Children[1].Arrange(new Rect(size.Width-b.Width,0,b.Width,h));
            if(Children.Count==3)
                Children[2].Arrange(twoLines?new Rect(10,h+10,Math.Max(0,size.Width-10),Children[2].DesiredSize.Height):
                    new Rect(a.Width+18,0,Math.Max(0,size.Width-a.Width-b.Width-30),h));
            return size;
        }
    }

    internal sealed partial class Desk
    {
        static string SlotTitle(DeviceSettings settings,int n)
        {
            return BoardNames.Title(settings,n);
        }
        bool CanSelectBoard
        {
            get{return current!=null&&(active==Peripheral.Atk||active==Peripheral.MelGeek)&&!hubReading&&!SavingChanges&&
                !BlockControls&&!CalibrationActive&&!mouseSleeping&&overlay==null;}
        }
        FrameworkElement ProfileButtons()
        {
            var bank=current;
            var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=4,Rows=1};
            for(int i=0;i<4;i++)
            {
                int n=i;
                string label=SlotTitle(bank,n);
                bool selected=n==bank.Slot;
                var title=U.Text(label,12.5,selected?"White":"Muted",selected);
                title.TextAlignment=TextAlignment.Center;
                string tip=(selected?"正在使用":"切换到")+"「"+label+"」";
                if(bank.SlotNames!=null&&label!=bank.SlotNames[n])tip+="   ·   "+bank.SlotNames[n];
                var b=U.Btn(title,delegate{
                    if(CanSelectBoard&&current.Model==bank.Model&&HubLive&&n!=current.Slot)CommitProduct(n);
                },selected?"Primary":"Clear",selected?"White":"Muted",tip+"\n右键重命名");
                b.Height=28;b.MinHeight=28;b.Padding=new Thickness(2,1,2,1);
                b.Margin=new Thickness(1,0,1,0);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                b.PreviewMouseRightButtonUp+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
                    e.Handled=true;RenameDialog(n);
                };
                AutomationProperties.SetName(b,"板载 "+(n+1)+"  "+label);
                AutomationProperties.SetItemStatus(b,selected?"当前配置":"");
                buttons.Children.Add(b);
            }
            var pencil=U.IconBtn("pencil","重命名当前配置",delegate{RenameDialog(current.Slot);},"Clear","Muted",15);
            var row=U.Row(U.Right(U.Box(buttons,"Control",10,2,3),6),pencil);
            row.MaxWidth=820;row.VerticalAlignment=VerticalAlignment.Center;
            return row;
        }
        void RenameDialog(int n)
        {
            if(!CanSelectBoard||n<0||n>=4||current.SlotNames==null)return;
            var source=current;bool keyboard=source.Kind==Peripheral.MelGeek;
            string original=source.SlotNames[n],fallback=keyboard?BoardNames.Default(n):"板载配置 "+(n+1);
            var input=EditorText(original,"配置名称",32,260);
            input.TextAlignment=TextAlignment.Left;input.Padding=new Thickness(9,2,9,2);
            var hint=U.Text("",12,"Muted");
            var count=U.Text("",12,"Dim");
            Action save=delegate{
                string name=input.Text.Trim();
                if(BoardNames.Error(name)!=null||name==original)return;
                Dismiss();
                if(CanSelectBoard&&current==source&&HubLive)CommitProduct(n,rename:name);
            };
            var go=U.Btn("保存名称",save,"Primary","White");
            var reset=U.Btn("默认名称",delegate{input.Text=fallback;input.Focus();input.SelectAll();},"Clear","Blue");
            reset.HorizontalAlignment=HorizontalAlignment.Left;
            Action check=delegate{
                string value=input.Text.Trim(),error=BoardNames.Error(value);
                count.Text=System.Text.Encoding.UTF8.GetByteCount(value)+" / "+BoardNames.Limit+" 字节";
                hint.Text=error??(keyboard?"名称会写入键盘板载存储。":"鼠标只返回编号，名称保存在本机。");
                hint.Foreground=U.B(error==null?"Muted":"Orange");
                go.IsEnabled=error==null&&value!=original;
            };
            input.TextChanged+=delegate{check();};
            input.KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
                if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;save();}
            };
            check();ShowSheet("重命名板载配置 "+(n+1),U.V(U.Row(input,count),U.Above(hint,10),
                U.Above(U.Row(reset,DialogActions(go)),18)),458);
            input.Focus();input.SelectAll();
        }
        void OpenOnboard()
        {
            if(!CanSelectBoard)return;
            var source=current;
            bool keyboard=source.Kind==Peripheral.MelGeek;
            BoardGroups parts=keyboard||source.Profile.DpiLight?BoardGroups.Common:BoardGroups.Performance|BoardGroups.Keys;
            var content=U.V(U.Paragraph("更改已保存到当前板载配置「"+source.SlotName+"」。可重新核对，或把选中的项目复制到另一个配置。",13));
            var check=U.Btn("核对当前配置",delegate{
                Dismiss();if(CanSelectBoard&&current==source&&HubLive)CommitProduct(source.Slot,BoardGroups.All);
            },"BlueWash","Blue");
            var archive=U.Btn("备份全部…",delegate{
                Dismiss();if(CanSelectBoard&&current==source)ArchiveDialog(false);
            },"Control","Ink");
            content.Children.Add(U.Above(U.Row(U.Text(source.SlotName,14,"Ink",true),U.H(U.Right(archive,8),check)),12));
            content.Children.Add(U.Rule(14));
            string[] labels=keyboard?new[]{"磁轴性能","四层改键","灯光与灯箱"}:new[]{"DPI 与性能","按键与快捷键","指示灯"};
            var targets=U.H();
            var flags=U.H();
            bool withRules=false;
            var rules=SettingRow("同时复制超级键和宏","会替换目标中的规则及绑定。关闭后保留目标的这些设置。",
                U.Switch("同时复制超级键和宏",false,delegate(bool on){withRules=on;}));
            for(int i=0;i<3;i++)
            {
                BoardGroups part=(BoardGroups)(1<<i);
                if(part==BoardGroups.Lights&&!keyboard&&!source.Profile.DpiLight)continue;
                var toggle=U.Switch(labels[i],true,delegate(bool on){
                    parts=on?parts|part:parts&~part;
                    if(part==BoardGroups.Keys){rules.IsEnabled=on;rules.Opacity=on?1:.5;}
                    targets.IsEnabled=parts!=BoardGroups.None;
                });
                flags.Children.Add(U.Right(U.H(U.Right(toggle,7),U.Text(labels[i],13,"Ink")),19));
            }
            content.Children.Add(U.Text("另存到其他板载配置",14,"Ink",true));
            content.Children.Add(U.Above(flags,14));
            if(keyboard)content.Children.Add(U.Above(rules,14));
            content.Children.Add(U.Above(U.Paragraph("写入前备份目标配置，完成后切回当前配置。"+(keyboard?"保留系统键及未识别的功能。":"保留宏及其绑定、未识别的按键和接收器设置。"),12.5,"Dim"),12));
            for(int i=0;i<4;i++)
            {
                if(i==source.Slot)continue;
                int n=i;
                string label=SlotTitle(source,n);
                var button=Compact(label,delegate{
                    bool include=keyboard&&withRules&&(parts&BoardGroups.Keys)!=0;
                    BoardGroups chosen=include?parts|BoardGroups.Rules:parts;
                    Confirm("覆盖「"+label+"」中的所选项目？",(include?"目标中的超级键和宏也会被替换。":"")+"会短暂切换设备配置，完成后回到「"+source.SlotName+"」。请在切换期间暂停操作设备。",
                        "确认复制",delegate{if(CanSelectBoard&&current==source&&HubLive)CommitProduct(n,chosen);});
                });
                button.MaxWidth=143;button.ToolTip=label;
                targets.Children.Add(U.Right(button,10));
            }
            content.Children.Add(U.Above(targets,14));
            ShowSheet("保存到板载",content,519);
        }
    }
}
