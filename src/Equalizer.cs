using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    // The curve is an interpolation between the ten gains, not a measurement
    // of the listener's frequency response. Each marker is a real slider.
    internal sealed class EqPlot : FrameworkElement
    {
        internal readonly int[] Gains;
        internal int Hover=-1,FocusedBand=-1;
        internal EqPlot(int[] initial){Gains=initial;IsHitTestVisible=false;}
        protected override void OnRender(DrawingContext c)
        {
            double width=ActualWidth,height=ActualHeight;
            if(width<30||height<30)return;
            double dx=width/10;
            Func<double,double> y=db=>10+(12-db)/24*(height-20);
            var zero=new Pen(U.B("Off"),1);
            var grid=new Pen(U.B("Rule"),1);
            var active=new Pen(U.B("Blue"),2.2);
            for(int db=-12;db<=12;db+=6)c.DrawLine(db==0?zero:grid,new Point(0,y(db)),new Point(width,y(db)));
            var shape=new StreamGeometry();
            using(var context=shape.Open())
            {
                context.BeginFigure(new Point(0,height-10),true,false);
                context.LineTo(new Point(0,y(Gains[0])),false,false);
                context.LineTo(new Point(dx/2,y(Gains[0])),true,false);
                for(int i=1;i<10;i++)
                {
                    double x=i*dx;
                    context.BezierTo(new Point(x,y(Gains[i-1])),new Point(x,y(Gains[i])),new Point(x+.5*dx,y(Gains[i])),true,true);
                }
                context.LineTo(new Point(width,y(Gains[9])),true,false);
                context.LineTo(new Point(width,height-10),false,false);
            }
            shape.Freeze();
            var color=U.B("Blue").Color;
            var wash=new LinearGradientBrush(Color.FromArgb(U.Dark?(byte)66:(byte)38,color.R,color.G,color.B),
                Color.FromArgb(2,color.R,color.G,color.B),90);
            c.DrawGeometry(wash,active,shape);
            for(int i=0;i<10;i++)
            {
                var point=new Point((i+.5)*dx,y(Gains[i]));
                c.DrawLine(grid,new Point(point.X,10),new Point(point.X,height-10));
                c.DrawLine(new Pen(U.B("Blue"),2.2),new Point(point.X,y(0)),point);
                bool highlighted=i==Hover||i==FocusedBand;
                double radius=highlighted?8:6.5;
                c.DrawEllipse(U.B("Surface"),active,point,radius,radius);
                if(i==FocusedBand)c.DrawEllipse(U.B("Blue"),null,point,4,4);
            }
        }
    }

    internal sealed partial class Desk
    {
        static string GainText(int n){return (n>0?"+":"")+n;}
        internal static int[] ActiveBands(DeviceSettings s)
        {
            int slot=s["preset"];
            if(BlackShark.Fixed(slot))return BlackShark.ReferenceCurve(slot);
            var gains=slot==BlackShark.Custom?Enumerable.Range(0,10).Select(i=>s["eq"+i]).ToArray():
                s.ReportedPreset==slot?s.ReportedBands:null;
            if(gains==null||gains.Length!=10||gains.Any(v=>v< -12||v>12))return null;
            return (int[])gains.Clone();
        }
        void EditEqualizer(int[] values)
        {
            if(active!=Peripheral.Razer||edit==null||BlockControls||values.Length!=10||values.Any(v=>v< -12||v>12))return;
            edit["preset"]=BlackShark.Custom;
            for(int i=0;i<10;i++)edit["eq"+i]=values[i];
            DeviceEdited();
        }
        FrameworkElement CurveControls(int[] initial,Action<int[]> changed,string label,string[] frequencies=null,int height=204)
        {
            var data=(int[])initial.Clone();
            var curve=new EqPlot(data);
            var plot=new Grid{Height=height};
            var top=new UniformGrid{Rows=1,Columns=10};
            var bottom=new UniformGrid{Rows=1,Columns=10};
            var controls=new UniformGrid{Rows=1,Columns=10};
            plot.Children.Add(curve);plot.Children.Add(controls);
            for(int index=0;index<10;index++)
            {
                int i=index;
                var freq=(frequencies??BlackShark.Bands)[i]+" Hz";
                var labelHz=U.Text(freq,12,"Muted");
                labelHz.HorizontalAlignment=HorizontalAlignment.Center;bottom.Children.Add(labelHz);
                var slider=new Rail{Style=(Style)Application.Current.FindResource("EqBand"),
                    SmallChange=1.0/24,LargeChange=.25,Value=(data[i]+12)/24.0,
                    LayoutTransform=new RotateTransform(-90),Cursor=Cursors.SizeNS};
                var number=Compact(GainText(data[i]),delegate{},true);
                number.Width=49;number.HorizontalAlignment=HorizontalAlignment.Center;
                number.FontWeight=FontWeights.SemiBold;number.Padding=new Thickness(0);
                number.ToolTip="点此输入 "+freq+" 的增益";
                top.Children.Add(number);
                AutomationProperties.SetName(slider,label+" "+freq);
                AutomationProperties.SetName(number,"输入 "+freq+" 增益");
                Action sync=delegate{
                    number.Content=GainText(data[i]);
                    slider.ToolTip=freq+"   "+GainText(data[i])+" dB";
                    AutomationProperties.SetItemStatus(slider,GainText(data[i])+" dB");
                };
                sync();
                slider.MouseEnter+=delegate{curve.Hover=i;curve.InvalidateVisual();};
                slider.MouseLeave+=delegate{curve.Hover=-1;curve.InvalidateVisual();};
                slider.IsKeyboardFocusedChanged+=delegate{
                    if(slider.IsKeyboardFocused)curve.FocusedBand=i;
                    else if(curve.FocusedBand==i)curve.FocusedBand=-1;
                    curve.InvalidateVisual();
                };
                slider.ValueChanged+=delegate{
                    int next=Bounded((int)Math.Round(slider.Value*24)-12,-12,12);
                    if(next==data[i])return;
                    data[i]=next;sync();curve.InvalidateVisual();changed(data);
                };
                slider.Nudge=delta=>slider.Value=(Bounded(data[i]+Math.Sign(delta)*(Math.Abs(delta)>1?3:1),-12,12)+12)/24.0;
                slider.End=delegate{slider.Value=(data[i]+12)/24.0;FinishAdjustment();};
                slider.PreviewMouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){slider.Value=.5;e.Handled=true;};
                number.Click+=delegate{
                    var field=new TextBox{Text=data[i].ToString(CultureInfo.InvariantCulture),FontSize=18,MaxLength=3,
                        VerticalContentAlignment=VerticalAlignment.Center,Height=39,Padding=new Thickness(11,3,11,3),
                        Background=U.B("Inset"),Foreground=U.B("Ink"),BorderBrush=U.B("Rule"),CaretBrush=U.B("Blue")};
                    var hint=U.Text("输入 −12 到 +12 之间的整数，单位 dB。",13,"Muted");
                    Action done=delegate{
                        int value;
                        if(!Int32.TryParse(field.Text,out value)||value< -12||value>12){hint.Text="请输入 −12 到 +12 的整数。";hint.Foreground=U.B("Red");return;}
                        Dismiss();slider.Value=(value+12)/24.0;
                    };
                    field.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;done();}};
                    ShowSheet(freq+" 增益",U.V(hint,U.Above(field,12),U.Above(DialogActions(U.Btn("确定",done,"Primary","White")),17)),358);
                    field.Focus();field.SelectAll();
                };
                controls.Children.Add(slider);
            }
            var result=new Grid();
            result.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(38)});
            result.ColumnDefinitions.Add(new ColumnDefinition());
            var labels=new Canvas{Height=height};
            for(int db=-12;db<=12;db+=6)
            {
                var tick=U.Text(GainText(db),11.5,"Dim");tick.TextAlignment=TextAlignment.Right;tick.Width=28;
                Canvas.SetTop(tick,2+(12-db)/24.0*(height-20));labels.Children.Add(tick);
            }
            var unit=U.Text("dB",12,"Dim",true);unit.Height=29;
            Put(result,U.V(unit,U.Above(labels,8)),0,0);
            Put(result,U.V(top,U.Above(plot,8),U.Above(bottom,3)),0,1);
            return U.Box(result,"Inset",15,17,15);
        }
    }
}
