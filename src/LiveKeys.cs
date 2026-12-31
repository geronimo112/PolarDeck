using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        readonly DispatcherTimer travelTimer=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(16)};
        readonly byte[] levels=new byte[Made68.Count];
        readonly int[] adc=new int[Made68.Count];
        readonly bool[] complete=new bool[Made68.Count];
        MagneticFeed feed;
        Task travelTask;
        DeviceSettings interruptedTravel;
        bool CalibrationActive{get{return feed!=null&&feed.Begin;}}
        bool TravelVisible
        {
            get{return HubLive&&IsVisible&&IsActive&&overlay==null&&active==Peripheral.MelGeek&&
                current!=null&&!hubReading&&!hubWriting&&!hubMissing&&
                (tab==7||tab<3&&selectedKeys.Count!=0&&switchView!=null);}
        }
        void InitTravel()
        {
            Activated+=delegate{SyncTravel();};
            Deactivated+=delegate{StopKeyAdjustment();EndTravel(false);if(lampBoard!=null)lampBoard.Activate(false);};
            travelTimer.Tick+=delegate{PaintTravel();};
        }
        void FilterTravelKeys()
        {
            if(feed!=null&&!feed.Stop&&!feed.CalibrationPage&&tab<3)feed.Select(selectedKeys.ToArray(),edit);
            if(selectedKeys.Count==0&&tab<3)EndTravel(false);
        }
        void EndTravel(bool wait)
        {
            travelTimer.Stop();
            if(feed==null)return;
            feed.Stop=true;
            if(wait&&travelTask!=null)travelTask.Wait();
            Array.Clear(levels,0,levels.Length);Array.Clear(adc,0,adc.Length);Array.Clear(complete,0,complete.Length);
            if(active==Peripheral.MelGeek&&edit!=null)
            {
                if(tab<3&&switchView!=null){RefreshSwitch();UpdateCaps();}
                if(tab==7)ShowAxisStatus();
            }
        }
        void SyncTravel()
        {
            SyncLights();
            if(!TravelVisible||current==interruptedTravel)
            {
                if(feed!=null&&!feed.Stop)EndTravel(false);
                return;
            }
            if(feed!=null)
            {
                if(feed.CalibrationPage!=(tab==7))EndTravel(false);
                else if(!feed.Stop)FilterTravelKeys();
                return;
            }
            if(current["report"]!=0)
            {
                interruptedTravel=current;
                HubMessage("键盘的行程通道已被占用。请关闭其他驱动后重新读取。","Orange");return;
            }
            var next=feed=new MagneticFeed(tab==7);
            next.Select(tab==7?Enumerable.Range(0,Made68.Count).ToArray():selectedKeys.ToArray(),edit);
            var basis=current;
            travelTimer.Start();
            travelTask=Task.Run(delegate{
                try
                {
                    lock(deviceGate)
                    {
                        if(!next.Stop)using(var device=new Made68(new DeviceWire(Peripheral.MelGeek,false,basis.Path)))device.Watch(next,basis);
                    }
                }
                catch(Exception e){next.Problem=FriendlyError(e);}
                PostDevice(delegate{
                    if(feed!=next)return;
                    EndTravel(false);feed=null;travelTask=null;
                    if(active==Peripheral.MelGeek&&current==basis)
                    {
                        if(next.RestoreProblem!=null||next.Problem!=null)
                        {
                            interruptedTravel=basis;
                            HubMessage(next.RestoreProblem??next.Problem,"Orange");
                        }
                        else if(next.Confirmed)HubMessage("键盘已确认保存校准数据。","Green");
                        else if(next.Begin)HubMessage("已退出手动校准，未发送保存请求。");
                        UpdateHubFooter();
                        if(tab==7)ShowAxisStatus();
                    }
                    SyncTravel();
                });
            });
        }
        void PaintTravel()
        {
            if(feed==null||feed.Stop||!TravelVisible){EndTravel(false);return;}
            if(!feed.Ready)return;
            if(tab==7){feed.Snapshot(levels,adc,complete);ShowAxisStatus();return;}
            PaintSelectedMotion(feed);
        }
        void PaintSelectedMotion(MagneticFeed source)
        {
            if(switchView==null||selectedKeys.Count==0)return;
            var m=source.SelectedMotion(sampleKey,levels,switchView.Motion);
            foreach(int i in selectedKeys)
            {
                var ink=U.B(levels[i]>1?"Green":"Primary");
                var b=keyFaces[i];
                if(b.Background!=ink)b.Background=b.BorderBrush=ink;
            }
            if(m==null||!selectedKeys.Contains(m.Index))return;
            if(m.Index!=sampleKey){sampleKey=m.Index;RefreshSwitch();}
            var visible=switchView.Motion;
            if(m.SameFrame(visible))return;
            switchView.Show(m,tab);
            RefreshDepthCaption();
        }
        bool TravelKey(KeyEventArgs e)
        {
            if(!TravelVisible||feed==null||!feed.Ready||e.OriginalSource is TextBox)return false;
            if(tab<3&&Keyboard.Modifiers==ModifierKeys.Control&&
                (e.Key==Key.S||e.Key==Key.Z||e.Key==Key.Q||e.Key==Key.R))return false;
            // Suppress focus navigation and accidental slider/button activation
            // in this window while the corresponding physical key is being tested.
            int index=-1;
            switch(e.Key)
            {
                case Key.Escape:index=0;break;
                case Key.Space:index=61;break;
                case Key.Enter:index=42;break;
                case Key.Tab:index=15;break;
                case Key.Home:index=14;break;
                case Key.Up:index=56;break;
                case Key.Left:index=65;break;
                case Key.Down:index=66;break;
                case Key.Right:index=67;break;
                case Key.PageDown:index=57;break;
                case Key.PageUp:index=43;break;
            }
            int code=MacroTape.FromKey(e.Key==Key.System?e.SystemKey:e.Key);
            if(CalibrationActive||tab==7&&index>=0&&index!=0||tab<3&&(index>=0&&selectedKeys.Contains(index)||
                code>0&&selectedKeys.Any(i=>edit["map"+i]==code||Made68.Defaults[i]==code)))
            {e.Handled=true;return true;}
            return false;
        }
    }
}
