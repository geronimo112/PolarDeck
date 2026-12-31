using System;
using System.Collections.Generic;
using System.Linq;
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
        static readonly Dictionary<CoolerLook,ImageSource> coolerDrawings=new Dictionary<CoolerLook,ImageSource>();
        // Gallery artwork follows the detected panel, even after a model is
        // selected. The original 320 x 240 clock icon is loaded in Gallery.cs.
        static ImageSource PanelPicture(CoolerPanel p)
        {
            var sample=new CoolerScene{Panel=p,ClockStyle=p.Round?5:0};
            var pixels=new byte[p.Pixels*4];
            using(var canvas=new CoolerCanvas(p))
                canvas.Render(sample,new DateTime(2026,1,1,10,8,36),null,null,false,pixels);
            var screen=BitmapSource.Create(p.Width,p.Height,96,96,PixelFormats.Bgra32,null,pixels,p.Width*4);
            var illustration=new DrawingGroup();
            double w=p.Width,h=p.Height;
            Geometry face=p.Round?(Geometry)new EllipseGeometry(new Rect(0,0,w,h)):
                new RectangleGeometry(new Rect(0,0,w,h),17,17);
            using(var draw=illustration.Open())
            {
                var edge=new LinearGradientBrush(Color.FromRgb(104,109,123),Color.FromRgb(37,39,48),55);
                draw.DrawGeometry(Brushes.Black,new Pen(edge,41),face);
                draw.DrawGeometry(Brushes.Black,new Pen(Brushes.Black,34),face);
                draw.PushClip(face);draw.DrawImage(screen,new Rect(0,0,w,h));draw.Pop();
            }
            var image=new DrawingImage(illustration);image.Freeze();return image;
        }
        // Small original illustrations distinguish fan count and finish.
        // They are not a reference for a device's exact pump or screen geometry.
        static ImageSource CoolerDrawing(CoolerLook look)
        {
            var group=new DrawingGroup();
            bool light=look.White;
            var edge=new SolidColorBrush(light?Color.FromRgb(151,164,186):Color.FromRgb(14,17,27));
            var shell=new LinearGradientBrush(light?Colors.White:Color.FromRgb(70,77,93),
                light?Color.FromRgb(197,208,224):Color.FromRgb(27,32,42),80);
            var blade=new LinearGradientBrush(light?Colors.White:Color.FromRgb(95,115,141),
                light?Color.FromRgb(167,196,221):Color.FromRgb(27,37,55),15);
            var rgb=new LinearGradientBrush(Color.FromRgb(46,224,239),Color.FromRgb(158,112,255),50);
            var fin=Geometry.Parse("M -6,-4 Q -14,-18 -4,-28 Q 2,-32 13,-26 Q 3,-18 5,-5 Z");
            double width=look.Fans*72+17;
            using(var draw=group.Open())
            {
                for(int i=0;i<2;i++)
                {
                    double offset=13*i;
                    var pipe=new PathGeometry();
                    var curve=new PathFigure{StartPoint=new Point(width-6,48-offset)};
                    curve.Segments.Add(new BezierSegment(new Point(width+47+offset,43-offset),
                        new Point(width+15+offset,134+offset),new Point(width-48,119+offset),true));
                    pipe.Figures.Add(curve);
                    draw.DrawGeometry(null,new Pen(edge,9),pipe);
                    draw.DrawGeometry(null,new Pen(shell,6),pipe);
                }
                draw.DrawRoundedRectangle(edge,null,new Rect(0,6,width,79),7,7);
                draw.DrawRoundedRectangle(shell,new Pen(edge,1.5),new Rect(0,0,width,80),6,6);
                for(int f=0;f<look.Fans;f++)
                {
                    draw.PushTransform(new TranslateTransform(42+f*72,40));
                    var center=new Point(0,0);
                    draw.DrawRoundedRectangle(shell,new Pen(edge,.8),new Rect(-35,-35,70,70),6,6);
                    draw.DrawEllipse(edge,new Pen(rgb,3.5),center,30,30);
                    for(int j=0;j<9;j++)
                    {
                        draw.PushTransform(new RotateTransform(40*j));
                        draw.DrawGeometry(blade,null,fin);draw.Pop();
                    }
                    draw.DrawEllipse(shell,new Pen(rgb,1.7),center,9,9);
                    draw.Pop();
                }
                double x=width-109;
                draw.DrawRoundedRectangle(edge,null,new Rect(x,99,66,53),10,10);
                draw.DrawRoundedRectangle(shell,new Pen(edge,1.3),new Rect(x,95,66,53),10,10);
                draw.DrawImage(ProductAsset("MythCool.png",Int32Rect.Empty),new Rect(x+5,100,56,43));
            }
            var image=new DrawingImage(group);image.Freeze();return image;
        }
        static Image CoolerIllustration(CoolerLook look,double height)
        {
            ImageSource source;
            if(!coolerDrawings.TryGetValue(look,out source))
                coolerDrawings.Add(look,source=CoolerDrawing(look));
            var image=new Image{Source=source,Stretch=Stretch.Uniform,MaxHeight=height,MaxWidth=height*2.85,
                HorizontalAlignment=HorizontalAlignment.Stretch,IsHitTestVisible=false};
            AutomationProperties.SetName(image,look.Title+" 示意图");
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            return image;
        }

        void CoolerLookDialog()
        {
            var card=ActiveCard;
            if(active!=Peripheral.MythCool||card==null||card.ScreenKey==null||overlay!=null)return;
            var panel=card.Profile.Panel;
            string key=card.ScreenKey;
            var chosen=card.Look;
            int initial=chosen!=null?chosen.Group:panel.Width==panel.Height&&!panel.Round?1:
                panel.Width<panel.Height||panel.Round?2:0;
            var list=new UniformGrid{Rows=2,Columns=2,Margin=new Thickness(-3,8,-3,5)};
            var status=U.Text(chosen==null?"当前使用面板名称":"已确认   ·   "+chosen.Label,12.5,"Muted");
            Action<CoolerLook> choose=delegate(CoolerLook next){
                var currentCard=ActiveCard;
                if(currentCard==null||currentCard.ScreenKey!=key||currentCard.Profile.Panel!=panel||!currentCard.Recognized)
                {Dismiss();HubMessage("水冷屏连接已变化，请重新读取。","Orange");return;}
                try{CoolerLook.Save(panel,key,next);}
                catch(Exception){status.Text="未能保存型号，请检查数据目录。";status.Foreground=U.B("Red");return;}
                currentCard.Look=next;Dismiss();DrawHub(true);
            };
            Action<int> show=delegate(int group){
                list.Children.Clear();
                foreach(var look in CoolerLook.All.Where(x=>x.Group==group))
                {
                    var picture=CoolerIllustration(look,73);
                    var label=U.Text(look.Label,13,chosen==look?"Blue":"Ink",chosen==look);
                    label.HorizontalAlignment=HorizontalAlignment.Center;
                    var tile=CoolerChoice(U.V(U.Above(picture,3),U.Above(label,6)),look.Title,chosen==look,()=>choose(look));
                    tile.Height=117;list.Children.Add(tile);
                }
            };
            var groups=U.Segments(new[]{"V LCD 系列","B-GT 系列","SYN 与 E 系列"},initial,show);
            show(initial);
            var reset=U.Btn("使用面板名称",()=>choose(null),"Clear","Blue");
            reset.IsEnabled=chosen!=null;
            var description=U.Paragraph("屏幕为 "+panel.Code+"（"+panel.Size+"）。下图仅示意风扇数量和配色。选择型号只更改本机名称，首页图标不变。",13);
            ShowSheet("水冷型号",U.V(description,U.Above(groups,13),list,U.Row(status,reset)),546);
        }
    }
}
