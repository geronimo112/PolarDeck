using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        TextBlock hubStatus;
        Border powerBadge;
        Button hubReset,hubSave,hubLibrary,hubRefresh;
        FrameworkElement hubSlot;
        ScrollViewer productScroll;
        FrameworkElement productHeader;
        void DrawHub(bool keepScroll=false)
        {
            if(!integrated||MicActive||hubHost==null)return;
            ClearTriggerView();boomPanel=null;
            if(!BoomPage)ClearBoom();
            double y=keepScroll&&productScroll!=null?productScroll.VerticalOffset:0;
            hubHost.Children.Clear();
            productScroll=null;productHeader=hubSlot=null;hubReset=hubSave=hubLibrary=hubRefresh=null;
            hubStatus=null;powerBadge=null;ClearSoundViews();
            hubHost.Background=U.B(active.HasValue?"Background":U.Dark?"#171719":"#F5F5F7");
            if(active==null)hubHost.Children.Add(audioPage?AudioPage(y):catalogOpen?CatalogPage(y):Gallery());
            else
            {
                var product=active.Value;
                var pageGrid=HubRows(-1,0,-1);
                pageGrid.MaxWidth=1270;
                productHeader=ProductHeader(product);Put(pageGrid,productHeader,0);
                var body=new StackPanel();
                if(product==Peripheral.Razer)HeadsetView(body);
                else if(product==Peripheral.MythCool)CoolerView(body);
                else if(current!=null)
                {
                    if(product==Peripheral.MelGeek)KeysView(body);
                    else MouseView(body);
                }
                else
                {
                    var picture=ActiveCard!=null&&ActiveCard.ReceiverOnly?ReceiverPicture(158):ProductPicture(product,158,ActiveCard==null?null:ActiveCard.Model);picture.MaxWidth=380;
                    var loading=U.V(picture,U.Above(U.Text(hubReading&&!mouseSleeping?"正在读取设置…":mouseSleeping?"等待鼠标唤醒":"未能读取设备",18,"Ink",true),18));
                    if(!String.IsNullOrEmpty(readError))
                    {
                        var explanation=U.Paragraph(readError,13);explanation.MaxWidth=530;explanation.TextAlignment=TextAlignment.Center;
                        loading.Children.Add(U.Above(explanation,9));
                        loading.Children.Add(U.Above(U.Btn("重新读取",delegate{ReadProduct();},"Primary","White"),15));
                    }
                    foreach(FrameworkElement child in loading.Children)child.HorizontalAlignment=HorizontalAlignment.Center;
                    body.Children.Add(U.Above(loading,45));
                }
                productScroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,Focusable=false,
                    Padding=new Thickness(40,16,40,product==Peripheral.MelGeek&&KeyboardSection(tab)==0?14:22)};
                Put(pageGrid,productScroll,1);
                if(y>0)productScroll.ScrollToVerticalOffset(y);
                Put(pageGrid,product==Peripheral.MythCool?CoolerFooter():ProductFooter(),2);
                hubHost.Children.Add(pageGrid);
            }
            UpdateHubFooter();
            SyncTravel();
        }
        void SelectProductPage(Peripheral type,int page)
        {
            if(active!=type||page==tab||overlay!=null)return;
            if(type==Peripheral.Razer&&WaitForSave(delegate{SelectProductPage(type,page);}))return;
            tab=page;hubNotice="";DrawHub();RefreshAudio();
        }
        FrameworkElement ProductHeader(Peripheral type)
        {
            var chosen=ActiveCard;
            string name=current!=null&&current.Profile!=null?current.Profile.Title:chosen!=null?chosen.Name:Attached.Product(type);
            var back=BackToDevices();
            var line=new Border{Width=1,Height=18,Background=U.B("Divider")};
            var left=U.H(U.Right(back,11),U.Right(line,23),U.Text(name,20,"Ink",true));
            var tools=U.H();
            if(type==Peripheral.MythCool)
            {
                var panel=chosen!=null&&chosen.Recognized?chosen.Profile.Panel:null;
                tools.Children.Add(U.Right(U.Text(panel==null?"USB":panel.Code+(panel.Tested?"   ·   USB":"   ·   待实测"),
                    13,panel!=null&&!panel.Tested?"Orange":"Dim"),12));
                var appearance=U.Btn("水冷型号",CoolerLookDialog,"Clear","Blue","选择冷排型号和颜色，仅更改本机显示名称");
                appearance.IsEnabled=chosen!=null&&chosen.ScreenKey!=null;
                tools.Children.Add(U.Right(appearance,7));
                tools.Children.Add(U.Btn("USB 驱动",CoolerDriverDialog,"Control","Ink"));
            }
            if(current!=null)
            {
                if(current.Battery>=0)tools.Children.Add(U.Right(powerBadge=PowerBadge(current),16));
                if(type!=Peripheral.Razer)hubSlot=ProfileButtons();
                hubLibrary=U.Btn(BoomPage?"耳麦预设与备份":"预设与备份",OpenProductLibrary,"Clear","Blue");
                tools.Children.Add(U.Right(hubLibrary,4));
                hubSave=type==Peripheral.Razer?U.Btn(BoomPage?"保存耳麦预设…":"保存预设…",SaveProduct,"Control","Ink","保存预设  Ctrl+S"):
                    U.Btn("保存到板载",OpenOnboard,"BlueWash","Blue","核对当前配置，或另存到其他板载配置");
                tools.Children.Add(hubSave);
            }
            var headline=new DeviceHeadline();
            headline.Children.Add(left);headline.Children.Add(tools);
            if(hubSlot!=null)headline.Children.Add(hubSlot);
            var bar=U.Space(headline,30,37,40,0);
            var frame=U.V(bar);
            if(current!=null||type==Peripheral.Razer)
            {
                var titles=type==Peripheral.MelGeek?new[]{"性能",null,null,"按键","灯光",null,null,null,"超级键",null,null,"设备"}:
                    type==Peripheral.Atk?new[]{"性能",null,"按键与宏","灯光"}:new[]{"耳机与耳麦","播放均衡器","耳麦音效"};
                var tabs=U.H();
                foreach(int i in type==Peripheral.MelGeek?new[]{0,3,8,4,11}:type==Peripheral.Atk?new[]{0,2,3}:Enumerable.Range(0,titles.Length))
                {
                    if(titles[i]==null||type==Peripheral.Atk&&i==3&&!current.Profile.DpiLight)continue;
                    int n=i;bool selected=i==(type==Peripheral.MelGeek?KeyboardSection(tab):tab);
                    var b=U.Btn(titles[i],delegate{if(!selected)SelectProductPage(type,n);},"Clear",selected?"Blue":"Muted");
                    b.Padding=new Thickness(7,1,7,1);b.Height=35;b.FontSize=14;
                    b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
                    AutomationProperties.SetItemStatus(b,selected?"当前页面":"");
                    tabs.Children.Add(U.Right(U.V(b,new Border{Height=2,Background=U.B(selected?"Blue":"Clear"),CornerRadius=new CornerRadius(1)}),19));
                }
                FrameworkElement navigation=tabs;
                var secondary=type==Peripheral.MelGeek?KeyboardNav():null;
                if(secondary!=null)navigation=U.Row(tabs,secondary);
                frame.Children.Add(U.Space(navigation,34,15,40,0));
            }
            else frame.Children.Add(U.Above(new Border(),18));
            frame.Children.Add(U.Space(U.Rule(0),40,0,40,0));
            return frame;
        }
        static Border PowerBadge(DeviceSettings s)
        {
            string name=s.Battery+"%"+(s.Charging?"  ·  充电中":"");
            var text=U.Text(name,12,s.Battery<=15?"Orange":"Green",true);
            var pill=U.Box(text,s.Battery<=15?"OrangeWash":"GreenWash",8,10,4);
            pill.ToolTip="最近一次读取的电量";return pill;
        }
        void SyncPower()
        {
            if(powerBadge==null||current==null||current.Battery<0)return;
            var label=(TextBlock)powerBadge.Child;
            label.Text=current.Battery+"%"+(current.Charging?"  ·  充电中":"");
            label.Foreground=U.B(current.Battery<=15?"Orange":"Green");
            powerBadge.Background=U.B(current.Battery<=15?"OrangeWash":"GreenWash");
        }
        FrameworkElement ProductFooter()
        {
            hubStatus=U.Text("",12.5,"Dim");
            hubRefresh=U.IconBtn("refresh","重新读取  F5",delegate{ReadProduct();},"Clear","Muted",16);
            hubReset=U.Btn("撤销上次更改",UndoProduct,"Clear","Blue","恢复上次更改前的设置  Ctrl+Z");
            var row=new DockPanel();
            DockPanel.SetDock(hubRefresh,Dock.Left);row.Children.Add(U.Right(hubRefresh,9));
            DockPanel.SetDock(hubReset,Dock.Right);row.Children.Add(hubReset);row.Children.Add(hubStatus);
            return U.V(U.Rule(0),U.Space(row,33,12,40,14));
        }
        void UpdateHubFooter()
        {
            if(hubStatus==null||MicActive)return;
            if(active==null)
            {
                if(audioPage)
                {
                    hubStatus.Text=String.IsNullOrEmpty(hubNotice)?"与 Windows 同步，调节后立即生效":hubNotice;
                    hubStatus.Foreground=U.B(String.IsNullOrEmpty(hubNotice)?"Dim":hubColor);
                    hubStatus.ToolTip=hubStatus.Text;return;
                }
                if(!String.IsNullOrEmpty(hubNotice)){hubStatus.Text=hubNotice;hubStatus.Foreground=U.B(hubColor);}
                return;
            }
            if(active==Peripheral.MythCool){UpdateCoolerFooter();return;}
            bool dirty=HubDirty;
            string normal=hubReading?"正在读取设备设置…":
                current==null?active==Peripheral.Razer?"系统音量和耳麦输入可独立使用":mouseSleeping?"移动鼠标后将自动读取":"等待设备回应":
                dirty?AdjustingRail?"松开滑杆后生效":BoomDirty?"正在同步耳麦输入设置…":"正在同步到设备…":active==Peripheral.Razer?
                    (tab==0?"音量与 Windows 同步   ·   电源和免打扰保存到耳机":tab==2?"耳麦音效在此电脑上生效   ·   监听保存到耳机":"设置自动同步到耳机"):
                active==Peripheral.Atk&&tab==3&&!current.WiredMouse?"鼠标灯光保存到当前配置   ·   8K 接收器单独保存":
                "已读取「"+current.SlotName+"」   ·   修改自动保存到板载";
            hubStatus.Text=String.IsNullOrEmpty(hubNotice)?normal:hubNotice;
            hubStatus.ToolTip=hubStatus.Text;hubStatus.Foreground=U.B(String.IsNullOrEmpty(hubNotice)?dirty?"Blue":"Dim":hubColor);
            if(productHeader!=null)productHeader.IsEnabled=afterSaving==null&&!CalibrationActive;
            if(productScroll!=null)productScroll.IsEnabled=!BlockControls&&!(active==Peripheral.Razer&&tab!=0&&linked==false&&current!=null);
            bool ready=!SavingChanges&&!hubReading&&!BlockControls&&!CalibrationActive;
            if(hubSlot!=null)hubSlot.IsEnabled=ready;
            bool canSave=ready&&(!BoomPage||boom!=null&&!readingBoom);
            if(hubSave!=null)hubSave.IsEnabled=canSave;
            if(hubLibrary!=null)hubLibrary.IsEnabled=canSave;
            if(hubReset!=null)
            {
                hubReset.Visibility=lastApplied!=null||BoomPage&&boomUndo!=null?Visibility.Visible:Visibility.Collapsed;
                hubReset.IsEnabled=ready;
                hubRefresh.IsEnabled=!hubWriting&&!hubReading&&afterSaving==null&&!CalibrationActive;
            }
        }
        void SaveProduct()
        {
            if(edit==null||SavingChanges||hubReading||overlay!=null||BlockControls||CalibrationActive)return;
            if(BoomPage)
            {
                if(boom==null||readingBoom)return;
                var observed=boom.Copy();
                NamePreset("保存耳麦预设","耳麦 "+DateTime.Now.ToString("MMdd-HHmm"),
                    "仅保存本机耳麦音效和十段输入均衡器。播放、硬件监听、音量和静音保持独立。",
                    "保存",delegate(string name){BoomFiles.Save(observed,name);});
                return;
            }
            var input=new TextBox{FontSize=14,Height=38,MaxLength=32,Foreground=U.B("Ink"),CaretBrush=U.B("Blue"),
                Background=U.B("Inset"),BorderBrush=U.B("Rule"),VerticalContentAlignment=VerticalAlignment.Center,
                Padding=new Thickness(10,4,10,4),Text=Attached.Category(edit.Kind)+" "+DateTime.Now.ToString("MMdd-HHmm")};
            var error=U.Text("",12,"Red");AutomationProperties.SetName(input,"预设名称");
            Action saveAction=delegate{
                try{DeviceSession.ValidatePreview(current,edit);DeviceFiles.Save(edit,input.Text);Dismiss();HubMessage("已保存本机预设","Green");}
                catch(Exception e){error.Text=e.Message;error.ToolTip=error.Text;}
            };
            input.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;saveAction();}};
            var ok=U.Btn("保存",saveAction,"Primary","White");
            string description=edit.Kind==Peripheral.Razer?"仅保存耳机内的设置。系统音量、耳麦音量和本机耳麦音效保持独立。":"保存设备当前设置，稍后可在这台电脑上重新加载。";
            ShowSheet("保存预设",U.V(U.Paragraph(description),U.Above(input,12),U.Above(error,5),U.Above(DialogActions(ok),14)),430);
            input.Focus();input.SelectAll();
        }
        void OpenProductLibrary(){ProductLibrary(true);}
        void ProductLibrary(bool savedFirst)
        {
            if(current==null||SavingChanges||hubReading||BlockControls)return;
            bool capture=BoomPage;
            if(capture&&(boom==null||readingBoom))return;
            var content=new StackPanel();var list=new StackPanel();
            int offset=0;
            const int batch=12;
            Action<bool> draw=null;
            draw=delegate(bool saved){
                list.Children.Clear();
                try
                {
                    var history=capture?BoomFiles.History(saved):DeviceFiles.History(current,saved);
                    if(history.Length==0)list.Children.Add(U.Above(U.Text(saved?"还没有保存预设。":"首次写入设置前会自动建立备份。",13,"Dim"),15));
                    if(offset>=history.Length)offset=0;
                    if(history.Length>batch)
                    {
                        var prev=Compact("上一页",delegate{offset-=batch;draw(saved);});
                        var next=Compact("下一页",delegate{offset+=batch;draw(saved);});
                        prev.IsEnabled=offset>0;next.IsEnabled=offset+batch<history.Length;
                        var count=U.Text((offset+1)+" – "+Math.Min(offset+batch,history.Length)+"   /   "+history.Length,12.5,"Dim");
                        list.Children.Add(U.Above(U.Row(count,U.H(U.Right(prev,6),next)),8));
                    }
                    foreach(string path in history.Skip(offset).Take(batch))
                    {
                        string file=path;
                        DateTime time=File.GetLastWriteTime(file);
                        string name=Path.GetFileNameWithoutExtension(path);
                        int at=name.IndexOf(' ');
                        bool group=!capture&&!saved&&Path.GetDirectoryName(file)==DeviceFiles.ArchiveFolder(current);
                        string label=saved&&at>=0?name.Substring(at+1):group?"整组备份 · 位置 "+(current.Slot+1):"应用前的设置";
                        var text=U.V(U.Text(label,14,"Ink",true),U.Above(U.Text(time.ToString("yyyy-MM-dd   HH:mm:ss"),12,"Dim"),3));
                        var load=U.Btn(saved?"使用":"恢复",delegate{
                            try
                            {
                                if(capture){var preset=BoomFiles.Read(file,boom);Dismiss();UseBoomPreset(preset);}
                                else{var snapshot=DeviceFiles.Read(file,current);Dismiss();UsePreset(snapshot);}
                            }
                            catch(Exception ex){Dismiss();HubMessage(ex.Message,"Red");}
                        },"BlueWash","Blue");
                        if(capture)load.IsEnabled=!boom.Bypassed;
                        var export=U.IconBtn("export","导出 "+label,delegate{ExportPreset(file,label);},"Clear","Muted",16);
                        var tools=U.H(U.Right(load,5),export);
                        if(saved)tools.Children.Add(U.IconBtn("pencil","重命名 "+label,delegate{RenamePreset(file,label);},"Clear","Muted",15));
                        if(saved)tools.Children.Add(U.IconBtn("trash","删除预设",delegate{
                            Confirm("删除这个预设？","将删除本机保存的「"+label+"」。设备上的设置不会改变。","删除",delegate{
                                try{File.Delete(file);OpenProductLibrary();}catch(Exception e){HubMessage(e.Message,"Red");}
                            });
                        },"Clear","Dim",16));
                        list.Children.Add(U.Rule(11));list.Children.Add(U.Row(text,tools));
                    }
                }
                catch(Exception e){list.Children.Add(U.Paragraph(e.Message,13,"Red"));}
            };
            content.Children.Add(U.Segments(new[]{"我的预设","自动备份"},savedFirst?0:1,delegate(int n){offset=0;draw(n==0);}));
            content.Children.Add(U.Above(U.Row(U.Paragraph(capture?boom.Bypassed?"Windows 已关闭耳麦增强。":"仅更改本机耳麦音效。":"点「使用」或「恢复」才写入设备。",12.5,"Muted"),
                U.H(U.Right(Compact("导入文件…",ImportPreset),8),Compact("保存当前预设…",delegate{Dismiss();SaveProduct();},true))),13));
            content.Children.Add(list);draw(savedFirst);
            ShowSheet(capture?"耳麦预设与备份":"预设与备份",content,574);
        }
        void UsePreset(DeviceSettings s)
        {
            try
            {
                var next=s.Copy();
                DeviceSession.ValidatePreview(current,next);
                if(current.Same(next)){HubMessage("这份设置已在使用");return;}
                edit=next;
                if(s.Kind==Peripheral.Atk){chosenStage=-1;together=Enumerable.Range(0,edit["count"]).All(i=>edit["x"+i]==edit["y"+i]);}
                DeviceEdited();DrawHub(true);FlushChanges();
            }
            catch(Exception e){HubMessage(e.Message,"Red");}
        }
    }
}
