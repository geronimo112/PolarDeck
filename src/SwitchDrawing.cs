using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class SwitchView
    {
        static void RectPart(DrawingContext c,double x,double y,double w,double h,double radius,Brush fill,Pen line=null)
        {c.DrawRoundedRectangle(fill,line,new Rect(x,y,w,h),radius,radius);}
        static void Line(DrawingContext c,Pen p,double x1,double y1,double x2,double y2)
        {c.DrawLine(p,new Point(x1,y1),new Point(x2,y2));}
        static void Part(DrawingContext c,string path,Brush fill,Pen pen=null)
        {var g=Geometry.Parse(path);g.Freeze();c.DrawGeometry(fill,pen,g);}
        void TextAt(DrawingContext c,string text,double x,double y,double size,string color,bool bold=false,double align=.5)
        {
            var glyph=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(U.Typeface,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),
                size,U.B(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            c.DrawText(glyph,new Point(x-glyph.Width*align,y-.5*glyph.Height));
        }
        static LinearGradientBrush Metal(string left,string center,string right)
        {
            var brush=new LinearGradientBrush(U.B(left).Color,U.B(right).Color,0);
            brush.GradientStops.Add(new GradientStop(U.B(center).Color,.42));brush.Freeze();return brush;
        }
        void CrossSection(DrawingContext c)
        {
            var m=Motion;
            double travel=m.Depth/(double)m.Max*32;
            var edge=new Pen(U.B(U.Dark?"#788CA4":"#9AAEC2"),.9);
            var highlight=new Pen(U.B("#CBFFFFFF"),1.0);
            var shadow=new Pen(U.B(U.Dark?"#475976":"#738AA1"),.9);
            var glass=Metal(U.Dark?"#5F7089":"#CEDCE9",U.Dark?"#364357":"#F7FBFF",U.Dark?"#657B95":"#B3C5D6");
            var ledge=Metal("#96A9BD","#ECF5FF","#7992AB");
            var silver=Metal("#708091","#FFFFFF","#778597");
            var violet=Metal("#7862B1","#C9BDF7","#8371C8");
            var deep=new Pen(U.B("#64509B"),.9);
            c.DrawEllipse(U.B("#168091AA"),null,new Point(0,151),49,5);
            c.DrawEllipse(U.B("#1A617997"),null,new Point(0,150),35,3);
            // Cutaway of the upper housing, rear guides and bottom case.
            Part(c,"M-49,85 L-42,79 -31,54 Q-30,51 -24,51 L24,51 Q30,51 31,54 L42,79 49,85 L49,95 -49,95 Z",glass,edge);
            Part(c,"M-31,56 L-23,47 23,47 31,56 25,62 -25,62 Z",ledge,edge);
            c.DrawEllipse(U.B("#66637991"),null,new Point(0,56),22,5);
            Part(c,"M-43,94 L43,94 40,128 31,139 -31,139 -40,128 Z",glass,edge);
            RectPart(c,-28,68,56,59,4,U.B(U.Dark?"#212D3C":"#E7F0F8"),shadow);
            RectPart(c,-21,74,42,49,3,U.B(U.Dark?"#2E3E51":"#F4F8FC"));
            RectPart(c,-9,108,18,24,3,ledge,edge);
            // The exposed, cruciform stem and magnet travel as one piece.
            c.PushTransform(new TranslateTransform(0,travel));
            RectPart(c,-13,29,26,43,3,violet,deep);
            RectPart(c,-18,53,36,13,2,violet,deep);
            RectPart(c,-10,55,20,3,1,U.B("#AAE5DEFF"));
            RectPart(c,-7,70,14,24,2,Metal("#637084","#D7DDE7","#737E8F"),shadow);
            RectPart(c,-6,88,12,5,1,U.B("#7361BB"));
            Part(c,"M-17,18 L-6,21 -6,25 6,25 6,21 17,18 17,41 7,44 7,48 -7,48 -7,44 -17,41 Z",violet,deep);
            Part(c,"M-6,24 L6,24 6,48 -6,48 Z",U.Gradient("#D4C6FF","#AB95E9",90),deep);
            Part(c,"M6,24 L10,20 17,18 17,41 10,44 6,47 Z",U.B("#8773C3"));
            Part(c,"M-6,10 L6,10 6,15 17,15 17,21 6,21 6,26 -6,26 -6,21 -17,21 -17,15 -6,15 Z",U.Gradient("#F6EFFF","#BAA6EF",90),deep);
            Line(c,highlight,-5,11,5,11);Line(c,highlight,-16,16,-5,16);
            RectPart(c,-19,66,38,6,2,violet,deep);
            c.Pop();
            for(int i=-1;i<=1;i+=2)
            {
                int x=i*35;
                RectPart(c,x-3.5,79,7,44,2,glass,edge);
                RectPart(c,x-4.5,97,9,9,1,ledge,edge);
                Line(c,highlight,x-2,82,x-2,95);
                RectPart(c,i*21-3,137,6,8,1.5,ledge,edge);
            }
            // Spring, front lips, latches and a small sensor below the magnet.
            double start=73+travel,pitch=(126-start)/6;
            var back=new Pen(U.B("#7B8EA2"),1.6);
            var wire=new Pen(silver,2.25);
            var rim=new Pen(U.B("#65788D"),3.05);
            for(int i=0;i<6;i++)
            {
                double y=start+i*pitch;
                Line(c,back,15,y,-15,y+pitch*.5);
                Line(c,rim,-15,y+pitch*.5,15,y+pitch);
                Line(c,wire,-15,y+pitch*.5,15,y+pitch);
            }
            RectPart(c,-29,56,12,10,2,glass,edge);
            RectPart(c,17,56,12,10,2,glass,edge);
            RectPart(c,-50,87,100,7,2,U.B("#55ABC7E3"),edge);
            Line(c,highlight,-48,88,48,88);
            RectPart(c,-36,126,72,11,2.8,glass,edge);
            RectPart(c,-13,130,26,5,1.5,U.B(U.Dark?"#263547":"#6B7587"));
            RectPart(c,-8,131,16,2.5,1,U.B(m.Pressed?"#68E1AC":"#B6C3D5"));
            Line(c,highlight,-32,127,32,127);
        }
        static string ContinuousInk{get{return U.Dark?"#CAB5FF":"#6941B8";}}
        static string ContinuousWash{get{return U.Dark?"#3B3055":"#EFE9FC";}}
        internal int? UpPreview,DownPreview,DeadPreview;
        const double Top=16;
        double Bottom{get{return ActualHeight-16;}}
        internal double ScaleX{get{return ActualWidth*.46;}}
        protected override bool VerticalScale{get{return true;}}
        protected override double Length{get{return Bottom-Top;}}
        protected override double Domain{get{return Motion==null?1:Motion.Max;}}
        protected override int Initial{get{return Motion==null?Original:Motion.Ap;}}
        int ApValue{get{return Sliding?Showing:Initial;}}
        internal double Level(int n){return Top+Math.Max(0,Math.Min(1,n/Domain))*Length;}
        internal Rect Handle
        {
            get
            {
                double left=ScaleX+Math.Min(35,ActualWidth*.113);
                return new Rect(left,Level(ApValue)-14,Math.Max(1,Math.Min(125,ActualWidth-left-1)),28);
            }
        }
        protected override bool Hit(Point p)
        {
            if(Motion==null||Length<=1)return false;
            return (p.X>=ScaleX-26&&p.X<=Handle.Left+3&&p.Y>=1&&p.Y<=ActualHeight-1)||Handle.Contains(p);
        }
        protected override bool NumberAt(Point p){return Handle.Contains(p);}
        protected override bool AtThumb(Point p){return p.X>=ScaleX-3&&Math.Abs(p.Y-Level(ApValue))<=6;}
        protected override int At(Point p){return Snap((p.Y-Top)*Domain/Math.Max(1,Length));}

        void RapidBand(DrawingContext c,double x,double ap)
        {
            var m=Motion;
            double boundary=Sliding&&m.Rapid?(m.Continuous?0:ApValue/Domain):RangeEdge;
            double start=Top+boundary*Length,band=x+14;
            RectPart(c,band-6,Top,12,Length,5,U.B("Control"));
            if(start>Top+4)
                Line(c,new Pen(U.B("Off"),1){DashStyle=DashStyles.Dash},band,Top+1,band,start-1);
            if(start<Bottom-.01)
            {
                var fill=U.B(m.Continuous?(U.Dark?"#795ABF":"#BEAAF0"):(U.Dark?"#265E99":"#9FCBFB"));
                RectPart(c,band-6,start,12,Bottom-start,Math.Min(4,(Bottom-start)*.5),fill);
            }
            if(m.Rapid||boundary<.999)
            {
                RectPart(c,band-8,start-1.8,16,3.6,1.8,U.B(m.Continuous?ContinuousInk:"Blue"));
                if(Math.Abs(start-ap)>6)
                    Line(c,new Pen(U.B(m.Continuous?ContinuousInk:"Blue"),1.2),band+6,start,band+10,start);
            }
        }
        void DrawHandle(DrawingContext c)
        {
            var box=Handle;
            double a=box.Left,b=box.Top+14,w=box.Width;
            bool hot=(Hot||Sliding||IsKeyboardFocused)&&!Locked;
            string ink=Locked?"Dim":hot?"White":"Blue";
            string baseColor=Locked?"Control":hot?"Primary":"Surface";
            string line=Locked?"Off":hot?"Primary":U.Dark?"#4778A7":"#99C5F3";
            Line(c,new Pen(U.B(Locked?"Off":"Primary"),2.25),ScaleX+3,b,a+1,b);
            if(!Locked)c.DrawEllipse(U.B("Primary"),new Pen(U.B("Inset"),1),new Point(ScaleX+14,b),4.5,4.5);
            RectPart(c,a,b-12.5,w,28,8,U.B("#0A172743"));
            RectPart(c,a,b-14,w,28,8,U.B(baseColor),new Pen(U.B(line),1));
            if(!Locked)
            {
                for(int i=-1;i<=1;i++)
                    for(int j=0;j<2;j++)c.DrawEllipse(U.B(ink),null,new Point(a+10+j*4,b+i*4),.95,.95);
            }
            string label=Locked?"AP 自适应":(w<100?"":"AP  ")+Number(ApValue)+" mm";
            TextAt(c,label,a+w*.5+(Locked?0:7),b,w<100?11.5:12.5,ink,true);
        }
        void RangeNotes(DrawingContext c)
        {
            var m=Motion;
            var box=Handle;
            double x=box.X+box.Width*.5;
            bool top=box.Y+14>ActualHeight*.5;
            double center=top?Top+21:Bottom-21;
            double w=Math.Min(116,box.Width);
            if(Sliding)
            {
                var oldPen=new Pen(U.B("PlotIn"),1.1){DashStyle=DashStyles.Dot};
                double old=Level(m.Ap);
                if(Math.Abs(old-Level(ApValue))>5)Line(c,oldPen,ScaleX-9,old,box.Left-4,old);
                TextAt(c,Mixed?"原值不同":"原值  "+Number(m.Ap),x,center-8,11.5,"Dim");
                TextAt(c,"Esc 取消",x,center+12,11.5,"Dim");return;
            }
            if(!m.Rapid)
            {
                TextAt(c,"↑ RP 释放",x,center-9,11.5,"Dim");
                TextAt(c,Number(m.Rp)+" mm",x,center+10,12.5,"Orange",true);
                return;
            }
            var up=UpPreview??m.Up;
            var down=DownPreview??m.Down;
            var tint=m.Continuous?ContinuousInk:"Blue";
            RectPart(c,x-w*.5,center-30,w,20,5,U.B(m.Continuous?ContinuousWash:"BlueWash"));
            TextAt(c,m.Continuous?"CRT  全行程":"RT  从 AP 开始",x,center-20,w<96?10.5:11.5,tint,true);
            if(m.Adaptive)
            {
                TextAt(c,"自适应灵敏度",x,center+12,11.5,"Dim");
                return;
            }
            Action<double,bool,string,string> line=delegate(double offset,bool active,string text,string color){
                if(active)RectPart(c,x-w*.5,center+offset-10,w,20,5,U.B(color=="Green"?"GreenWash":"OrangeWash"));
                TextAt(c,text,x,center+offset,w<98?10.5:11.5,color,active);
            };
            line(2,m.Pressed||UpPreview.HasValue,"↑ 抬起  "+Number(up),"Orange");
            line(23,m.Armed&&!m.Pressed||DownPreview.HasValue,"↓ 再按  "+Number(down),"Green");
        }
        internal Rect StateBadge
        {
            get
            {
                // The bottom tick has a two-decimal label. Reserve its width
                // and an extra gap even when the window shows a scrollbar.
                double center=ActualWidth*.177;
                double half=Math.Min(39,Math.Max(0,ScaleX-42-center));
                return new Rect(center-half,ActualHeight-24,half*2,22);
            }
        }
        protected override void OnRender(DrawingContext c)
        {
            var m=Motion;
            if(m==null||ActualWidth<180||ActualHeight<125)return;
            double width=ActualWidth,h=ActualHeight;
            c.DrawRectangle(U.B("Clear"),null,new Rect(0,0,width,h));
            double factor=Math.Min(Math.Min(width/287,h/178),1.06);
            var badge=StateBadge;
            double left=badge.Left+badge.Width/2,x=ScaleX;
            c.PushTransform(new TranslateTransform(left,(h-23-157*factor)*.5));
            c.PushTransform(new ScaleTransform(factor,factor));CrossSection(c);c.Pop();c.Pop();
            string state=m.Pressed?"Green":m.Armed?"Blue":"Dim";
            RectPart(c,badge.Left,badge.Top,badge.Width,badge.Height,11,U.B(m.Pressed?"GreenWash":m.Armed?"BlueWash":"Surface"));
            TextAt(c,m.State,left,h-13,12,state,true);
            var major=new Pen(U.B("PlotIn"),1);
            var minor=new Pen(U.B("Off"),1);
            RectPart(c,x-2,Top,4,Length,2,U.B("RailBase"));
            RectPart(c,x-2,Top,4,Math.Max(0,Level(m.Depth)-Top),2,U.B(m.Pressed?"Green":"Primary"));
            for(int i=0;i<m.Max;i+=10)
            {
                bool big=i%50==0;
                Line(c,big?major:minor,x-(big?11:7),Level(i),x-4,Level(i));
                if(big&&m.Max-i>35&&i%100==0)
                    TextAt(c,(i/100).ToString(),x-14,Level(i),11.5,"Dim",false,1);
            }
            Line(c,major,x-11,Bottom,x-4,Bottom);
            TextAt(c,Number(m.Max),x-12,Bottom,10.5,"Dim",false,1);
            int dead=DeadPreview??m.Dead;
            if(dead>0)RectPart(c,x-3,Level(m.Max-dead)-1,6,Math.Max(2,Bottom-Level(m.Max-dead)+1),1,U.B(U.Dark?"#FFBB66":"#E08A1C"));
            double ap=Level(ApValue);
            RapidBand(c,x,ap);
            if(!m.Rapid)Line(c,new Pen(U.B("Orange"),1.5),x+5,Level(Sliding?Made68.Release(ApValue):m.Rp),x+19,Level(Sliding?Made68.Release(ApValue):m.Rp));
            if(Limit>0&&Limit<Domain&&Allowed)
            {
                double bound=Level(Limit);
                RectPart(c,x+8,bound,12,Bottom-bound,3,U.B(U.Dark?"#9F37373D":"#ACDDDDE3"));
            }
            if(!Sliding&&(m.Armed||m.Pressed)&&!m.Adaptive)
            {
                double next=Level(m.Next);
                var ink=U.B(m.Pressed?"Orange":"Green");
                Line(c,new Pen(ink,1.8),x-10,next,x+22,next);
                c.DrawEllipse(ink,new Pen(U.B("Inset"),1),new Point(x+22,next),3.5,3.5);
            }
            c.DrawEllipse(U.B("Surface"),new Pen(U.B(m.Pressed?"Green":"Primary"),2.3),new Point(x,Level(m.Depth)),5,5);
            RangeNotes(c);DrawHandle(c);
        }
    }
}
