using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static readonly int[] Swatches={0xffffff,0xffead0,0xff3838,0xff8500,0xffdf00,0x39d94f,0x00c997,0x00ddff,
            0x0080ff,0x2636ff,0x8849ff,0xc540ff,0xff42a7,0};
        static string HexColor(int rgb){return "#"+rgb.ToString("X6",CultureInfo.InvariantCulture);}
        static bool NeedsWhite(int rgb)
        {
            Func<double,double> light=x=>x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);
            return .2126*light((rgb>>16)/255.0)+.7152*light(((rgb>>8)&255)/255.0)+.0722*light((rgb&255)/255.0)<.19;
        }
        void ColorEditor(StackPanel controls)
        {
            int rgb=edit["rgb"+selectedKeys.Min];
            bool uniform=selectedKeys.All(i=>edit["rgb"+i]==rgb);
            Action<int> paint=delegate(int c){SetSelected("rgb",c);BuildKeyEditor();};
            var choose=Compact("自定义颜色…",delegate{ChooseColor(rgb,paint);},true);
            var restore=Compact("熄灭所选键",delegate{
                foreach(int i in selectedKeys)edit["rgb"+i]=0;
                DeviceEdited();UpdateCaps();BuildKeyEditor();
            });
            var title=U.H(U.Right(U.Text("按键背光",15,"Ink",true),11),U.Text(uniform?HexColor(rgb):"多种颜色",13,"Dim"));
            controls.Children.Add(U.Row(title,U.H(U.Right(restore,8),choose)));
            var row=new UniformGrid{Rows=1};
            foreach(int item in Swatches)
            {
                int color=item;
                string hex=HexColor(color);
                var check=U.Text(uniform&&rgb==color?"✓":"",16,NeedsWhite(color)?"White":"Black",true);
                var button=U.Btn(check,delegate{paint(color);},hex,"Ink",color==0?"熄灭所选键":hex);
                button.Height=34;button.Padding=new Thickness(0);button.Margin=new Thickness(3);
                button.BorderBrush=U.B("Divider");row.Children.Add(button);
            }
            controls.Children.Add(U.Above(row,10));
            if(selectedKeys.Count>=2)
            {
                controls.Children.Add(U.Rule(12));
                controls.Children.Add(U.Row(U.V(U.Text("选区渐变",15,"Ink",true),U.Above(U.Paragraph("悬停查看配色，点击后只改变选中的灯珠。",12.5,"Dim"),5)),
                    U.Right(new Border{Child=GradientTools(true),Width=480},3)));
            }
            bool direct=edit["mode"]==1;
            var hint=U.Paragraph("拖动或按住 Ctrl 多选，右键熄灭单灯。"+(direct?"":"部分动态灯效会覆盖逐键配色。"),12.5,"Dim");
            controls.Children.Add(U.Above(direct?(FrameworkElement)hint:U.Row(hint,Compact("切到常亮",delegate{
                LightingTheme.UseMode(edit,1);DeviceEdited();BuildKeyEditor();
            },true)),12));
        }
        void ChooseColor(int initial,Action<int> done)
        {
            var content=new StackPanel();
            var preview=U.Box(null,HexColor(initial),10);preview.Height=44;preview.BorderThickness=new Thickness(1);
            preview.BorderBrush=U.B("Divider");
            var text=new TextBox{Width=108,FontSize=15,Height=38,MaxLength=7,Foreground=U.B("Ink"),Background=U.B("Inset"),
                BorderBrush=U.B("Rule"),CaretBrush=U.B("Blue"),VerticalContentAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Center,Text=HexColor(initial)};
            AutomationProperties.SetName(text,"六位十六进制色值");
            content.Children.Add(U.Row(U.Right(preview,14),text));
            int color=initial;
            var rails=new Rail[3];var numbers=new TextBlock[3];bool updating=false;
            var ok=U.Btn("使用此颜色",delegate{Dismiss();done(color);},"Primary","White");
            var error=U.Text("",12.5,"Red");
            Action<bool> refresh=delegate(bool fromText){
                if(updating)return;
                updating=true;
                try
                {
                    string value=text.Text.Trim();
                    if(value.StartsWith("#",StringComparison.Ordinal))value=value.Substring(1);
                    if(fromText)
                    {
                        int parsed;
                        if(value.Length!=6||!int.TryParse(value,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out parsed))
                        {error.Text="请输入六位色值，如 #66CCFF。";ok.IsEnabled=false;return;}
                        color=parsed;
                    }
                    error.Text="";ok.IsEnabled=true;
                    for(int n=0;n<3;n++)
                    {
                        int v=(color>>(16-8*n))&255;
                        numbers[n].Text=Unitless(v);
                        if(fromText)rails[n].Value=v/255.0;
                    }
                    if(!fromText)text.Text=HexColor(color);
                    preview.Background=U.Solid(HexColor(color));
                }
                finally{updating=false;}
            };
            for(int i=0;i<3;i++)
            {
                int idx=i,shift=16-8*i;
                string title=new[]{"红色   R","绿色   G","蓝色   B"}[i];
                var rail=rails[i]=new Rail{SmallChange=1.0/255,LargeChange=10.0/255};
                rail.Nudge=delegate(int amount){rail.Value=Bounded(((color>>shift)&255)+amount,0,255)/255.0;};
                AutomationProperties.SetName(rail,title);
                rail.ValueChanged+=delegate{
                    if(updating)return;
                    color=(color&~(255<<shift))|((int)Math.Round(rail.Value*255)<<shift);
                    refresh(false);
                };
                numbers[idx]=U.Text("",13,"Dim");
                content.Children.Add(U.Above(U.Row(U.Text(title,14,"Ink",true),numbers[idx]),16));
                content.Children.Add(rail);
            }
            text.TextChanged+=delegate{refresh(true);};
            text.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter&&ok.IsEnabled){e.Handled=true;Dismiss();done(color);}
            };
            refresh(true);
            content.Children.Add(U.Above(error,8));content.Children.Add(U.Above(DialogActions(ok),8));
            ShowSheet(active==Peripheral.MythCool?"自定义水冷屏配色":active==Peripheral.Atk?"自定义档位颜色":"自定义按键颜色",content,460);text.Focus();text.SelectAll();
        }
    }
}
