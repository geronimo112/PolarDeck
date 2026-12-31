using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    // The entire rail is draggable. Wheel input only changes a focused control.
    internal class Rail : Slider
    {
        public Action End;
        public Action<int> Nudge;
        public bool Dragging {get;private set;}
        double offset;
        public double? ReferencePosition;
        protected override void OnRender(DrawingContext c)
        {
            base.OnRender(c);
            if(ReferencePosition.HasValue&&ActualWidth>20)
            {
                double x=10+ReferencePosition.Value*(ActualWidth-20);
                c.DrawRoundedRectangle(U.B("Dim"),null,new Rect(x-1,ActualHeight/2+6,2,7),1,1);
            }
        }
        public Rail()
        {
            Style=(Style)Application.Current.Resources[typeof(Slider)];
            Minimum=0;Maximum=1;SmallChange=.01;LargeChange=.10;
        }
        void Move(double x)
        {
            Value=Math.Max(0,Math.Min(1,(x-offset-10)/Math.Max(1,ActualWidth-20)));
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(e.ChangedButton!=MouseButton.Left)return;
            Focus();
            double x=e.GetPosition(this).X;
            double dx=x-(10+Value*Math.Max(1,ActualWidth-20));
            offset=Math.Abs(dx)<=10?dx:0;
            if(!CaptureMouse())return;
            Dragging=true;Move(x);e.Handled=true;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {if(Dragging){Move(e.GetPosition(this).X);e.Handled=true;}else base.OnPreviewMouseMove(e);}
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {if(Dragging){ReleaseMouseCapture();e.Handled=true;}else base.OnPreviewMouseLeftButtonUp(e);}
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if(!Dragging)return;
            Dragging=false;if(End!=null)End();
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            int delta=e.Key==Key.Right||e.Key==Key.Up ? 1 : e.Key==Key.Left||e.Key==Key.Down ? -1:0;
            if(delta!=0)
            {
                Nudge(delta*(Keyboard.Modifiers==ModifierKeys.Shift?10:1));e.Handled=true;
            }
            else base.OnPreviewKeyDown(e);
        }
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {if(IsKeyboardFocusWithin){Nudge(Math.Sign(e.Delta));e.Handled=true;}else base.OnPreviewMouseWheel(e);}
    }

    internal sealed class Knob : StackPanel
    {
        readonly Definition d;
        readonly Rail rail;
        readonly Button number;
        readonly TextBox input;
        readonly TextBlock label;
        readonly Action<double> edit;
        readonly Func<double> get;
        readonly Func<bool> changed;
        bool syncing,shownDirty;
        double shownValue=Double.NaN;
        public bool Dragging {get{return rail.Dragging;}}
        public Knob(Definition def,Func<double> initial,Action<double> onEdit,Func<bool> dirty,Action end,string color="Blue",bool inline=false,double? reference=null)
        {
            d=def;edit=onEdit;get=initial;changed=dirty;
            label=U.Text(d.Label,14,"Ink",false);label.ToolTip=d.Tip;
            number=U.Btn("",StartInput,"Inset","Blue","点按输入数值，回车确认");
            number.MinHeight=25;number.Height=26;number.Padding=new Thickness(6,0,6,0);
            number.MinWidth=76;number.FontSize=13;number.FontWeight=FontWeights.SemiBold;
            input=new TextBox{Width=82,Height=26,Background=U.B("Control"),Foreground=U.B("Ink"),
                FontSize=14,TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                BorderBrush=U.B("Blue"),CaretBrush=U.B("Blue"),Visibility=Visibility.Collapsed,MaxLength=12};
            input.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter){e.Handled=true;Commit();}
                if(e.Key==Key.Escape){e.Handled=true;StopInput();}
            };
            input.LostKeyboardFocus+=delegate{if(input.IsVisible)StopInput();};
            AutomationProperties.SetName(input,d.Label+"数值");
            var field=new Grid();field.Children.Add(number);field.Children.Add(input);
            rail=new Rail{Foreground=U.B("Blue")};
            var hint=Hint.For(d);
            var mark=Hint.Mark(d,reference);
            if(reference.HasValue)rail.ReferencePosition=d.Fraction(reference.Value);
            hint.Attach(rail,mark);
            hint.Attach(label,mark);
            hint.Attach(number,mark);
            rail.End=delegate{Sync();end();};
            rail.Nudge=delegate(int n)
            {
                double current=get();
                double v=d.Snap(current+n*d.Step);
                // A 256-step logarithmic control may have coarser hardware resolution.
                if(d.Group==0 || d.Group==2 || d.Group==3)
                {
                    double normalized=d.Fraction(current);
                    if(Math.Abs(normalized-d.Fraction(v))<.65/255)
                        v=d.Clamp(d.Log ? d.Min*Math.Pow(d.Max/d.Min,normalized+n/255.0) :
                            current+n*(d.Max-d.Min)/255.0);
                }
                edit(v);Sync();end();
            };
            rail.ValueChanged+=delegate
            {
                if(syncing)return;
                edit(d.At(rail.Value));Sync();
                if(!rail.Dragging)end();
            };
            AutomationProperties.SetName(rail,d.Label);
            AutomationProperties.SetHelpText(input, "范围 "+d.Min+" 至 "+d.Max+" "+d.Unit+"，回车确认，Esc 返回。");
            if(inline)
            {
                var g=new Grid{Height=42};
                g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(108)});
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(95)});
                g.Children.Add(label);Grid.SetColumn(rail,1);g.Children.Add(rail);
                field.HorizontalAlignment=HorizontalAlignment.Right;field.VerticalAlignment=VerticalAlignment.Center;
                Grid.SetColumn(field,2);g.Children.Add(field);
                Children.Add(g);
            }
            else
            {
                Children.Add(U.Row(label,field));
                Children.Add(U.Above(rail,4));
            }
            Sync();
        }
        void StartInput()
        {
            number.Visibility=Visibility.Collapsed;
            input.Text=d.Readout(get()).ToString("0.##",CultureInfo.InvariantCulture);
            input.BorderBrush=U.B("Blue");
            input.ToolTip=d.Min<0&&d.Max<=0?"可省略负号，输入 38 即为 −38 dB":
                String.Format("范围 {0:0.##} 至 {1:0.##} {2}",d.Min,d.Max,d.Unit);
            input.Visibility=Visibility.Visible;
            input.Focus();input.SelectAll();
        }
        void StopInput(){input.Visibility=Visibility.Collapsed;number.Visibility=Visibility.Visible;}
        void Commit()
        {
            double v;
            if(!d.TryInput(input.Text,out v))
            {
                input.BorderBrush=U.B("Red");input.SelectAll();return;
            }
            StopInput();edit(v);rail.Focus();Sync();if(rail.End!=null)rail.End();
        }
        public void Sync()
        {
            syncing=true;
            double v=get();
            bool dirty=changed();
            if(v!=shownValue||dirty!=shownDirty)
            {
                string caption=d.Display(v);
                number.Content=caption;
                number.Background=U.B(dirty?"BlueWash":"Clear");
                number.Foreground=U.B(dirty?"Blue":"Muted");
                label.Foreground=U.B(dirty?"Blue":"Ink");
                AutomationProperties.SetName(number,"编辑"+d.Label+"，当前"+caption);
                AutomationProperties.SetItemStatus(rail,caption);
                shownValue=v;shownDirty=dirty;
            }
            if(!rail.Dragging)rail.Value=d.Fraction(v);
            syncing=false;
        }
    }

    // Static input/output relationship. Attack, release and the compressor knee are not modelled.
    internal sealed class Curve : FrameworkElement
    {
        public double Threshold=-24, Ratio=2, Makeup=0;
        public bool Enabled=true;
        protected override void OnRender(DrawingContext c)
        {
            double w=ActualWidth,h=ActualHeight;
            if(w<=1||h<=1)return;
            var grid=new Pen(U.B("Grid"),1);grid.Freeze();
            for(int i=0;i<=5;i++)
            {
                c.DrawLine(grid,new Point(w*i/5,0),new Point(w*i/5,h));
                c.DrawLine(grid,new Point(0,h*i/5),new Point(w,h*i/5));
            }
            var refPen=new Pen(U.B("Dim"),1){DashStyle=DashStyles.Dash};
            c.DrawLine(refPen,new Point(0,h),new Point(w,0));
            var pen=new Pen(U.B(Enabled?"Blue":"Dim"),2);
            var knee=new Point(w*(1+Threshold/60),-h*(Threshold+Makeup)/60);
            c.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
            c.DrawLine(pen,new Point(0,h*(1-Makeup/60)),knee);
            c.DrawLine(pen,knee,new Point(w,-h*(Threshold-Threshold/Ratio+Makeup)/60));
            c.Pop();
            if(knee.Y>=0&&knee.Y<=h)
            {
                c.DrawLine(refPen,new Point(knee.X,h),knee);
                c.DrawEllipse(U.B("Surface"),pen,knee,4.5,4.5);
            }
        }
    }
}
