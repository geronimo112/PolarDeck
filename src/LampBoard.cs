using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed class LampBoard : FrameworkElement
    {
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(34)};
        readonly Stopwatch clock=new Stopwatch();
        readonly SwitchLights effect=new SwitchLights();
        readonly int[] keys=new int[Made68.Count],bar=new int[48];
        readonly Dictionary<int,Glow> palette=new Dictionary<int,Glow>();
        readonly HashSet<int> stroke=new HashSet<int>();
        readonly SortedSet<int> selection;
        readonly Func<DeviceSettings> read;
        readonly Action<int,bool,bool> select;
        readonly bool painting;
        bool enabled,disposed,dragging,add;
        int hover=-1,focus=-1;
        double quiet;
        DeviceSettings sample;
        DeviceSettings Display { get{return sample??read();} }
        internal void Preview(DeviceSettings setting)
        {
            if(disposed||ReferenceEquals(sample,setting))return;
            sample=setting;effect.Clear();quiet=0;Refresh();
        }
        internal bool ShowColors;
        internal Action<int> ClearColor;
        sealed class Glow
        {
            internal readonly Brush Spot,Light,Bloom;
            internal readonly Color Tint;
            internal Glow(int rgb)
            {
                byte r=(byte)(rgb>>16),g=(byte)(rgb>>8),b=(byte)rgb;
                int peak=Math.Max(r,Math.Max(g,b));
                // A small, emissive LED remains visible even at low PWM levels.
                // Keep saturation and taper the halo as its brightness falls.
                double gain=peak==0?0:Math.Min(255,Math.Sqrt(255*peak)*1.17)/peak;
                r=(byte)Math.Round(r*gain);g=(byte)Math.Round(g*gain);b=(byte)Math.Round(b*gain);
                Tint=Color.FromRgb(r,g,b);
                var color=new SolidColorBrush(Tint);color.Freeze();Light=color;
                byte extra=(byte)(Math.Max(r,Math.Max(g,b))*.49);
                var led=new SolidColorBrush(Color.FromRgb((byte)Math.Min(255,r+extra),(byte)Math.Min(255,g+extra),(byte)Math.Min(255,b+extra)));
                led.Freeze();Spot=led;
                int alpha=peak==0?0:(int)Math.Min(228,38+Math.Sqrt(peak)*15.0);
                var radial=new RadialGradientBrush(Color.FromArgb((byte)alpha,r,g,b),Color.FromArgb(0,r,g,b));
                radial.GradientStops.Insert(1,new GradientStop(Color.FromArgb((byte)(alpha*.52),r,g,b),.43));
                radial.Freeze();Bloom=radial;
            }
        }
        Glow ColorFor(int rgb)
        {
            // Bound animated brush memory; never cache frames in the theme.
            int k=rgb&0xf8f8f8;
            Glow glow;
            if(!palette.TryGetValue(k,out glow))
            {
                if(palette.Count>1152)palette.Clear();
                palette.Add(k,glow=new Glow(k));
            }
            return glow;
        }
        internal LampBoard(Func<DeviceSettings> state,SortedSet<int> selected,bool editor,Action<int,bool,bool> change)
        {
            read=state;selection=selected;painting=editor;select=change;
            Width=MadeLayout.Width;Height=MadeLayout.Height;Focusable=editor;
            AutomationProperties.SetName(this,editor?"68 个轴位配色。使用方向键移动，空格选择。":"轴体灯光预览");
            FocusVisualStyle=null;
            timer.Tick+=delegate{
                if(!Animating()){timer.Stop();return;}
                InvalidateVisual();
            };
            Loaded+=delegate{Resume();};
            IsVisibleChanged+=delegate{Resume();};
            Unloaded+=delegate{Pause();};
            LostMouseCapture+=delegate{dragging=false;};
            ToolTipService.SetInitialShowDelay(this,180);
        }
        internal void DisposeView()
        {
            disposed=true;sample=null;
            if(IsMouseCaptured)ReleaseMouseCapture();
            Pause();palette.Clear();
        }
        internal void Activate(bool active)
        {
            enabled=active;
            if(enabled)Resume();else Pause();
        }
        void Pause(){timer.Stop();clock.Stop();effect.Clear();quiet=0;}
        void Resume()
        {
            if(!enabled||disposed||!IsVisible){Pause();return;}
            clock.Start();Refresh();
        }
        bool Animating()
        {
            if(disposed||!enabled||!IsVisible||!clock.IsRunning)return false;
            var s=Display;if(s==null)return false;
            int mode=s["mode"];
            return s["bar"]>1||!ShowColors&&mode>1&&((mode!=5&&mode!=6)||clock.Elapsed.TotalSeconds<quiet);
        }
        internal void Refresh()
        {
            if(disposed)return;
            if(Animating()&&!timer.IsEnabled)timer.Start();
            InvalidateVisual();
        }
        internal void Hit(int i)
        {
            if(!enabled||disposed||ShowColors||i<0||i>=keys.Length)return;
            int m=Display["mode"];if(m!=5&&m!=6)return;
            double seconds=clock.Elapsed.TotalSeconds;
            effect.Strike(i,seconds);quiet=seconds+4.1;Refresh();
        }
        void PointAt(int index)
        {
            if(hover==index)return;
            hover=index;
            Cursor=hover>=0&&painting?Cursors.Hand:Cursors.Arrow;
            ToolTip=index<0?null:Made68.KeyName(index)+"    "+String.Format("#{0:X6}",read()["rgb"+index]);
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);PointAt(-1);}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(disposed)return;
            int i=MadeLayout.At(e.GetPosition(this));PointAt(i);
            if(!dragging||!painting||i<0||e.LeftButton!=MouseButtonState.Pressed||!stroke.Add(i))return;
            focus=i;select(i,true,add);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(!painting||disposed)return;
            int i=MadeLayout.At(e.GetPosition(this));
            if(i<0)return;
            bool many=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
            e.Handled=true;Focus();focus=i;
            dragging=CaptureMouse();stroke.Clear();stroke.Add(i);
            add=!many||!selection.Contains(i);
            select(i,many,add);
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(!dragging)return;
            dragging=false;ReleaseMouseCapture();e.Handled=true;
        }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            if(!painting||disposed||ClearColor==null)return;
            int i=MadeLayout.At(e.GetPosition(this));
            if(i>=0){e.Handled=true;ClearColor(i);}
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(!painting||disposed)return;
            if(focus<0)focus=selection.Count==0?0:selection.Min;
            if(e.Key==Key.Left||e.Key==Key.Right)
                focus=Math.Max(0,Math.Min(67,focus+(e.Key==Key.Left?-1:1)));
            else if(e.Key==Key.Up||e.Key==Key.Down)
            {
                Point p=MadeLayout.Switches[focus];
                int n=MadeLayout.At(new Point(p.X,p.Y+(e.Key==Key.Up?-48:48)));if(n>=0)focus=n;
            }
            else if(e.Key==Key.Space||e.Key==Key.Enter)
            {
                bool many=(Keyboard.Modifiers&ModifierKeys.Control)!=0;select(focus,many,!many||!selection.Contains(focus));
            }
            else return;
            AutomationProperties.SetItemStatus(this,Made68.KeyName(focus)+(selection.Contains(focus)?"  已选中":""));
            e.Handled=true;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext g)
        {
            if(disposed||Display==null)return;
            effect.Render(Display,ShowColors,clock.Elapsed.TotalSeconds,keys,bar);
            g.DrawDrawing(LampPlate.Case);
            var strip=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            bool dark=true;
            for(int i=0;i<bar.Length;i++)
            {
                if(bar[i]!=0)dark=false;
                strip.GradientStops.Add(new GradientStop(ColorFor(bar[i]).Tint,(i+.5)/bar.Length));
            }
            if(!dark)
            {
                strip.Freeze();
                g.DrawRoundedRectangle(strip,null,LampPlate.Strip,2,2);
                var glare=U.B("#60FFFFFF");
                g.DrawRoundedRectangle(glare,null,new Rect(20,15,MadeLayout.Width-40,8),3,3);
            }
            for(int i=0;i<keys.Length;i++)
            {
                if(keys[i]==0)continue;
                var light=ColorFor(keys[i]);
                g.DrawEllipse(light.Bloom,null,MadeLayout.Lights[i],34,30);
            }
            g.DrawDrawing(LampPlate.Switches);
            for(int i=0;i<keys.Length;i++)
            {
                Point p=MadeLayout.Lights[i];
                if(keys[i]!=0)
                {
                    var light=ColorFor(keys[i]);
                    // The south-facing LED lights the lower transparent housing.
                    g.PushOpacity(.45);
                    g.DrawEllipse(light.Bloom,null,p+new Vector(0,-1.4),21.5,14.4);
                    g.Pop();
                    g.DrawEllipse(light.Bloom,null,p,15.8,9.3);
                    g.DrawRoundedRectangle(light.Light,null,new Rect(p.X-6.6,p.Y-2.4,13.2,4.8),.9,.9);
                    g.DrawRoundedRectangle(light.Spot,null,new Rect(p.X-4.9,p.Y-1.7,9.8,3.4),.8,.8);
                }
                bool chosen=painting&&selection.Contains(i);
                if(!chosen&&i!=hover&&!(IsKeyboardFocused&&i==focus))continue;
                var c=MadeLayout.Switches[i];var bounds=new Rect(c.X-21.25,c.Y-21.25,42.5,42.5);
                g.DrawRoundedRectangle(null,new Pen(U.B(chosen?"#0672DC":"#34679A"),chosen?2.4:1.5),bounds,6,6);
                if(chosen)
                {
                    var corner=new Point(c.X+16.7,c.Y-16.7);
                    g.DrawEllipse(U.B("#1689EF"),new Pen(U.B("White"),1),corner,5.7,5.7);
                    var tick=new Pen(U.B("White"),1.55);
                    g.DrawLine(tick,corner+new Vector(-2.6,0),corner+new Vector(-.7,2));
                    g.DrawLine(tick,corner+new Vector(-.7,2),corner+new Vector(2.85,-2.15));
                }
            }
        }
    }
}
