using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        int gradientPath=2;
        readonly int[] gradientColors={0x3cffc9,0x007bff,0xee42fc};
        void BarControls(StackPanel body)
        {
            int selected=edit["bar"];
            if(selected==0)return;
            var level=AdjustValue("亮度","lum"+selected,0,248,1,n=>n+" / 248");
            var speed=selected==1?null:AdjustValue("速度","tempo"+selected,1,8,1,n=>n+" / 8");
            body.Children.Add(U.Above(speed==null?level:U.Cols(24,level,speed),18));
            if(new[]{3,4,7,8,10}.Contains(selected))return;
            var hue=AdjustValue("色相","hue"+selected,0,255,1,Unitless);
            var saturation=AdjustValue("饱和度","sat"+selected,0,255,1,Unitless);
            var track=new LinearGradientBrush();
            string[] colors={"#FF3535","#FADC00","#00CA2D","#00E9FF","#1C52FF","#ED00F9","#FF3535"};
            for(int i=0;i<colors.Length;i++)track.GradientStops.Add(new GradientStop(U.B(colors[i]).Color,i/6.0));
            track.StartPoint=new Point(0,.5);track.EndPoint=new Point(1,.5);track.Freeze();
            var strip=new Border{Height=5,CornerRadius=new CornerRadius(3),Background=track,Margin=new Thickness(10,3,10,0)};
            body.Children.Add(U.Above(U.Cols(24,U.V(hue,strip),saturation),14));
        }
        void LightThemeControls(StackPanel body)
        {
            var match=U.Switch("应用主题时同步灯箱",matchLightBar,delegate(bool n){matchLightBar=n;});
            body.Children.Add(U.Above(U.Row(U.Text("自定义三色渐变",15,"Ink",true),
                U.H(U.Right(U.Text("点选主题时同步灯箱",12.5,"Muted"),9),match)),16));
            body.Children.Add(U.Above(GradientTools(false),11));
            body.Children.Add(U.Above(U.Paragraph("可调整三个色点和方向。应用渐变会切换到常亮，保留灯箱设置。",12,"Dim"),9));
        }
        void PaintGradient(DeviceSettings target,int[] indexes,bool partial)
        {
            var colors=LightingTheme.Gradient(indexes,gradientPath,gradientColors);
            for(int i=0;i<indexes.Length;i++)target["rgb"+indexes[i]]=colors[i];
            if(!partial)LightingTheme.UseMode(target,1);
        }
        FrameworkElement GradientTools(bool partial)
        {
            var panel=U.V();
            var buttons=new Button[3];
            var path=U.Segments(LightingTheme.Directions,gradientPath,delegate(int n){gradientPath=n;});
            var strip=new Border{Height=6,CornerRadius=new CornerRadius(3)};
            Action repaint=delegate{
                var blend=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
                for(int i=0;i<3;i++)
                {
                    int rgb=gradientColors[i];
                    var brush=U.Solid(HexColor(rgb));
                    buttons[i].Background=brush;buttons[i].Content=HexColor(rgb);
                    buttons[i].Foreground=U.B(NeedsWhite(rgb)?"White":"Black");
                    blend.GradientStops.Add(new GradientStop(brush.Color,i*.5));
                }
                blend.Freeze();strip.Background=blend;
            };
            for(int i=0;i<3;i++)
            {
                int n=i;
                buttons[n]=Compact("",delegate{
                    ChooseColor(gradientColors[n],delegate(int c){gradientColors[n]=c;repaint();});
                });
                buttons[n].BorderBrush=U.B("Divider");
                buttons[n].Padding=new Thickness(5,1,5,1);
                buttons[n].ToolTip=new[]{"起始色","中间色","结束色"}[i];
                AutomationProperties.SetName(buttons[n],buttons[n].ToolTip.ToString());
            }
            repaint();
            var reverse=Compact("反转",delegate{Array.Reverse(gradientColors);repaint();});
            var apply=U.Btn(partial?"应用到所选":"应用到整板",delegate{
                if(active!=Peripheral.MelGeek||lampBoard==null)return;
                lampBoard.Preview(null);
                PaintGradient(edit,partial?selectedKeys.ToArray():LightingTheme.AllKeys,partial);
                DeviceEdited();if(partial){UpdateCaps();BuildKeyEditor();}else DrawHub(true);
            },"Primary","White");
            var surface=lampBoard;
            apply.MouseEnter+=delegate{
                if(lampBoard!=surface||overlay!=null)return;
                var sample=edit.Copy();
                PaintGradient(sample,partial?selectedKeys.ToArray():LightingTheme.AllKeys,partial);
                surface.Preview(sample);
            };
            apply.MouseLeave+=delegate{if(lampBoard==surface)surface.Preview(null);};
            panel.Children.Add(U.Row(U.Right(U.Cols(7,buttons),10),reverse));
            panel.Children.Add(U.Above(strip,7));
            panel.Children.Add(U.Above(U.Row(U.Right(path,15),apply),11));
            return panel;
        }
    }
}
