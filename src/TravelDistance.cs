using System;
using System.Windows;
using System.Windows.Media;

namespace NT1Desk
{
    // A distance is measured from a reversal (RT) or from the bottom (DZ).
    // Neither value is an absolute position on the actuation ruler.
    internal sealed class TravelDistance : KeyDial
    {
        readonly string accent;
        internal TravelDistance(string key,bool joined)
        {
            accent=key=="dead"?(U.Dark?"#FFB961":"#CB721C"):joined?"Blue":key=="up"?"Orange":"Green";
            Height=key=="dead"?34:joined?29:26;
        }
        protected override bool Hit(Point p)
        {return p.X>=0&&p.Y>=0&&p.X<=ActualWidth&&p.Y<=ActualHeight;}
        protected override bool AtThumb(Point p){return Math.Abs(p.X-X(Original))<8;}
        protected override int At(Point p)
        {return Snap(First+(p.X-11)*Domain/Math.Max(1,Length));}
        double X(double n)
        {return 11+Math.Max(0,Math.Min(1,(n-First)/Math.Max(1,Domain)))*Length;}
        protected override void OnRender(DrawingContext c)
        {
            if(ActualWidth<40||Domain<=0)return;
            bool dead=Field=="dead";
            var ink=U.B(IsEnabled?accent:"Off");
            double y=ActualHeight*.5,x=X(Showing);
            c.DrawRectangle(U.B("Clear"),null,new Rect(0,0,ActualWidth,ActualHeight));
            c.DrawRoundedRectangle(U.B("RailBase"),null,new Rect(11,y-2,Length,4),2,2);
            if(!Mixed||Sliding)c.DrawRoundedRectangle(ink,null,new Rect(11,y-2,x-11,4),2,2);
            if(dead)
            {
                for(int i=First;i<=Limit;i+=Step)
                {
                    double tx=X(i),r=i%5==0?6:4;
                    c.DrawRoundedRectangle(i<=Showing&&(!Mixed||Sliding)?ink:U.B("Off"),null,new Rect(tx-1,y-r,2,2*r),1,1);
                }
            }
            else
            {
                for(int i=20;i<Limit;i+=20)
                    c.DrawEllipse(U.B("Inset"),null,new Point(X(i),y),.95,.95);
            }
            if(Sliding&&Original!=Showing&&!Mixed)c.DrawEllipse(U.B("Surface"),new Pen(U.B("Dim"),1),new Point(X(Original),y),3,3);
            if(Mixed&&!Sliding)
            {
                // A mixed selection has no single thumb position to highlight.
                if(IsKeyboardFocused)c.DrawRoundedRectangle(ink,null,new Rect(11,y-1,Length,2),1,1);
                return;
            }
            bool active=Hot||Sliding||IsKeyboardFocused;
            c.DrawEllipse(U.B("#131C2D43"),null,new Point(x,y+1.5),10.5,10.5);
            c.DrawEllipse(U.B("Surface"),new Pen(ink,active?2.2:1.5),new Point(x,y),9.1,9.1);
            c.DrawEllipse(ink,null,new Point(x,y),active?4.5:2.6,active?4.5:2.6);
        }
    }
}
