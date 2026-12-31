using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed class MacroPlan
    {
        internal sealed class Note
        {
            internal int Key,Start,End,Lane,Index,Release=-1;
            internal bool Error,Wheel;
        }
        internal readonly List<Note> Notes=new List<Note>();
        internal readonly int[] Times;
        internal int Total,Lanes;
        internal MacroPlan(List<Stroke> steps,int? interval)
        {
            Times=new int[steps.Count];
            var held=new Dictionary<int,Note>();
            var lanes=new List<int>();
            for(int i=0;i<steps.Count;i++)
            {
                var step=steps[i];
                int delay=interval??step.Delay;
                Times[i]=Total;
                Note current;
                if(step.State==2&&held.TryGetValue(step.Key,out current))
                {
                    current.End=Total;current.Release=i;held.Remove(step.Key);lanes[current.Lane]=Total;
                }
                else
                {
                    int lane=lanes.FindIndex(t=>t<=Total);
                    if(lane<0){lane=lanes.Count;lanes.Add(0);}
                    bool wheel=step.State==3;
                    bool error=!wheel&&(step.State!=1||held.ContainsKey(step.Key));
                    var note=new Note{Key=step.Key,Start=Total,Lane=lane,Index=i,Error=error,Wheel=wheel};
                    if(error||wheel)lanes[lane]=note.End=Total+Math.Max(1,delay);
                    else{lanes[lane]=int.MaxValue;held.Add(step.Key,note);}
                    Notes.Add(note);
                }
                // A wheel step contains an impulse and a return-to-zero report.
                Total+=delay*(step.State==3?2:1);
            }
            foreach(var note in held.Values){note.End=Total;note.Error=true;}
            Lanes=lanes.Count;
        }
    }

    internal sealed class MacroTimeline : EditorTrack
    {
        readonly List<Stroke> rows;
        readonly SuperKey rule;
        MacroPlan plan;
        bool RandomGap{get{return rule!=null&&rule.Style==1;}}
        int selected=-1;
        internal MacroTimeline(List<Stroke> actions,SuperKey macro=null):base(67,"动作时间轴")
        {
            rows=actions;rule=macro;Reset();
            ToolTip="彩条表示按键保持时间，空白表示间隔。移到下方动作上查看对应位置。";
        }
        internal void Select(int index)
        {
            if(index>=rows.Count)index=-1;
            selected=index;int max=Math.Max(1,plan.Total);
            Mark(index<0?-1:plan.Times[index]/(double)max);
            InvalidateVisual();
        }
        internal void Reset()
        {
            plan=new MacroPlan(rows,RandomGap?(rule.Min+rule.Max)/2:(int?)null);
            Height=50+Math.Max(1,Math.Min(5,plan.Lanes))*20;
            Select(selected);
        }
        static string Time(int ms){return ms<1000?ms+" ms":(ms/1000.0).ToString("0.###")+" s";}
        protected override void Draw(DrawingContext g)
        {
            int max=Math.Max(1,plan.Total);
            double left=16,width=W-left*2;
            Func<double,double> x=t=>left+width*t/max;
            bool error=plan.Notes.Any(n=>n.Error);
            string caption=error?"橙色动作缺少配对的按下或松开":
                selected<0?"动作时间轴":(selected+1).ToString("00")+"     "+Desk.CodeName(rows[selected].Key)+"   "+
                (rows[selected].State==1?"按下":rows[selected].State==2?"松开":"滚动")+"    ·    "+Time(plan.Times[selected]);
            Label(g,caption,15,14,12.5,error?"Orange":selected<0?"Muted":"Blue",true,0,W-220);
            string summary=(RandomGap?"平均一轮  ":"一轮  ")+Time(plan.Total);
            Label(g,summary,W-15,14,12,"Muted",false,1);
            for(int q=0;q<=4;q++)
            {
                double tick=x(max*q*.25);
                Line(g,tick,28,tick,H-21,"Divider");
                Label(g,Time((int)Math.Round(plan.Total*q*.25)),tick,H-12,10.5,"Dim",false,q==0?0:q==4?1:.5);
            }
            foreach(var note in plan.Notes)
            {
                double start=x(note.Start),end=Math.Min(W-left,x(note.End));
                bool on=selected==note.Index||selected==note.Release&&selected>=0;
                int lane=note.Lane;
                double pitch=(H-50)/Math.Max(1,plan.Lanes);
                double y=28+lane*pitch;
                string fill=note.Error?"Orange":lane==0?"Primary":lane==1?"#0B8A78":"#8852D0";
                double span=Math.Max(2,end-start-1);
                if(!on)g.PushOpacity(selected<0?.84:.45);
                double height=Math.Max(1,pitch-2);
                g.DrawRoundedRectangle(U.B(fill),null,new Rect(start,y,span,height),3.5,3.5);
                if(span>16&&height>=11)Label(g,Desk.CodeName(note.Key),start+span*.5,y+height*.5,11,"White",true,.5,span-5);
                if(!on)g.Pop();
            }
            if(Position>=0)
            {
                double pos=x(Position*max);Line(g,pos,26,pos,H-21,"Ink",1.6);
                g.DrawEllipse(U.B("Ink"),null,new Point(pos,26),2.8,2.8);
            }
        }
    }
}
