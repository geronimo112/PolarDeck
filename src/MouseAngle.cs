using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    // Fit an unoriented line to horizontal sweeps. Equal contributions from
    // both directions prevent a single fast return stroke from dominating.
    internal sealed class AngleSamples
    {
        double xx,xy,yy,left,right;
        int samples;
        internal int Progress{get{return Math.Min(100,(int)Math.Min(samples*100.0/48,Math.Min(left,right)/4));}}
        internal bool Valid{get{return Progress==100&&xx>yy&&Math.Sqrt((xx-yy)*(xx-yy)+4*xy*xy)>.80*(xx+yy);}}
        internal double Angle{get{return .5*Math.Atan2(2*xy,xx-yy)*180/Math.PI;}}
        internal int Correction(int start){return Math.Max(-30,Math.Min(30,start-(int)Math.Round(Angle,MidpointRounding.AwayFromZero)));}
        internal void Add(double dx,double dy)
        {
            double length=Math.Sqrt(dx*dx+dy*dy);
            if(!(length>=1&&length<=90))return;
            if(dx<0)left-=dx;else right+=dx;
            samples++;
            xx+=dx*dx/length;yy+=dy*dy/length;xy+=dx*dy/length;
        }
    }

    internal sealed partial class Desk
    {
        void AdvancedMouse(StackPanel motion,StackPanel sleep)
        {
            var align=Compact("方向校准",MeasureAngle,true);
            var reset=RapidLink("回到 0°",delegate{edit["angle"]=0;DeviceEdited();DrawHub(true);});
            var rotate=U.Switch("启用角度修正",edit["rotate"]!=0,delegate(bool on){
                edit["rotate"]=on?1:0;DeviceEdited();DrawHub(true);
            });
            var head=U.Row(U.H(U.Right(U.Text("传感器角度",15,"Ink",true),12),rotate),U.H(U.Right(reset,12),align));
            head.ToolTip="按平时握鼠标的姿势，修正光标水平移动的方向。";
            motion.Children.Add(head);
            var angle=Adjust("旋转角度",edit["angle"],-30,30,1,n=>n+"°",delegate(int n){
                edit["angle"]=n;DeviceEdited();
            },inline:true);
            if(edit["rotate"]==0){angle.IsEnabled=false;angle.Opacity=.8;}
            motion.Children.Add(U.Above(angle,9));
            motion.Children.Add(U.Rule(11));
            var bhop=U.Switch("滚轮防误触",edit["bhop"]!=0,delegate(bool enabled){
                edit["bhop"]=enabled?100:0;DeviceEdited();DrawHub(true);
            });
            motion.Children.Add(SettingRow("滚轮防误触  ·  BHOP","忽略第一格，确认时间内再次滚动才上报。",bhop));
            if(edit["bhop"]!=0)motion.Children.Add(U.Above(Adjust("确认时间",edit["bhop"],100,1000,10,n=>n+" ms",
                delegate(int n){edit["bhop"]=n;DeviceEdited();},inline:true),7));

            string[] choices={"30 秒","1 分","2 分","3 分","5 分","20 分","25 分","30 分"};
            sleep.Children.Add(U.Row(U.Text("闲置休眠",15,"Ink",true),U.Text("同时更新传感器休眠",12,"Dim")));
            sleep.Children.Add(U.Above(SleepChoices(choices,"sleep",true),13));
            sleep.Children.Add(U.Rule(11));
            sleep.Children.Add(FlagSetting("自定义传感器休眠",null,"peakTimer",true));
            if(edit["peakTimer"]!=0)sleep.Children.Add(U.Above(SleepChoices(choices,"peakDuration",false),9));
        }
        FrameworkElement SleepChoices(string[] labels,string field,bool both)
        {
            var segments=U.Segments(labels,Array.IndexOf(Duckbill.SleepValues,edit[field]),delegate(int i){
                edit[field]=Duckbill.SleepValues[i];
                if(both){edit["peakDuration"]=Duckbill.SleepValues[i];edit["peakTimer"]=1;}
                DeviceEdited();if(both)DrawHub(true);
            });
            foreach(Button btn in ((Panel)segments.Child).Children)btn.Padding=new Thickness(1);
            System.Windows.Automation.AutomationProperties.SetName(segments,both?"闲置休眠时长":"传感器休眠时长");
            return segments;
        }
        void MeasureAngle()
        {
            if(!CanSelectBoard||active!=Peripheral.Atk)return;
            var source=current;
            var plot=new Canvas{Height=178,Background=U.B("Inset"),ClipToBounds=true};
            var area=U.Box(plot,"Inset",12,10,4);
            var guide=new System.Windows.Shapes.Line{Y1=89,Y2=89,Stroke=U.B("Dim"),StrokeThickness=1,
                StrokeDashArray=new DoubleCollection{5,5},IsHitTestVisible=false};
            var cursor=new System.Windows.Shapes.Polyline{Stroke=U.B("Primary"),StrokeThickness=2,IsHitTestVisible=false};
            var flat=new System.Windows.Shapes.Polyline{Stroke=U.B("Green"),StrokeThickness=2,IsHitTestVisible=false};
            plot.Children.Add(guide);plot.Children.Add(cursor);plot.Children.Add(flat);
            plot.SizeChanged+=delegate{guide.X2=plot.ActualWidth;};
            var samples=new AngleSamples();
            var status=U.Text("在区域里左右来回移动",13,"Muted");
            var value=U.Text("—",16,"Blue",true);
            int baseAngle=source["rotate"]==1?source["angle"]:0;
            int stage=source["stage"];double ratio=(double)source["x"+stage]/source["y"+stage];
            var use=U.Btn("使用校准角度",delegate{
                if(current!=source||active!=Peripheral.Atk||!samples.Valid||SavingChanges||BlockControls)return;
                Dismiss();
                edit["angle"]=samples.Correction(baseAngle);edit["rotate"]=1;DeviceEdited();DrawHub(true);
            },"Primary","White");
            use.IsEnabled=false;
            Point? last=null;
            var reset=Compact("重新测量",delegate{
                last=null;cursor.Points.Clear();flat.Points.Clear();samples=new AngleSamples();
                use.IsEnabled=false;value.Text="—";status.Text="在区域里左右来回移动";
            });
            plot.MouseLeave+=delegate{last=null;};
            plot.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!IsActive||current!=source||!plot.IsMouseOver)return;
                Point p=e.GetPosition(plot);
                if(last.HasValue)
                {
                    var delta=p-last.Value;
                    samples.Add(delta.X,delta.Y*ratio);
                }
                else{cursor.Points.Clear();flat.Points.Clear();}
                last=p;
                cursor.Points.Add(p);
                if(cursor.Points.Count>160)cursor.Points.RemoveAt(0);
                flat.Points.Clear();
                use.IsEnabled=samples.Valid&&Math.Abs(samples.Angle)<=43;
                if(use.IsEnabled)
                {
                    double offset=Math.Tan((baseAngle-samples.Correction(baseAngle))*Math.PI/180)/ratio;
                    var start=cursor.Points[0];
                    foreach(var q in cursor.Points)flat.Points.Add(new Point(q.X,89+q.Y-start.Y-offset*(q.X-start.X)));
                    value.Text=baseAngle+"°   →   "+samples.Correction(baseAngle)+"°";
                    status.Text="可继续水平移动以微调";
                }
                else
                {
                    value.Text=samples.Progress+"%";
                    status.Text=samples.Progress<100?"保持自然握姿，水平来回移动":"偏离水平方向较多，请重新测量";
                }
            };
            var content=U.V(U.Paragraph("按照平时的握姿，在下方区域内左右移动鼠标。蓝线是实测轨迹，绿线是修正后的估计轨迹。只有点击使用才会写入。"),
                U.Above(area,14),U.Above(U.Row(status,value),15),
                U.Above(U.Row(reset,DialogActions(use)),20));
            ShowSheet("方向校准",content,592);
        }
    }
}
