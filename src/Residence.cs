using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        ITray tray;
        bool inTray,exitRequested,started;
        Button closeButton;
        WindowState returnState=WindowState.Normal;

        // For an explicitly enabled login start, create the existing tray owner
        // without first showing a window. Fall back to the window if Explorer is not ready.
        internal bool StartInTray()
        {
            if(!prefs.Resident||started)return false;
            new WindowInteropHelper(this).EnsureHandle();
            if(tray==null||!tray.Ensure())return false;
            inTray=true;
            BeginDesk();
            return true;
        }
        void BeginDesk()
        {
            if(started)return;
            started=true;engine.Start();HubVisibilityChanged();
            // Only Program opts into login and startup playback. A read-only
            // integration host may construct a Desk and visit device pages.
            if(loginStart!=null)BeginCoolerRestore();
        }

        void AttachDesktop(object sender,EventArgs e)
        {
            var handle=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(DesktopMessage);
            DesktopShell.StyleWindow(this,prefs.Dark);
            if(tray==null)tray=new DesktopShell(handle);
            if(prefs.Resident)tray.Ensure();
        }
        IntPtr DesktopMessage(IntPtr window,int message,IntPtr w,IntPtr l,ref bool handled)
        {
            if(closing||allowClose)return IntPtr.Zero;
            if(message==0x0219&&integrated)UsbNotice();
            if(message!=0&&message==DesktopShell.RestoreMessage)
            {
                handled=true;
                QueueDesktop(ShowDesk);
            }
            else if(message!=0&&message==DesktopShell.TaskbarCreated&&prefs.Resident)
                QueueDesktop(RecoverTray);
            else if(message==DesktopShell.CallbackMessage&&prefs.Resident)
            {
                var native=tray as DesktopShell;
                if(native!=null)
                {
                    handled=true;
                    if(native.IsOpenEvent(l))QueueDesktop(ShowDesk);
                    else if(native.IsMenuEvent(l))QueueDesktop(delegate{
                        int choice=native.Menu();
                        if(choice==1)ShowDesk();
                        if(choice==2)RequestExit();
                    });
                }
            }
            return IntPtr.Zero;
        }
        void QueueDesktop(Action work)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Normal,(Action)delegate{
                if(!closing&&!allowClose)work();
            });
        }
        void RecoverTray()
        {
            if(!prefs.Resident||tray==null||tray.Ensure())return;
            // A lost notification area must never strand an invisible process.
            if(inTray)ShowDesk();
            Tell("系统托盘暂不可用。按 Ctrl+Q 可退出。","Orange");
        }
        void SetResident(bool enabled)
        {
            prefs.Resident=enabled;
            if(tray!=null)
            {
                if(enabled)RecoverTray();
                else tray.Remove();
            }
            UpdateCloseTip();SavePrefs();
        }
        void UpdateCloseTip()
        {
            string action=prefs.Resident?"关闭到系统托盘":"退出 PolarDeck";
            closeButton.ToolTip=action;
            AutomationProperties.SetName(closeButton,action);
        }
        void ParkDesk()
        {
            if(inTray)return;
            if(tray==null||!tray.Ensure())
            {
                Tell("系统托盘暂不可用。按 Ctrl+Q 可退出。","Orange");
                return;
            }
            inTray=true;
            HubVisibilityChanged();
            CancelLive();
            if(calibrationPanel!=null)Dismiss();
            noticeTimer.Stop();notice=null;
            UpdatePolling();
            engine.Park();
            Hide();
            deferLive=Dirty;
        }
        void ShowDesk()
        {
            if(closing||allowClose)return;
            bool returning=inTray;
            if(returning&&MicActive)
            {
                busy=true;
                SyncBottom();
                if(!paused)history.Separate();
            }
            if(WindowState==WindowState.Minimized)WindowState=returnState;
            if(!IsVisible)Show();
            if(returning)
            {
                inTray=false;
                // Park released both device handles. Re-read before allowing writes.
                engine.Sleeping=!MicActive;
                if(!MicActive&&active.HasValue&&!SavingChanges&&!hubReading&&overlay==null)ReadProduct();
                UpdatePolling();HubVisibilityChanged();
            }
            if(ShowActivated)Activate();
        }
        void RequestExit()
        {
            if(closing||exitRequested)return;
            exitRequested=true;
            try{Close();}
            finally{exitRequested=false;}
        }
        internal void EndSession(){endingSession=true;allowClose=true;}
        void FinishDesktop()
        {
            closing=true;
            StopHub();
            if(tray!=null)tray.Remove();
            noticeTimer.Stop();CancelLive();
            if(calWatch!=null)calWatch.Stop();
            engine.Dispose();
        }
    }
}
