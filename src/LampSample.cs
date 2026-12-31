using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NT1Desk
{
    // Small stills are drawn in the same switch coordinates as the main preview.
    // Only the large board needs a clock while the lighting page is visible.
    internal static class LampSample
    {
        static SolidColorBrush Ink(int rgb)
        {
            var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
            brush.Freeze();return brush;
        }
        static void Diode(DrawingContext g,double x,double y,double w,double h,int color)
        {
            int dark=0x414851;
            var box=new Rect(x,y,w,h);
            if(color==0){g.DrawRoundedRectangle(Ink(dark),null,box,1,1);return;}
            g.PushOpacity(.19);g.DrawRoundedRectangle(Ink(color),null,new Rect(x-1,y-1,w+2,h+2),2,2);g.Pop();
            g.DrawRoundedRectangle(Ink(LightingTheme.Blend(dark,color,.94)),null,box,1,1);
        }
        internal static Image Draw(DeviceSettings live,int page,int index)
        {
            var plate=new DrawingGroup();
            using(var g=plate.Open())
            {
                g.DrawRoundedRectangle(U.Gradient("#171D28","#242835",90),null,new Rect(0,0,108,36),5,5);
                var keys=new int[Made68.Count];var bar=new int[32];
                if(page==12)keys=LightingTheme.Library[index].Colors;
                else if(page==4&&index==11)keys=LightingTheme.Library[4].Colors;
                else
                {
                    // Normalize brightness only for the thumbnail so an inactive mode
                    // with its brightness at zero remains identifiable.
                    var s=live.Copy();var pattern=new SwitchLights();
                    if(page==4)
                    {
                        s["mode"]=index;s["light"+index]=59;s["speed"+index]=4;
                        for(int i=0;i<keys.Length;i++)s["rgb"+i]=0x56d6ff;
                        if(s.Has("random"+index))s["random"+index]=1;
                        if(s.Has("rising"+index))s["rising"+index]=1;
                        pattern.Strike(35,1.14);pattern.Strike(17,1.26);pattern.Strike(41,1.31);
                        pattern.Render(s,false,1.39,keys,bar);
                        if(index==2||index==3)
                            for(int i=0;i<keys.Length;i++)
                            {
                                double x=MadeLayout.Lights[i].X/MadeLayout.Width;
                                keys[i]=index==2?SwitchLights.Hsv(.6+x*.35,.78,1):
                                    LightingTheme.Blend(0x29234d,0xdf7bff,Math.Pow(Math.Sin(Math.PI*x),2));
                            }
                    }
                    else
                    {
                        s["bar"]=index;
                        if(index>0){s["hue"+index]=index==5||index==9?12:136;s["sat"+index]=195;s["lum"+index]=248;s["tempo"+index]=4;}
                        pattern.Render(s,false,index==2?.79:1.23,keys,bar);
                    }
                }
                if(page==6)
                {
                    g.DrawRoundedRectangle(U.B("#475260"),null,new Rect(4,12,100,12),3,3);
                    for(int i=0;i<bar.Length;i++)Diode(g,6+i*3,14,2.6,8,bar[i]);
                    g.DrawRoundedRectangle(U.B("#45FFFFFF"),null,new Rect(6,14,96,2),1,1);
                }
                else for(int i=0;i<keys.Length;i++)
                {
                    var pt=MadeLayout.Switches[i];
                    double x=6+(pt.X-MadeLayout.Left)/MadeLayout.Pitch*6;
                    double y=4.1+(pt.Y-MadeLayout.Top)/MadeLayout.Pitch*5.55;
                    Diode(g,x-2.05,y-1.63,4.1,3.26,keys[i]);
                }
            }
            plate.Freeze();
            var img=new Image{Source=new DrawingImage(plate),Height=36,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
            return img;
        }
    }
}
