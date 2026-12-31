using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        // Only a short-lived working copy is needed for controls in motion and
        // edits that arrive while the previous hardware transaction is in flight.
        readonly DispatcherTimer sendChanges=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
        Func<DeviceSettings,DeviceSettings,DeviceSettings> sendToDevice=DeviceSession.ApplyDevice;
        Func<Peripheral,DeviceSettings> readAfterFailure=null;
        bool exclusiveSave;
        Action afterSaving;
        bool SavingChanges{get{return hubWriting||HubDirty;}}
        bool BlockControls{get{return exclusiveSave||afterSaving!=null||hubMissing||mouseSleeping&&current!=null;}}
        static bool AdjustingRail
        {
            get{var rail=Mouse.Captured as Rail;return rail!=null&&rail.Dragging;}
        }
        void InitImmediateUpdates()
        {
            sendChanges.Tick+=delegate{FlushChanges();};
        }
        void CancelChanges()
        {
            sendChanges.Stop();
            if(!hubWriting&&current!=null)edit=current.Copy();
            if(!hubWriting&&boom!=null)boomEdit=boom.Copy();
        }
        void DeviceEdited()
        {
            if(!active.HasValue||MicActive||current==null)return;
            if(lampBoard!=null)lampBoard.Refresh();
            hubNotice="";sendChanges.Stop();
            if(started&&!closing&&!hubWriting&&HubDirty&&!AdjustingRail)sendChanges.Start();
            UpdateHubFooter();
        }
        void FinishAdjustment()
        {
            if(!started||MicActive||closing||current==null||hubWriting||!HubDirty)return;
            FlushChanges();
        }
        bool WaitForSave(Action next)
        {
            if(!started||!SavingChanges)return false;
            afterSaving=next;
            UpdateHubFooter();FlushChanges();
            return true;
        }
        void ResumeAfterSave()
        {
            var next=afterSaving;afterSaving=null;
            UpdateHubFooter();ResumeScan();SyncTravel();
            if(next!=null&&!closing)Dispatcher.BeginInvoke(DispatcherPriority.Normal,next);
        }
        void FlushChanges()
        {
            sendChanges.Stop();
            if(!started||closing||hubWriting||MicActive||!active.HasValue)return;
            if(!HubDirty){ResumeAfterSave();return;}
            if(hubReading||AdjustingRail){sendChanges.Start();return;}
            if(hubMissing||mouseSleeping||active==Peripheral.Razer&&linked==false)
            {
                CancelChanges();DrawHub(true);
                HubMessage("连接已断开，此次更改没有写入。","Orange");
                afterSaving=null;UpdateHubFooter();return;
            }
            if(BoomDirty){CommitBoom();return;}
            CommitProduct(null);
        }
        static DeviceSettings PendingValues(DeviceSettings sent,DeviceSettings local,DeviceSettings confirmed)
        {
            var next=confirmed.Copy();
            if(!sent.Compatible(local)||!sent.Compatible(confirmed))return next;
            next.MergePrograms(sent,local);
            foreach(var pair in local.Values)
                if(pair.Value!=sent[pair.Key])next[pair.Key]=pair.Value;
            return next;
        }
        void CommitProduct(int? slot,BoardGroups parts=BoardGroups.None,int[] positions=null,int switchType=0,string rename=null)
        {
            if(!started||hubWriting||current==null||edit==null||closing)return;
            EndTravel(false);
            sendChanges.Stop();
            var a=current.Copy();var b=edit.Copy();int task=++job;
            hubWriting=true;
            bool changing=positions!=null;
            exclusiveSave=changing||slot.HasValue||a.Kind==Peripheral.Razer&&a["preset"]!=b["preset"];
            bool copy=parts!=BoardGroups.None;
            HubMessage(rename!=null?"正在保存配置名称…":changing?"正在备份并更换轴体，请勿触碰按键…":copy?(a.Slot==slot?"正在核对板载设置…":"正在备份并复制板载配置…"):slot.HasValue?"正在切换板载配置…":"正在同步到设备…","Blue");
            Task.Run(delegate{
                DeviceSettings result=null,actual=null;
                string problem=null;bool asleep=false;
                try{lock(deviceGate)result=rename!=null?BoardNames.Rename(a,slot.Value,rename):changing?Made68.ChangeSwitchOnDevice(a,positions,switchType):copy?DeviceSession.SaveToDevice(a,slot.Value,parts):
                    slot.HasValue?DeviceSession.SwitchDevice(a,slot.Value):sendToDevice(a,b);}
                catch(Exception error)
                {
                    problem=FriendlyError(error);
                    try{lock(deviceGate)actual=readAfterFailure==null?DeviceSession.ReadExpected(a):readAfterFailure(a.Kind);}
                    catch(Exception recovery){asleep=recovery is SleepingMouse;}
                }
                PostDevice(delegate{
                    if(task!=job||closing)return;
                    bool redraw=exclusiveSave;
                    hubWriting=exclusiveSave=false;
                    if(result==null)
                    {
                        // A failed or conflicting edit is never replayed on a later connection.
                        sendChanges.Stop();afterSaving=null;
                        if(overlay!=null)Dismiss();
                        current=actual;edit=actual==null?null:actual.Copy();lastApplied=null;
                        mouseSleeping=asleep;
                        if(asleep&&HubLive)retryMouse.Start();
                        readError=problem;chosenStage=-1;
                        if(current!=null&&active==Peripheral.Atk)together=Enumerable.Range(0,current["count"]).All(i=>current["x"+i]==current["y"+i]);
                        DrawHub(true);
                        HubMessage("未能同步。"+problem+(actual==null?"":" 已重新读取设备。"),"Red");
                        if(!inTray&&problem.Contains("未能确认完整恢复"))ShowSheet("请核对设备设置",U.Paragraph(problem,14),480);
                        if(active==Peripheral.Razer)RefreshAudio();
                        ResumeScan();return;
                    }
                    var next=changing||slot.HasValue?result.Copy():PendingValues(b,edit,result);
                    lastApplied=changing||slot.HasValue?null:a;boomUndo=null;
                    current=result;edit=next;
                    if(slot.HasValue)
                    {
                        chosenStage=-1;
                        if(active==Peripheral.Atk)together=Enumerable.Range(0,current["count"]).All(i=>current["x"+i]==current["y"+i]);
                    }
                    if(HubDirty)
                    {
                        HubMessage("正在同步到设备…","Blue");
                        if(!AdjustingRail)FlushChanges();
                        return;
                    }
                    if(redraw)DrawHub(true);
                    else
                    {
                        SyncPower();
                        if(active==Peripheral.MelGeek&&tab!=4&&tab!=6&&selectionLabel!=null)UpdateCaps();
                    }
                    HubMessage(rename!=null?"已"+(a.Kind==Peripheral.Atk?"在本机":"在键盘上")+"保存「"+SlotTitle(current,slot.Value)+"」。":
                        changing?"已设为"+Made68.SwitchName(switchType)+"，请前往「按键校准」。":copy?(slot==current.Slot?"已核对当前板载设置，与设备一致。":
                        "已另存到「"+SlotTitle(current,slot.Value)+"」，已返回「"+current.SlotName+"」。"):
                        slot.HasValue?"已切换到「"+current.SlotName+"」":current.Kind==Peripheral.Razer?"已同步到耳机":"已保存到「"+current.SlotName+"」","Green");
                    if(active==Peripheral.Razer)RefreshAudio();
                    ResumeAfterSave();
                });
            });
        }
        void UndoProduct()
        {
            if(current==null||hubWriting||HubDirty||hubReading||BlockControls)return;
            if(BoomPage&&boomUndo!=null)
            {
                boomEdit=boomUndo.Copy();DeviceEdited();DrawHub(true);
                return;
            }
            if(lastApplied!=null)UsePreset(lastApplied);
        }
    }
}
