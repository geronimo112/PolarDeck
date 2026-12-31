using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        // Small catalogue examples use synthetic values and never reach a feed
        // or the USB worker. Only the large preview uses the live clock/sensors.
        BitmapSource[] coolerExamples;
        CoolerScene exampleStyle;
        void PrepareExamples()
        {
            var s=coolerScene;
            if(exampleStyle!=null&&exampleStyle.Panel==s.Panel&&exampleStyle.Mode==s.Mode&&exampleStyle.Typeface==s.Typeface&&
                exampleStyle.Palette==s.Palette&&exampleStyle.CustomColor==s.CustomColor&&
                exampleStyle.TwelveHour==s.TwelveHour&&exampleStyle.Seconds==s.Seconds)return;
            exampleStyle=s.Copy();
            var sample=new CoolerScene{Panel=s.Panel,Mode=s.Mode,Palette=s.Palette,CustomColor=s.CustomColor,
                TwelveHour=s.TwelveHour,Seconds=s.Seconds,Typeface=s.Typeface};
            var time=new DateTime(2026,12,31,10,8,36);
            var pixels=new byte[s.Panel.Pixels*4];
            var data=new CoolerStats{Cpu=38,Ram=54,Gpu=72,Degrees=58};
            coolerExamples=new BitmapSource[CoolerTheme.Styles(s.Mode).Length];
            using(var canvas=new CoolerCanvas(s.Panel))
            {
                if(s.Mode==CoolerMode.System)
                {
                    // Use the same rendering path as all other examples, with a
                    // short fixed sequence so the trend tile shows its structure.
                    for(int j=0;j<31;j++)
                        canvas.Remember(new CoolerStats{Cpu=22+j*27%47,Gpu=39+j*13%40});
                }
                for(int i=0;i<coolerExamples.Length;i++)
                {
                    sample.Style=i;
                    canvas.Render(sample,time,data,null,false,pixels);
                    var image=BitmapSource.Create(s.Panel.Width,s.Panel.Height,96,96,PixelFormats.Bgra32,null,pixels,s.Panel.Width*4);
                    image.Freeze();coolerExamples[i]=image;
                }
            }
        }
        FrameworkElement CoolerTabs()
        {
            var tabs=U.H();
            var labels=new[]{"样式","字体","底图"};
            for(int i=0;i<labels.Length;i++)
            {
                int k=i;
                bool chosen=i==coolerSection;
                var b=U.Btn(labels[i],delegate{
                    if(coolerSection!=k){coolerSection=k;DrawHub(true);}
                },"Clear",chosen?"Blue":"Muted");
                b.FontWeight=chosen?FontWeights.Bold:FontWeights.Normal;
                b.Height=b.MinHeight=28;b.Width=52;b.Padding=new Thickness(2,0,2,0);b.FontSize=13.5;
                AutomationProperties.SetItemStatus(b,chosen?"已选择":"");
                var border=U.Box(null,chosen?"Blue":"Clear",1,0,0);border.Height=2;border.Width=28;
                tabs.Children.Add(U.Right(U.V(b,border),10));
            }
            var subtitle=U.Text(coolerSection==1?"数字字体":coolerSection==2?"时钟与监控共用":
                (coolerScene.Mode==CoolerMode.Clock?"时钟":"监控")+"样式示例",12,"Dim");
            return U.V(U.Row(tabs,subtitle),U.Rule(0));
        }
        static Button CoolerChoice(FrameworkElement item,string name,bool chosen,Action apply)
        {
            var btn=U.Btn(item,apply,chosen?"BlueWash":"Inset","Ink");
            btn.Padding=new Thickness(3,5,3,4);btn.BorderBrush=U.B(chosen?"Blue":"Clear");
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;btn.Margin=new Thickness(3);
            AutomationProperties.SetName(btn,name);AutomationProperties.SetItemStatus(btn,chosen?"已选择":"未选择");
            return btn;
        }
        FrameworkElement CoolerStyles()
        {
            PrepareExamples();
            var s=coolerScene;
            var names=CoolerTheme.Styles(s.Mode);
            var tiles=new UniformGrid{Rows=2,Columns=3,Margin=new Thickness(-3,-3,-3,0)};
            for(int i=0;i<names.Length;i++)
            {
                int k=i;bool chosen=i==s.Style;
                double scale=Math.Min(95.0/s.Panel.Width,66.0/s.Panel.Height);
                var image=new Image{Source=coolerExamples[i],Stretch=Stretch.Uniform,Width=s.Panel.Width*scale,Height=s.Panel.Height*scale};
                var bounds=new Rect(0,0,image.Width,image.Height);
                image.Clip=s.Panel.Round?(Geometry)new EllipseGeometry(bounds):new RectangleGeometry(bounds,5,5);
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                var label=U.Text(names[i],12.5,chosen?"Blue":"Muted",chosen);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var stage=new Grid{Height=66};
                stage.Children.Add(image);
                var button=CoolerChoice(U.V(stage,U.Above(label,3)),names[i],chosen,delegate{
                    if(k!=coolerScene.Style)EditCooler(c=>c.Style=k);
                });
                tiles.Children.Add(button);
            }
            var row=new UniformGrid{Rows=1,Columns=CoolerTheme.Custom};
            for(int i=0;i<CoolerTheme.Custom;i++)
            {
                int k=i,accent=CoolerTheme.Accent[k];
                var mark=U.Text(s.Palette==k?"✓":"",13,"White",true);
                mark.HorizontalAlignment=HorizontalAlignment.Center;
                var dot=U.Box(mark,"Clear",14,0,0);
                dot.Width=dot.Height=24;
                dot.Background=U.Gradient(HexColor(accent),HexColor(CoolerTheme.Horizon[k]),63);
                if(s.Palette==k)mark.Foreground=U.B(NeedsWhite(CoolerTheme.Horizon[k])?"White":"Black");
                var b=U.Btn(dot,delegate{EditCooler(c=>c.Palette=k);},"Clear","Ink",CoolerTheme.Colors[i]);
                b.Padding=new Thickness(0);b.Height=b.MinHeight=31;b.Width=32;
                b.BorderBrush=U.B(s.Palette==i?"Blue":"Clear");
                AutomationProperties.SetItemStatus(b,s.Palette==i?"已选择":"未选择");
                row.Children.Add(b);
            }
            var custom=U.Btn(s.Palette==CoolerTheme.Custom?HexColor(s.CustomColor):"自定义…",delegate{
                ChooseColor(CoolerTheme.ColorOf(s),rgb=>EditCooler(delegate(CoolerScene c){c.CustomColor=rgb;c.Palette=CoolerTheme.Custom;}));
            },s.Palette==CoolerTheme.Custom?"BlueWash":"Control",s.Palette==CoolerTheme.Custom?"Blue":"Muted");
            custom.MinWidth=78;custom.Padding=new Thickness(8,1,8,1);custom.FontSize=12.5;
            custom.Height=custom.MinHeight=31;AutomationProperties.SetName(custom,"自定义水冷屏配色");
            return U.V(tiles,U.Above(U.Row(U.Right(row,8),custom),10));
        }
        FrameworkElement CoolerFonts()
        {
            var s=coolerScene;
            var grid=new UniformGrid{Rows=2,Columns=3,Margin=new Thickness(-3,-3,-3,0)};
            for(int i=0;i<CoolerTheme.Fonts.Length;i++)
            {
                int k=i;bool chosen=s.Typeface==i;
                string name=CoolerTheme.Fonts[i];
                var display=U.Text(s.Mode==CoolerMode.Clock?"12:48":"68%",23,chosen?"Blue":"Ink");
                display.FontFamily=new FontFamily(CoolerTheme.Families[i]+", Segoe UI");
                if(i==2)display.FontWeight=FontWeights.Bold;
                display.Height=34;display.HorizontalAlignment=HorizontalAlignment.Center;
                var label=U.Text(name,12.5,chosen?"Blue":"Muted",chosen);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var button=CoolerChoice(U.V(display,U.Above(label,3)),name+" · "+CoolerTheme.Families[i],chosen,
                    delegate{if(s.Typeface!=k)EditCooler(c=>c.Typeface=k);});
                button.ToolTip=CoolerTheme.Families[i];grid.Children.Add(button);
            }
            var body=U.V(grid,U.Rule(12));
            if(s.Mode==CoolerMode.Clock)
            {
                var cycle=U.Segments(new[]{"24 小时","12 小时"},s.TwelveHour?1:0,n=>EditCooler(c=>c.TwelveHour=n==1));
                cycle.Width=186;AutomationProperties.SetName(cycle,"时间格式");
                body.Children.Add(U.Row(U.Text("时间格式",13.5,"Ink"),cycle));
                var seconds=U.Switch("显示秒钟",s.Seconds,v=>EditCooler(c=>c.Seconds=v));
                body.Children.Add(U.Above(U.Row(U.Text("显示秒钟",13.5,"Ink"),seconds),15));
            }
            else body.Children.Add(U.Paragraph("数字使用所选字体。CPU 和内存由 Windows 提供，GPU 负载与温度需要 NVIDIA 驱动支持。暂无读数时显示横线。",13,"Dim"));
            return body;
        }
    }
}
