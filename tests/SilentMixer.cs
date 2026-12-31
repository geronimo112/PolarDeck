using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    // Run only via -CheckSilentMixer in a uniquely named test process.
    // The WASAPI client never obtains a render buffer and never starts.
    internal static class SilentMixer
    {
        [ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Client
        {
            void Initialize(int share,uint flags,long duration,long period,IntPtr format,ref Guid group);
            void GetBufferSize();void GetStreamLatency();void GetCurrentPadding();void IsFormatSupported();
            void GetMixFormat(out IntPtr ptr);void GetDevicePeriod();
            void Start();void Stop();void Reset();void SetEventHandle();
            void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)] out object service);
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Level
        {
            void SetMasterVolume(float a,ref Guid context);
            void GetMasterVolume(out float a);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted,ref Guid context);
            void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
        }
        static void Verify(bool ok,string label)
        {
            if(!ok)throw new IOException(label);
            Console.WriteLine("PASS "+label);
        }
        static void CheckRoute(SessionLevel self,bool capture)
        {
            int direction=capture?1:0;
            var pref=AppRoute.Load(self);
            var list=pref.Choices[direction];
            var target=list.Defaults[0];
            if(String.IsNullOrWhiteSpace(target))
            {
                Console.WriteLine("SKIP no default device for direction "+direction);return;
            }
            Verify(pref.Preferences[direction].All(x=>x==null),"temporary process has no existing preference");
            try
            {
                pref.Apply(capture,target);
                var actual=AppRoute.Load(self);
                Verify(actual.Preferences[direction].All(x=>AppRoute.Same(x,target)),
                    capture?"own process input selected":"own process output selected");
            }
            finally
            {
                using(var policy=new AppPolicy())
                {
                    for(int role=0;role<2;role++)
                        if(AppRoute.Same(policy.Read(self.ProcessId,capture,role),target))
                            policy.Write(self.ProcessId,capture,role,null);
                    Verify(policy.Read(self.ProcessId,capture,0)==null&&policy.Read(self.ProcessId,capture,1)==null,
                        "both roles of own process restored to follow system");
                }
            }
            Verify(list.Defaults.SequenceEqual(Audio.Endpoints(capture).Defaults),"all Windows defaults unchanged");
        }
        static void CheckLevel(SessionLevel self,Level own)
        {
            Guid context=Guid.NewGuid();
            float prior;bool previous;
            own.GetMasterVolume(out prior);own.GetMute(out previous);
            try
            {
                own.SetMasterVolume(.31f,ref context);own.SetMute(true,ref context);
                var changed=PlaybackSessions.Read(self.Endpoint).Single(r=>r.SameSession(self));
                Verify(changed.Muted&&Math.Abs(changed.Volume-.31f)<.001,"read external change to own silent session");
                var result=PlaybackSessions.Change(changed,.32f,null);
                float value;bool mute;
                own.GetMasterVolume(out value);own.GetMute(out mute);
                Verify(Math.Abs(.32f-value)<.001&&mute,"session level change preserves mute");
                bool blocked=false;
                try{PlaybackSessions.Change(changed,.33f,null);}catch(IOException){blocked=true;}
                Verify(blocked,"stale value rejected");
                PlaybackSessions.Change(result,null,false);own.GetMute(out mute);
                Verify(!mute,"session mute is independent");
            }
            finally
            {
                try{own.SetMasterVolume(prior,ref context);}
                finally{own.SetMute(previous,ref context);}
            }
            var restored=PlaybackSessions.Read(self.Endpoint).Single(r=>r.SameSession(self));
            Verify(Math.Abs(prior-restored.Volume)<.001&&restored.Muted==previous,"own session restored");
        }
        [MTAThread] static int Main()
        {
            try
            {
                using(var monitor=new Audio(AudioTarget.SystemPlayback))
                {
                    var before=monitor.Read();
                    string id;
                    var device=Audio.Find(AudioTarget.SystemPlayback,out id);
                    object obj=null,level=null;
                    IntPtr format=IntPtr.Zero;
                    try
                    {
                        var group=Guid.NewGuid();
                        int pid;
                        using(var app=Process.GetCurrentProcess())pid=app.Id;
                        var guid=typeof(Client).GUID;
                        device.Activate(ref guid,23,IntPtr.Zero,out obj);
                        var client=(Client)obj;
                        client.GetMixFormat(out format);
                        const uint NoPersist=0x80000;
                        client.Initialize(0,NoPersist,1000000,0,format,ref group);
                        guid=typeof(Level).GUID;
                        client.GetService(ref guid,out level);
                        var self=PlaybackSessions.Read(id).Single(r=>r.ProcessId==pid);
                        Verify(self.Instance.IndexOf(group.ToString("D"),StringComparison.OrdinalIgnoreCase)>=0&&!self.Active&&!self.SystemSounds,
                            "unique, inactive WASAPI session owned by this test");
                        CheckLevel(self,(Level)level);
                        CheckRoute(self,false);
                        CheckRoute(self,true);
                    }
                    finally
                    {
                        if(level!=null)Marshal.ReleaseComObject(level);
                        if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);
                        if(obj!=null)Marshal.ReleaseComObject(obj);
                        Marshal.ReleaseComObject(device);
                    }
                    var after=monitor.Read();
                    Verify(after.Id==before.Id&&after.Scalar==before.Scalar&&after.Muted==before.Muted,
                        "master volume and mute unchanged, no stream started");
                }
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
