using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Made68
    {
        static readonly string[] SwitchNames={"","磁白轴","磁玉轴","青蜂轴","禾金轴","万磁王轴","磁玉轴 Pro",
            "磁玉轴 Max","磁玉轴 Gaming","万磁王 Mini","万磁王 RGB","天王轴标准版","天王轴 SE","天王轴电竞版",
            "白蛇万磁王轴","太阿轴","圣心万磁王轴","紫心万磁王轴","反斗万磁王白轴","零 35 轴","蜂蜜轴",
            "八宝轴","花火轴","泰山磁轴","马年限定轴","万磁王 Lite","万磁王 Pro","水母磁轴"};
        internal static string SwitchName(int id)
        {return id>0&&id<SwitchNames.Length?SwitchNames[id]:"轴体 "+id;}
    }

    internal sealed partial class Desk
    {
        TextBlock axisProgress,axisInstruction,axisValue;
        Button startAxis,saveAxis,cancelAxis;
        FrameworkElement axisOptions;
        int axisMode;
        void ClearCalibrationView()
        {
            axisProgress=axisInstruction=axisValue=null;
            startAxis=saveAxis=cancelAxis=null;axisOptions=null;
        }
        FrameworkElement SensorMap()
        {
            var rows=U.V();
            int start=0;
            foreach(int count in new[]{15,15,14,14,10})
            {
                var row=new Grid();
                for(int column=0;column<count;column++)
                {
                    int i=start+column;
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(WidthUnit(i),GridUnitType.Star)});
                    var key=legends[i]=U.Text(Made68.Names[i],12.5,"Ink",true);
                    var value=values[i]=U.Text("—",11,"Dim");
                    key.HorizontalAlignment=value.HorizontalAlignment=HorizontalAlignment.Center;
                    var b=keyFaces[i]=U.Btn(U.V(key,value),delegate{});
                    b.Focusable=false;b.IsTabStop=false;b.Padding=new Thickness(1);b.Height=42;b.Margin=new Thickness(2.4);
                    b.ToolTip=Made68.KeyName(i)+"  ·  "+Made68.SwitchName(edit.SwitchTypes[i])+"\n总行程 "+Millimetres(edit["max"+i]);
                    AutomationProperties.SetName(b,Made68.KeyName(i)+" 传感器");
                    Put(row,b,0,column);
                }
                rows.Children.Add(row);start+=count;
            }
            return U.Box(rows,"Inset",15,8,8);
        }
        void AxisPage(StackPanel body)
        {
            string[] types=edit.SwitchTypes.Distinct().Select(Made68.SwitchName).ToArray();
            var heading=Heading(types.Length==1?types[0]:"混合轴体  ·  "+types.Length+" 种",
                "按下实体键查看传感器数据。毫米数按轴体行程估算。");
            var mode=U.Segments(new[]{"行程 mm","传感器 ADC","轴体编号"},axisMode,delegate(int n){axisMode=n;ShowAxisStatus();});
            mode.Width=284;
            body.Children.Add(U.Row(heading,mode));
            body.Children.Add(U.Above(SensorMap(),12));
            axisProgress=U.Text("手动校准",16,"Ink",true);
            axisValue=U.Text("",13,"Blue",true);
            axisInstruction=U.Paragraph("",13);
            startAxis=U.Btn("开始手动校准",StartAxis,"Primary","White");
            cancelAxis=U.Btn("取消校准",delegate{EndTravel(false);});
            saveAxis=U.Btn("保存校准数据",delegate{
                if(feed==null||feed.Stop||!feed.CanSave)return;
                feed.Save=true;ShowAxisStatus();
            },"Primary","White");
            foreach(var b in new[]{startAxis,cancelAxis,saveAxis})b.Focusable=false;
            var actions=U.H(startAxis,U.Right(cancelAxis,8),saveAxis);
            var card=U.V(U.Row(U.H(U.Right(axisProgress,14),axisValue),actions),U.Above(axisInstruction,7));
            body.Children.Add(U.Above(U.Box(card,"Inset",15,18,15),14));
            axisOptions=FlagSetting("自动校准","日常使用时由键盘持续校准。更换轴体或拆装键盘后，可单独手动校准。","autoCal");
            body.Children.Add(U.Above(axisOptions,17));
            ShowAxisStatus();
        }
        void StartAxis()
        {
            if(feed==null||!feed.CalibrationPage||!feed.Ready||feed.Begin||feed.Stop||SavingChanges||!TravelVisible)return;
            feed.Begin=true;UpdateHubFooter();ShowAxisStatus();
        }
        void ShowAxisStatus()
        {
            if(tab!=7||active!=Peripheral.MelGeek||edit==null||axisProgress==null)return;
            bool manual=CalibrationActive,monitor=feed!=null&&!feed.Stop&&feed.Ready&&feed.CalibrationPage;
            bool waiting=manual&&monitor&&!feed.ShowReady;
            int total=0;
            for(int i=0;i<Made68.Count;i++)
            {
                bool good=manual&&monitor&&!waiting&&complete[i];
                if(good)total++;
                bool moving=monitor&&levels[i]>1;
                string note=good?"✓":axisMode==2?"#"+edit.SwitchTypes[i]:
                    !monitor||adc[i]==0?"—":axisMode==1?adc[i].ToString():(Made68.DepthHundredths(levels[i],edit["max"+i])*.01).ToString("0.00");
                string color=good?"Green":moving?"Primary":"Surface";
                var b=keyFaces[i];
                if(values[i].Text==note&&b.Background==U.B(color))continue;
                values[i].Text=note;
                b.Background=U.B(color);b.BorderBrush=U.B(good||moving?color:"Divider");
                legends[i].Foreground=U.B(good||moving?"White":"Ink");
                values[i].Foreground=U.B(good||moving?"White":"Dim");
            }
            axisProgress.Text=manual?(feed.Save?"正在保存校准数据…":!monitor?"正在退出校准…":waiting?"请松开所有按键":"按到底并保持"):"手动校准";
            axisValue.Text=manual?(waiting?Math.Max(1,2-(int)(feed.Calibrating?Clock.Now-feed.Since:0))+" 秒":
                "已通过 "+total+" / 68"):(monitor?"实时读取中":"");
            axisInstruction.Text=manual?
                (waiting?"请勿触碰键盘。倒计时结束后，再逐个按下需要校准的按键。":
                "用正常力度将需要校准的键按到底，等键位变绿再松开。只需校准有需要的按键，完成后点保存。离开窗口将取消未保存的校准。"):
                "先将键盘平放并松开所有按键。点击开始后等 2 秒，再把要校准的按键按到底并保持，直到键位变绿。";
            axisOptions.IsEnabled=!manual;
            startAxis.Visibility=manual?Visibility.Collapsed:Visibility.Visible;
            cancelAxis.Visibility=saveAxis.Visibility=manual?Visibility.Visible:Visibility.Collapsed;
            startAxis.IsEnabled=monitor&&!SavingChanges;
            saveAxis.IsEnabled=manual&&monitor&&!feed.Save&&feed.CanSave;
            cancelAxis.IsEnabled=manual&&monitor&&!feed.Save;
        }
    }
}
