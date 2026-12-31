using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed class MouseStatus
    {
        internal DeviceModel Profile;
        internal int Slot,Stage,Rate,Count,Battery;
        internal bool Charging;
        internal static int Flags(byte[] p)
        {
            if(p==null||p.Length!=17||p[0]!=8||p[1]!=10||p[2]!=0||p[5]<1||p[5]>10||Duckbill.Check(p,0,17)!=0)
                return 0;
            return p[6]&127;
        }
    }
    internal sealed partial class Desk
    {
        int mouseGeneration,mouseFlags;
        bool watchingMouse,checkingMouse;
        readonly DispatcherTimer mouseWatch=new DispatcherTimer();
        void InitMouseWatch()
        {
            mouseWatch.Tick+=delegate{
                if(!HubLive||active!=Peripheral.Atk){StopMouseWatch();return;}
                if(!watchingMouse)WatchMouse();
                if(current==null||mouseSleeping){QueueMousePoll(15);return;}
                ProbeMouse();
            };
        }
        void StopMouseWatch()
        {
            Interlocked.Increment(ref mouseGeneration);
            watchingMouse=false;checkingMouse=false;mouseFlags=0;mouseWatch.Stop();
        }
        void QueueMousePoll(double seconds)
        {
            if(!HubLive||active!=Peripheral.Atk)return;
            mouseWatch.Stop();mouseWatch.Interval=TimeSpan.FromSeconds(seconds);mouseWatch.Start();
        }
        void WatchMouse()
        {
            if(!HubLive||active!=Peripheral.Atk){StopMouseWatch();return;}
            if(watchingMouse)return;
            QueueMousePoll(15);
            watchingMouse=true;
            int generation=Interlocked.Increment(ref mouseGeneration);string path=activePath;
            Task.Run(delegate{
                try
                {
                    using(var io=new DeviceWire(Peripheral.Atk,false,path))
                    while(generation==Volatile.Read(ref mouseGeneration))
                    {
                        // Only vendor 0x0a status messages. No pointer, wheel or key events.
                        var packet=io.Wait(p=>MouseStatus.Flags(p)!=0,1100);
                        if(packet==null)continue;
                        int flags=MouseStatus.Flags(packet);
                        PostDevice(delegate{
                            if(generation!=mouseGeneration||!HubLive||hubWriting)return;
                            mouseFlags|=flags;QueueMousePoll(.38);
                        });
                    }
                }
                catch(Exception){/* USB removal is handled by discovery. */}
                finally{PostDevice(delegate{if(generation==mouseGeneration)watchingMouse=false;});}
            });
        }
        void ProbeMouse()
        {
            if(!HubLive||active!=Peripheral.Atk||checkingMouse||current==null||hubMissing)return;
            if(hubReading||hubWriting||overlay!=null||Mouse.Captured!=null){QueueMousePoll(1);return;}
            int generation=mouseGeneration,version=job,flags=mouseFlags;string path=current.Path;
            mouseFlags=0;checkingMouse=true;
            QueueMousePoll(15);
            Task.Run(delegate{
                MouseStatus status=null;bool sleeping=false,invalid=false;
                try{lock(deviceGate)using(var device=new Duckbill(new DeviceWire(Peripheral.Atk,false,path)))status=device.Status();}
                catch(SleepingMouse){sleeping=true;}
                catch(InvalidDataException){invalid=true;}
                catch(Exception){/* A later read or the preflight check verifies the full identity. */}
                PostDevice(delegate{
                    if(generation!=mouseGeneration)return;
                    checkingMouse=false;
                    if(!HubLive||active!=Peripheral.Atk||version!=job||current==null||hubWriting||hubReading)return;
                    if(invalid){RefreshMouseIdentity();return;}
                    if(status!=null||sleeping)ReceiveStatus(status,flags);
                });
            });
        }
        void RefreshMouseIdentity()
        {
            // Do not keep a stale editor open after a receiver changes model.
            CancelChanges();lastApplied=null;chosenStage=-1;
            if(!HubLive)return;
            if(overlay!=null)Dismiss();
            ReadProduct();
        }
        void ReceiveStatus(MouseStatus status,int flags)
        {
            if(status==null)
            {
                bool pending=HubDirty;
                if(pending){CancelChanges();DrawHub(true);}
                if(!mouseSleeping)HubMessage(pending?"鼠标已休眠，最后的更改未发送。":"鼠标已休眠，移动鼠标即可继续。","Orange");
                mouseSleeping=true;
                if(HubLive)retryMouse.Start();
                UpdateHubFooter();return;
            }
            if(status.Profile!=null&&status.Profile!=current.Profile)
            {
                RefreshMouseIdentity();
                return;
            }
            bool waking=mouseSleeping;
            mouseSleeping=false;retryMouse.Stop();
            current.Battery=edit.Battery=status.Battery;
            current.Charging=edit.Charging=status.Charging;SyncPower();
            bool changed=current.Slot!=status.Slot||current["stage"]!=status.Stage||current["count"]!=status.Count||
                current["rate"]!=status.Rate||(flags&0x3f)!=0;
            if(changed&&HubDirty)
            {
                HubMessage("鼠标报告了设置变化，正在核对。","Orange");return;
            }
            if(changed||waking&&!HubDirty)
            {
                if(overlay!=null||Mouse.Captured!=null){mouseFlags|=flags|1;QueueMousePoll(1);return;}
                if(current.Slot!=status.Slot||current["stage"]!=status.Stage)chosenStage=-1;
                if(HubLive)ReadProduct(true);else UpdateHubFooter();
                return;
            }
            if(waking)HubMessage("鼠标已唤醒","Blue");
        }
    }
}
