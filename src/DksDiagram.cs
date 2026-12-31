using System;
using System.Windows;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed class DksDiagram : EditorTrack
    {
        readonly SuperKey rule;
        readonly int span;
        readonly bool absolute;
        internal DksDiagram(SuperKey item,int range,bool direct):base(68,"DKS 行程和四个触发位置")
        {
            rule=item;span=range;absolute=direct;
            ToolTip="按下经过浅触、深触，抬起按相反顺序返回。图中位置与下方四列对应，横向表示阶段顺序。";
        }
        internal void Reset(){InvalidateVisual();}
        internal void Select(int column){Mark(column<0?-1:.25+column/6.0);}
        protected override void Draw(DrawingContext g)
        {
            int bottom=absolute?rule.Second:span-rule.Second;
            bool ordered=rule.First<bottom&&bottom<=span;
            if(Position>=0)g.DrawRoundedRectangle(U.B("BlueWash"),null,new Rect(W*(Position-1.0/12)+3,0,W/6-6,H),5,5);
            double top=13,deep=H-10,depth=deep-top;
            double start=top+depth*Clamp(rule.First/(double)span);
            double end=top+depth*Clamp(bottom/(double)span);
            var stages=new[]{new Point(W*.139,top),new Point(W*.25,start),new Point(W*5/12,end),new Point(W*.5,deep),
                new Point(W*7/12,end),new Point(W*.75,start),new Point(W*.861,top)};
            double a=start,b=end;
            if(Math.Abs(b-a)<19){double mid=Math.Min(deep-9,Math.Max(top+9,(a+b)/2));a=mid-9;b=mid+9;}
            Label(g,(rule.First*.01).ToString("0.0")+" mm",17,a,12,"Blue",true);
            Label(g,(bottom*.01).ToString("0.0")+" mm",17,b,12,"Green",true);
            Label(g,ordered?"":"深度冲突",W*.924,H*.5,11.5,"Orange",false,.5);

            Line(g,W*.105,start,W*.895,start,"Divider");
            Line(g,W*.105,end,W*.895,end,"Divider");
            var fill=new StreamGeometry();
            using(var path=fill.Open())
            {
                path.BeginFigure(stages[0],true,true);
                for(int i=1;i<stages.Length;i++)path.LineTo(stages[i],true,false);
            }
            g.DrawGeometry(U.Gradient(U.Dark?"#204989FA":"#124989FA",U.Dark?"#544989FA":"#394989FA",90),null,fill);
            for(int i=0;i<stages.Length-1;i++)
            {
                var p=stages[i];var q=stages[i+1];
                Line(g,p.X,p.Y,q.X,q.Y,i<3?"Blue":"Green",2.3);
            }
            var markers=new[]{1,2,4,5};
            for(int i=0;i<4;i++)
            {
                var p=stages[markers[i]];
                var ink=U.B(i<2?"Primary":"#008569");
                Line(g,p.X,p.Y+8,p.X,H-2,"Divider");
                g.DrawEllipse(ink,new Pen(U.B("Surface"),1.2),p,9.6,9.6);
                Label(g,(i+1).ToString(),p.X,p.Y-.3,11,"White",true,.5);
            }
        }
    }
}
