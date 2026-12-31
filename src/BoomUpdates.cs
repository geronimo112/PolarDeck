using System;
using System.IO;
using System.Threading.Tasks;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        BoomSettings boom,boomEdit,boomUndo;
        Func<BoomSettings,BoomSettings,BoomSettings> boomCall=(before,next)=>BoomWorker.Call(before,next);
        string boomError;
        bool readingBoom;
        int boomRevision;
        bool BoomPage{get{return active==Peripheral.Razer&&tab==2&&current!=null;}}
        bool BoomDirty{get{return BoomPage&&boom!=null&&boomEdit!=null&&!boom.Same(boomEdit);}}
        void ClearBoom()
        {
            boomRevision++;readingBoom=false;boomError=null;boom=boomEdit=boomUndo=null;
        }
        void LoadBoom()
        {
            if(!started||!BoomPage||closing||readingBoom||boom!=null||boomError!=null||linked==false)return;
            int generation=++boomRevision;
            readingBoom=true;
            Task.Run(delegate{
                BoomSettings observed=null;string error=null;
                try{observed=boomCall(null,null);observed.Validate();}
                catch(Exception e){error=FriendlyError(e);observed=null;}
                PostDevice(delegate{
                    if(generation!=boomRevision||!BoomPage||closing)return;
                    readingBoom=false;
                    boom=observed;boomEdit=observed==null?null:observed.Copy();boomError=error;
                    if(boomPanel!=null)FillBoomPanel();
                    UpdateHubFooter();
                });
            });
        }
        void EditBoom(Action<BoomSettings> change,bool redraw=false)
        {
            if(!BoomPage||boomEdit==null||boomEdit.Bypassed||BlockControls||linked==false||closing)return;
            change(boomEdit);
            DeviceEdited();
            if(redraw&&boomPanel!=null)FillBoomPanel();
        }
        void UseBoomPreset(BoomSettings snapshot)
        {
            if(!BoomPage||boom==null||boom.Bypassed||SavingChanges||BlockControls||readingBoom||hubReading)return;
            if(!boom.SameTarget(snapshot))throw new IOException("耳麦输入已变化，请重新选择预设。");
            snapshot.Validate();
            if(boom.Same(snapshot)){HubMessage("耳麦音效已与预设一致。","Dim");return;}
            boomEdit=snapshot.Copy();DeviceEdited();DrawHub(true);FlushChanges();
        }
        void CommitBoom()
        {
            if(!BoomDirty||hubWriting||!started||closing)return;
            var before=boom.Copy();var next=boomEdit.Copy();
            int task=++job;
            hubWriting=true;
            HubMessage("正在同步耳麦输入设置…","Blue");
            Task.Run(delegate{
                BoomSettings observed=null;string error=null;
                try
                {
                    observed=boomCall(before,next);
                    if(!next.Same(observed))throw new IOException("耳麦同步后回读不一致。");
                }
                catch(Exception e)
                {
                    error=FriendlyError(e);
                    try{observed=boomCall(null,null);observed.Validate();}
                    catch{observed=null;}
                }
                PostDevice(delegate{
                    if(task!=job||closing)return;
                    hubWriting=false;
                    if(linked==false||hubMissing)
                    {
                        CancelChanges();afterSaving=null;
                        LinkNotification(new HeadsetEvent{Id=32,Value=0});
                        ResumeScan();return;
                    }
                    if(error!=null)
                    {
                        sendChanges.Stop();afterSaving=null;
                        CancelChanges();boom=observed;boomEdit=observed==null?null:observed.Copy();
                        boomUndo=null;boomError=observed==null?error:null;
                        if(overlay!=null)Dismiss();
                        DrawHub(true);HubMessage(error+(observed==null?"":" 已重新读取。"),"Orange");ResumeScan();return;
                    }
                    // boomEdit may already contain a later slider movement. The worker
                    // confirmed exactly the submitted values, so keep that newer edit.
                    boom=observed;boomUndo=before;lastApplied=null;
                    if(HubDirty)
                    {
                        HubMessage("正在同步设置…","Blue");
                        if(!AdjustingRail)FlushChanges();
                        return;
                    }
                    HubMessage("已同步耳麦输入设置","Green");
                    ResumeAfterSave();
                });
            });
        }
    }
}
