using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        sealed class SoundCard
        {
            internal Button Selector;
            internal TextBlock Format,Communication;
            internal SoundList List;
            internal void Render(SoundList list,EndpointInfo data)
            {
                List=list;Selector.IsEnabled=list!=null&&list.Devices.Length!=0;
                Format.Text=data==null?"":(data.Channels>0?data.Channels+" 声道   ·   ":"")+data.Format;
                Communication.Text=list==null?"暂时无法读取设备列表":
                    list.Devices.Length==0?"未连接设备":
                    list.Defaults[2]==null?"未选择通信设备":
                    list.Defaults[0]==list.Defaults[2]?"通信也使用此设备":"通信  ·  "+list.NameOf(list.Defaults[2]);
                Communication.ToolTip=Communication.Text;
            }
        }
        readonly SoundCard[] soundCards=new SoundCard[2];
        bool audioPage,changingRoute;
        bool SoundVisible{get{return audioPage||active==Peripheral.Razer&&tab==0;}}
        void ClearSoundViews()
        {
            output=input=null;muteHint=null;sessionList=null;appLevels.Clear();
            sessionCaption=null;sessionSnapshot=null;
            soundCards[0]=soundCards[1]=null;audioRevision++;
        }
        void OpenAudioPage()
        {
            if(audioPage||catalogOpen||changingRoute||overlay!=null||busy)return;
            if(active==Peripheral.Razer)
            {
                if(WaitForSave(OpenAudioPage))return;
                job++;hubReading=false;hubMissing=false;readError=null;
                current=edit=lastApplied=null;active=null;
            }
            if(active.HasValue)return;
            audioPage=true;activeSessionsOnly=false;hubNotice="";
            pendingScan=manualScan=false;usbDebounce.Stop();
            DrawHub();HubVisibilityChanged();
        }
        void RefreshAudio()
        {
            if(!HubLive||!SoundVisible||output==null||readingAudio||changingRoute)return;
            int revision=audioRevision;
            var views=new[]{output,input};
            bool[] skip=views.Select(x=>x.Sending||x.Slider.Dragging).ToArray();
            bool system=audioPage;
            bool sessions=system&&!skip[0]&&!MixerBusy;
            readingAudio=true;
            Task.Run(delegate{
                var states=new EndpointInfo[2];var names=new string[2];var lists=new SoundList[2];
                for(int i=0;i<2;i++)
                {
                    if(skip[i])continue;
                    if(system)try{lists[i]=Audio.Endpoints(i==1);}catch{}
                    try
                    {
                        using(var audio=new Audio(views[i].Target))
                        {states[i]=audio.Read();names[i]=audio.FriendlyName();}
                        if(lists[i]!=null&&lists[i].Defaults[0]!=states[i].Id)lists[i]=null;
                    }
                    catch{states[i]=null;}
                }
                SessionLevel[] levels=null;
                if(sessions)try{levels=PlaybackSessions.ReadAll(lists[0]);}catch{}
                PostDevice(delegate{
                    readingAudio=false;
                    if(!HubLive||output==null||!SoundVisible)return;
                    if(revision!=audioRevision){RefreshAudio();return;}
                    for(int i=0;i<2;i++)
                    {
                        if(skip[i]||views[i].Sending||views[i].Slider.Dragging)continue;
                        views[i].Display(states[i],names[i]);
                        if(system)soundCards[i].Render(lists[i],states[i]);
                    }
                    if(sessions)ShowSessions(levels);
                });
            });
        }
        FrameworkElement AudioPage(double offset)
        {
            var canvas=HubRows(-1,0,-1);canvas.MaxWidth=1150;
            var title=U.H(U.Right(BackToDevices(),16),U.Right(new Border{Width=1,Height=17,Background=U.B("Divider")},21),
                U.Text("音频设置",23,"Ink",true));
            var reset=U.IconBtn("refresh","重新读取  F5",RefreshAudio,"Clear","Muted",17);
            var more=Compact("Windows 声音设置",SoundSettings);
            Put(canvas,U.Space(U.Row(title,U.H(U.Right(reset,9),more)),1,0,5,22),0);
            output=new VolumePanel{Target=AudioTarget.SystemPlayback};
            input=new VolumePanel{Target=AudioTarget.SystemCapture};
            var body=U.V(U.Cols(16,AudioCard(output,0),AudioCard(input,1)));
            AppMixer(body);
            productScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Content=body,Padding=new Thickness(5,0,5,4),Focusable=false};
            Put(canvas,productScroll,1);
            if(offset>0)productScroll.ScrollToVerticalOffset(offset);
            hubStatus=U.Text("",12.5,"Dim");
            Put(canvas,U.Space(hubStatus,6,13,4,1),2);
            return U.Space(canvas,34,36,34,23);
        }
        FrameworkElement AudioCard(VolumePanel view,int index)
        {
            bool capture=index==1;
            var title=capture?"默认输入":"默认输出";
            var card=soundCards[index]=new SoundCard();
            CreateVolume(view,capture?"输入音量":"输出音量");
            card.Format=U.Text("",12,"Dim");
            card.Communication=U.Text("",12.5,"Dim");
            var heading=U.Row(U.H(U.Right(U.Icon(capture?"mic":"speaker","Blue",19),9),U.Text(title,16,"Ink",true)),card.Format);
            view.Caption.FontSize=14;view.Caption.Foreground=U.B("Ink");
            card.Selector=U.Btn(U.Row(U.Right(view.Caption,12),U.Icon("down","Muted",15)),delegate{DeviceChooser(card.List);},"Inset","Ink");
            card.Selector.IsEnabled=false;card.Selector.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            card.Selector.Height=39;card.Selector.Padding=new Thickness(13,1,12,1);
            AutomationProperties.SetName(card.Selector,"选择"+title+"和通信设备");
            var level=U.Row(U.Right(view.Slider,12),U.H(U.Right(view.Readout,15),view.Toggle));
            view.Readout.TextAlignment=TextAlignment.Right;view.Readout.Width=48;view.Readout.FontSize=14;
            return U.Box(U.V(heading,U.Above(card.Selector,15),U.Above(card.Communication,7),U.Above(level,16)),"Surface",17,22,19);
        }
        void DeviceChooser(SoundList list)
        {
            if(!audioPage||changingRoute||list==null||MixerBusy||input.Sending||output.Sending)return;
            var body=U.V();
            foreach(var endpoint in list.Devices)
            {
                bool general=endpoint.Id==list.Defaults[0]&&endpoint.Id==list.Defaults[1];
                bool chat=endpoint.Id==list.Defaults[2];
                var main=SoundChoice(general,"默认设备","设为默认",delegate{SwitchSound(list,endpoint.Id,false);});
                var comm=SoundChoice(chat,"通信设备","用于通信",delegate{SwitchSound(list,endpoint.Id,true);});
                var name=U.Paragraph(endpoint.Name,14,"Ink");
                AutomationProperties.SetName(main,endpoint.Name+(general?" 当前系统默认":" 设为系统默认"));
                AutomationProperties.SetName(comm,endpoint.Name+(chat?" 当前默认通信":" 设为默认通信"));
                if(body.Children.Count!=0)body.Children.Add(U.Rule(13));
                body.Children.Add(U.Row(U.Right(name,16),U.H(U.Right(main,9),comm)));
            }
            body.Children.Add(U.Above(U.Paragraph("默认设备供系统和媒体使用。通话软件可以单独使用通信设备。",12.5,"Dim"),19));
            ShowSheet(list.Capture?"选择输入设备":"选择输出设备",body,640);
        }
        FrameworkElement SoundChoice(bool chosen,string label,string action,Action change)
        {
            FrameworkElement item;
            if(chosen)
            {
                var mark=U.H(U.Right(U.Icon("check","Blue",13),5),U.Text(label,12.5,"Blue",true));
                mark.HorizontalAlignment=HorizontalAlignment.Center;
                item=U.Box(mark,"BlueWash",8,5,2);
            }
            else item=Compact(action,change);
            item.Width=94;item.Height=32;return item;
        }
        void SwitchSound(SoundList list,string id,bool chat)
        {
            if(!HubLive||!audioPage||changingRoute||overlay==null||!list.Has(id))return;
            Dismiss();
            ChangeRouting(delegate{Audio.SetDefault(list,id,chat);},chat?"已切换默认通信设备":"已切换默认"+(list.Capture?"输入":"输出"));
        }
        void ChangeRouting(Action apply,string success)
        {
            changingRoute=true;audioRevision++;
            productScroll.IsEnabled=false;HubMessage("正在切换音频设备…","Blue");
            Task.Run(delegate{
                string error=null;
                try{apply();}catch(Exception ex){error=FriendlyError(ex);}
                PostDevice(delegate{
                    changingRoute=false;
                    if(!audioPage)return;
                    productScroll.IsEnabled=true;
                    HubMessage(error??success,error==null?"Green":"Orange");
                    RefreshAudio();
                });
            });
        }
    }
}
