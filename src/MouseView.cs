using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        bool together=true;
        int chosenStage=-1;
        static readonly int[] DpiStops=Enumerable.Range(1,1000).Select(i=>i*10)
            .Concat(Enumerable.Range(201,400).Select(i=>i*50))
            .Concat(Enumerable.Range(301,120).Select(i=>i*100)).ToArray();
        static string DpiLine(DeviceSettings state,int stage)
        {
            int x=state["x"+stage],y=state["y"+stage];
            return x==y?x+" DPI":x+" × "+y;
        }
        static FrameworkElement MouseColumns(FrameworkElement a,FrameworkElement b,double leftWeight=1)
        {
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(leftWeight,GridUnitType.Star)});
            columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(41)});
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            Put(columns,a,0,0);
            Put(columns,new Border{Width=1,Background=U.B("Divider")},0,1);
            Put(columns,b,0,2);
            return columns;
        }
        FrameworkElement MouseSummary(TextBlock dpi,TextBlock rate)
        {
            var picture=ProductPicture(Peripheral.Atk,76,edit.Profile);picture.Height=76;picture.Width=73;
            var art=new Grid();if(U.Dark)art.Background=PhotoBackdrop();
            art.Children.Add(picture);
            var readings=U.V(dpi,U.Above(rate,4));readings.VerticalAlignment=VerticalAlignment.Center;
            var info=U.V(U.Text("PAW3950 Ultra",12,"Muted",true),U.Above(U.Text("鼠标  "+edit.Firmware,12,"Dim"),3),
                edit.WiredMouse?null:U.Above(U.Text("接收器  "+edit.Hardware,12,"Dim"),3));
            info.VerticalAlignment=VerticalAlignment.Center;
            info.ToolTip="固件版本";
            var dock=new DockPanel();DockPanel.SetDock(art,Dock.Left);
            dock.Children.Add(U.Right(art,10));dock.Children.Add(U.Row(U.Right(readings,5),info));
            return U.Box(dock,"Inset",14,13,7);
        }
        string RateLine(){return edit["rate"]+" Hz   ·   "+(edit.WiredMouse?"USB 有线":"2.4 GHz");}
        void MouseView(StackPanel body)
        {
            if(chosenStage<0||chosenStage>=edit["count"])chosenStage=edit["stage"];
            var dpi=U.Text(DpiLine(edit,edit["stage"]),18,"Ink",true);
            var rate=U.Text(RateLine(),12.5,"Dim");
            var summary=MouseSummary(dpi,rate);
            if(tab==2)
            {
                var keys=U.V(summary);var macros=U.V();
                MouseButtons(keys);MouseMacros(macros);
                body.Children.Add(MouseColumns(keys,macros,.79));return;
            }
            if(tab==3&&edit.Profile.DpiLight){MouseLighting(body,summary);return;}
            var left=U.V();var right=U.V(summary);
            Sensitivity(left,dpi,rate);SensorSettings(right);
            body.Children.Add(MouseColumns(left,right));
            body.Children.Add(U.Rule(15));
            var motion=U.V();var sleep=U.V();AdvancedMouse(motion,sleep);
            body.Children.Add(MouseColumns(motion,sleep));
            body.Children.Add(U.Rule(15));
            if(!edit.WiredMouse&&!edit.Profile.DpiLight)ReceiverLighting(body);
            SystemMouse(body);
        }
        FrameworkElement EnumSetting(string title,string hint,string field,string[] labels,int[] number,double width,bool redraw=false)
        {
            return Choice(title,hint,labels,Array.IndexOf(number,edit[field]),delegate(int i){
                edit[field]=number[i];DeviceEdited();if(redraw)DrawHub(true);
            },width);
        }
        FrameworkElement DpiStages(Action<int> select,TextBlock[] values)
        {
            var row=new UniformGrid{Columns=edit["count"],Rows=1};
            for(int i=0;i<edit["count"];i++)
            {
                int stage=i;bool selected=stage==chosenStage;
                var name=U.Text("档位 "+(i+1),11.5,selected?"Blue":"Dim");
                var detail=values[i]=U.Text(DpiValue(i),13,selected?"Blue":"Ink",true);
                detail.TextAlignment=TextAlignment.Center;
                detail.HorizontalAlignment=HorizontalAlignment.Center;name.HorizontalAlignment=HorizontalAlignment.Center;
                var label=U.H(name);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                if(i==edit["stage"])label.Children.Add(U.Space(U.Dot("Green",5),5,1,0,0));
                var button=U.Btn(U.V(label,U.Above(detail,3)),delegate{select(stage);},selected?"BlueWash":"Inset");
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.BorderBrush=U.B(selected?"Focus":"Clear");
                button.Margin=new Thickness(2);button.Height=Enumerable.Range(0,edit["count"]).Any(n=>edit["x"+n]!=edit["y"+n])||!together?68:54;button.Padding=new Thickness(2);
                AutomationProperties.SetName(button,"DPI 档位 "+(i+1));
                button.ToolTip=edit["stage"]==i?"当前使用的档位":"查看或调整此档位";
                row.Children.Add(button);
            }
            return row;
        }
        string DpiValue(int i)
        {
            return edit["x"+i]==edit["y"+i]?edit["x"+i].ToString():edit["x"+i]+"\n"+edit["y"+i];
        }
        void Sensitivity(StackPanel right,TextBlock activeDpi,TextBlock rate)
        {
            int stage=chosenStage;
            var count=U.Segments(new[]{"1","2","3","4","5","6"},edit["count"]-1,delegate(int i){
                edit["count"]=i+1;chosenStage=Math.Min(chosenStage,i);
                edit["stage"]=Math.Min(edit["stage"],i);DeviceEdited();DrawHub(true);
            });
            count.Width=186;
            right.Children.Add(U.Row(U.Text("DPI 档位",16,"Ink",true),U.H(U.Right(U.Text("档位数",12.5,"Dim"),10),count)));
            var values=new TextBlock[6];
            right.Children.Add(U.Above(DpiStages(delegate(int n){chosenStage=n;DrawHub(true);},values),10));
            var makeCurrent=U.Btn("设为当前档",delegate{edit["stage"]=stage;DeviceEdited();DrawHub(true);},"BlueWash","Blue");
            var link=U.Switch("同步 X、Y 轴",together,delegate(bool on){
                together=on;if(on){edit["y"+stage]=edit["x"+stage];DeviceEdited();}DrawHub(true);
            });
            var linked=U.H(U.Right(U.Text("同步 X / Y",13,"Muted"),8),link);
            FrameworkElement use=edit["stage"]==stage?(FrameworkElement)U.H(U.Right(U.Dot("Green",6),8),U.Text("当前使用",13,"Green")):makeCurrent;
            right.Children.Add(U.Above(U.Row(use,linked),11));
            bool coupled=together&&edit["x"+stage]==edit["y"+stage];
            if(!coupled)link.IsChecked=false;
            Action sync=delegate{
                values[stage].Text=DpiValue(stage);
                activeDpi.Text=DpiLine(edit,edit["stage"]);DeviceEdited();
            };
            right.Children.Add(U.Above(AdjustStops(coupled?"灵敏度":"横向 X",edit["x"+stage],DpiStops,Unitless,delegate(int n){
                edit["x"+stage]=n;if(coupled)edit["y"+stage]=n;sync();
            }),12));
            if(!coupled)right.Children.Add(U.Above(AdjustStops("纵向 Y",edit["y"+stage],DpiStops,Unitless,
                delegate(int n){edit["y"+stage]=n;sync();}),9));
            right.Children.Add(U.Above(U.Text("点击数值可精确输入，步长随 DPI 范围变化。",12,"Dim"),3));
            right.Children.Add(U.Rule(11));
            var rateTitle=U.Text("回报率  ·  Hz",14,"Ink",true);
            rateTitle.ToolTip="回报率越高，耗电量和处理器负载通常也越高。";
            right.Children.Add(rateTitle);
            right.Children.Add(U.Above(U.Segments(Duckbill.Rates.Select(n=>n+"").ToArray(),Array.IndexOf(Duckbill.Rates,edit["rate"]),delegate(int i){
                edit["rate"]=Duckbill.Rates[i];rate.Text=RateLine();DeviceEdited();
            }),10));
            right.Children.Add(U.Rule(11));
            right.Children.Add(Adjust("抬升高度",edit["lod"]+6,7,17,1,n=>(n*.1).ToString("0.0")+" mm",
                delegate(int n){edit["lod"]=n-6;DeviceEdited();},"鼠标离开垫面达到这个距离后停止追踪。",false,10));
        }
        FrameworkElement SensorToggle(string title,string hint,string help,string key)
        {
            var line=FlagSetting(title,hint,key);
            line.ToolTip=help;
            AutomationProperties.SetHelpText(line,help);
            return U.Box(line,"Inset",11,12,10);
        }
        void SensorSettings(StackPanel panel)
        {
            var power=EnumSetting("性能模式",null,"power",new[]{"标准","竞技","竞技 MAX"},new[]{0,1,2},231);
            power.ToolTip="竞技 MAX 会增加耗电。";
            panel.Children.Add(U.Above(power,15));
            panel.Children.Add(U.Rule(11));
            int[] ms={0,1,2,4,8,15,20};
            panel.Children.Add(U.Row(U.Text("按键消抖  ·  ms",14,"Ink",true),U.Text("误双击时可适当调高",12,"Dim")));
            panel.Children.Add(U.Above(U.Segments(ms.Select(n=>n.ToString()).ToArray(),Array.IndexOf(ms,edit["debounce"]),
                delegate(int i){edit["debounce"]=ms[i];DeviceEdited();}),9));
            panel.Children.Add(U.Rule(11));
            panel.Children.Add(U.Cols(10,SensorToggle("移动同步","采样与上报对齐","让传感器采样与 USB 报告保持同步。","sync"),
                SensorToggle("直线修正","微调直线轨迹","让接近直线的轨迹更平直。","snap")));
            var ripple=SensorToggle("波纹修正","抑制高 DPI 抖动","降低高 DPI 时的细小抖动。","ripple");
            panel.Children.Add(U.Above(edit.WiredMouse?ripple:U.Cols(10,ripple,
                SensorToggle("远距离模式","增强无线连接","增强远距离无线连接，开启后会增加耗电。","far")),10));
        }
        static readonly string[] Buttons={"左键","右键","滚轮按下","后侧键","前侧键","底部按键"};
        void ReceiverLighting(StackPanel panel)
        {
            panel.Children.Add(Heading("8K 无线接收器","接收器指示灯单独设置，切换板载配置时保留。"));
            panel.Children.Add(U.Above(U.Segments(new[]{"关闭","回报率","电量","低电量警告"},edit["receiverLed"],delegate(int n){
                edit["receiverLed"]=n;DeviceEdited();DrawHub(true);
            }),12));
            if(edit["receiverLed"]==1)
            {
                var colors=new[]{"#E2BF16","#F48E35","#E85258","#327BF6","#B558DC","#1BBC6C","#22BFCF"};
                var row=new UniformGrid{Rows=1};
                for(int i=0;i<colors.Length;i++)row.Children.Add(U.H(U.Right(U.Dot(colors[i],9),5),
                    U.Text(Duckbill.Rates[i]+"",12.5,edit["rate"]==Duckbill.Rates[i]?"Ink":"Dim",edit["rate"]==Duckbill.Rates[i])));
                panel.Children.Add(U.Above(row,11));
            }
            else if(edit["receiverLed"]==2)panel.Children.Add(U.Above(U.H(U.Right(U.Dot("#15B464",10),7),U.Right(U.Text("高电量",12.5,"Dim"),23),
                U.Right(U.Dot("#E1BD0A",10),7),U.Right(U.Text("中等电量",12.5,"Dim"),23),U.Right(U.Dot("#F14B47",10),7),U.Text("低电量",12.5,"Dim")),11));
            else if(edit["receiverLed"]==3)panel.Children.Add(U.Above(U.Text("仅当鼠标电量低时闪烁红灯。",12.5,"Dim"),10));
            panel.Children.Add(U.Rule(17));
        }
        void MouseLighting(StackPanel body,FrameworkElement summary)
        {
            var settings=U.V(summary);
            var panel=U.V();
            body.Children.Add(MouseColumns(settings,panel,.88));
            settings.Children.Add(U.Above(FlagSetting("DPI 指示灯","关闭后仍可预设档位颜色。","led",true),18));
            settings.Children.Add(U.Rule(12));
            settings.Children.Add(EnumSetting("灯光模式",null,"effect",new[]{"熄灭","常亮","呼吸"},new[]{0,1,2},208));
            settings.Children.Add(U.Rule(12));
            settings.Children.Add(EnumSetting("亮度",null,"brightness",new[]{"低","中","高"},new[]{16,128,255},208));
            settings.Children.Add(U.Rule(12));
            settings.Children.Add(EnumSetting("速度",null,"speed",new[]{"慢","中","快"},new[]{1,3,5},208));
            settings.Children.Add(U.Rule(12));
            settings.Children.Add(FlagSetting("移动时熄灯","移动鼠标时暂时关闭灯光。","moveDark"));
            if(!edit.WiredMouse)ReceiverLighting(panel);
            panel.Children.Add(U.Row(Heading("档位颜色"),U.Text("点击色值自定义",12,"Dim")));
            for(int i=0;i<edit["count"];i++)
            {
                int stage=i;
                int[] colors={0xeb4040,0xff8437,0xffc928,0x00ff00,0x00ffff,0x0000ff,0xb254ff,0xff00ff,0xffffff};
                var swatches=U.H();
                foreach(int rgb in colors)
                {
                    int choice=rgb;
                    var dot=U.Dot("#"+rgb.ToString("X6"),17);
                    dot.BorderBrush=U.B("#30000000");dot.BorderThickness=new Thickness(1);
                    var swatch=U.Btn(dot,delegate{edit["rgb"+stage]=choice;DeviceEdited();DrawHub(true);},edit["rgb"+i]==rgb?"Control":"Clear");
                    swatch.Height=28;swatch.MinHeight=28;swatch.Width=26;swatch.Margin=new Thickness(1.5,0,1.5,0);swatch.Padding=new Thickness(1);
                    swatch.BorderBrush=U.B(edit["rgb"+i]==rgb?"Blue":"Clear");
                    AutomationProperties.SetName(swatch,"档位 "+(stage+1)+" 颜色 "+rgb.ToString("X6"));
                    swatches.Children.Add(swatch);
                }
                string hex=HexColor(edit["rgb"+stage]);
                var chip=U.Dot(hex,14);chip.BorderBrush=U.B("Divider");chip.BorderThickness=new Thickness(1);
                var other=U.Btn(U.H(U.Right(chip,7),U.Text(hex,12,"Ink")),delegate{
                    ChooseColor(edit["rgb"+stage],delegate(int c){edit["rgb"+stage]=c;DeviceEdited();DrawHub(true);});
                },"Control","Ink","自定义档位 "+(stage+1)+" 的颜色");
                other.Padding=new Thickness(8,2,8,2);other.MinHeight=30;other.Height=30;other.Margin=new Thickness(8,0,0,0);
                swatches.Children.Add(other);
                var who=U.H(U.Right(U.Text("档位 "+(stage+1),12.5,"Muted",true),10),U.Text(DpiLine(edit,i),12.5,"Dim"));
                if(stage==edit["stage"])who.Children.Add(U.Space(U.Dot("Green",5),7,1,0,0));
                panel.Children.Add(U.Above(U.V(who,U.Above(swatches,2)),9));
            }
        }
    }
}
