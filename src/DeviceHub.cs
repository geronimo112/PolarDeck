using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed class Attached
    {
        internal Peripheral Kind;
        internal string State;
        internal DeviceModel Model;
        internal DeviceModel Profile{get{return Model??DeviceModel.Default(Kind);}}
        internal string ReceiverPath;
        internal bool Ready;
        internal string Receiver;
        internal bool ReceiverPresent;
        internal bool WiredMouse{get{return Kind==Peripheral.Atk&&DeviceWire.DirectMouse(Receiver);}}
        internal bool Recognized;
        internal bool ReceiverOnly{get{return Kind==Peripheral.Atk&&!Ready&&!Recognized&&!WiredMouse&&!Remembered;}}
        internal bool Remembered;
        internal string ScreenKey;
        internal CoolerLook Look;
        internal void IdentifyScreen(CoolerIdentity id)
        {
            Model=DeviceModel.ForPanel(id.Panel);ScreenKey=id.Binding;
            Look=CoolerLook.Read(id.Panel,ScreenKey);
        }
        internal string Name
        {
            get
            {
                if(ReceiverOnly)return "ATK 8K 接收器";
                if(Kind==Peripheral.MythCool&&!Recognized&&!Ready&&!Remembered)return "USB 副屏";
                if(Kind==Peripheral.MythCool&&Look!=null)return Look.Title;
                return Profile.Title;
            }
        }
        internal static string Product(Peripheral kind){return DeviceModel.Default(kind).Title;}
        internal static string Category(Peripheral kind)
        {
            if(kind==Peripheral.MythCool)return "水冷屏";
            return kind==Peripheral.Rode?"麦克风":kind==Peripheral.Atk?"鼠标":kind==Peripheral.Razer?"耳机":"键盘";
        }
        internal static string Art(Peripheral kind){return DeviceModel.Default(kind).Art;}
        // USB enumeration is the sole source of cards. One vendor HID interface
        // represents the whole product, including any Windows audio functions.
        internal static List<Attached> Discover(Peripheral kind,bool queryMouse,object gate)
        {
            var found=new List<Attached>();
            if(kind==Peripheral.Rode)
            {
                if(Hid.Find().Count>0)found.Add(new Attached{Kind=kind,Ready=true,State="USB 已连接"});
                return found;
            }
            if(kind==Peripheral.MythCool)
            {
                var screen=CoolerUsb.Discover();
                if(screen!=null)found.Add(screen);
                return found;
            }
            var ids=DeviceWire.Descriptors(kind).Where(h=>DeviceWire.Match(kind,h)).ToArray();
            foreach(var match in ids)
            {
                var item=new Attached{Kind=kind,Ready=kind!=Peripheral.Atk,Receiver=match.Path,
                    Model=DeviceModel.Descriptor(kind,match),State=kind==Peripheral.MelGeek?"USB 已连接":"2.4 GHz 接收器"};
                if(kind==Peripheral.Razer&&ids.Length!=1)
                {item.State="有多个相同设备";item.Ready=false;found.Add(item);break;}
                if(kind==Peripheral.Atk)
                {
                    item.ReceiverPresent=!item.WiredMouse;
                    if(item.WiredMouse)item.State="USB 已连接";else item.ReceiverPath=match.Path;
                    if(queryMouse)
                    {
                        try
                        {
                            using(var mouse=new Duckbill(new DeviceWire(kind,false,match.Path)))
                            {
                                // Descriptor reads must never own the global write gate.
                                lock(gate)mouse.Identify();
                                item.Model=mouse.Profile;
                            }
                            item.Ready=item.Recognized=true;item.State=item.WiredMouse?"USB 有线已连接":"2.4 GHz 已连接";
                        }
                        catch(SleepingMouse){item.State="等待鼠标唤醒";}
                        catch(IOException){item.State=item.WiredMouse?"USB 等待回应":"接收器已连接";}
                        catch(InvalidDataException){item.State="型号待确认";}
                        catch(System.ComponentModel.Win32Exception){item.State=item.WiredMouse?"USB 暂时忙碌":"接收器暂时忙碌";}
                    }
                }
                found.Add(item);
            }
            return found;
        }
        internal static void MergeTransports(List<Attached> list)
        {
            var mice=list.Where(x=>x.Kind==Peripheral.Atk).ToArray();
            foreach(var receiver in mice.Where(x=>!x.WiredMouse))
            {
                var direct=mice.Where(x=>x.WiredMouse&&!x.ReceiverPresent&&
                    x.Model!=null&&x.Model==receiver.Model).ToArray();
                if(direct.Length!=1)continue;
                direct[0].ReceiverPresent=true;direct[0].ReceiverPath=receiver.Receiver;
                list.Remove(receiver);
            }
        }
    }

    internal sealed partial class Desk
    {
        bool integrated,scanning,scanned,hubReading,hubWriting,hubMissing,mouseSleeping;
        bool pendingScan,manualScan;
        Grid hubHost;
        Peripheral? active;
        string activePath;
        Attached ActiveCard{get{return attached.FirstOrDefault(d=>d.Kind==active&&(activePath==null||d.Receiver==activePath));}}
        int job,tab;
        List<Attached> attached=new List<Attached>();
        DeviceSettings current,edit;
        DeviceSettings lastApplied;
        readonly object deviceGate=new object();
        DeviceDiscovery probes;
        string scanWarning="";
        readonly DispatcherTimer discovery=new DispatcherTimer{Interval=TimeSpan.FromSeconds(6)};
        readonly DispatcherTimer usbDebounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        readonly DispatcherTimer retryMouse=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        string hubNotice="",hubColor="Dim",readError;
        bool MicActive{get{return !integrated||active==Peripheral.Rode;}}
        bool HubDirty{get{return BoomDirty||current!=null&&edit!=null&&!current.Same(edit);}}
        bool HubLive{get{return started&&integrated&&!closing&&!inTray&&WindowState!=WindowState.Minimized;}}
        void HubMessage(string text,string color="Dim")
        {
            hubNotice=text;hubColor=color;UpdateHubFooter();
        }
        internal void EnableDevices()
        {
            integrated=true;
            engine.Park();
            probes=new DeviceDiscovery((kind,mouse,headset)=>DeviceDiscovery.Read(kind,mouse,headset,deviceGate));
            discovery.Tick+=delegate{Scan(false);};
            usbDebounce.Tick+=delegate{usbDebounce.Stop();Scan(false);};
            retryMouse.Tick+=delegate{
                if(!HubLive||active!=Peripheral.Atk||!mouseSleeping||hubReading||hubWriting||overlay!=null||hubMissing)return;
                if(current!=null)ProbeMouse();else ReadProduct(true);
            };
            InitAudioRefresh();InitLinkEvents();InitMouseWatch();InitImmediateUpdates();InitTravel();
            BuildShell();
        }
        void UsbNotice()
        {
            if(!HubLive)return;
            if(audioPage){RefreshAudio();return;}
            usbDebounce.Stop();usbDebounce.Start();
        }
        void StopHub()
        {
            CloseCooler();
            StopFirmwareFile();
            StopSoftwareUpdates();
            CancelCatalog();
            EndTravel(true);
            ClearTriggerView();
            pendingScan=manualScan=false;
            sendChanges.Stop();afterSaving=null;
            discovery.Stop();usbDebounce.Stop();retryMouse.Stop();soundRefresh.Stop();
            EndLinkEvents();StopMouseWatch();
            job++;
        }
        void HubVisibilityChanged()
        {
            if(!integrated)return;
            if(started&&active==Peripheral.MythCool)CoolerVisibility(HubLive);
            SyncTravel();
            if(!HubLive)
            {
                discovery.Stop();usbDebounce.Stop();retryMouse.Stop();soundRefresh.Stop();EndLinkEvents();StopMouseWatch();
                return;
            }
            if(active==null&&!audioPage)discovery.Start();else discovery.Stop();
            if(active==Peripheral.Atk&&mouseSleeping)retryMouse.Start();else retryMouse.Stop();
            WatchMouse();
            if(active==Peripheral.Razer||audioPage){soundRefresh.Start();RefreshAudio();}else soundRefresh.Stop();
            CheckLinkListener();
            if(active==Peripheral.Razer&&!hubReading&&current==null){connectionChecks=0;ScheduleLinkCheck(1.1);}
            else if(active!=Peripheral.Razer)linkRetry.Stop();
            Scan(false);
        }
        static string FriendlyError(Exception e)
        {
            if(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException)return e.Message;
            return "暂时无法和设备通信，请检查连接后重新读取。 ("+e.HResult.ToString("X8")+")";
        }
        void Scan(bool manual)
        {
            if(!HubLive||audioPage)return;
            if(scanning||hubReading||hubWriting){pendingScan=true;manualScan|=manual;return;}
            pendingScan=manualScan=false;
            scanning=true;
            bool checkMouse=active==null;
            bool checkHeadset=checkMouse&&(manual||!attached.Any(item=>item.Kind==Peripheral.Razer));
            if(manual&&active==null)HubMessage("正在检查 USB 设备…");
            Task.Run(async delegate{
                DiscoveryResult result;
                try{result=await probes.Collect(checkMouse,checkHeadset).ConfigureAwait(false);}
                catch(Exception)
                {
                    result=new DiscoveryResult();
                    result.Unavailable.AddRange(KnownProducts.Order);
                }
                PostDevice(delegate{
                    scanning=false;
                    if(!HubLive||audioPage)return;
                    if(pendingScan)ResumeScan();
                    var list=result.Devices;
                    var connection=result.Headset;
                    // A late or faulty descriptor is not evidence of removal.
                    // Leave the editor intact, but never publish a stale card
                    // as a new connection on the gallery.
                    if(active.HasValue&&result.Unavailable.Contains(active.Value))return;
                    if(connection.HasValue&&active==null){linked=connection;if(linked!=true)lastPower=null;}
                    foreach(var item in list)
                    {
                        var previous=attached.FirstOrDefault(x=>x.Kind==item.Kind&&x.Receiver==item.Receiver);
                        if(previous!=null&&item.Kind==Peripheral.Atk)
                        {
                            if(!checkMouse||item.State=="等待鼠标唤醒")
                            {
                                if(!checkMouse){item.Ready=previous.Ready;item.State=previous.State;}
                                item.Model=previous.Model;item.Recognized=previous.Recognized;
                            }
                        }
                        if(item.Kind==Peripheral.Atk&&!item.WiredMouse&&item.State=="等待鼠标唤醒"&&item.Model==null)
                        {
                            var remembered=known.OnlyMouse;
                            if(remembered!=null&&list.Count(d=>d.Kind==Peripheral.Atk)==1){item.Model=remembered;item.Recognized=true;}
                        }
                        MarkLink(item);
                    }
                    foreach(var receiver in list.Where(d=>d.Kind==Peripheral.Atk&&!d.WiredMouse&&(!checkMouse||d.State=="等待鼠标唤醒")))
                    {
                        var previous=attached.FirstOrDefault(d=>d.WiredMouse&&d.ReceiverPath==receiver.Receiver);
                        if(previous!=null&&receiver.Model==null)
                        {
                            receiver.Model=previous.Model;receiver.Recognized=true;receiver.State="等待鼠标唤醒";
                        }
                    }
                    Attached.MergeTransports(list);
                    Func<Attached,string> identity=x=>x.Profile.Id+x.Name+x.State+x.Receiver+x.ReceiverPresent+x.ReceiverPath+x.ScreenKey;
                    string warning=result.Warning;
                    bool changed=!scanned||warning!=scanWarning||!list.Select(identity).SequenceEqual(attached.Select(identity));
                    scanWarning=warning;
                    var oldMouse=active==Peripheral.Atk?ActiveCard:null;
                    var newMouse=oldMouse==null?null:list.FirstOrDefault(x=>x.Kind==Peripheral.Atk&&x.Receiver==oldMouse.Receiver);
                    if(oldMouse!=null&&newMouse==null)
                        newMouse=list.FirstOrDefault(x=>x.Kind==Peripheral.Atk&&oldMouse.Model!=null&&x.Model==oldMouse.Model);
                    bool switchMouse=newMouse!=null&&oldMouse.Receiver!=newMouse.Receiver;
                    attached=list;scanned=true;known.Observe(list);
                    RestoreAfterScan();
                    CheckLinkListener();
                    if(active==null)
                    {
                        if(changed||manual)
                        {
                            hubNotice=scanWarning!=""?scanWarning:manual?"设备列表已更新":"";
                            hubColor=scanWarning!=""?"Orange":"Dim";
                            if(catalogOpen)UpdateInventoryIfChanged();else DrawHub();
                        }
                        return;
                    }
                    if(switchMouse)
                    {
                        if(hubReading||hubWriting){pendingScan=true;return;}
                        if(overlay!=null)Dismiss();
                        afterSaving=null;CancelChanges();StopMouseWatch();activePath=newMouse.Receiver;
                        chosenStage=-1;mouseSleeping=hubMissing=false;retryMouse.Stop();
                        ReadProduct();WatchMouse();return;
                    }
                    if(active==Peripheral.Rode||hubReading||hubWriting)return;
                    if(active==Peripheral.MythCool&&ActiveCard!=null&&ActiveCard.ScreenKey!=null&&coolerIdentity!=null&&
                        ActiveCard.ScreenKey!=coolerIdentity.Binding)
                    {
                        if(overlay!=null)Dismiss();
                        CancelCoolerRestore();InterruptCooler();coolerIdentity=null;coolerScene=null;
                        ReturnToDevices();HubMessage("水冷屏已更换，请重新进入并核对设备。","Orange");return;
                    }
                    if(active==Peripheral.MelGeek&&current!=null&&ActiveCard!=null&&ActiveCard.Profile!=current.Profile)
                    {
                        if(overlay!=null)Dismiss();
                        afterSaving=null;CancelChanges();ResetKeySelection();ReadProduct();return;
                    }
                    bool missing=ActiveCard==null;
                    if(missing==hubMissing)return;
                    hubMissing=missing;
                    if(missing)
                    {
                        if(active==Peripheral.MythCool){coolerIdentity=null;InterruptCooler();}
                        StopKeyAdjustment();
                        CancelChanges();
                        HubMessage("USB 已断开，重连后会重新读取。","Orange");
                        if(overlay==null)ReturnToDevices();
                    }
                    else ReadProduct();
                });
            });
        }
        void ResumeScan()
        {
            if(pendingScan&&HubLive&&!scanning&&!hubReading&&!hubWriting)Scan(manualScan);
        }
        Button BackToDevices()
        {
            var b=U.Btn(U.H(U.Right(U.Icon("back","Blue",16),6),U.Text("所有设备",14,"Blue",true)),
                ReturnToDevices,"Clear","Blue","返回所有设备  Esc");
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Padding=new Thickness(9,2,10,2);
            return b;
        }
        void ReturnToDevices()
        {
            if(busy||overlay!=null)return;
            if(audioPage)
            {
                if(changingRoute)return;
                audioPage=false;hubNotice="";DrawHub();HubVisibilityChanged();return;
            }
            if(catalogOpen){catalogOpen=false;CancelCatalog();DrawHub();return;}
            if(!MicActive&&WaitForSave(ReturnToDevices))return;
            if(MicActive&&Dirty)
            {
                Confirm("放弃麦克风草稿？","返回设备列表后，麦克风会保留上次应用的设置。","放弃并返回",delegate{
                    if(Dirty)Discard();
                    edit=null;ReturnToDevices();
                });
                return;
            }
            job++;hubReading=false;mouseSleeping=false;hubMissing=false;
            CancelLive();engine.Park();online=false;busy=false;
            if(active==Peripheral.Rode){info=null;identity=null;offlineReason="正在连接麦克风";}
            if(active==Peripheral.MythCool)DetachCoolerPreview();
            active=null;activePath=null;current=edit=lastApplied=null;
            hubNotice="";readError=null;
            shell.Visibility=Visibility.Collapsed;hubHost.Visibility=Visibility.Visible;
            DrawHub();HubVisibilityChanged();
        }
        void EnterProduct(Attached item)
        {
            if(catalogOpen||audioPage)return;
            // The refresh timer replaces the snapshot even if all labels are unchanged.
            // An existing card must still open, using the current hardware identity.
            if(active!=null||overlay!=null||item==null||item.Remembered||!attached.Any(x=>x.Kind==item.Kind&&x.Receiver==item.Receiver&&x.Model==item.Model))return;
            active=item.Kind;activePath=item.Receiver;hubMissing=false;tab=0;readError=null;hubNotice="";
            current=edit=lastApplied=null;
            mouseSleeping=false;ResetKeySelection();together=true;chosenStage=-1;
            if(MicActive)
            {
                hubHost.Children.Clear();hubHost.Visibility=Visibility.Collapsed;
                shell.Visibility=Visibility.Visible;online=false;info=null;busy=false;
                offlineReason="正在连接麦克风";notice=null;Navigate(Page.Main,true);
                engine.Sleeping=false;
            }
            else ReadProduct();
            HubVisibilityChanged();
        }
        void ReadProduct(bool wakeCheck=false)
        {
            if(active==null||MicActive||hubReading||overlay!=null)return;
            if(active==Peripheral.MythCool){ReadCooler();return;}
            if(wakeCheck&&SavingChanges)return;
            if(!wakeCheck&&WaitForSave(delegate{ReadProduct();}))return;
            EndTravel(false);
            var kind=active.Value;string path=activePath;
            int task=++job;
            hubReading=true;
            if(!wakeCheck)
            {
                if(kind==Peripheral.Razer){connectionChecks=0;linkRetry.Stop();}
                readError=null;hubNotice="";current=edit=lastApplied=null;
                DrawHub();
            }
            Task.Run(delegate{
                DeviceSettings state=null;string error=null;bool sleeping=false;
                try{lock(deviceGate)state=DeviceSession.ReadDevice(kind,path);}
                catch(Exception ex){sleeping=ex is SleepingMouse;error=FriendlyError(ex);}
                PostDevice(delegate{
                    if(task!=job||closing||active!=kind)return;
                    hubReading=false;
                    ResumeScan();
                    if(wakeCheck&&(HubDirty||overlay!=null||Mouse.Captured!=null))
                    {
                        if(kind==Peripheral.Razer&&state!=null)ScheduleLinkCheck(1.4);
                        else if(kind==Peripheral.Atk&&state!=null)QueueMousePoll(1.4);
                        UpdateHubFooter();
                        return;
                    }
                    if(wakeCheck&&sleeping){if(current!=null)ReceiveStatus(null,0);return;}
                    if(kind==Peripheral.Razer)
                    {
                        if(state!=null)
                        {
                            linked=true;lastPower=state.Battery<0?(int?)null:state.Battery;linkRetry.Stop();
                        }
                        else
                        {
                            linked=null;lastPower=null;
                            if(connectionChecks<3)ScheduleLinkCheck(new[]{5.0,14.0,38.0}[connectionChecks]);
                            if(wakeCheck&&current==null)return;
                        }
                    }
                    mouseSleeping=sleeping;
                    if(HubLive&&sleeping)retryMouse.Start();else retryMouse.Stop();
                    if(wakeCheck&&state!=null&&current!=null&&current.Same(state)&&
                        (kind!=Peripheral.Razer||(current.ReportedBands??new int[0]).SequenceEqual(state.ReportedBands??new int[0])))
                    {
                        current=state;edit=state.Copy();SyncPower();
                        if(muteHint!=null)muteHint.Text=MuteMessage();
                        HubMessage("");return;
                    }
                    if(wakeCheck)lastApplied=null;
                    current=state;edit=state==null?null:state.Copy();readError=error;hubMissing=false;
                    if(state!=null&&kind==Peripheral.Atk&&tab==3&&!state.Profile.DpiLight)tab=0;
                    if(state!=null&&kind==Peripheral.MelGeek)mappingLayer=state["layer"];
                    if(state!=null&&kind==Peripheral.Atk)
                    {
                        together=Enumerable.Range(0,state["count"]).All(i=>state["x"+i]==state["y"+i]);
                        var item=attached.FirstOrDefault(x=>x.Kind==kind&&x.Receiver==state.Path);
                        if(item!=null){item.Model=state.Profile;item.Recognized=item.Ready=true;item.State=state.WiredMouse?"USB 有线已连接":"2.4 GHz 已连接";known.Observe(attached);}
                    }
                    hubNotice="";DrawHub(wakeCheck);
                    if(kind==Peripheral.Razer)RefreshAudio();
                });
            });
        }
        void HubShortcut(KeyEventArgs e)
        {
            if(overlay!=null||e.OriginalSource is TextBox)return;
            if(audioPage)
            {
                if(e.Key==Key.Escape){ReturnToDevices();e.Handled=true;}
                if(e.Key==Key.F5||e.Key==Key.R&&Keyboard.Modifiers==ModifierKeys.Control){RefreshAudio();e.Handled=true;}
                return;
            }
            if(catalogOpen)
            {
                if(e.Key==Key.Escape){ReturnToDevices();e.Handled=true;}
                if(e.Key==Key.F5){StartCatalog(true,null);e.Handled=true;}
                return;
            }
            PreviewLamp(e);
            if(e.Key==Key.Escape&&active!=null){ReturnToDevices();e.Handled=true;return;}
            if(e.Key==Key.F5||e.Key==Key.R&&Keyboard.Modifiers==ModifierKeys.Control)
            {if(active==null)Scan(true);else ReadProduct();e.Handled=true;return;}
            if(Keyboard.Modifiers!=ModifierKeys.Control||current==null)return;
            switch(e.Key)
            {
                case Key.Z:UndoProduct();break;
                case Key.S:SaveProduct();break;
                default:return;
            }
            e.Handled=true;
        }
    }
}
