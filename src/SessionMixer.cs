using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        sealed class SessionFader
        {
            internal SessionLevel Last;
            internal TextBlock Number,Status;
            internal Rail Rail;
            internal Button Mute;
            internal bool Reading,Writing;
            internal void Sync(SessionLevel state)
            {
                if(Writing||Rail.Dragging)return;
                Reading=true;
                try
                {
                    Last=state;
                    Rail.Value=state.Volume;
                    Number.Text=Math.Round(state.Volume*100)+"%";
                    Status.Text=(state.Active?"活动中":"空闲")+(state.OtherOutput&&!String.IsNullOrEmpty(state.DeviceName)?"  ·  "+state.DeviceName:"");
                    Status.ToolTip=state.DeviceName;
                    Status.Foreground=U.B(state.Active?"Green":"Dim");
                    Mute.Content=state.Muted?"取消静音":"静音";
                    Mute.Background=U.B(state.Muted?"OrangeWash":"Control");
                    Mute.Foreground=U.B(state.Muted?"Orange":"Muted");
                    AutomationProperties.SetItemStatus(Rail,Number.Text);
                }
                finally{Reading=false;}
            }
        }
        StackPanel sessionList;
        TextBlock sessionCaption;
        SessionLevel[] sessionSnapshot;
        bool activeSessionsOnly;
        readonly List<SessionFader> appLevels=new List<SessionFader>();
        bool MixerBusy{get{return appLevels.Any(f=>f.Rail.Dragging||f.Writing);}}
        void WriteSession(SessionFader row,float? value,bool? mute)
        {
            if(!HubLive||row.Writing||row.Reading||!appLevels.Contains(row)||row.Last==null||!audioPage||changingRoute)return;
            var expected=row.Last;row.Writing=true;audioRevision++;
            row.Rail.IsEnabled=row.Mute.IsEnabled=false;
            Task.Run(delegate{
                SessionLevel result=null;string error=null;
                try{result=PlaybackSessions.Change(expected,value,mute);}
                catch(Exception ex){error=FriendlyError(ex);}
                PostDevice(delegate{
                    row.Writing=false;
                    if(!appLevels.Contains(row))return;
                    row.Rail.IsEnabled=row.Mute.IsEnabled=true;
                    row.Sync(result??expected);
                    if(error!=null)HubMessage(error,"Orange");else HubMessage("");
                    RefreshAudio();
                });
            });
        }
        FrameworkElement MixerItem(SessionLevel level,string title)
        {
            var item=new SessionFader{Rail=new Rail(),Number=U.Text("",13.5,"Blue",true),Status=U.Text("",12,"Dim")};
            appLevels.Add(item);
            var rail=item.Rail;
            var label=U.Text(title,14,"Ink",true);label.ToolTip=title;
            var identity=U.V(label,U.Above(item.Status,2));identity.Width=186;
            var number=item.Number;number.Width=53;number.TextAlignment=TextAlignment.Right;
            var mute=item.Mute=Compact("静音",delegate{WriteSession(item,null,!item.Last.Muted);});mute.Width=81;
            AutomationProperties.SetName(mute,title+" 静音开关");
            AutomationProperties.SetName(rail,title+" 应用音量");
            rail.ValueChanged+=delegate{
                if(item.Reading)return;
                number.Text=Math.Round(rail.Value*100)+"%";
                if(!rail.Dragging)WriteSession(item,(float)rail.Value,null);
            };
            rail.Nudge=delegate(int delta){rail.Value=Math.Max(0,Math.Min(1,Math.Round(rail.Value*100+delta)*.01));};
            rail.End=delegate{WriteSession(item,(float)(Math.Round(rail.Value*100)*.01),null);};
            item.Sync(level);
            var host=new DockPanel();
            FrameworkElement icon=level.SystemSounds?U.Tile("speaker","Blue","BlueWash",34):AppIcon(level);
            var left=U.H(U.Right(icon,13),identity);
            DockPanel.SetDock(left,Dock.Left);host.Children.Add(U.Right(left,18));
            FrameworkElement route=new Border{Width=40};
            if(!level.SystemSounds&&level.ProcessId!=0)
            {
                var choices=U.IconBtn("next","选择 "+title+" 的输入与输出",delegate{OpenAppDevices(item);},"Clear","Muted",16);
                route=U.Space(choices,7,0,0,0);
            }
            var values=U.H(U.Right(number,18),mute,route);DockPanel.SetDock(values,Dock.Right);host.Children.Add(values);
            host.Children.Add(U.Right(rail,8));
            return host;
        }
        void OpenAppDevices(SessionFader row)
        {
            if(overlay!=null||!HubLive||!audioPage||changingRoute||MixerBusy||output.Sending||input.Sending||!appLevels.Contains(row))return;
            var session=row.Last;
            var body=U.V(U.Text("正在读取应用的音频设备…",13,"Dim"));
            ShowSheet(session.Name+" 的音频设备",body,602);
            var visible=overlay;
            Task.Run(delegate{
                AppRoute settings=null;string error=null;
                try{settings=AppRoute.Load(session);}
                catch(Exception ex){error=AppRoute.Feedback(ex);}
                PostDevice(delegate{
                    if(overlay!=visible||!audioPage)return;
                    body.Children.Clear();
                    if(settings==null){body.Children.Add(U.Paragraph(error,13,"Orange"));return;}
                    AppChoices(body,settings);
                });
            });
        }
        void AppChoices(StackPanel body,AppRoute prefs)
        {
            for(int i=0;i<2;i++)
            {
                var list=prefs.Choices[i];var saved=prefs.Preferences[i];bool capture=i==1;
                bool mixed=!AppRoute.Same(saved[0],saved[1]);
                bool missing=saved[0]!=null&&!list.Devices.Any(x=>AppRoute.Same(x.Id,saved[0]));
                if(i!=0)body.Children.Add(U.Rule(15));
                string heading=capture?"输入设备":"输出设备";
                body.Children.Add(U.H(U.Right(U.Icon(capture?"mic":"speaker","Blue",17),8),U.Text(heading,15,"Ink",true)));
                if(mixed||missing)body.Children.Add(U.Above(U.Paragraph(mixed?"系统和媒体的设备不同，选择后会统一设置。":"原先指定的设备已断开。",12,"Orange"),6));
                foreach(var device in new[]{new SoundDevice{Name="跟随系统"}}.Concat(list.Devices))
                {
                    bool selected=!mixed&&AppRoute.Same(device.Id,saved[0]);
                    string id=device.Id;
                    var title=U.Text(device.Name,13.5,selected?"Blue":"Ink",selected);
                    title.ToolTip=device.Name;
                    FrameworkElement content=selected?(FrameworkElement)U.Row(U.Right(title,10),U.Icon("check","Blue",17)):title;
                    var pick=U.Btn(content,delegate{
                        if(!HubLive||!audioPage||changingRoute||overlay==null)return;
                        Dismiss();
                        if(!selected)ChangeRouting(delegate{prefs.Apply(capture,id);},prefs.App.Name+" 的"+heading+"已更新");
                    },selected?"BlueWash":"Inset");
                    pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;pick.Height=38;
                    AutomationProperties.SetName(pick,heading+"  "+device.Name);
                    AutomationProperties.SetItemStatus(pick,selected?"当前偏好":"");
                    body.Children.Add(U.Above(pick,7));
                }
            }
            body.Children.Add(U.Above(U.Paragraph("只影响此应用。部分程序需要重新开始播放或通话才会切换设备。",12.5,"Dim"),17));
        }
        static FrameworkElement AppIcon(SessionLevel level)
        {
            var initial=U.Text(System.Globalization.StringInfo.GetNextTextElement(level.Name).ToUpperInvariant(),16,"Muted",true);
            initial.HorizontalAlignment=HorizontalAlignment.Center;
            var icon=U.Box(initial,"Inset",10,0,0);icon.Width=icon.Height=34;
            return icon;
        }
        void ShowSessions(SessionLevel[] values)
        {
            if(sessionList==null||MixerBusy)return;
            sessionSnapshot=values;
            if(values!=null)
            {
                if(activeSessionsOnly)values=values.Where(x=>x.Active).ToArray();
                sessionCaption.Text=values.Length+" 个会话";
            }
            else sessionCaption.Text="";
            if(values!=null&&values.Length>0&&values.Length==appLevels.Count&&
                values.Select((v,i)=>v.SameSession(appLevels[i].Last)).All(b=>b))
            {
                for(int i=0;i<values.Length;i++)appLevels[i].Sync(values[i]);return;
            }
            sessionList.Children.Clear();appLevels.Clear();
            if(values==null||values.Length==0)
            {
                sessionList.Children.Add(U.Paragraph(values==null?"暂时无法读取应用音量。":activeSessionsOnly?"当前没有活动的播放会话。":"播放音频后，对应的应用会出现在这里。",13,"Dim"));
                return;
            }
            var seen=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var level in values)
            {
                int n;seen.TryGetValue(level.Name,out n);seen[level.Name]=n+1;
                if(appLevels.Count!=0)sessionList.Children.Add(U.Rule(9));
                sessionList.Children.Add(MixerItem(level,level.Name+(n==0?"":"  ("+(n+1)+")")));
            }
        }
        void AppMixer(StackPanel body)
        {
            sessionCaption=U.Text("",12.5,"Dim");
            var title=U.H(U.Right(U.Text("音量合成器",17,"Ink",true),11),sessionCaption);
            var filter=U.Segments(new[]{"全部应用","活动中"},activeSessionsOnly?1:0,delegate(int index){
                activeSessionsOnly=index==1;ShowSessions(sessionSnapshot);
            });filter.Width=151;
            sessionList=U.V(U.Text("正在读取应用音量…",12.5,"Dim"));
            var mixer=U.Box(U.V(U.Row(title,filter),U.Rule(14),sessionList),"Surface",17,23,20);
            body.Children.Add(U.Above(mixer,16));
        }
    }
}
