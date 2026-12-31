using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NT1Desk
{
    // Tracks are part of the editor. The marker follows the row or column
    // under the pointer or keyboard focus and never runs by itself.
    internal abstract class EditorTrack : FrameworkElement
    {
        protected double W{get{return ActualWidth;}}
        protected double H{get{return ActualHeight;}}
        static readonly DependencyProperty PositionProperty=DependencyProperty.Register("Position",typeof(double),typeof(EditorTrack),
            new FrameworkPropertyMetadata(-1d,FrameworkPropertyMetadataOptions.AffectsRender));
        protected double Position{get{return (double)GetValue(PositionProperty);}}
        protected EditorTrack(int height,string label)
        {
            Height=height;Focusable=false;
            AutomationProperties.SetName(this,label);
        }
        protected void Mark(double destination)
        {
            double from=Position;
            SetValue(PositionProperty,destination);
            if(from<0||destination<0||from==destination||!IsVisible||!SystemParameters.ClientAreaAnimation)
            {BeginAnimation(PositionProperty,null);return;}
            var movement=new DoubleAnimation(from,destination,TimeSpan.FromMilliseconds(125))
                {EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            BeginAnimation(PositionProperty,movement);
        }
        protected static double Clamp(double v){return Math.Max(0,Math.Min(1,v));}
        protected void Label(DrawingContext g,string value,double x,double y,double size,string ink,
            bool bold=false,double align=0,double max=999)
        {
            if(max<8||String.IsNullOrEmpty(value))return;
            var txt=new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                new Typeface(U.Typeface,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),
                size,U.B(ink),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            txt.MaxTextWidth=max;txt.MaxLineCount=1;txt.Trimming=TextTrimming.CharacterEllipsis;
            g.DrawText(txt,new Point(x-align*txt.Width,y-txt.Height/2));
        }
        protected static void Line(DrawingContext g,double x1,double y1,double x2,double y2,string color,double width=1)
        {
            var pen=new Pen(U.B(color),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            g.DrawLine(pen,new Point(x1,y1),new Point(x2,y2));
        }
        protected sealed override void OnRender(DrawingContext g)
        {
            if(W<50||H<10)return;
            g.PushClip(new RectangleGeometry(new Rect(0,0,W,H),9,9));
            Draw(g);g.Pop();
        }
        protected abstract void Draw(DrawingContext g);
    }
}
