using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static void AssertHub(bool ok,string label){Tests.Check(ok,"multi-device UI "+label);}
        void CheckHubLayout()
        {
            foreach(var size in new[]{new Size(904,610),new Size(1076,804),new Size(1310,960)})
            {
                LayoutAt((int)size.Width,(int)size.Height);
                if(productScroll!=null)
                    AssertHub(productScroll.ExtentWidth<=productScroll.ViewportWidth+1&&productScroll.ViewportHeight>300,
                        active+" tab "+tab+" at "+size+" horizontal width");
                foreach(var btn in TooltipTests.Elements(hubHost).OfType<Button>().Where(x=>x.IsEnabled&&x.Visibility==Visibility.Visible))
                    AssertHub(btn.ActualWidth>0&&btn.ActualHeight>0,"button reachable "+btn.Content);
            }
        }
        internal static void TestHub()
        {
            var before=U.Dark;
            foreach(bool dark in new[]{false,true})
            {
                U.Theme(dark);
                var mic=new Simulated();
                var view=new Desk(mic,new Preferences{Dark=dark});
                view.EnableDevices();
                view.CheckDiscovery();
                view.HubPages(mic);
                view.ImmediateControls();
                view.StopHub();mic.Dispose();
            }
            U.Theme(before);
            Console.WriteLine("PASS live gallery filtering, 3 window sizes, both themes, all product tabs, selection, audio grouping and action isolation");
        }
        void PumpUntil(Func<bool> ready)
        {
            var elapsed=Stopwatch.StartNew();
            while(!ready())
            {
                Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,(Action)delegate{});
                if(elapsed.ElapsedMilliseconds>4000)throw new Exception("Timed out awaiting simulated auto-save");
                Thread.Sleep(5);
            }
        }
        void ImmediateControls()
        {
            var wire=new SimMade();
            DeviceSession device=new Made68(wire);
            sendToDevice=(a,b)=>device.ApplySelection(a,b);
            readAfterFailure=kind=>device.Read();
            active=Peripheral.MelGeek;tab=0;current=device.Read();edit=current.Copy();
            ResetKeySelection();DrawHub();LayoutAt(1076,804);
            started=true;
            var slider=TooltipTests.Elements(productScroll).OfType<Rail>().Single(r=>AutomationProperties.GetName(r)=="触发行程  AP");
            for(int i=0;i<5;i++)slider.Nudge(1);
            AssertHub(sendChanges.IsEnabled&&wire.writes==0,"coalesce quick key changes");
            PumpUntil(()=>!SavingChanges);
            AssertHub(current["ap17"]==150&&wire.writes==1,"automatic keyboard write and verification");
            AssertHub(!TooltipTests.Elements(hubHost).OfType<Button>().Any(b=>new[]{"放弃修改","应用更改","查看改动"}.Contains(b.Content as string)),"no staging actions");
            SetSelected("ap",160);FinishAdjustment();
            AssertHub(hubWriting&&productScroll.IsEnabled,"immediate slider release");
            SetSelected("ap",170);SetSelected("ap",180);
            bool navigated=false;
            AssertHub(WaitForSave(delegate{navigated=true;}),"wait for final coalesced write");
            PumpUntil(()=>navigated);
            AssertHub(!SavingChanges&&current["ap17"]==180&&device.Read().Same(current)&&wire.writes==3,"last value wins during writes");
            UndoProduct();PumpUntil(()=>!SavingChanges);
            AssertHub(current["ap17"]==160&&wire.writes==4,"one-step undo syncs immediately");
            wire.failOn=5;
            SetSelected("ap",210);FinishAdjustment();SetSelected("ap",220);
            PumpUntil(()=>!SavingChanges);
            AssertHub(hubColor=="Red"&&current["ap17"]==160&&device.Read().Same(edit)&&!sendChanges.IsEnabled,"discard pending values after error");
            var mouse=new SimMouse();device=new Duckbill(mouse);
            active=Peripheral.Atk;current=device.Read();edit=current.Copy();lastApplied=null;
            chosenStage=-1;together=true;DrawHub();LayoutAt(1076,804);
            slider=TooltipTests.Elements(productScroll).OfType<Rail>().First();
            slider.Nudge(1);PumpUntil(()=>!SavingChanges);
            AssertHub(mouse.writes==1&&current["x0"]==1610&&current["y0"]==1610,"automatic mouse write");
            var shark=new SimShark();device=new BlackShark(shark);
            linked=true;active=Peripheral.Razer;current=device.Read();edit=current.Copy();lastApplied=null;tab=1;DrawHub();
            PickSoundMode(255);PumpUntil(()=>!SavingChanges);
            AssertHub(current["preset"]==255&&edit["eq0"]==0&&shark.eqWrites==0,"switch mode auto-reads real bands");
            slider=TooltipTests.Elements(productScroll).OfType<Rail>().First();
            slider.Nudge(1);PumpUntil(()=>!SavingChanges);
            AssertHub(shark.eqWrites==1&&edit["eq0"]==1,"automatic custom EQ write");
            var saved=current.Copy();saved["eq5"]=4;
            PickSoundMode(7);PumpUntil(()=>!SavingChanges);
            UsePreset(saved);PumpUntil(()=>!SavingChanges);
            AssertHub(shark.eqWrites==2&&device.Read().Same(saved),"saved curve activates and verifies custom before writing");
            CheckCapturePage(shark);
            started=false;ReturnToDevices();
            AssertHub(active==null&&overlay==null&&!sendChanges.IsEnabled,"no draft after leaving peripherals");
            Console.WriteLine("PASS automatic writes on release, coalescing, final value on navigation, undo, rollback, custom curve and no draft prompts");
        }
        void CheckAdvancedForms()
        {
            tab=8;superKind=1;DrawHub();
            var before=current.Copy();
            foreach(int style in AdvancedTypes)
            {
                var item=new SuperKey(1,2){Name="Test"};
                ConfigureStyle(item,style);
                foreach(int code in new[]{225,4,41}.Take(item.Capacity))item.Steps.Add(new Stroke(code));
                ProgramEditor(item,false);LayoutAt(904,610);
                AssertHub(overlay!=null,"advanced editor "+style);
                var labels=TooltipTests.Elements(overlay).OfType<TextBlock>().ToArray();
                var buttons=TooltipTests.Elements(overlay).OfType<Button>().ToArray();
                var fields=TooltipTests.Elements(overlay).OfType<TextBox>().ToArray();
                AssertHub(buttons.Any(b=>b.Content as string=="写入板载")&&
                    !buttons.Any(b=>b.Content as string=="播放"),"inline edit actions "+style);
                Action<string,string> enter=delegate(string title,string text){
                    var box=fields.Single(t=>AutomationProperties.GetName(t)==title);
                    box.Text=text;
                    box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,0,box,null)
                        {RoutedEvent=Keyboard.LostKeyboardFocusEvent});
                };
                if(style==4)
                {
                    AssertHub(buttons.Any(b=>AutomationProperties.GetName(b).StartsWith("轻点")&&b.Content as string==CodeName(4))&&
                        buttons.Any(b=>AutomationProperties.GetName(b).StartsWith("长按")&&b.Content as string==CodeName(225)),"tap / hold order");
                    enter("长按时间","250");
                    AssertHub(item.First==250&&labels.Any(t=>t.Text=="短于 250 ms")&&labels.Any(t=>t.Text=="达到 250 ms"),"live tap boundary");
                }
                if(style==5)
                {
                    enter("长按时间","50");
                    AssertHub(item.First==100&&buttons.Any(b=>AutomationProperties.GetName(b).StartsWith("切换输出")),"toggle duration lower bound");
                }
                if(style==6)
                {
                    var hint=labels.Single(t=>t.Text.StartsWith("请让下一段"));
                    AssertHub(hint.Visibility==Visibility.Collapsed,"initial multi-point order");
                    enter("中段深度","0.4");
                    AssertHub(item.Second==40&&hint.Visibility==Visibility.Visible,"invalid multi-point order");
                    enter("中段深度","1,8");
                    AssertHub(item.Second==180&&hint.Visibility==Visibility.Collapsed&&item.First==60&&item.Third==250,"recovered multi-point order");
                }
                Dismiss();
                AssertHub(!HubDirty&&before.Same(current)&&!SavingChanges,"closing editor cannot save "+style);
            }
        }
        void HubPages(Simulated mic)
        {
            AssertHub(!MicActive&&mic.Sleeping&&!mic.Listen,"microphone idle on gallery");
            scanned=true;
            TestSoundPage();
            for(int n=0;n<=KnownProducts.Order.Length;n++)
            {
                attached=Enumerable.Range(0,n).Select(i=>new Attached{Kind=(Peripheral)i,Ready=true,State="已连接"}).ToList();
                DrawHub();CheckHubLayout();
                var entries=TooltipTests.Elements(hubHost).OfType<Button>().Count(b=>b.Style==Application.Current.FindResource("ProductCard"));
                AssertHub(entries==n,"gallery count "+n);
                AssertHub(TooltipTests.Elements(hubHost).OfType<Image>().Count()==n,"pictures "+n);
            }
            ApplicationOptions();LayoutAt(904,610);AssertHub(!hubHost.IsEnabled,"sheet locks gallery");
            AssertHub(TooltipTests.Elements(overlay).OfType<TextBlock>().Any(t=>t.Text.Contains(ReleaseInfo.Edition)
                &&t.Text.Contains(ReleaseInfo.Developer)),"settings edition and developer");
            Guide();LayoutAt(904,610);
            AssertHub(TooltipTests.Elements(overlay).OfType<TextBlock>().Any(t=>t.Text.Contains("MADE68 Ultra+ GL")),"built-in guide");
            AboutHub();LayoutAt(904,610);
            var aboutText=TooltipTests.Elements(overlay).OfType<TextBlock>().Select(t=>t.Text).ToArray();
            foreach(var word in new[]{ReleaseInfo.Product,ReleaseInfo.Developer,ReleaseInfo.Version,ReleaseInfo.DisplayVersion})
                AssertHub(aboutText.Contains(word),"about "+word);
            ThirdPartyNotices();LayoutAt(904,610);
            AssertHub(TooltipTests.Elements(overlay).OfType<TextBlock>().Any(t=>t.Text.Contains("MIT License")),"embedded third party credits");
            AboutHub();LayoutAt(1076,804);Dismiss();
            CheckSoftwareUpdatePanel();
            AssertHub(hubHost.IsEnabled&&mic.writes==0,"about returns without writes");
            var visibleCard=attached[0];
            attached.RemoveAt(0);EnterProduct(visibleCard);AssertHub(active==null,"removed device ignored");
            attached.Insert(0,new Attached{Kind=Peripheral.Rode,Ready=true,State="已连接"});
            EnterProduct(visibleCard);mic.Refresh();LayoutAt(1076,804);
            AssertHub(MicActive&&online&&shell.Visibility==Visibility.Visible&&!mic.Sleeping,"existing RODE panel");
            ReturnToDevices();AssertHub(!MicActive&&mic.Sleeping&&!online&&shell.Visibility==Visibility.Collapsed,"microphone park on exit");
            mic.Refresh();AssertHub(!online&&mic.writes==0,"ignore delayed microphone response");
            var made=new Made68(new SimMade()).Read();
            active=Peripheral.MelGeek;current=made;edit=made.Copy();ResetKeySelection();
            DrawHub();OpenOnboard();LayoutAt(904,610);AssertHub(overlay!=null,"onboard profiles");Dismiss();
            foreach(int page in new[]{0,1,2,3,4,5,6,7,8,9,11,12}){tab=page;DrawHub();CheckHubLayout();}
            CheckTriggerLayout();
            CheckArchiveConfirmation();
            CheckPairDialogActions();
            MultiSwitchChecks();
            CheckDialInteractions();
            tab=0;DrawHub();PickKeys(Movement);
            SetSelected("down",9);
            AssertHub(edit["up17"]==9&&edit["up31"]==9&&edit["up56"]==50,"linked sensitivity");
            edit["split"]=1;SetSelected("down",22);BuildKeyEditor();CheckHubLayout();
            AssertHub(edit["up17"]==9&&edit["down17"]==22,"split sensitivity");
            SetSelected("adaptive",1);SetSelected("extreme",1);BuildKeyEditor();CheckHubLayout();
            SetSelected("ap",130);AssertHub(edit["ap17"]==100,"adaptive guard");
            SetSelected("preference",2);AssertHub(edit["extreme33"]==0,"adaptive choice exits extreme");
            CancelChanges();
            tab=6;edit["bar"]=11;DrawHub();CheckHubLayout();CancelChanges();
            tab=5;DrawHub();SetSelected("rgb",0x00aaff);BuildKeyEditor();CheckHubLayout();
            AssertHub(edit["rgb17"]==0x00aaff&&edit["rgb16"]==0xffffff&&HubDirty,"selected colors only");
            ChooseColor(0x00aaff,c=>SetSelected("rgb",c));LayoutAt(904,610);
            AssertHub(overlay!=null&&NeedsWhite(0x110088)&&!NeedsWhite(0xffff00),"color dialog and text contrast");
            Dismiss();CancelChanges();
            tab=0;DrawHub();PickKeys(new[]{17,31,32,33});SetSelected("ap",120);
            AssertHub(HubDirty&&edit["ap17"]==120&&edit["release31"]==110&&edit["ap34"]==150,"WASD edits");
            OpenOnboard();AssertHub(overlay==null&&HubDirty,"block profile switch with pending edits");
            CancelChanges();
            PickKey(30,false);PickKey(42,true);AssertHub(selectedKeys.Count==2,"additive key selection");
            PickKeys(Enumerable.Range(0,68).Except(selectedKeys));AssertHub(selectedKeys.Count==66&&!selectedKeys.Contains(42),"invert keys");
            PickKeys(new int[0]);CheckHubLayout();
            PickKey(57,false);tab=3;DrawHub();PickCode(57);LayoutAt(904,610);Dismiss();
            CheckAdvancedForms();tab=3;DrawHub();
            SaveProduct();LayoutAt(904,610);Dismiss();OpenProductLibrary();LayoutAt(904,610);Dismiss();
            hubWriting=true;UpdateHubFooter();AssertHub(productScroll.IsEnabled&&!hubSave.IsEnabled,"editing during background save");
            hubWriting=false;ReturnToDevices();AssertHub(active==null&&overlay==null,"no draft prompt");
            active=Peripheral.Atk;current=new Duckbill(new SimMouse()).Read();edit=current.Copy();
            edit["count"]=6;edit["led"]=1;edit["rotate"]=1;together=false;
            foreach(int page in new[]{0,2,3}){tab=page;DrawHub();CheckHubLayout();}
            tab=0;DrawHub();LayoutAt(904,610);
            AssertHub(DpiStops.Length==1520&&DpiStops[999]==10000&&DpiStops[1000]==10050&&DpiStops.Last()==42000,"DPI rail");
            var rails=TooltipTests.Elements(productScroll).OfType<Rail>().ToArray();
            int old=edit["x0"];rails[0].Nudge(1);
            AssertHub(edit["x0"]==old+10&&edit["y0"]==old,"axis isolation");
            ReceiveStatus(null,0);
            AssertHub(mouseSleeping&&!productScroll.IsEnabled&&!HubDirty&&edit["x0"]==old,"sleep cancels unsent DPI");
            ReceiveStatus(new MouseStatus{Slot=0,Stage=1,Count=2,Rate=4000,Battery=70},1);
            AssertHub(!mouseSleeping&&edit["x0"]==old&&edit.Battery==70&&!HubDirty,"wake never replays an edit");
            for(int i=0;i<4;i++){ButtonOptions(5,i);LayoutAt(904,610);AssertHub(overlay!=null,"mouse assignment "+i);Dismiss();}
            MouseMacroDialog(1);LayoutAt(904,610);AssertHub(overlay!=null,"mouse program");Dismiss();
            RenameDialog(2);LayoutAt(904,610);AssertHub(overlay!=null,"rename mouse profile");Dismiss();
            current=new Duckbill(new SimMouse{direct=true}).Read();edit=current.Copy();
            foreach(int page in new[]{0,2,3}){tab=page;DrawHub();CheckHubLayout();}
            tab=3;DrawHub();AssertHub(!TooltipTests.Elements(productScroll).OfType<TextBlock>().Any(x=>x.Text.Contains("接收器")),"receiver absent on cable");
            ReturnToDevices();
            CheckModelViews();
            CheckCoolerView();
            active=Peripheral.Razer;tab=0;readError="测试无响应";DrawHub();CheckHubLayout();
            AssertHub(output!=null&&input!=null&&output.Target==AudioTarget.SystemPlayback&&input.Target==AudioTarget.Boom,"two system controls, no hardware dependency");
            AssertHub(TooltipTests.Elements(hubHost).OfType<Rail>().Count()==2,"one playback volume and one capture level");
            AssertHub(sessionList==null&&!audioPage,"no session mixer inside the headset");
            PlaybackCurveChecks();
            var audio=new SimShark();audio.state[19]=255;current=new BlackShark(audio).Read();edit=current.Copy();
            for(tab=0;tab<3;tab++){DrawHub();CheckHubLayout();}
            tab=0;DrawHub();LinkNotification(new HeadsetEvent{Id=85,Value=1});
            AssertHub(current.PhysicalMute==true&&muteHint.Text.Contains("静音"),"physical mute event");
            LinkNotification(new HeadsetEvent{Id=33,Value=35});AssertHub(current.Battery==35&&!HubDirty,"battery metadata independent");
            edit["side"]=1;LinkNotification(new HeadsetEvent{Id=32,Value=0});
            AssertHub(!HubDirty&&current==null&&linked==false&&input!=null,"link loss cancels unsubmitted writes, keeps audio");
            ReturnToDevices();
            AssertHub(mic.writes==0,"no crossover into RODE");
        }
    }
}
