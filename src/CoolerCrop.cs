using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
using SourceSize=System.Drawing.Size;
using RectangleF=System.Drawing.RectangleF;

namespace NT1Desk
{
    internal static class CoolerCrop
    {
        internal static void Reset(CoolerScene s){s.Zoom=100;s.PanX=s.PanY=50;}

        // Use source coordinates, so a narrow panorama never needs an
        // intermediate bitmap larger than the actual screen.
        internal static RectangleF Area(CoolerScene s,int sourceW,int sourceH)
        {
            if(sourceW<=0||sourceH<=0)throw new ArgumentOutOfRangeException("source");
            bool vertical=(s.Turn&1)!=0;
            int w=vertical?s.Panel.Height:s.Panel.Width,h=vertical?s.Panel.Width:s.Panel.Height;
            double scale=Math.Max(w/(double)sourceW,h/(double)sourceH)*s.Zoom/100;
            float sw=Math.Min(sourceW,(float)(w/scale)),sh=Math.Min(sourceH,(float)(h/scale));
            return new RectangleF((sourceW-sw)*s.PanX/100f,(sourceH-sh)*s.PanY/100f,sw,sh);
        }
        static int Offset(int initial,double delta,double extra)
        {
            if(extra<.0001)return initial;
            return (int)Math.Round(Math.Max(0,Math.Min(100,initial-100*delta/extra)));
        }
        // Drag lengths are expressed in fractions of the visible preview.
        // Undo the panel rotation to move the image in the pointer direction.
        internal static void Pan(CoolerScene target,CoolerScene origin,SourceSize source,double dx,double dy)
        {
            if(source.IsEmpty)return;
            var crop=Area(origin,source.Width,source.Height);
            double u=origin.Turn==0?dx:origin.Turn==1?dy:origin.Turn==2?-dx:-dy;
            double v=origin.Turn==0?dy:origin.Turn==1?-dx:origin.Turn==2?-dy:dx;
            target.PanX=Offset(origin.PanX,u,source.Width/crop.Width-1);
            target.PanY=Offset(origin.PanY,v,source.Height/crop.Height-1);
        }
    }

    internal sealed partial class Desk
    {
        void EnableWallpaperPan(Grid panel)
        {
            CoolerScene start=null;
            Point down=new Point();
            SourceSize source=SourceSize.Empty;
            panel.Focusable=true;panel.Cursor=Cursors.SizeAll;
            panel.ToolTip="拖动调整底图位置，也可使用方向键移动。";
            AutomationProperties.SetName(panel,"调整底图位置");
            Action<double,double> move=delegate(double dx,double dy){
                if(start==null||source.IsEmpty||coolerScene==null||!start.SameSource(coolerScene))return;
                var candidate=start.Copy();
                CoolerCrop.Pan(candidate,start,source,dx/panel.ActualWidth,dy/panel.ActualHeight);
                if(candidate.PanX==coolerScene.PanX&&candidate.PanY==coolerScene.PanY)return;
                EditCooler(delegate(CoolerScene s){s.PanX=candidate.PanX;s.PanY=candidate.PanY;},false);
            };
            panel.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(coolerDraft==null||coolerDraft.SourceSize.IsEmpty||overlay!=null)return;
                down=e.GetPosition(panel);source=coolerDraft.SourceSize;start=coolerScene.Copy();
                panel.Focus();panel.CaptureMouse();e.Handled=true;
            };
            panel.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!panel.IsMouseCaptured)return;
                if(e.LeftButton!=MouseButtonState.Pressed){panel.ReleaseMouseCapture();return;}
                var delta=e.GetPosition(panel)-down;move(delta.X,delta.Y);e.Handled=true;
            };
            panel.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(!panel.IsMouseCaptured)return;
                var delta=e.GetPosition(panel)-down;move(delta.X,delta.Y);
                panel.ReleaseMouseCapture();e.Handled=true;
            };
            panel.LostMouseCapture+=delegate{start=null;};
            panel.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(overlay!=null||coolerDraft==null||panel.IsMouseCaptured||Keyboard.Modifiers!=ModifierKeys.None)return;
                int x=e.Key==Key.Left?-1:e.Key==Key.Right?1:0,y=e.Key==Key.Up?-1:e.Key==Key.Down?1:0;
                if(x==0&&y==0)return;
                start=coolerScene.Copy();source=coolerDraft.SourceSize;
                move(x*8,y*8);start=null;e.Handled=true;
            };
        }
    }
}
