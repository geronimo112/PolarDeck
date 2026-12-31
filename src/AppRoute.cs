using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    internal sealed class AppRoute
    {
        internal readonly SessionLevel App;
        internal readonly SoundList[] Choices;
        internal readonly string[][] Preferences;
        readonly long started;
        internal AppRoute(SessionLevel app,SoundList[] choices,string[][] values,long start)
        {
            App=app;Choices=choices;Preferences=values;started=start;
        }
        static long Lifetime(SessionLevel app)
        {
            if(app==null||app.SystemSounds||app.ProcessId==0||app.ProcessId>Int32.MaxValue)
                throw new IOException("此会话无法分配单独的音频设备。");
            try
            {
                using(var process=Process.GetProcessById((int)app.ProcessId))
                {
                    if(!process.HasExited)return process.StartTime.ToUniversalTime().Ticks;
                }
            }
            catch(ArgumentException){}
            catch(InvalidOperationException){}
            catch(System.ComponentModel.Win32Exception){throw new IOException("没有权限修改这个应用的音频偏好。");}
            throw new IOException("此应用已关闭，音频设备分配已取消。");
        }
        static void CheckSession(SessionLevel app)
        {
            var current=PlaybackSessions.ReadAll(Audio.Endpoints(false));
            if(current==null||!current.Any(app.SameSession))throw new IOException("此应用的播放会话已更换，请重新选择。");
        }
        internal static string Feedback(Exception problem)
        {
            if(problem is IOException)return problem.Message;
            if(problem.HResult==unchecked((int)0x80070057))return "应用的音频会话已经结束，或 Windows 不支持为它切换设备。";
            return "暂时无法访问应用的音频偏好。可以在 Windows 音量合成器中检查。";
        }
        internal static AppRoute Load(SessionLevel app)
        {
            long birth=Lifetime(app);
            CheckSession(app);
            var lists=new[]{Audio.Endpoints(false),Audio.Endpoints(true)};
            var values=new string[2][];
            using(var policy=new AppPolicy())
                for(int i=0;i<2;i++)values[i]=new[]{policy.Read(app.ProcessId,i==1,0),policy.Read(app.ProcessId,i==1,1)};
            if(birth!=Lifetime(app))throw new IOException("应用已重启，请重新选择。");
            return new AppRoute(app,lists,values,birth);
        }
        // Windows stores preferences for the app identity. Validate the exact live
        // process and both roles so a stale picker never overwrites another change.
        internal static void Select(SoundList list,string[] seen,string id,Func<int,string> read,Action<int,string> write)
        {
            if(id!=null&&!list.Has(id))throw new IOException("所选的音频设备已断开。");
            if(!Same(seen[0],read(0))||!Same(seen[1],read(1)))throw new IOException("此应用的音频偏好已改变，请重新选择。");
            try
            {
                for(int role=0;role<2;role++)
                {
                    string value=read(role);
                    if(Same(value,id))continue;
                    if(!Same(seen[role],value))throw new IOException("此应用的音频偏好有变化。");
                    write(role,id);
                }
                if(!Same(read(0),id)||!Same(read(1),id))throw new IOException("Windows 未确认新的应用音频设备。");
            }
            catch
            {
                for(int role=1;role>=0;role--)
                    try{if(!Same(seen[role],id)&&Same(read(role),id))write(role,seen[role]);}catch{}
                throw;
            }
        }
        internal static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal void Apply(bool capture,string id)
        {
            int index=capture?1:0;
            if(id!=null&&!Choices[index].Has(id))throw new IOException("请选择列表中的音频设备。");
            if(Lifetime(App)!=started)throw new IOException("应用已重新启动。");
            CheckSession(App);
            var actual=Audio.Endpoints(capture);
            try
            {
                using(var policy=new AppPolicy())
                    Select(actual,Preferences[index],id,role=>policy.Read(App.ProcessId,capture,role),
                        delegate(int role,string choice)
                        {
                            if(Lifetime(App)!=started)throw new IOException("应用已重新启动。");
                            policy.Write(App.ProcessId,capture,role,choice);
                        });
            }
            catch(COMException ex){throw new IOException(Feedback(ex));}
        }
    }
}
