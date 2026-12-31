using System;
using System.Windows;
using System.Windows.Media;

namespace NT1Desk
{
    internal static class LampPlate
    {
        internal static readonly DrawingGroup Case=BuildPlate(),Switches=BuildTops();
        internal static readonly Rect Strip=new Rect(18.5,9.5,MadeLayout.Width-37,23);
        static void Round(DrawingContext g,Brush fill,double x,double y,double width,double height,double radius)
        {g.DrawRoundedRectangle(fill,null,new Rect(x,y,width,height),radius,radius);}
        static void Screw(DrawingContext g,double x,double y)
        {
            g.DrawEllipse(U.B("#C9CED6"),null,new Point(x,y+.55),2.4,2.4);
            g.DrawEllipse(U.B("#6E7581"),null,new Point(x,y),2.05,2.05);
            g.DrawEllipse(U.B("#D1D4DA"),null,new Point(x,y-.35),1.62,1.62);
            g.DrawLine(new Pen(U.B("#686D7C"),.85),new Point(x-.82,y+.62),new Point(x+.82,y-.87));
        }
        static LinearGradientBrush Metal(double angle,params string[] stops)
        {
            var tint=new LinearGradientBrush();
            for(int i=0;i<stops.Length;i++)
                tint.GradientStops.Add(new GradientStop(U.B(stops[i]).Color,i/(stops.Length-1.0)));
            tint.StartPoint=new Point(0,0);tint.EndPoint=new Point(angle==90?0:1,angle==90?1:0);
            tint.Freeze();return tint;
        }
        static DrawingGroup BuildPlate()
        {
            var drawing=new DrawingGroup();
            using(var g=drawing.Open())
            {
                double w=MadeLayout.Width,h=MadeLayout.Height;
                // The black end plates fit outside the silver aluminium rim.
                Round(g,U.B("#9299A6"),4,3,w-8,h-3,8);
                Round(g,Metal(0,"#BEC3CE","#F4F6F9","#D9DDE4","#F6F7F9","#B0B6BF"),5,1,w-10,h-3,7);
                Round(g,Metal(90,"#C1C6D1","#EEF0F4","#E4E8EE","#DDE1E9","#FAFAFC"),9,1.5,w-18,h-6,5);
                Round(g,U.B("#FAFCFF"),12,2,w-24,1,.5);
                for(int j=0;j<2;j++)
                {
                    double x=j==0?.5:w-7.5;
                    Round(g,U.B("#1A1B20"),x,1,7,h-4,3);
                    for(int k=0;k<73;k++)
                    {
                        var line=new Pen(U.B(k%2==0?"#45474D":"#31343B"),1.45);
                        g.DrawLine(line,new Point(x+.6,k*4+7),new Point(x+6.4,k*4+3.4));
                    }
                    double rim=j==0?7.5:w-16.5;
                    Round(g,Metal(0,"#ACB2BF","#F6F8FA","#DBDFE5","#F7F8FC"),rim,3,9,h-8,1);
                    Screw(g,rim+4.6,21);Screw(g,rim+4.6,h-21);
                }
                Round(g,U.B("#A8AFBC"),16,6,w-32,31,3);
                Round(g,Metal(90,"#A5AEBB","#F3F7FC","#D9E1EA","#FCFDFE","#B6BFCB"),17,6.8,w-34,28.6,2.8);
                // Clear diffuser over a white reflector with polished upper and lower edges.
                Round(g,Metal(0,"#DCE3EC","#F4F8FA","#EAEFF5","#F6FAFD","#D8E0EB"),18.5,10,w-37,22,2);
                Round(g,U.B("#F9FAFC"),17,38,w-34,1.7,.7);
                // White solder mask. Shallow recessed openings cast a tight edge shadow.
                Round(g,U.B("#A8AEBB"),16.5,41,w-33,h-52,5);
                Round(g,U.B("#D4D8E0"),17.5,42,w-35,h-54,4.5);
                Round(g,U.Gradient("#FAFBFD","#F2F4F7",90),18.5,43.3,w-37,h-56.3,4.2);
                var well=U.Gradient("#929AA8","#B9BEC9",90);
                var bezel=U.Gradient("#D6D9E0","#FAFBFD",90);
                for(int i=0;i<Made68.Count;i++)
                {
                    Point p=MadeLayout.Switches[i];
                    Round(g,U.B("#47979FAB"),p.X-20,p.Y-18.5,40,40,5.2);
                    Round(g,bezel,p.X-20,p.Y-20,40,40,4.8);
                    Round(g,well,p.X-18.9,p.Y-19,37.8,37.8,4.2);
                    Round(g,U.B("#CBD1DF"),p.X-17.5,p.Y-17.6,35,35,3.3);
                    if(MadeLayout.Units(i)<2)continue;
                    double reach=(i==61?2.625:.625)*MadeLayout.Pitch;
                    Round(g,U.B("#949BAA"),p.X-reach,p.Y+13,reach*2,2.3,1);
                    Round(g,U.B("#D8DDE4"),p.X-reach,p.Y+13,reach*2,1,1);
                    foreach(int side in new[]{-1,1})
                    {
                        double cx=p.X+reach*side;
                        Round(g,U.B("#B2B8C5"),cx-6.5,p.Y-13,13,28,2.5);
                        Round(g,U.Gradient("#6B6D7A","#414653",90),cx-5,p.Y-11,10,23,2);
                        Round(g,U.B("#252939"),cx-4,p.Y-6,8,12,1);
                        Cross(g,cx,p.Y,3.8,U.B("#A6A8B4"));
                    }
                }
                Round(g,U.B("#FAFAFC"),19,h-10,w-38,1.15,.45);
                for(int i=0;i<3;i++)Screw(g,32+i*(w/2-32),h-7.3);
            }
            drawing.Freeze();return drawing;
        }
        static void Cross(DrawingContext g,double x,double y,double r,Brush fill)
        {
            double d=r*.32;
            Round(g,fill,x-r,y-d,r*2,d*2,.65);Round(g,fill,x-d,y-r,d*2,r*2,.65);
        }
        static DrawingGroup BuildTops()
        {
            var drawing=new DrawingGroup();
            using(var g=drawing.Open())
            {
                double w=MadeLayout.Width;
                Round(g,U.B("#1CD4E8F4"),18,7,w-36,27,2);
                Round(g,U.B("#E0FFFFFF"),19,7.5,w-38,1.25,.55);
                Round(g,U.B("#55FFFFFF"),19,10.8,w-38,.73,.3);
                Round(g,U.B("#CDFFFFFF"),19,32,w-38,1.7,.6);
                Round(g,U.B("#889DAEC2"),19,34,w-38,.8,.3);
                Round(g,U.B("#62FFFFFF"),19,28.5,w-38,.85,.3);
                foreach(double origin in new[]{.095,.51,.762})
                {
                    double x=origin*w;
                    g.DrawLine(new Pen(U.B("#39FFFFFF"),18),new Point(x,26),new Point(x+29,15));
                    g.DrawLine(new Pen(U.B("#37FFFFFF"),4),new Point(x+29,29),new Point(x+65,11));
                }
                var topLight=U.Gradient("#F7F8FB","#AFB8C9",80);
                var frame=U.Gradient("#919AAE","#67738D",90);
                var shell=U.Gradient("#9FFCFCFF","#65696A86",66);
                var stem=U.Gradient("#DCD1FD","#7250BA",75);
                var cross=U.Gradient("#D7C0FF","#A88CE1",83);
                var trim=new Pen(U.B("#EEFAFBFF"),.8);
                for(int i=0;i<Made68.Count;i++)
                {
                    Point p=MadeLayout.Switches[i];double x=p.X,y=p.Y;
                    g.DrawRoundedRectangle(shell,trim,new Rect(x-16.5,y-16.5,33,33),3,3);
                    Round(g,U.B("#9168718A"),x-14,y-14,28,23,2);
                    Round(g,topLight,x-12.4,y-16,24.8,2.8,1);
                    foreach(int dir in new[]{-1,1})
                    {
                        Round(g,frame,x+dir*16-1.9,y-7.6,3.8,15.2,.8);
                        Round(g,U.B("#E0E5EE"),x+dir*16-1.3,y-3.9,2.6,7.8,.3);
                        Round(g,U.B("#9C737B98"),x+dir*11.2-2,y+9,4,5,.8);
                        g.DrawLine(trim,new Point(x+dir*14.8,y-13),new Point(x+dir*11.2,y-9.5));
                    }
                    g.DrawEllipse(U.B("#D547425F"),null,p,11.3,10.9);
                    g.DrawEllipse(stem,null,p,9.8,9.5);
                    g.DrawEllipse(U.B("#291D42"),null,p,8.35,8.05);
                    g.DrawEllipse(U.B("#473369"),null,new Point(x,y+.45),7.45,7.15);
                    Cross(g,x,y+.75,6.6,U.B("#1F1839"));
                    Cross(g,x,y-.65,6.35,cross);
                    Round(g,U.B("#C8F0DDFF"),x-5.3,y-2.15,10.6,.8,.3);
                    Round(g,U.B("#6C181827"),x-8.3,y+8.7,16.6,6.2,1.8);
                    Round(g,U.B("#5AC9CDE2"),x-7.6,y+9.5,15.2,4.5,1.15);
                    Round(g,U.B("#A3EFF4FF"),x-12,y+15.4,24,.8,.25);
                }
            }
            drawing.Freeze();return drawing;
        }
    }
}
