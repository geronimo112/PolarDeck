using System;
using System.Drawing;

namespace NT1Desk
{
    internal sealed partial class CoolerCanvas
    {
        const int Samples=32;
        readonly CoolerStats[] history=new CoolerStats[Samples];
        int historyCount;
        CoolerStats lastSample;

        internal void Remember(CoolerStats stats)
        {
            // Animated backdrops render many times per sensor sample.
            if(lastSample!=stats)
            {
                Array.Copy(history,1,history,0,Samples-1);history[Samples-1]=lastSample=stats;
                if(historyCount<Samples)historyCount++;
            }
        }
        void SystemFace(DateTime time,CoolerStats stats)
        {
            Remember(stats);
            switch(scene.SystemStyle)
            {
                case 1:Twin(stats,time);break;
                case 2:Matrix(stats,time);break;
                case 3:Trends(stats,time);break;
                case 4:Bars(stats,time);break;
                case 5:Focus(stats,time);break;
                default:Overview(stats,time);break;
            }
        }
        void Title(string name,DateTime time)
        {
            Label(name,16,22,15,accent,width-123,-1);
            Number(time.ToString("HH:mm:ss",Inv),width-16,22,17,Soft,92,1);
        }
        void Meter(string label,int value,float x,float y,float length)
        {
            Label(label,x,y,17,Soft,60,-1);
            Number(Value(value,"%"),x+length,y,23,White,length-70,1);
            Line(x+2,y+22,length-4,Color.FromArgb(42,White),6);
            if(value>0)Line(x+2,y+22,(length-4)*Math.Min(100,value)/100f,accent,6);
        }
        void Overview(CoolerStats s,DateTime time)
        {
            Title("GPU",time);
            int m=tall?17:20;
            Number(Value(s.Degrees,"°C"),m-3,tall?height*.24f:height*.315f,tall?54:64,White,tall?width-2*m:width-126,-1);
            if(tall)Meter("GPU",s.Gpu,m,height*.422f,width-2*m);
            else
            {
                int x=width-88,y=(int)(height*.37f);
                for(int i=0;i<14;i++)
                {
                    int h=6+i*3;
                    Fill(x+i*5,y-h,3,h,s.Gpu>=0&&i*100<s.Gpu*14?accent:Color.FromArgb(50,White));
                }
                Number(Value(s.Gpu,"%"),width-m,y+16,17,accent,80,1);
            }
            Meter("CPU",s.Cpu,m,tall?height*.62f:height*.57f,width-2*m);
            Meter("RAM",s.Ram,m,height-43,width-2*m);
        }
        void Gauge(string name,int value,float x,float y,float r,Color color)
        {
            Arc(x,y,r,138,264,Color.FromArgb(43,White),r*.137f);
            if(value>0)Arc(x,y,r,138,2.64f*value,color,r*.137f);
            for(int i=0;i<=10;i++)
                Radial(x,y,r*.80f,r*.86f,(228+26.4*i)/360.0,Color.FromArgb(155,Soft),1.2f);
            Number(Value(value,"%"),x,y-r*.06f,r*.51f,White,r*1.52f);
            Label(name,x,y+r*.63f,Math.Max(13,r*.245f),color,r*1.1f);
        }
        void Twin(CoolerStats s,DateTime time)
        {
            Title("SYSTEM",time);
            float cy=(height-16)*.49f,r=Math.Min(width*.193f,height*.246f);
            Gauge("CPU",s.Cpu,width*.268f,cy,r,accent);
            Gauge("GPU",s.Gpu,width*.732f,cy,r,Mix(White,accent,.48f));
            float y=height-(tall?72:48);
            Line(16,y,width-32,Color.FromArgb(62,White),1);
            for(int i=0;i<2;i++)
            {
                float x=width*(i==0?.265f:.735f);
                float mid=(height+y)/2;
                Label(i==0?"RAM":"GPU",x-14,mid,14,Soft,40,1);
                Number(i==0?Value(s.Ram,"%"):Value(s.Degrees,"°C"),x-6,mid,19,White,width*.21f,-1);
            }
        }
        void Matrix(CoolerStats s,DateTime time)
        {
            Title("MONITOR",time);
            float cw=(width-36)/2f,ch=(height-64)/2f;
            for(int i=0;i<4;i++)
            {
                float x=13+(i%2)*(cw+10),y=41+(i/2)*(ch+10);
                Color tint=i==3?accent:White;
                Fill(x,y,cw,ch,wall?Color.FromArgb(133,Dark):i==3?Color.FromArgb(62,horizon):Color.FromArgb(25,White),12);
                int value=i==0?s.Cpu:i==1?s.Ram:i==2?s.Gpu:s.Degrees;
                Label(i==0?"CPU":i==1?"RAM":i==2?"GPU":"GPU  °C",x+12,y+ch*.24f,14,accent,cw-22,-1);
                Number(Value(value,i==3?"°C":"%"),x+10,y+ch*.62f,Math.Min(43,ch*.48f),tint,cw-20,-1);
                if(i<3)
                {
                    Line(x+13,y+ch-9,cw-26,Color.FromArgb(35,White),2.5f);
                    if(value>0)Line(x+13,y+ch-9,(cw-26)*value/100f,accent,2.5f);
                }
            }
        }
        void Trends(CoolerStats s,DateTime time)
        {
            Title("LIVE",time);
            float h=(height-80)/2f;
            for(int row=0;row<2;row++)
            {
                float top=40+h*row,x=width*.335f,w=width-17-x;
                Color color=row==0?accent:Mix(White,accent,.33f);
                Label(row==0?"CPU":"GPU",16,top+h*.23f,15,color,x-22,-1);
                Number(Value(row==0?s.Cpu:s.Gpu,"%"),14,top+h*.59f,29,White,x-21,-1);
                for(int i=0;i<4;i++)Line(x,top+h*(.12f+i*.23f),w,Color.FromArgb(40,Soft),1);
                PointF? prev=null;
                for(int i=Samples-historyCount;i<Samples;i++)
                {
                    int v=row==0?history[i].Cpu:history[i].Gpu;
                    if(v<0){prev=null;continue;}
                    var point=new PointF(x+w*i/(Samples-1),top+h*(.81f-.69f*v/100));
                    if(prev.HasValue)Stroke(prev.Value.X,prev.Value.Y,point.X,point.Y,color,2.5f);
                    if(i==Samples-1||!prev.HasValue)Circle(point.X,point.Y,i==Samples-1?3.4f:1.4f,color);
                    prev=point;
                }
            }
            Line(16,height-40,width-32,Color.FromArgb(55,White),1);
            Label("RAM   "+Value(s.Ram,"%"),16,height-20,16,Soft,width*.43f,-1);
            Label("GPU   "+Value(s.Degrees,"°C"),width-16,height-20,16,accent,width*.43f,1);
        }
        void Bars(CoolerStats s,DateTime time)
        {
            Title("LOAD",time);
            float h=(height-86)/3f;
            for(int j=0;j<3;j++)
            {
                int value=j==0?s.Cpu:j==1?s.Gpu:s.Ram;
                float y=40+h*j+h*.23f;
                Label(j==0?"CPU":j==1?"GPU":"RAM",17,y,16,Soft,82,-1);
                Number(Value(value,"%"),width-17,y,21,White,width*.6f,1);
                int count=width<280?24:32;
                float step=(width-32f)/count;
                for(int i=0;i<count;i++)
                {
                    Color c=i*100<value*count?Mix(accent,White,.48f*i/count):Color.FromArgb(41,White);
                    Fill(16+i*step,y+h*.33f,step-2,Math.Min(16,h*.24f),c,1.5f);
                }
            }
            Label("GPU  TEMP",16,height-25,14,accent,width*.5f,-1);
            Number(Value(s.Degrees,"°C"),width-16,height-25,23,White,width*.46f,1);
        }
        void Focus(CoolerStats s,DateTime time)
        {
            float x=width/2f,y=height*.377f,r=Math.Min(width*.369f,height*.302f);
            Arc(x,y,r,147,246,Color.FromArgb(46,White),8);
            if(s.Cpu>0)Arc(x,y,r,147,s.Cpu*2.46f,accent,8);
            for(int i=0;i<=32;i++)
                Radial(x,y,r+10,r+(i%4==0?15:12),(237+246.0*i/32)/360,Color.FromArgb(140,accent),1.3f);
            Label("CPU",x,y-r*.46f,16,accent,65);
            Number(Value(s.Cpu,"%"),x,y+r*.05f,r*.61f,White,r*1.68f);
            Label(time.ToString("HH:mm:ss",Inv),x,y+r*.54f,15,Soft,r*1.15f);
            float bottom=height*.714f;
            Line(15,bottom,width-30,Color.FromArgb(54,White),1);
            for(int i=0;i<3;i++)
            {
                float center=width*(i+.5f)/3;
                Label(i==0?"RAM":i==1?"GPU":"GPU °C",center,bottom+(height-bottom)*.29f,13,accent,width*.29f);
                Number(i==0?Value(s.Ram,"%"):i==1?Value(s.Gpu,"%"):Value(s.Degrees,"°C"),
                    center,bottom+(height-bottom)*.66f,22,White,width*.29f);
            }
        }
    }
}
