using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NT1Desk
{
    internal sealed partial class CoolerCanvas
    {
        string Period(DateTime time){return scene.TwelveHour?time.ToString("tt",Inv):"";}
        string TimeText(DateTime time){return CoolerTheme.Clock(time,scene.TwelveHour,false);}
        string DateText(DateTime time){return time.ToString("MM 月 dd 日   dddd",Chinese);}
        void ClockFace(DateTime time)
        {
            switch(scene.ClockStyle)
            {
                case 1:Dial(time);break;
                case 2:Flip(time);break;
                case 3:PhotoClock(time);break;
                case 4:Calendar(time);break;
                case 5:Orbit(time);break;
                default:Waves(time);break;
            }
        }
        void Waves(DateTime time)
        {
            float day=height*.15f,center=height*.425f;
            if(!wall)
            {
                // Overlapping curves are drawn below the seconds track.
                for(int i=0;i<4;i++)
                {
                    float level=height*.865f+i*height*.06f;
                    using(var ridge=new GraphicsPath())
                    {
                        ridge.AddBezier(-4,level-15+i*12,width*.24f,level+62-i*7,width*.58f,level-95+i*8,width+4,level-18+i*7);
                        ridge.AddLine(width+4,height+4,-4,height+4);ridge.CloseFigure();
                        using(var brush=new LinearGradientBrush(new PointF(0,level-47),new PointF(0,level+72),
                            i==0?accent:i==1?horizon:ground,i==2?horizon:ground))g.FillPath(brush,ridge);
                        using(var edge=new Pen(Color.FromArgb(i==0?180:85,accent),1f))g.DrawPath(edge,ridge);
                    }
                }
            }
            bool topSeconds=scene.Seconds&&tall;
            float side=topSeconds?40:0;
            Label(DateText(time),18,day,17,accent,width-40-side-(scene.TwelveHour?32:0),-1,false,true);
            Label(Period(time),width-18-side,day,14,Soft,30,1);
            if(topSeconds)Number(time.ToString("ss",Inv),width-18,day,24,White,34,1);
            Number(TimeText(time),14,center,Math.Min(100,width*.31f),White,width-31-(scene.Seconds&&!tall?50:0),-1);
            if(scene.Seconds&&!tall)Number(time.ToString("ss",Inv),width-16,center+13,32,accent,44,1);
            if(!scene.Seconds)return;
            for(int i=0;i<60;i++)
            {
                float x=20+(width-40)*i/59f,baseline=height*.67f;
                Stroke(x,baseline-(i%5==0?8:3),x,baseline,i<=time.Second?accent:Color.FromArgb(82,White),1.8f);
            }
        }
        void Dial(DateTime time)
        {
            float x=width/2f,y=height/2f,r=Math.Min(width,height)*.445f;
            if(!wall)
            {
                Arc(x,y,r+5,-90,360,Color.FromArgb(58,accent),1);
                Circle(x,y,r-3,Color.FromArgb(94,ground));
                Circle(x,y,r*.69f,Color.FromArgb(82,Dark));
            }
            for(int i=0;i<60;i++)
            {
                bool mark=i%5==0;
                Radial(x,y,r*(mark?.89f:.96f),r,i/60.0,mark?accent:Color.FromArgb(120,Soft),mark?3:1.15f);
            }
            Number("12",x,y-r*.735f,22,White,48);
            Number("3",x+r*.735f,y,22,White,24);
            Number("9",x-r*.735f,y,22,White,24);
            Number("6",x,y+r*.735f,22,White,24);
            Label(time.ToString("MMM  dd",Inv).ToUpperInvariant(),x,y+r*.39f,12,Soft,r*.84f);
            if(scene.TwelveHour)Label(Period(time),x,y-r*.38f,12,accent,35);
            double minute=(time.Minute+time.Second/60.0)/60.0,hour=(time.Hour%12+minute)/12;
            Radial(x,y,-6,r*.46f,hour,Color.FromArgb(155,Dark),9);
            Radial(x,y,-6,r*.71f,minute,Color.FromArgb(155,Dark),7);
            Radial(x,y,-6,r*.46f,hour,White,6.5f);
            Radial(x,y,-6,r*.71f,minute,White,4);
            if(scene.Seconds)Radial(x,y,-r*.15f,r*.84f,time.Second/60.0,accent,2);
            Circle(x,y,6,accent);Circle(x,y,2.5f,Dark);
        }
        void Flip(DateTime time)
        {
            float cw=(width-36)/2f,ch=Math.Min(height*.55f,cw*1.18f),y=height*.49f;
            Label(DateText(time),width/2f,(y-ch/2)*.5f,16,Soft,width-42,0,false,true);
            for(int i=0;i<2;i++)
            {
                float left=13+i*(cw+10),top=y-ch/2;
                Fill(left,top+3,cw,ch,Color.FromArgb(115,Color.Black),12);
                Fill(left,top,cw,ch,Color.FromArgb(wall?192:255,Mix(ground,horizon,.24f)),12);
                Fill(left,top,cw,ch/2+1,Color.FromArgb(24,White),10);
                Number(time.ToString(i==0?(scene.TwelveHour?"hh":"HH"):"mm",Inv),left+cw/2,y-2,Math.Min(105,cw*.78f),i==0?White:accent,cw-12);
                Fill(left,y-1,cw,2,Color.FromArgb(206,Dark));
                Fill(left+1,y-6,5,12,Dark,2);Fill(left+cw-6,y-6,5,12,Dark,2);
            }
            float foot=(height+y+ch/2)/2f;
            Label(scene.TwelveHour?Period(time):time.ToString("ddd",Inv).ToUpperInvariant(),16,foot,15,accent,52,-1);
            if(scene.Seconds)
            {
                Line(68,foot,width-132,Color.FromArgb(62,White),4);
                Line(68,foot,(width-132)*time.Second/59f,accent,4);
                Number(time.ToString("ss",Inv),width-17,foot,20,White,42,1);
            }
            else Label(time.Year.ToString(Inv),width-15,foot,15,Soft,62,1);
        }
        void PhotoClock(DateTime time)
        {
            // Preserve a large unobstructed area for a personal photo.
            if(!wall)
            {
                float r=Math.Min(width,height)*.28f;
                Circle(width*.73f,height*.34f,r,Color.FromArgb(85,horizon));
                for(int i=0;i<11;i++)
                    Arc(width*.71f-i*1.5f,height*.34f+i*1.4f,r+i*3.7f,-123+i*5,174,Color.FromArgb(115-i*8,accent),1.2f);
            }
            float h=height-85;
            Label(Period(time),19,h-44,14,accent,40,-1);
            Number(CoolerTheme.Clock(time,scene.TwelveHour,scene.Seconds),16,h,
                scene.Seconds?63:81,White,width-32,-1);
            Line(20,height-34,24,accent,3);
            Label(DateText(time),55,height-34,16,White,width-70,-1,false,true);
        }
        void Calendar(DateTime time)
        {
            int start=((int)new DateTime(time.Year,time.Month,1).DayOfWeek+6)%7;
            int days=DateTime.DaysInMonth(time.Year,time.Month),weeks=(days+start+6)/7;
            float header=tall?height*.32f:height*.30f;
            Label(time.ToString("yyyy  /  MM",Inv),16,header*.28f,14,accent,width*.47f,-1);
            Label(time.ToString("dddd",Chinese)+(scene.TwelveHour?"   "+Period(time):""),width-16,header*.28f,14,Soft,width*.46f,1,false,true);
            Number(TimeText(time),14,header*.72f,Math.Min(52,header*.59f),White,width-88,-1);
            if(scene.Seconds)Number(time.ToString("ss",Inv),width-17,header*.73f,23,accent,50,1);
            Line(16,header+5,width-32,Color.FromArgb(65,White),1);
            float cw=(width-24)/7f,ch=(height-header-14)/(weeks+1);
            for(int i=0;i<7;i++)
                Label("一二三四五六日"[i].ToString(),12+(i+.5f)*cw,header+7+ch*.5f,
                    Math.Min(14,ch*.53f),i>=5?accent:Soft,cw-3,0,false,true);
            for(int day=1;day<=days;day++)
            {
                int i=start+day-1;
                float x=12+(i%7+.5f)*cw,y=header+7+ch*(1.5f+i/7);
                bool today=day==time.Day;
                if(today)Circle(x,y,Math.Min(cw,ch)*.48f,accent);
                Number(day.ToString(Inv),x,y,Math.Min(17,ch*.66f),today?Dark:i%7>=5?accent:White,cw-3);
            }
        }
        void Orbit(DateTime time)
        {
            float x=width/2f,y=height/2f,r=Math.Min(width,height)*.44f;
            double fraction=scene.Seconds?time.Second/60.0:time.Minute/60.0;
            Arc(x,y,r,0,360,Color.FromArgb(38,White),7);
            Arc(x,y,r,-90,(float)fraction*360,accent,7);
            for(int i=0;i<60;i++)
                Radial(x,y,r-13,r-(i%5==0?19:15),i/60.0,i%5==0?accent:Color.FromArgb(96,Soft),1.6f);
            double a=fraction*Math.PI*2;
            Circle(x+(float)Math.Sin(a)*r,y-(float)Math.Cos(a)*r,4.3f,White);
            Label(time.ToString("ddd  dd  MMM",Inv).ToUpperInvariant(),x,y-r*.41f,14,accent,r*1.34f);
            Number(TimeText(time),x,y-1,r*.56f,White,r*1.47f);
            string bottom=scene.Seconds?time.ToString("ss",Inv):time.ToString("yyyy",Inv);
            Number(bottom+(scene.TwelveHour?"  "+Period(time):""),x,y+r*.41f,20,accent,r*1.08f);
        }
    }
}
