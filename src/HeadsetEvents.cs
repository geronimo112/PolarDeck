using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NT1Desk
{
    // The 0555 receiver can pack several PI records into a single 64-byte report.
    // Walk their declared boundaries instead of assuming the first is the answer.
    // Never inspect the zero padding, or consume a notification as a reply.
    internal static class HeadsetPacket
    {
        internal static IEnumerable<int> Messages(byte[] frame,int type)
        {
            var empty=Enumerable.Empty<int>();
            if(frame==null||frame.Length!=64||frame[0]!=2||frame[1]>62)return empty;
            var offsets=new List<int>(3);
            int limit=2+frame[1];
            for(int start=2;start<limit;)
            {
                if(limit-start<10||frame[start]!=0x50||frame[start+1]!=0x49)return empty;
                int length=frame[start+8]+256*frame[start+9];
                int op=start+10;
                if(length<2||op+length>limit)return empty;
                if(frame[start+2]==8)
                {
                    if(length<3||frame[op+2]!=length-3)return empty;
                    if(frame[op+1]==type)offsets.Add(op);
                }
                start=op+length;
            }
            return offsets;
        }
        internal static byte[] Reply(byte[] frame,int command)
        {
            byte[] answer=null;
            foreach(int op in Messages(frame,1))
            {
                if(frame[op]!=command)continue;
                if(answer!=null)return null;
                answer=new byte[frame[op+2]];
                Buffer.BlockCopy(frame,op+3,answer,0,answer.Length);
            }
            return answer;
        }
    }

    // Consumer-control collections are left to Windows.
    internal sealed class HeadsetEvent
    {
        internal int Id,Value;
        internal static IEnumerable<HeadsetEvent> Parse(byte[] frame)
        {
            foreach(int op in HeadsetPacket.Messages(frame,2))
            {
                if(frame[op]==0x15&&frame[op+2]==10){yield return new HeadsetEvent{Id=0x15};continue;}
                if(frame[op+2]!=1)continue;
                int id=frame[op],value=frame[op+3];
                if((id==32&&value<=1)||(id==33&&value<=100)||id==42||(id==85&&value<=1)||
                    (id==19&&BlackShark.Presets.Contains(value)))yield return new HeadsetEvent{Id=id,Value=value};
            }
        }
    }
    internal sealed partial class Desk
    {
        int readerGeneration;
        bool receiving;
        bool? linked;
        int? lastPower;
        TextBlock muteHint;
        int connectionChecks;
        readonly DispatcherTimer linkRetry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
        void InitLinkEvents()
        {
            linkRetry.Tick+=delegate{
                linkRetry.Stop();
                if(HubLive&&active==Peripheral.Razer&&!hubReading&&!hubWriting&&!HubDirty&&overlay==null)
                {
                    if(output!=null&&(output.Slider.Dragging||input.Slider.Dragging||output.Sending||input.Sending)){linkRetry.Start();return;}
                    connectionChecks++;ReadProduct(true);
                }
            };
        }
        void EndLinkEvents()
        {
            Interlocked.Increment(ref readerGeneration);receiving=false;linkRetry.Stop();
        }
        void CheckLinkListener()
        {
            bool available=attached.Any(x=>x.Kind==Peripheral.Razer);
            if(!available){linked=null;lastPower=null;}
            if(!HubLive||!available||(active.HasValue&&active!=Peripheral.Razer))
            {EndLinkEvents();return;}
            if(receiving)return;
            receiving=true;
            int id=Interlocked.Increment(ref readerGeneration);
            Task.Run(delegate{
                try
                {
                    using(var io=new DeviceWire(Peripheral.Razer))
                    while(id==Volatile.Read(ref readerGeneration))
                    {
                        var report=io.Wait(p=>p[0]==2,1100);
                        if(report==null)continue;
                        var events=HeadsetEvent.Parse(report).ToArray();
                        if(events.Length==0)continue;
                        PostDevice(delegate{
                            if(id!=readerGeneration||!HubLive)return;
                            foreach(var ev in events)LinkNotification(ev);
                        });
                    }
                }
                catch(Exception){/* USB removal. The discovery pass owns reconnection. */}
                finally{PostDevice(delegate{if(id==readerGeneration)receiving=false;});}
            });
        }
        void MarkLink(Attached item)
        {
            if(item.Kind!=Peripheral.Razer||!linked.HasValue||item.State=="有多个相同设备")return;
            item.State=linked.Value?"2.4 GHz 已连接"+(lastPower.HasValue?"   ·   "+lastPower.Value+"%":""):"等待耳机连接";
        }
        void LinkNotification(HeadsetEvent ev)
        {
            if(ev.Id==32){linked=ev.Value==1;if(!linked.Value)lastPower=null;}
            if(ev.Id==33){lastPower=ev.Value;linked=true;}
            if(active==null)
            {
                var device=attached.FirstOrDefault(x=>x.Kind==Peripheral.Razer);
                if(device!=null&&overlay==null&&(ev.Id==32||ev.Id==33))
                {MarkLink(device);if(catalogOpen)UpdateInventoryIfChanged();else if(!audioPage)DrawHub();}
                return;
            }
            if(active!=Peripheral.Razer)return;
            if(ev.Id==32&&ev.Value==0)
            {
                linkRetry.Stop();
                if(!hubWriting&&!hubReading)
                {
                    bool pending=HubDirty;CancelChanges();afterSaving=null;
                    if(overlay!=null)Dismiss();
                    current=edit=lastApplied=null;
                    readError="耳机的无线连接已断开，恢复后将自动重试。";
                    DrawHub();RefreshAudio();
                    if(pending)HubMessage("无线连接中断，最后的更改未发送。","Orange");
                }
                else HubMessage("耳机的无线连接已断开。","Orange");
                return;
            }
            if((ev.Id==32||ev.Id==33)&&current==null&&!hubWriting&&!hubReading&&!HubDirty)
            {
                connectionChecks=0;ScheduleLinkCheck(.8);
            }
            if(ev.Id==32&&ev.Value==1&&HubDirty)HubMessage("耳机已重连，正在核对设置。","Blue");
            if(current==null||hubWriting||hubReading)return;
            if(ev.Id==33||ev.Id==42)
            {
                if(ev.Id==33)current.Battery=edit.Battery=ev.Value;
                else current.Charging=edit.Charging=ev.Value!=0;
                SyncPower();
            }
            if(ev.Id==85)
            {
                current.PhysicalMute=edit.PhysicalMute=ev.Value==1;
                if(muteHint!=null)
                {
                    muteHint.Text=MuteMessage();
                    muteHint.Foreground=U.B(ev.Value==1?"Orange":"Dim");
                }
            }
            if(ev.Id==0x15&&!HubDirty&&!BlackShark.Fixed(current["preset"]))ScheduleLinkCheck(.45);
            if(ev.Id==19&&ev.Value!=current["preset"])
            {
                if(HubDirty){CancelChanges();DrawHub(true);HubMessage("耳机已切换音效，正在重新读取。","Orange");}
                ScheduleLinkCheck(.45);
            }
        }
        void ScheduleLinkCheck(double seconds)
        {
            if(!HubLive||active!=Peripheral.Razer)return;
            linkRetry.Stop();linkRetry.Interval=TimeSpan.FromSeconds(seconds);linkRetry.Start();
        }
        string MuteMessage()
        {
            if(current==null||!current.PhysicalMute.HasValue)return "只调节这副耳机的麦克风，不影响其他录音设备。";
            return current.PhysicalMute.Value?"耳机实体按键已静音，请按耳机上的静音键恢复。":"耳机实体麦克风已开启。";
        }
    }
}
