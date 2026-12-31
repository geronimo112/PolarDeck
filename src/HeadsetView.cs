using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace NT1Desk
{
    internal enum MediaKey:ushort { Next=0xb0,Previous=0xb1,PlayPause=0xb3 }
    internal static class Media
    {
        // x64 INPUT is 40 bytes. Only media-key down/up pairs may be emitted here.
        [StructLayout(LayoutKind.Explicit,Size=40)]
        internal struct Event
        {
            [FieldOffset(0)] public uint Kind;
            [FieldOffset(8)] public ushort Key;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll",SetLastError=true)]
        static extern uint SendInput(uint count,Event[] inputs,int length);
        internal static Event[] Events(MediaKey key)
        {
            if(key!=MediaKey.Next&&key!=MediaKey.Previous&&key!=MediaKey.PlayPause)throw new ArgumentOutOfRangeException("key");
            return new[]{new Event{Kind=1,Key=(ushort)key,Flags=1},new Event{Kind=1,Key=(ushort)key,Flags=3}};
        }
        internal static void Tap(MediaKey key)
        {
            var inputs=Events(key);int size=Marshal.SizeOf(typeof(Event));
            uint sent=SendInput(2,inputs,size);
            if(sent==1)SendInput(1,new[]{inputs[1]},size);
            if(sent!=2)throw new IOException("Windows 未接受媒体按键。");
        }
    }
    internal sealed class VolumePanel
    {
        internal AudioTarget Target;
        internal TextBlock Caption,Readout;
        internal Rail Slider;
        internal Button Toggle;
        internal EndpointInfo State;
        internal bool Syncing,Sending;
        internal void Display(EndpointInfo data,string name)
        {
            if(Sending||Slider.Dragging)return;
            State=data;Syncing=true;
            try
            {
                Slider.IsEnabled=Toggle.IsEnabled=data!=null;
                Caption.Text=data==null?Target==AudioTarget.Boom?"未检测到耳麦输入":Target==AudioTarget.SystemCapture?"没有默认输入设备":"没有默认播放设备":name;
                Caption.ToolTip=Caption.Text;
                Readout.Text=data==null?"—":Math.Round(data.Scalar*100)+"%";
                if(data==null){Toggle.Content="静音";return;}
                Slider.Value=data.Scalar;
                Toggle.Content=data.Muted?"取消静音":"静音";
                Toggle.Background=U.B(data.Muted?"OrangeWash":"Control");
                Toggle.Foreground=U.B(data.Muted?"Orange":"Muted");
                AutomationProperties.SetItemStatus(Slider,Readout.Text);
            }
            finally{Syncing=false;}
        }
        internal static void CheckChange(EndpointInfo current,EndpointInfo seen,double? scalar,bool? muted)
        {
            if(current==null||seen==null||current.Id!=seen.Id||String.IsNullOrWhiteSpace(seen.Id))
                throw new IOException("音频设备已切换，请重新调节。");
            if(scalar.HasValue==muted.HasValue||scalar.HasValue&&!(scalar>=0&&scalar<=1))
                throw new InvalidDataException("请选择音量或静音。");
            if(scalar.HasValue&&Math.Abs(current.Scalar-seen.Scalar)>.002f||muted.HasValue&&current.Muted!=seen.Muted)
                throw new IOException("系统音量或静音状态已改变，已重新读取。");
        }
        internal static EndpointInfo Update(AudioTarget channel,string expectedId,double? scalar,bool? muted,EndpointInfo expected=null)
        {
            if(channel!=AudioTarget.SystemPlayback&&channel!=AudioTarget.Boom&&channel!=AudioTarget.SystemCapture)throw new InvalidOperationException();
            using(var audio=new Audio(channel))
            {
                var current=audio.Read();
                if(current.Id!=expectedId)throw new IOException("Windows 已切换音频设备，请确认当前设备后再调节。");
                if(expected!=null)CheckChange(current,expected,scalar,muted);
                if(scalar.HasValue)return audio.SetScalar((float)scalar.Value);
                if(muted.HasValue)return audio.Mute(muted.Value);
                return current;
            }
        }
    }

    internal sealed partial class Desk
    {
        readonly DispatcherTimer soundRefresh=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(810)};
        VolumePanel output,input;
        bool readingAudio;
        int audioRevision;
        void InitAudioRefresh(){soundRefresh.Tick+=delegate{RefreshAudio();};}
        void ChangeAudio(VolumePanel panel,double? scalar,bool? muted)
        {
            if(!HubLive||!SoundVisible||panel!=input&&panel!=output||panel.Sending||panel.State==null||panel.Syncing||hubWriting||changingRoute)return;
            var expected=panel.State;
            panel.Sending=true;panel.Toggle.IsEnabled=false;audioRevision++;
            panel.Slider.IsEnabled=false;
            Task.Run(delegate{
                string error=null;EndpointInfo after=null;
                try{after=VolumePanel.Update(panel.Target,expected.Id,scalar,muted,expected);}
                catch(Exception e){error=FriendlyError(e);}
                PostDevice(delegate{
                    panel.Sending=false;
                    if(output!=panel&&input!=panel)return;
                    panel.Display(after??expected,panel.Caption.Text);
                    if(error!=null)HubMessage(error,"Orange");else HubMessage("");
                    RefreshAudio();
                });
            });
        }
        void CreateVolume(VolumePanel panel,string label)
        {
            var readout=panel.Readout=U.Text("—",16,"Blue",true);
            panel.Caption=U.Text("正在读取 Windows 设置…",12.5,"Dim");
            var slider=panel.Slider=new Rail{IsEnabled=false,LargeChange=.1,SmallChange=.01};
            var toggle=panel.Toggle=U.Btn("静音",delegate{
                if(panel.State!=null)ChangeAudio(panel,null,!panel.State.Muted);
            });
            toggle.IsEnabled=false;toggle.MinWidth=78;toggle.Height=31;
            AutomationProperties.SetName(toggle,label+"静音开关");
            AutomationProperties.SetName(slider,label);
            slider.ValueChanged+=delegate{
                if(panel.Syncing)return;
                readout.Text=Math.Round(slider.Value*100)+"%";
                if(!slider.Dragging)ChangeAudio(panel,slider.Value,null);
            };
            slider.Nudge=delegate(int delta){slider.Value=Math.Max(0,Math.Min(1,Math.Round(slider.Value*100+delta)*.01));};
            slider.End=delegate{if(panel==output||panel==input)ChangeAudio(panel,Math.Round(slider.Value*100)*.01,null);};
        }
        FrameworkElement AudioRow(VolumePanel panel,string label)
        {
            CreateVolume(panel,label);
            return U.V(U.Row(U.Text(label,16,"Ink",true),panel.Readout),U.Above(panel.Caption,5),
                U.Above(U.Row(U.Right(panel.Slider,16),panel.Toggle),11));
        }
        Button PlayButton(string glyph,string label,MediaKey key,bool prominent=false)
        {
            var b=U.IconBtn(glyph,label,delegate{
                try{Media.Tap(key);}
                catch(Exception ex){HubMessage(ex.Message,"Orange");}
            },prominent?"Primary":"Control",prominent?"White":"Ink",prominent?21:17);
            b.MinHeight=0;b.Width=prominent?62:44;b.Height=prominent?42:37;return b;
        }
        FrameworkElement LinkInformation()
        {
            bool pending=String.IsNullOrEmpty(readError);
            var info=U.Paragraph(pending?"正在读取耳机电量和板载设置…":readError,12.5,pending?"Dim":"Orange");
            var retry=U.Btn("重新读取",delegate{ReadProduct();},"Clear","Blue");retry.IsEnabled=!pending;
            var help=pending?null:U.Above(U.Paragraph("如果正在用蓝牙，双击耳机的 SmartSwitch / EQ 键切回 USB 接收器，再重新读取。",12.5,"Muted"),4);
            return U.Box(U.Row(U.Right(U.V(info,help),14),retry),pending?"Inset":"OrangeWash",12,16,9);
        }
        void HeadsetView(StackPanel body)
        {
            if(tab==0)
            {
                var photo=ProductPicture(Peripheral.Razer,181);photo.Height=181;
                photo.Margin=new Thickness(18,0,-18,0);
                var backdrop=new Grid();
                if(U.Dark)backdrop.Background=PhotoBackdrop();
                backdrop.Children.Add(photo);
                var buttons=U.H(U.Right(PlayButton("previousTrack","上一曲",MediaKey.Previous),11),
                    U.Right(PlayButton("playPause","播放或暂停",MediaKey.PlayPause,true),11),
                    PlayButton("nextTrack","下一曲",MediaKey.Next));
                buttons.HorizontalAlignment=HorizontalAlignment.Center;
                var left=U.Box(U.V(backdrop,U.Above(buttons,13)),"Inset",16,16,13);
                left.Width=260;left.VerticalAlignment=VerticalAlignment.Top;
                output=new VolumePanel{Target=AudioTarget.SystemPlayback};
                input=new VolumePanel{Target=AudioTarget.Boom};
                var right=U.V(AudioRow(output,"系统音量"),
                    U.Above(U.Paragraph("跟随 Windows 默认播放设备，与系统音量同步。",12.5,"Dim"),8),U.Rule(21),
                    AudioRow(input,"耳麦输入"));
                muteHint=U.Paragraph(MuteMessage(),12.5,current!=null&&current.PhysicalMute==true?"Orange":"Dim");
                right.Children.Add(U.Above(muteHint,8));
                var row=new DockPanel();DockPanel.SetDock(left,Dock.Left);
                row.Children.Add(U.Right(left,36));row.Children.Add(U.Above(right,10));
                body.Children.Add(U.Above(row,6));
                body.Children.Add(U.Above(U.Row(U.Paragraph("音量和静音即时生效，媒体按键控制当前播放器。",12.5,"Dim"),
                    U.Btn("音频设置",OpenAudioPage,"Clear","Blue")),8));
                if(current==null)body.Children.Add(U.Above(LinkInformation(),9));
                else
                {
                    body.Children.Add(U.Rule(12));
                    var timer=U.Switch("自动关机",edit["idle"]!=0,delegate(bool on){
                        edit["idle"]=on?Math.Max(15,current["idle"]):0;DeviceEdited();DrawHub(true);
                    });
                    var sleep=U.V(SettingRow("自动关机","连续无音频播放后关闭耳机。",timer));
                    if(edit["idle"]>0)sleep.Children.Add(U.Above(Adjust("等待时间",edit["idle"],5,60,1,
                        n=>n+" 分钟",delegate(int n){edit["idle"]=n;DeviceEdited();},inline:true),8));
                    var dnd=FlagSetting("蓝牙免打扰","使用 2.4 GHz 时减少蓝牙来电的打扰。","dnd");
                    body.Children.Add(U.Cols(14,U.Box(sleep,"Inset",14,17,14),U.Box(dnd,"Inset",14,17,14)));
                }
                return;
            }
            if(current==null)
            {
                body.Children.Add(U.Above(LinkInformation(),8));
                body.Children.Add(U.Above(U.Paragraph("收到耳机的实际设置后，这里会开放调节。系统音量、媒体按键和耳麦输入仍可在「耳机与耳麦」中使用。"),14));
                return;
            }
            if(tab==1)Equalizer(body);
            else BoomView(body);
        }
        void Equalizer(StackPanel panel)
        {
            int activeIndex=Array.IndexOf(BlackShark.Presets,edit["preset"]);
            bool custom=edit["preset"]==BlackShark.Custom;
            bool changing=current["preset"]!=edit["preset"];
            var bands=ActiveBands(edit);
            bool preview=changing&&bands==null&&!custom;
            if(preview)bands=BlackShark.ReferenceCurve(edit["preset"]);
            var name=U.Text(BlackShark.PresetNames[activeIndex],18,"Ink",true);
            var clear=Compact("全部归零",delegate{
                EditEqualizer(new int[10]);DrawHub(true);
            });
            clear.IsEnabled=bands!=null&&!changing;
            var source=U.Text(changing?"正在同步…":BlackShark.Fixed(edit["preset"])?"标准预设":"板载曲线",12.5,"Dim");
            var top=U.Row(U.H(U.Right(name,14),U.Right(U.Text("十段均衡器   ·   ±12 dB",12.5,"Dim"),16),source),clear);
            panel.Children.Add(top);
            var group=new Grid();
            group.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(4,GridUnitType.Star)});
            group.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5,GridUnitType.Star)});
            for(int part=0;part<2;part++)
            {
                var grid=new UniformGrid{Rows=1,Columns=part==0?4:5};
                for(int j=part==0?0:4;j<(part==0?4:9);j++)
                {
                    int code=BlackShark.Presets[j];
                    var b=Compact(BlackShark.PresetNames[j],delegate{if(code!=edit["preset"])PickSoundMode(code);},code==edit["preset"]);
                    b.Height=33;b.Margin=new Thickness(2);b.Padding=new Thickness(2);
                    grid.Children.Add(b);
                }
                Put(group,U.Space(U.V(U.Text(part==0?"标准":"电竞",12,"Dim",true),U.Above(grid,5)),part==0?0:10,0,part==0?10:0,0),0,part);
            }
            panel.Children.Add(U.Above(group,10));
            if(bands==null){panel.Children.Add(U.Above(U.Paragraph(changing?"正在读取耳机的自定义曲线…":"重新读取耳机后可查看当前曲线。"),20));return;}
            var note=U.Paragraph(preview?"正在读取耳机，暂时显示该预设的初始曲线。":custom?"上下拖动圆点调节增益，双击归零。点击数字可以精确输入。":
                "上下拖动会将整条曲线复制到自定义模式。原预设保持不变，原自定义曲线会先备份。",12.5,"Dim");
            var controls=CurveControls(bands,delegate(int[] values){
                EditEqualizer(values);
                if(!custom){name.Text="自定义";source.Text="编辑中";note.Text="松手后写入自定义模式，原预设保持不变。";}
            },"播放均衡器");
            controls.IsEnabled=!changing;
            panel.Children.Add(U.Above(controls,15));
            panel.Children.Add(U.Above(note,11));
        }
        void PickSoundMode(int code)
        {
            if(WaitForSave(delegate{PickSoundMode(code);})||current==null||active!=Peripheral.Razer)return;
            edit["preset"]=code;DeviceEdited();DrawHub(true);
        }
    }
}
