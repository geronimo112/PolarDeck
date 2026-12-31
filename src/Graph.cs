using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed class History
    {
        public readonly List<Sample> Series=new List<Sample>(1300);
        public double LastTime {get{return Series.Count==0 ? -1 : Series[Series.Count-1].Time;}}
        public int Stage {get{return Series.Count==0?-1:Series[Series.Count-1].Stage;}}
        public bool BetweenSegments {get;private set;}
        public void Separate(){BetweenSegments=Series.Count>0;}
        public void Clear(){Series.Clear();BetweenSegments=false;}
        public void Add(Sample p)
        {
            if(Series.Count>0 && (Stage!=p.Stage || LastTime>p.Time || p.Time-LastTime>(BetweenSegments?4:2)))Clear();
            p.StartsSegment=BetweenSegments&&Series.Count>0;
            BetweenSegments=false;
            Series.Add(p);
            if(Series.Count>1500)Series.RemoveRange(0,300);
            if(Series.Count>1 && p.Time-Series[0].Time>35)Series.RemoveAll(a=>p.Time-a.Time>32);
        }
    }

    // Variable spacing: a single continuous graph shows speech, the gate threshold, and the noise floor.
    internal static class LevelScale
    {
        internal static readonly int[] SpeechTicks={0,-6,-12,-18,-24,-36,-48,-60,-84,-108};
        internal static readonly int[] FullTicks={0,-12,-24,-36,-48,-60,-84,-108};
        internal static double Fraction(double db,bool speech)
        {
            double depth=Math.Max(0,Math.Min(108,-db));
            if(speech)
            {
                if(depth<=24)return depth*.60/24;
                if(depth<=60)return .60+(depth-24)*.24/36;
                return .84+(depth-60)*.16/48;
            }
            return depth<=60 ? depth*.76/60 : .76+(depth-60)*.24/48;
        }
        internal static double Decibels(double t,bool speech)
        {
            t=Math.Max(0,Math.Min(1,t));
            if(speech)
            {
                if(t<=.60)return -24*t/.60;
                if(t<=.84)return -24-36*(t-.60)/.24;
                return -60-48*(t-.84)/.16;
            }
            return t<=.76 ? -60*t/.76 : -60-48*(t-.76)/.24;
        }
    }

    // A continuous scale with a readable linear region around both gate thresholds.
    // All levels remain visible. The anchor depends only on settings, never on audio.
    internal sealed class GateScale
    {
        public readonly int Upper,Lower;
        public readonly int[] Ticks;
        readonly double topSpan,midSpan;
        public GateScale(double threshold,double gap,bool guide)
        {
            int centre=(int)Math.Round((-threshold+gap*.5)/2)*2;
            Upper=Math.Max(0,centre-8);Lower=Upper+16;
            topSpan=Upper==0?0:Upper<10?.10:guide&&Upper>=20?.38:.18;
            midSpan=.82-topSpan;
            var ticks=new List<int>{0};
            if(guide&&Upper>=20)
            {
                int step=Upper<=34?6:12;
                for(int t=step;t<=Upper-step;t+=step)ticks.Add(-t);
            }
            else if(Upper>=18)ticks.Add(-2*(int)Math.Round(Upper/4.0));
            for(int d=Upper;d<=Lower;d+=4)if(d>0)ticks.Add(-d);
            ticks.Add(-4*(int)Math.Round((108+Lower)/8.0));ticks.Add(-108);
            Ticks=ticks.ToArray();
        }
        public bool Contains(double open,double gap)
        {
            return (Upper==0||-open>=Upper+2)&&-open+gap<=Lower-2;
        }
        public double Fraction(double db)
        {
            double d=Math.Max(0,Math.Min(108,-db));
            if(d<Upper)return d*topSpan/Upper;
            if(d<=Lower)return topSpan+(d-Upper)*midSpan/16;
            return .82+(d-Lower)*.18/(108-Lower);
        }
        public double Decibels(double fraction)
        {
            double t=Math.Max(0,Math.Min(1,fraction));
            if(t<topSpan)return -Upper*t/topSpan;
            if(t<=.82)return -Upper-(t-topSpan)*16/midSpan;
            return -Lower-(t-.82)*(108-Lower)/.18;
        }
    }

    internal sealed class LevelPlot : FrameworkElement
    {
        public History Data;
        public double Seconds=12;
        public bool Paused,Pending,Active,Muted,Online,ShowThreshold=true;
        public double Threshold=-45,Gap=4;
        public Action<double> Change;
        public Action EndDrag;
        public bool Comp,Guide,GateFocus;
        GateScale axis,gridAxis;
        internal GateScale GateAxis {get{return axis;}}
        public void AnchorGate(bool sliding)
        {
            if(!GateFocus||!ShowThreshold){axis=null;return;}
            double gap=Comp?0:Gap;
            if(axis==null||(!Dragging&&!sliding&&!axis.Contains(Threshold,gap)))
                axis=new GateScale(Threshold,gap,Guide);
        }
        DrawingGroup gridLayer;
        double gridW,gridH,gridSec,gridScale;
        bool gridPaused,gridGuide;
        Pen inPen,outPen;
        Brush inFill,outFill;
        public bool Dragging {get;private set;}
        public int Stage=-1;
        public string EmptyText;
        const double Left=38,Top=12;
        double Wide {get{return Math.Max(1,ActualWidth-Left-(axis==null||Comp?12:90));}}
        double Tall {get{return Math.Max(1,ActualHeight-Top-25);}}
        internal double Y(double db) {return Top+Tall*(axis==null?LevelScale.Fraction(db,Guide):axis.Fraction(db));}
        // Clip quieter samples rather than drawing a fictitious line along the lower limit.
        double TraceY(double db) {return db<-108?Top+Tall+8:Y(db);}
        internal double Value(double y)
        {
            double f=(y-Top)/Tall;
            double db=axis==null?LevelScale.Decibels(f,Guide):axis.Decibels(f);
            return Math.Max(-60,Math.Min(Comp?0:-1,Math.Round(db*10)/10));
        }
        double X(double t,double now){return Left+Wide*(1-(now-t)/Seconds);}
        const double HandleRadius=12;
        double offset;
        static readonly Typeface face=new Typeface(U.Typeface,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        static readonly Typeface strong=new Typeface(U.Typeface,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly CultureInfo culture=CultureInfo.GetCultureInfo("zh-CN");
        public LevelPlot()
        {
            QueryCursor+=QueryHandle;
            Focusable=true;
            SnapsToDevicePixels=false;UseLayoutRounding=false;
            AutomationProperties.SetName(this,"实时电平图。拖动实线或按上下方向键调整阈值");
        }
        void DrawText(DrawingContext c,string s,double x,double y,double size,string color,bool bold=false,double anchor=0)
        {
            var t=new FormattedText(s,culture,FlowDirection.LeftToRight,bold?strong:face,size,U.B(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            c.DrawText(t,new Point(x-anchor*t.Width,y-t.Height/2));
        }
        static Pen PenFor(string color,double width,bool dotted=false)
        {
            var p=new Pen(U.B(color),width);
            p.LineJoin=PenLineJoin.Round;
            if(dotted)p.DashStyle=new DashStyle(new double[]{4,4},0);
            p.Freeze();return p;
        }
        static Brush TraceFill(string name,bool output)
        {
            Color a=U.B(name).Color;
            Color b=a;a.A=(byte)(output?(U.Dark?47:33):(U.Dark?27:19));b.A=0;
            var fill=new LinearGradientBrush(a,b,90);fill.Freeze();return fill;
        }
        void DrawTrace(DrawingContext c,double now,bool output)
        {
            var list=Data.Series;
            string color=output?"PlotOut":"PlotIn";
            var line=output?outPen:inPen;
            int start=list.Count-1;
            while(start>=0&&list[start].Time>now-Seconds)start--;
            if(start<0)start=0;
            int i=start;
            while(i<list.Count)
            {
                int j=i+1;
                while(j<list.Count&&!list[j].StartsSegment&&list[j].Time-list[j-1].Time<.18)j++;
                Point first=new Point(X(list[i].Time,now),TraceY(output?list[i].Output:list[i].Input));
                var g=new StreamGeometry();Point last=first;
                using(var ctx=g.Open())
                {
                    ctx.BeginFigure(new Point(first.X,Top+Tall+9),true,false);
                    ctx.LineTo(first,false,false);
                    for(int k=i+1;k<j;k++)
                    {
                        var p=new Point(X(list[k].Time,now),TraceY(output?list[k].Output:list[k].Input));
                        double dx=(p.X-last.X)*.34;
                        if(dx<1.42)ctx.LineTo(p,true,false);
                        else ctx.BezierTo(new Point(last.X+dx,last.Y),new Point(p.X-dx,p.Y),p,true,true);
                        last=p;
                    }
                    ctx.LineTo(new Point(last.X,Top+Tall+9),false,false);
                }
                g.Freeze();
                c.DrawGeometry(output?outFill:inFill,line,g);
                if(j==list.Count&&last.X>Left&&last.Y<=Top+Tall&&Online&&!Muted&&!Data.BetweenSegments)
                {
                    c.DrawEllipse(U.B("Surface"),null,last,4.3,4.3);
                    c.DrawEllipse(U.B(color),null,last,3.1,3.1);
                }
                i=j;
            }
        }
        void PaintGrid(DrawingContext c)
        {
            var grid=PenFor("Grid",.9);
            var ticks=axis!=null?axis.Ticks:(Guide?LevelScale.SpeechTicks:LevelScale.FullTicks);
            foreach(int tick in ticks)
            {
                var y=Y(tick);
                bool seam=axis!=null?(-tick==axis.Upper||-tick==axis.Lower):tick==-60||(Guide&&tick==-24);
                DrawText(c,tick==0?"0":"−"+(-tick).ToString(),Left-8,y,11,"Dim",seam,1);
                c.DrawLine(seam?PenFor("Rule",1):grid,new Point(Left,y),new Point(Left+Wide,y));
            }
            for(int i=0;i<=4;i++)
            {
                double x=Left+Wide*i/4;
                if (i!=4)c.DrawLine(grid,new Point(x,Top),new Point(x,Top+Tall));
                DrawText(c,i==4?(Paused?"定格":"现在"):String.Format("−{0:0.#} s",Seconds*(1-i/4.0)),x,Top+Tall+15,11,"Dim",false,i==0?0:i==4?1:.5);
            }
            if(Guide)
            {
                double top=Y(VoiceRange.Upper),low=Y(VoiceRange.Lower);
                c.DrawRectangle(U.B("Target"),null,new Rect(Left,top,Wide,low-top));
                c.DrawRectangle(U.B("TargetKey"),null,new Rect(Left,top,2.8,low-top));
                c.PushOpacity(.63);
                c.DrawRectangle(U.B("Over"),null,new Rect(Left,Top,Wide,Y(VoiceRange.Headroom)-Top));
                c.Pop();
            }
        }
        void EnsureGrid()
        {
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(gridLayer!=null&&gridW==Wide&&gridH==Tall&&gridSec==Seconds&&gridPaused==Paused&&gridGuide==Guide&&gridAxis==axis&&gridScale==dpi)return;
            gridW=Wide;gridH=Tall;gridSec=Seconds;gridScale=dpi;gridPaused=Paused;gridGuide=Guide;gridAxis=axis;
            var group=new DrawingGroup();
            using(var c=group.Open())PaintGrid(c);
            group.Freeze();gridLayer=group;
            inPen=PenFor("PlotIn",1.45);outPen=PenFor("PlotOut",1.65);
            inFill=TraceFill("PlotIn",false);outFill=TraceFill("PlotOut",true);
        }
        protected override void OnRender(DrawingContext c)
        {
            var w=ActualWidth;
            if(w<150||ActualHeight<65)return;
            c.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,ActualHeight));
            double now=Data==null||Data.LastTime<0 ? Clock.Now : Data.LastTime;
            EnsureGrid();
            c.DrawDrawing(gridLayer);
            bool any=Data!=null&&Data.Series.Count>0;
            bool inactive=!Online||Muted;
            if(axis!=null&&!Comp)
            {
                double a=Y(Threshold),b=Y(Threshold-Gap);
                c.PushOpacity(U.Dark?.105:.057);
                c.DrawRectangle(U.B(Active?"Blue":"Dim"),null,new Rect(Left,a,Wide,Math.Max(0,b-a)));
                c.Pop();
            }
            if(any)
            {
                if(inactive)c.PushOpacity(.36);
                c.PushClip(new RectangleGeometry(new Rect(Left,Top-5,Wide+5,Tall+7)));
                DrawTrace(c,now,false);
                if(Stage!=4) DrawTrace(c,now,true);
                c.Pop();
                if(inactive)c.Pop();
            }
            if(ShowThreshold)
            {
                double y=Y(Threshold);
                bool hot=Dragging||IsKeyboardFocused;
                string color=Active?"Ink":"Dim";
                if(!Comp)
                {
                    c.PushOpacity(.7);
                    c.DrawLine(PenFor(color,1,true),new Point(Left,Y(Threshold-Gap)),new Point(Left+Wide,Y(Threshold-Gap)));
                    c.Pop();
                }
                c.DrawLine(PenFor(color,hot?1.7:1.05),new Point(Left,y),new Point(Left+Wide,y));
                bool preview=Pending||!Active;
                if(axis!=null&&!Comp)
                {
                    var close=Y(Threshold-Gap);
                    double centre=Math.Max(Top+10,Math.Min(Top+Tall-10,(y+close)/2));
                    double span=Math.Max(10.5,(close-y)/2);
                    GateLabel(c,y,centre-span,"开门",Threshold,preview?"Muted":"Ink",true);
                    GateLabel(c,close,centre+span,"关门",Threshold-Gap,"Muted",false);
                }
                else
                {
                    double shown=Comp?Codec.Def(Param.CompThreshold).Readout(Threshold):Threshold;
                    string label=(preview?"预览 ":"")+shown.ToString("0.0")+" dB";
                    double wide=preview?110:85;
                    double x=Left+Wide-wide-6;
                    c.DrawRoundedRectangle(U.B(Active?"Ink":"Control"),null,new Rect(x,y-11.5,wide,23),5,5);
                    DrawText(c,label,x+wide/2,y,12,Active?"Surface":"Muted",true,.5);
                }
                c.DrawEllipse(U.B("Surface"),PenFor(color,2),new Point(Left+3,y),hot?6:4.5,hot?6:4.5);
            }
            if(!any||inactive||!String.IsNullOrEmpty(EmptyText))
            {
                string status=EmptyText??(!Online?"等待麦克风连接":Muted?"麦克风已静音":"正在读取电平");
                double cy=Top+Tall*.72;
                c.DrawRoundedRectangle(U.B("Inset"),null,new Rect(Left+Wide/2-154,cy-15,308,30),10,10);
                DrawText(c,status,Left+Wide/2,cy,12,"Muted",false,.5);
            }
        }
        void GateLabel(DrawingContext c,double lineY,double labelY,string name,double db,string color,bool bold)
        {
            double right=Left+Wide;
            c.DrawLine(PenFor(color,1),new Point(right,lineY),new Point(right+10,labelY));
            DrawText(c,name+"  "+db.ToString("0.0").Replace('-','−'),right+15,labelY,12,color,bold);
        }
        // A cursor query can hint at the drag target without changing drawing state.
        void QueryHandle(object sender,QueryCursorEventArgs e)
        {
            if(!Online||!ShowThreshold)return;
            if(Dragging||Math.Abs(e.GetPosition(this).Y-Y(Threshold))<=HandleRadius)
            {
                e.Cursor=Cursors.SizeNS;
                e.Handled=true;
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(!Dragging||Change==null)return;
            double value=Value(e.GetPosition(this).Y-offset);
            if(Math.Abs(value-Threshold)>.00001)Change(value);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            double dy=e.GetPosition(this).Y-Y(Threshold);
            if(!ShowThreshold||!Online||Math.Abs(dy)>HandleRadius)return;
            Focus();
            if(!CaptureMouse())return;
            Dragging=true;offset=dy;e.Handled=true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if(Dragging)ReleaseMouseCapture();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if(!Dragging)return;
            Dragging=false;AnchorGate(false);InvalidateVisual();
            if(EndDrag!=null)EndDrag();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(ShowThreshold&&Online&&Change!=null&&(e.Key==Key.Up||e.Key==Key.Down))
            {
                double step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?.1:1;
                Change(Math.Max(-60,Math.Min(Comp?0:-1,Threshold+(e.Key==Key.Up?step:-step))));
                if(EndDrag!=null)EndDrag();
                e.Handled=true;
            }
            base.OnKeyDown(e);
        }
    }
}