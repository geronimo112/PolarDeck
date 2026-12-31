using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    internal sealed partial class Made68
    {
        internal static DeviceSettings ChangeSwitchOnDevice(DeviceSettings source,int[] positions,int type)
        {
            using(var device=new Made68(new DeviceWire(Peripheral.MelGeek,false,source.Path)))
                return device.ChangeSwitch(source,positions,type);
        }
        void SendTypes(DeviceSettings guard,int[] positions,int[] types)
        {
            Require(guard["report"]==0&&ReportMode()==0&&CalibrationState()!=1,"请先退出校准或行程监测。");
            for(int offset=0;offset<positions.Length;offset+=13)
            {
                Require(Slot()==guard.Slot&&Get(2,0x81,1)[0]==guard["layer"],"当前配置已切换。");
                int n=Math.Min(13,positions.Length-offset);
                var data=new byte[n*2+1];data[0]=(byte)n;
                for(int i=0;i<n;i++)
                {
                    int key=positions[offset+i];
                    data[1+2*i]=(byte)key;data[2+2*i]=(byte)types[key];
                }
                Set(10,0xa2,data);
            }
        }
        // A switch change may alter the maximum stroke and the firmware's
        // trigger defaults. Read them back, never push the old limits onto a new part.
        internal DeviceSettings ChangeSwitch(DeviceSettings source,int[] positions,int type)
        {
            Backup=null;
            Expect(source);
            Require(source.Kind==Peripheral.MelGeek,"键盘已变化，请重新读取。");
            Require(positions!=null&&positions.Length>0&&positions.All(i=>i>=0&&i<Count),"请先选择需要换轴的按键。");
            var before=Read();
            Require(before.Same(source),"键盘配置已在别处更改，请重新读取。");
            Require(before.SupportedSwitches.Contains(type),"此键盘不支持选择的轴体。");
            int[] keys=positions.Distinct().Where(i=>before.SwitchTypes[i]!=type).OrderBy(i=>i).ToArray();
            if(keys.Length==0)return before;
            Require(keys.All(i=>before.SupportedSwitches.Contains(before.SwitchTypes[i])),"部分原轴体不在支持列表中，无法安全更换。");
            var target=(int[])before.SwitchTypes.Clone();
            foreach(int key in keys)target[key]=type;
            Backup=DeviceFiles.Save(before);
            try
            {
                SendTypes(before,keys,target);
                var actual=Read();
                Require(actual.Slot==before.Slot&&actual["layer"]==before["layer"]&&actual.SwitchTypes.SequenceEqual(target),"轴体型号读回不一致。");
                return actual;
            }
            catch(Exception original)
            {
                try
                {
                    var actual=Read();
                    Require(actual.Slot==before.Slot&&actual["layer"]==before["layer"],"配置已切换。");
                    var undo=keys.Where(i=>actual.SwitchTypes[i]==type).ToArray();
                    if(undo.Length>0)SendTypes(actual,undo,before.SwitchTypes);
                    Require(Read().Same(before),"轴体或行程值发生改变。");
                }
                catch(Exception rollback)
                {
                    throw new IOException("未能确认完整恢复。"+rollback.Message+" 请核对实际轴体并重新校准。更换前的备份已保存在本机。",original);
                }
                throw new IOException(original.Message+" 已恢复并核对更换前的设置。",original);
            }
        }
    }

    internal sealed partial class Desk
    {
        void SwitchOptions(StackPanel controls)
        {
            var source=current;
            int[] keys=selectedKeys.ToArray();
            var models=keys.Select(i=>source.SwitchTypes[i]).GroupBy(n=>n).ToArray();
            string caption=models.Length==1?Made68.SwitchName(models[0].Key):"已选 "+models.Length+" 种轴体";
            var details=U.Text(caption+"    ·    "+source.SupportedSwitches.Length+" 种可选",14,"Ink",true);
            details.ToolTip=String.Join("\n",models.Select(g=>Made68.SwitchName(g.Key)+" × "+g.Count()));
            var calibrate=Compact("前往按键校准",delegate{if(CanSelectBoard){tab=7;DrawHub();}});
            controls.Children.Add(U.Row(details,calibrate));
            controls.Children.Add(U.Above(U.Paragraph("按实际安装的轴体选择型号。更换后请重新校准选中的按键。",12.5,"Dim"),4));
            var choices=new UniformGrid{Columns=5,Margin=new Thickness(-3,7,-3,0)};
            foreach(int id in source.SupportedSwitches)
            {
                int type=id;
                string name=Made68.SwitchName(type);
                int[] changes=keys.Where(i=>source.SwitchTypes[i]!=type).ToArray();
                bool chosen=changes.Length==0;
                var number=U.Text(type.ToString("00"),11.5,chosen?"White":"Dim");
                var text=U.Text(name,12.5,chosen?"White":"Ink",chosen);
                var b=U.Btn(U.H(U.Right(number,7),text),delegate{
                    if(chosen||!CanSelectBoard||current!=source)return;
                    string which=changes.Length<=4?String.Join("、",changes.Select(Made68.KeyName)):changes.Length+" 个按键";
                    Confirm("将"+(changes.Length<=4?" "+which+" ":which)+"设为"+name+"？",
                        "请确认已安装对应型号，然后松开键盘，使用鼠标确认。保存后请前往「按键校准」，重新校准更换的按键。","确认更换",delegate{
                            if(CanSelectBoard&&current==source&&HubLive)CommitProduct(null,BoardGroups.None,changes,type);
                        });
                },chosen?"Primary":"Control",chosen?"White":"Ink");
                b.Padding=new Thickness(2);b.Height=34;b.Margin=new Thickness(3);
                AutomationProperties.SetName(b,"轴体 "+type+" "+name+(chosen?" 已选":""));
                choices.Children.Add(b);
            }
            controls.Children.Add(choices);
        }
    }
}
