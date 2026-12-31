using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        static void AudioReject<T>(Action attempt,string label) where T:Exception
        {
            try{attempt();}catch(T){AssertHub(true,label);return;}
            throw new Exception("Accepted invalid sound choice: "+label);
        }
        static SoundList AudioFixture(bool capture,params string[] ids)
        {
            return new SoundList(capture,new[]{new SoundDevice{Id="a",Name="设备 A"},new SoundDevice{Id="b",Name="设备 B"}},ids);
        }
        static SessionLevel ExampleSession(string id="1",string endpoint="a",float value=.31f,bool muted=true,uint pid=76)
        {
            return new SessionLevel{Endpoint=endpoint,Instance=id,ProcessId=pid,Name="应用",Volume=value,Muted=muted,Active=id=="1"};
        }
        void TestSoundPage()
        {
            var before=ExampleSession();var newer=ExampleSession(value:.52f);
            PlaybackSessions.Check(before,newer,null,false);
            PlaybackSessions.Check(before,ExampleSession(muted:false),.4f,null);
            AudioReject<IOException>(()=>PlaybackSessions.Check(before,newer,.6f,null),"race on app volume");
            AudioReject<IOException>(()=>PlaybackSessions.Check(before,ExampleSession(muted:false),null,false),"race on mute");
            foreach(var stale in new[]{ExampleSession(endpoint:"b"),ExampleSession("other"),ExampleSession(pid:77)})
                AudioReject<IOException>(()=>PlaybackSessions.Check(before,stale,.5f,null),"exact endpoint, process and session");
            foreach(float v in new[]{-.1f,1.001f,float.NaN})AudioReject<InvalidDataException>(()=>PlaybackSessions.Check(before,before,v,null),"out of range");
            AudioReject<InvalidDataException>(()=>PlaybackSessions.Check(before,before,.5f,false),"volume AND mute");
            var master=new EndpointInfo{Id="a",Scalar=.6f,Muted=false,Rate=48000,Bits=24,Channels=2};
            var after=master.Copy();after.Scalar=.52f;
            VolumePanel.CheckChange(after,master,null,true);
            AudioReject<IOException>(()=>VolumePanel.CheckChange(after,master,.65f,null),"external volume adjustment");
            after.Id="b";AudioReject<IOException>(()=>VolumePanel.CheckChange(after,master,null,true),"changed default");
            foreach(bool capture in new[]{false,true})
            {
                var list=AudioFixture(capture,"a","a","a");
                string[] defaults=(string[])list.Defaults.Clone();
                Func<SoundList> read=()=>AudioFixture(capture,(string[])defaults.Clone());
                Action<string,int> write=(id,index)=>defaults[index]=id;
                SoundList.Select(list,"b",false,read,write);
                AssertHub(String.Join("",defaults)=="bba","normal vs communications");
                AudioReject<IOException>(()=>SoundList.Select(list,"b",false,read,write),"stale picker");
                SoundList.Select(read(),"b",true,read,write);
                AssertHub(String.Join("",defaults)=="bbb","communication role");
                AudioReject<IOException>(()=>SoundList.Select(read(),"c",true,read,write),"invalid selection");
                AudioReject<IOException>(()=>SoundList.Select(read(),"a",false,read,(id,r)=>{
                    if(r==1)throw new IOException();defaults[r]=id;}),"failed default");
                AssertHub(String.Join("",defaults)=="bbb","rollback after default error");
                const string example="{0.0.0.00000000}.{00000000-1111-2222-3333-444444444444}";
                var encoded=AppPolicy.Encode(example,capture);
                AssertHub(AppPolicy.Decode(encoded,capture)==example&&AppPolicy.Decode(null,capture)==null,"Windows routing format");
                AudioReject<IOException>(()=>AppPolicy.Decode(encoded,!capture),"wrong input/output token");
                var choices=new string[2];Func<int,string> get=r=>choices[r];
                Action<int,string> set=(r,id)=>choices[r]=id;
                AppRoute.Select(list,new string[2],"a",get,set);
                AssertHub(choices.SequenceEqual(new[]{"a","a"}),"per-app preference");
                AudioReject<IOException>(()=>AppRoute.Select(list,new string[2],"b",get,set),"reject stale app route");
                AudioReject<IOException>(()=>AppRoute.Select(list,new[]{"a","a"},"b",get,(r,id)=>{
                    if(r==1)throw new IOException();choices[r]=id;}),"second role failed");
                AssertHub(choices.SequenceEqual(new[]{"a","a"}),"restore per-app preference");
                AppRoute.Select(list,new[]{"a","a"},null,get,set);
                AssertHub(choices.All(x=>x==null),"revert to system");
            }
            OpenAudioPage();CheckHubLayout();
            AssertHub(audioPage&&active==null&&attached.Count==0&&output.Target==AudioTarget.SystemPlayback&&
                input.Target==AudioTarget.SystemCapture&&sessionList!=null,"independent audio without USB");
            var inputs=AudioFixture(true,"b","b","a");var outputs=AudioFixture(false,"a","a","a");
            soundCards[0].Render(outputs,master);soundCards[1].Render(inputs,master);
            DeviceChooser(inputs);LayoutAt(904,610);AssertHub(overlay!=null,"input selection");Dismiss();
            var intro=ExampleSession("2");
            ShowSessions(new[]{before,intro});var first=appLevels[0];CheckHubLayout();
            AssertHub(appLevels.Count==2&&first.Last.Muted&&Math.Abs(first.Rail.Value-.31)<.001,"separate same-name apps");
            ShowSessions(new[]{newer,intro});
            AssertHub(first==appLevels[0]&&Math.Abs(first.Rail.Value-.52)<.001&&!first.Writing,"external changes refresh in place");
            first.Writing=true;ShowSessions(new[]{before});AssertHub(appLevels.Count==2,"no redraw during write");
            first.Writing=false;activeSessionsOnly=true;ShowSessions(new[]{before,intro});AssertHub(appLevels.Count==1,"filter");
            var panel=U.V();AppChoices(panel,new AppRoute(before,new[]{outputs,inputs},new[]{new string[2],new[]{"b","b"}},0));
            ShowSheet("应用的音频设备",panel,602);LayoutAt(904,610);Dismiss();
            ShowSessions(null);AssertHub(appLevels.Count==0,"clear stale app on disconnect");
            ShowSessions(new SessionLevel[0]);CheckHubLayout();
            ReturnToDevices();AssertHub(!audioPage&&!catalogOpen&&output==null&&input==null&&sessionList==null&&sessionSnapshot==null,"no retained session data");
        }
    }
}
