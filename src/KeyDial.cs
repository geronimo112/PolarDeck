using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    // A pointer gesture only changes the picture. The HID edit path receives
    // one integer stop on button-up. Lost capture never acts as confirmation.
    internal abstract class KeyDial : Rail
    {
        internal string Field;
        internal int First,Limit,Step,Original,Showing;
        internal bool Mixed,Locked,Sliding;
        internal Func<bool> Available;
        internal Action<int?> PreviewStop;
        internal Action<int> SaveStop;
        internal Action EnterNumber;
        internal Action<int,bool> DisplayNumber;
        internal bool Hot;
        protected virtual bool VerticalScale{get{return false;}}
        protected virtual Cursor Pointer{get{return VerticalScale?Cursors.SizeNS:Cursors.SizeWE;}}
        protected abstract int At(Point p);
        protected abstract bool Hit(Point p);
        protected abstract bool AtThumb(Point p);
        protected virtual bool NumberAt(Point p){return false;}
        protected virtual bool CanJump(Point p){return true;}
        protected virtual int Initial{get{return Original;}}
        protected virtual double Length{get{return ActualWidth-22;}}
        protected virtual double Domain{get{return Limit-First;}}
        Point begin;
        bool number,relative,moved,typedClick,changing;
        int origin,oldShown;
        double units;
        internal bool Allowed{get{return !Locked&&IsEnabled&&Available!=null&&Available();}}
        internal KeyDial()
        {
            Style=(Style)Application.Current.Resources["EqBand"];
            IsKeyboardFocusedChanged+=delegate{InvalidateVisual();};
            Cursor=Cursors.Arrow;
            Nudge=delegate(int delta){
                if(Allowed&&!Sliding)Apply(ClampStop(Initial+delta*Step),false);
            };
            ValueChanged+=delegate{
                if(!changing&&!Sliding&&Step>0&&Allowed)Apply(Snap(First+Value*(Limit-First)),false);
            };
            Unloaded+=delegate{CancelGesture();};
            IsEnabledChanged+=delegate{if(!IsEnabled)CancelGesture();InvalidateVisual();};
        }
        internal void BindStops(string field,int first,int last,int step,int value,bool multiple)
        {
            Field=field;First=first;Step=step;Limit=first+Math.Max(0,(last-first)/step)*step;
            Original=Showing=value;Mixed=multiple;
            SmallChange=(double)Step/Math.Max(Step,Limit-First);
            LargeChange=Math.Min(1,10*SmallChange);
            Reflect();
        }
        void Reflect()
        {
            changing=true;
            try{Value=(double)(Showing-First)/Math.Max(Step,Limit-First);}
            finally{changing=false;}
            if(DisplayNumber!=null)DisplayNumber(Showing,Mixed&&!Sliding);
            InvalidateVisual();
        }
        protected int ClampStop(int n){return Math.Max(First,Math.Min(Limit,n));}
        protected int Snap(double raw)
        {
            if(Double.IsNaN(raw))return ClampStop(Original);
            double safe=Math.Max(First,Math.Min(Limit,raw));
            return ClampStop(First+(int)Math.Round((safe-First)/Step,MidpointRounding.AwayFromZero)*Step);
        }
        internal void Apply(int stop,bool release)
        {
            if(!Allowed||stop<First||stop>Limit||(stop-First)%Step!=0||!Mixed&&Original==stop)return;
            Original=Showing=stop;Mixed=false;Reflect();
            SaveStop(stop);
            if(release&&End!=null)End();
        }
        internal bool CanStart(Point point,bool value=false)
        {return !Sliding&&Allowed&&(value||Hit(point));}
        internal bool BeginGesture(Point point,bool value=false)
        {
            if(!CanStart(point,value))return false;
            number=value;begin=point;origin=Initial;oldShown=Showing;
            typedClick=number||NumberAt(point);moved=false;
            relative=number||AtThumb(point)||typedClick||!CanJump(point);
            units=number?Step/4.0:Domain/Math.Max(1,Length);
            Sliding=true;
            Cursor=number?Cursors.SizeWE:Pointer;
            Showing=relative?ClampStop(origin):At(point);
            Reflect();PreviewStop(Showing);return true;
        }
        internal void GestureAt(Point point)
        {
            if(!Sliding)return;
            if(!Allowed){CancelGesture();return;}
            double delta=VerticalScale&&!number?point.Y-begin.Y:point.X-begin.X;
            if(!moved&&Math.Abs(delta)<(number||typedClick?3:1.5))return;
            moved=true;
            int stop=relative?Snap(origin+delta*units):At(point);
            if(Showing==stop)return;
            Showing=stop;Reflect();PreviewStop(stop);
        }
        internal void CompleteGesture(bool confirm)
        {
            if(!Sliding)return;
            bool save=confirm&&Allowed;
            bool click=save&&typedClick&&!moved;
            int stop=Showing;
            bool changed=save&&!click&&(!relative||moved)&&(stop!=origin||Mixed&&!relative);
            Sliding=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            Cursor=Cursors.Arrow;Hot=false;
            Showing=oldShown;Reflect();PreviewStop(null);
            if(changed)Apply(stop,true);
            else if(click&&EnterNumber!=null&&Allowed)EnterNumber();
        }
        internal void CancelGesture(){CompleteGesture(false);}
        void Capture(Point point,bool value)
        {
            if(!CanStart(point,value))return;
            Focus();
            if(CaptureMouse()&&!BeginGesture(point,value))ReleaseMouseCapture();
        }
        internal void AttachNumber(Button button)
        {
            button.Cursor=Cursors.SizeWE;
            button.ToolTip="左右拖动微调，单击输入数值。按 Esc 取消拖动。";
            button.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                e.Handled=true;
                Capture(e.GetPosition(this),true);
            };
            button.Click+=delegate{if(Allowed&&EnterNumber!=null)EnterNumber();};
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled=true;
            if(e.ChangedButton==MouseButton.Left)Capture(e.GetPosition(this),false);
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            var point=e.GetPosition(this);
            if(Sliding)
            {
                e.Handled=true;
                if(e.LeftButton!=MouseButtonState.Pressed)CancelGesture();else GestureAt(point);
                return;
            }
            bool over=Allowed&&Hit(point);
            Cursor=over?Pointer:Cursors.Arrow;
            if(Hot!=over){Hot=over;InvalidateVisual();}
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if(!Sliding&&Hot){Hot=false;InvalidateVisual();}
            base.OnMouseLeave(e);
        }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(!Sliding)return;
            e.Handled=true;GestureAt(e.GetPosition(this));CompleteGesture(true);
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {if(!IsMouseCaptured)CancelGesture();base.OnLostMouseCapture(e);}
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            // Scrolling through a small window must not edit the keyboard.
            if(Sliding)e.Handled=true;
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if(Sliding){e.Handled=true;if(e.Key==Key.Escape)CancelGesture();return;}
            if(!Allowed)return;
            int forward=VerticalScale?-1:1;
            int delta=e.Key==Key.Right?1:e.Key==Key.Left?-1:e.Key==Key.Up?forward:e.Key==Key.Down?-forward:0;
            if(delta!=0){Nudge(delta*(Keyboard.Modifiers==ModifierKeys.Shift?10:1));e.Handled=true;}
            else if(e.Key==Key.Enter&&EnterNumber!=null){e.Handled=true;EnterNumber();}
            else if(e.Key==Key.Home||e.Key==Key.End){e.Handled=true;Apply(e.Key==Key.Home?First:Limit,false);}
        }
    }
}
