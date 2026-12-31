using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static byte[] ChartPixels(LevelPlot plot)
        {
            int width=(int)Math.Ceiling(plot.ActualWidth),height=(int)Math.Ceiling(plot.ActualHeight);
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(plot);
            var bytes=new byte[width*height*4];
            bitmap.CopyPixels(bytes,width*4,0);
            return bytes;
        }
        static void MouseTraffic(LevelPlot plot,int count)
        {
            // Routed events only. Do not move or capture the user's mouse.
            for(int i=0;i<count;i++)
            {
                plot.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,i){RoutedEvent=Mouse.MouseMoveEvent});
                Tests.Check(plot.IsArrangeValid,"pointer movement must not invalidate the chart");
            }
            plot.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,count){RoutedEvent=Mouse.MouseLeaveEvent});
            Tests.Check(plot.IsArrangeValid,"leaving the chart must not invalidate it");
        }
        internal void CheckGraphInput(Simulated device)
        {
            device.Start();
            int totalSamples=0,totalMoves=0;
            var pages=new[]{Page.Main,Page.Gate,Page.Compressor};
            foreach(var seconds in new[]{12,24})
            for(int i=0;i<pages.Length;i++)
            {
                prefs.Rate=i;prefs.Seconds=seconds;
                Navigate(pages[i],true);LayoutAt(1076,804);
                int hz=1000/device.Interval;
                Tests.Check(hz==10*(i+1)&&chart.Seconds==seconds,"chart settings");
                int stage=chart.Stage;
                history.Series.Clear();
                for(int k=0;k<=hz*seconds;k++)
                    device.Fire(new Sample(k/(double)hz,-46+25*Math.Sin(k*.33),-76+26*Math.Cos(k*.21),-4,stage));
                root.UpdateLayout();
                var initial=ChartPixels(chart);
                MouseTraffic(chart,512);totalMoves+=512;
                root.UpdateLayout();
                Tests.Check(!Dirty&&initial.SequenceEqual(ChartPixels(chart)),"no hover drawing or edits");
                int delivered=0;
                bool starved=false;
                // A continuous queue of Input callbacks used to starve every Background
                // delivery until the pointer stopped. Exercise the production PostDevice.
                for(int k=0;k<hz;k++)
                {
                    int n=k;
                    Dispatcher.BeginInvoke(DispatcherPriority.Input,(Action)delegate{
                        if(delivered!=n)starved=true;
                        root.UpdateLayout();
                        MouseTraffic(chart,16);totalMoves+=16;
                        PostDevice(delegate{
                            device.Fire(new Sample(seconds+(n+1)/(double)hz,-18,-22,0,stage));
                            delivered++;
                        });
                    });
                }
                Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
                root.UpdateLayout();
                Tests.Check(!starved&&delivered==hz&&history.LastTime==seconds+1,"data shown during input");
                Tests.Check(!initial.SequenceEqual(ChartPixels(chart)),"samples produce new pixels");
                totalSamples+=delivered;
                var pause=TooltipTests.Elements(pageBody).OfType<Button>().Single(b=>b.ToolTip as string=="暂停曲线");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                root.UpdateLayout();
                var frozen=ChartPixels(chart);
                device.Fire(new Sample(seconds+2,-5,-7,0,stage));
                MouseTraffic(chart,128);totalMoves+=128;
                root.UpdateLayout();
                Tests.Check(paused&&!device.Listen&&history.LastTime==seconds+1&&frozen.SequenceEqual(ChartPixels(chart)),"paused chart stable");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                device.Fire(new Sample(seconds+3,-4,-6,0,stage));
                Tests.Check(!paused&&device.Listen&&history.Series.Count==1&&history.LastTime==seconds+3,"resume chart");
                double target=chart.Comp?-17:-36;
                if(Math.Abs(target-chart.Threshold)<1)target-=2;
                chart.Change(target);chart.EndDrag();
                Tests.Check(Dirty&&Math.Abs(chart.Threshold-target)<.1&&device.writes==0,"threshold preview still responds");
                Discard();
            }
            Tests.Check(!Dirty&&device.writes==0,"no meter test writes");
            Console.WriteLine("PASS {0} routed moves without invalidation, {1} timely samples, pixels, pause/resume and thresholds on all plots",totalMoves,totalSamples);
        }
    }
}
