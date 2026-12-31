using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        bool catalogOpen,checkingCatalog,loadingInventory;
        int catalogPage,checkSerial;
        string inventoryKey="",catalogError;
        ReleaseItem[] catalog=new ReleaseItem[0];
        CancellationTokenSource lookupStop;
        DateTime? checkedAt;
        string InventoryKey()
        {
            return String.Join("|",known.Cards(attached,null).Select(x=>x.Profile.Id+"."+x.ReceiverPath+"."+
                (x.Remembered?"off":x.Receiver)+"."+x.Recognized+"."+x.ReceiverPresent+"."+
                (x.Kind==Peripheral.Razer?linked==true:x.Ready)));
        }
        void OpenCatalog()
        {
            if(active.HasValue||overlay!=null||audioPage)return;
            catalogOpen=true;catalogPage=0;hubNotice="";
            StartCatalog(false,null);
        }
        void UpdateInventoryIfChanged()
        {
            if(catalogOpen&&inventoryKey!=InventoryKey())
            {
                CancelCatalog();StartCatalog(false,null);
            }
        }
        void CancelCatalog()
        {
            checkSerial++;checkingCatalog=loadingInventory=false;
            if(lookupStop!=null){lookupStop.Cancel();lookupStop=null;}
            foreach(var item in catalog.Where(x=>x.Status==ReleaseStatus.Checking))item.Reset();
        }
        void StartCatalog(bool online,ReleaseItem one)
        {
            if(!catalogOpen||active!=null||checkingCatalog||loadingInventory||overlay!=null)return;
            int generation=++checkSerial;
            var stop=lookupStop=new CancellationTokenSource();
            var token=stop.Token;
            var devices=known.Cards(attached,null).ToArray();
            var key=InventoryKey();
            bool changed=key!=inventoryKey;
            inventoryKey=key;
            if(changed){catalog=new ReleaseItem[0];checkedAt=null;}
            checkingCatalog=online;loadingInventory=true;catalogError="";
            var previous=catalog.Select(r=>r.Clone()).ToArray();
            if(online)
                foreach(var entry in catalog.Where(r=>!r.Offline&&r.Id!=ReleaseKind.Headset&&(one==null||r.Matches(one))))
                    entry.Status=ReleaseStatus.Checking;
            DrawHub(true);
            Task.Run(delegate{
                try
                {
                    var rows=DeviceInventory.Scan(devices,deviceGate);
                    token.ThrowIfCancellationRequested();
                    for(int i=0;i<rows.Length;i++)
                    {
                        var row=rows[i];
                        if(online&&(one==null||row.Matches(one)))
                        {
                            if(!row.Offline&&row.Id!=ReleaseKind.Headset)row.Status=ReleaseStatus.Checking;
                            continue;
                        }
                        var old=previous.FirstOrDefault(r=>r.Matches(row)&&r.MouseSleeping==row.MouseSleeping&&
                            r.Local==row.Local&&r.Hardware==row.Hardware&&r.Build==row.Build);
                        if(old!=null&&old.Status!=ReleaseStatus.Checking)rows[i]=old;
                    }
                    PostDevice(delegate{
                        if(generation!=checkSerial||!catalogOpen)return;
                        catalog=rows;loadingInventory=false;
                        var headset=rows.FirstOrDefault(r=>r.Id==ReleaseKind.Headset&&!r.Offline);
                        if(headset!=null&&headset.Local!=null&&linked!=true)
                        {
                            linked=true;inventoryKey=InventoryKey();
                            foreach(var d in attached)MarkLink(d);
                        }
                        DrawHub(true);
                    });
                    if(online)
                    {
                        var work=rows.Where(r=>r.Status==ReleaseStatus.Checking).Select(r=>r.Clone()).ToArray();
                        Parallel.ForEach(work,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=token},delegate(ReleaseItem row){
                            ReleaseSources.Query(row,token);
                            PostDevice(delegate{
                                if(generation!=checkSerial||!catalogOpen)return;
                                int index=Array.FindIndex(catalog,r=>r.Matches(row));
                                if(index>=0)catalog[index]=row;
                                DrawHub(true);
                            });
                        });
                    }
                }
                catch(OperationCanceledException){}
                catch(Exception)
                {
                    PostDevice(delegate{if(generation==checkSerial)catalogError="无法读取全部版本，请重新检查。";});
                }
                finally
                {
                    PostDevice(delegate{
                        if(generation==checkSerial)
                        {
                            checkingCatalog=loadingInventory=false;lookupStop=null;
                            if(online&&String.IsNullOrEmpty(catalogError))checkedAt=DateTime.Now;
                            foreach(var item in catalog.Where(r=>r.Status==ReleaseStatus.Checking))item.Reset();
                            if(catalogOpen)DrawHub(true);
                        }
                        stop.Dispose();
                    });
                }
            });
        }
        static string ReleaseLabel(ReleaseItem row)
        {
            switch(row.Status)
            {
                case ReleaseStatus.Current:return row.Remote==null?"无需更新":"已是最新";
                case ReleaseStatus.New:return "有可用更新";
                case ReleaseStatus.Checking:return "正在检查";
                case ReleaseStatus.Unavailable:return "检查失败";
                case ReleaseStatus.Offline:return "设备未连接";
                case ReleaseStatus.Unlisted:return row.Id==ReleaseKind.Duckbill?"暂无公开固件":"仅本地版本";
                case ReleaseStatus.Older:return "当前版本较新";
                case ReleaseStatus.Unknown:return row.MouseSleeping?"等待鼠标唤醒":"设备未回应";
                default:return "尚未检查";
            }
        }
        static string ReleaseColor(ReleaseItem row)
        {
            switch(row.Status)
            {
                case ReleaseStatus.Current:return "Green";
                case ReleaseStatus.Unavailable:case ReleaseStatus.Unknown:return "Orange";
                case ReleaseStatus.New:case ReleaseStatus.Checking:return "Blue";
                default:return "Muted";
            }
        }
        static FrameworkElement VersionColumn(string text,string ink,double width,bool bold=false)
        {
            var t=U.Text(text,13,ink,bold);t.Width=width;return t;
        }
        static Grid CatalogColumns(FrameworkElement first,FrameworkElement last)
        {
            var line=U.Row(first,last);
            line.MinHeight=32;
            return line;
        }
        FrameworkElement CatalogRow(ReleaseItem item)
        {
            string local=item.Local??"—";
            string color=ReleaseColor(item);
            var status=U.H(U.Right(U.Dot(color,5),7),U.Text(ReleaseLabel(item),12.5,color,item.Status==ReleaseStatus.New));
            status.Width=127;
            var more=Compact(item.Status==ReleaseStatus.New?"查看更新":item.Status==ReleaseStatus.Unavailable?"查看原因":"详情",
                delegate{ReleaseDetails(item);},item.Status==ReleaseStatus.New);
            more.IsEnabled=item.Status!=ReleaseStatus.Checking;
            more.Width=83;more.Height=28;more.MinHeight=27;
            AutomationProperties.SetName(more,item.Title+" 更新详情");
            var data=U.H(VersionColumn(local,"Muted",104),VersionColumn(item.Remote??"—",item.Status==ReleaseStatus.New?"Blue":"Ink",110,
                item.Status==ReleaseStatus.New),status,more);
            return CatalogColumns(U.Text(item.Title,13.5,"Ink",true),data);
        }
        FrameworkElement CatalogGroup(ReleaseItem[] group)
        {
            var item=group[0];
            var stack=U.V();
            foreach(var row in group)
            {
                if(stack.Children.Count!=0)stack.Children.Add(U.Rule(5));
                stack.Children.Add(CatalogRow(row));
            }
            var name=item.Model.Title;
            bool receiverOnly=item.Device==Peripheral.Atk&&!catalog.Any(x=>x.SameCard(item)&&x.Id==ReleaseKind.Duckbill);
            if(receiverOnly)name="ATK 8K 接收器";
            if(item.Device==Peripheral.MelGeek)name=name.Replace("MelGeek ","");
            if(item.Device==Peripheral.Razer)name="BlackShark V2 Pro";
            var icon=receiverOnly?ReceiverPicture(58):ProductPicture(item.Device,item.Device==Peripheral.MelGeek?40:58,item.Model);
            icon.Width=110;icon.HorizontalAlignment=HorizontalAlignment.Center;
            var caption=U.Text(name,12.5,item.Offline?"Dim":"Ink",true);
            caption.HorizontalAlignment=HorizontalAlignment.Center;caption.ToolTip=name;
            var meta=U.V(icon,U.Above(caption,6));meta.Width=142;meta.VerticalAlignment=VerticalAlignment.Center;
            if(item.Offline)meta.Opacity=.55;
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(174)});
            body.ColumnDefinitions.Add(new ColumnDefinition());
            Put(body,U.Right(meta,18),0);Put(body,stack,0,1);
            stack.VerticalAlignment=VerticalAlignment.Center;
            return U.Box(body,"Surface",16,17,12);
        }
        FrameworkElement CatalogPage(double position)
        {
            var canvas=HubRows(-1,-1,-1,0,-1);canvas.MaxWidth=1150;
            var title=U.H(U.Right(BackToDevices(),16),U.Right(new Border{Width=1,Height=17,Background=U.B("Divider")},21),U.Text("固件更新",23,"Ink",true));
            bool busyCheck=checkingCatalog||loadingInventory;
            var start=U.ActionBtn("refresh",checkingCatalog?"正在检查…":"检查全部",delegate{StartCatalog(true,null);},true);
            start.IsEnabled=!busyCheck&&catalog.Any(row=>!row.Offline);
            var stop=Compact("停止",delegate{CancelCatalog();DrawHub(true);});
            var controls=U.H(checkingCatalog?U.Right(stop,10):null,start);
            Put(canvas,U.Row(title,controls),0);
            int n=catalog.Count(r=>r.Status==ReleaseStatus.New);
            var tabs=U.Segments(new[]{"全部固件","可更新  "+n},catalogPage,delegate(int i){catalogPage=i;DrawHub();});
            tabs.Width=212;
            string status=loadingInventory?"正在读取当前版本…":checkingCatalog?"正在查询最新版本…":
                !String.IsNullOrEmpty(catalogError)?catalogError:checkedAt==null?"已读取设备版本，点击检查后联网":
                "上次检查   "+checkedAt.Value.ToString("MM-dd  HH:mm")+"    ·    "+n+" 项可更新";
            Put(canvas,U.Space(U.Row(tabs,U.Text(status,12.5,"Dim")),5,21,4,10),1);
            var labels=CatalogColumns(U.Text("设备与固件",12.5,"Muted"),
                U.H(VersionColumn("当前版本","Dim",104),VersionColumn("最新版本","Dim",110),VersionColumn("检查结果","Dim",127),
                    VersionColumn("","Dim",83)));
            Put(canvas,U.Space(labels,23,0,21,4),2);
            var list=U.V();
            foreach(var kind in KnownProducts.Order)
            {
                var group=catalog.Where(r=>r.Device==kind&&(catalogPage==0||catalogPage==1&&r.Status==ReleaseStatus.New)).ToArray();
                foreach(var card in group.GroupBy(r=>new{r.Model,r.Offline,r.CardPath}))
                    list.Children.Add(U.Above(CatalogGroup(card.ToArray()),list.Children.Count==0?0:10));
            }
            if(list.Children.Count==0)
            {
                string hint=busyCheck?"正在读取…":catalog.Length==0?"连接支持的设备后，即可检查更新。":
                    checkedAt==null?"点击「检查全部」查询最新版本。":"本次检查未发现可更新的项目。";
                var empty=U.Text(hint,15,"Muted");empty.HorizontalAlignment=HorizontalAlignment.Center;
                list.Children.Add(U.Above(empty,84));
            }
            productScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Content=list,Padding=new Thickness(5,0,4,6),Focusable=false};
            Put(canvas,productScroll,3);
            if(position>0)productScroll.ScrollToVerticalOffset(position);
            var note=U.Paragraph("手动检查版本后，可另存支持的固件包。此操作不会刷写设备。",12,"Dim");
            Put(canvas,U.Space(U.Row(note,Compact("查询范围",UpdatePrivacy)),6,13,4,0),4);
            return U.Space(canvas,33,31,33,19);
        }
        void UpdatePrivacy()
        {
            ShowSheet("查询范围",U.V(
                Heading("设备","从已连接的外设读取当前固件版本。未连接的设备保留在列表中，重新连接后再检查。"),
                U.Rule(),Heading("联网检查","键盘查询使用型号、固件版本、硬件版本和构建日期。鼠标、接收器和麦克风按型号查阅固件清单。耳机仅显示设备返回的版本。"),
                U.Rule(),Heading("隐私","仅在手动检查或下载固件包时联网。序列号、宏、声音、按键和配置留在本机。")),546);
        }
        void ReleaseDetails(ReleaseItem shown)
        {
            var item=shown.Clone();
            var versions=U.Cols(15,Heading("当前版本",item.Local??"未读取"),Heading("最新版本",item.Remote??"—"),Heading("状态",ReleaseLabel(item)));
            string detail=!String.IsNullOrWhiteSpace(item.Detail)?item.Detail:item.Status==ReleaseStatus.Offline?"连接外设后再检查固件。":
                item.Status==ReleaseStatus.Local?"点击「检查此项」查询对应的最新版本。":"官方未提供更新说明。";
            if(item.Status==ReleaseStatus.Older)detail="官方清单比当前版本旧，保留现有版本。\n"+detail;
            var actions=U.H();
            if(FirmwareFile.Available(item))
                actions.Children.Add(U.Right(U.Btn("另存固件包…",delegate{SaveFirmwareFile(item);},"BlueWash","Blue"),9));
            if(item.Status!=ReleaseStatus.Offline&&item.Status!=ReleaseStatus.Unlisted&&!checkingCatalog&&!loadingInventory)
                actions.Children.Add(U.Right(U.Btn("检查此项",delegate{Dismiss();StartCatalog(true,item);}),9));
            actions.Children.Add(U.Btn("关闭",Dismiss,"Primary","White"));
            actions.HorizontalAlignment=HorizontalAlignment.Right;
            ShowSheet(item.Title,U.V(versions,U.Rule(17),U.Paragraph(detail,13.5,"Muted"),U.Above(actions,20)),558);
        }
    }
}
