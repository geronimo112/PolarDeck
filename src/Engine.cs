using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;

namespace NT1Desk
{
    internal sealed class Session
    {
        public Setup Current;
        public EndpointInfo Info;
        public int[] Simple;
        public string Identity;
    }
    internal interface IEngine : IDisposable
    {
        int Preferred {get;set;}
        int Interval {get;set;}
        bool Sleeping {get;set;}
        bool Listen {get;set;}
        event Action<Session> Connected;
        event Action<string> Offline;
        event Action<Sample> Meter;
        event Action<EndpointInfo> Endpoint;
        void Start();
        void Park();
        void Refresh();
        void Mute(bool muted,Action<string> done);
        void Apply(Setup before,Setup requested,Action<Setup,string> done);
    }
    internal sealed class Engine : IEngine
    {
        public event Action<Session> Connected;
        public event Action<string> Offline;
        public event Action<Sample> Meter;
        public event Action<EndpointInfo> Endpoint;
        readonly Action<Action> post;
        readonly Thread worker;
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly ConcurrentQueue<Action> commands=new ConcurrentQueue<Action>();
        volatile bool exit,listen=true;
        volatile int preferred=1,interval=50;
        volatile bool sleeping;
        int lastStage=-1;
        Hid hid;
        Audio audio;
        State state;
        EndpointInfo info;
        string lastError;
        double retry, nextInfo, nextEditor, nextSample;
        public int Preferred {get{return preferred;}set{preferred=value;}}
        public bool Listen
        {
            get{return listen;}
            set{if(listen==value)return;listen=value;if(!exit)wake.Set();}
        }
        public Engine(Action<Action> dispatch)
        {
            post=dispatch;
            worker=new Thread(Run){IsBackground=true,Name="NT1 device"};
            worker.SetApartmentState(ApartmentState.MTA);
        }
        public int Interval {get{return interval;}set{interval=Math.Max(33,Math.Min(125,value));}}
        public bool Sleeping
        {
            get {return sleeping;}
            set {sleeping=value;if(!exit)wake.Set();}
        }
        public void Start(){worker.Start();}
        public void Dispose()
        {
            exit=true;
            wake.Set();
            if(!worker.IsAlive||worker.Join(1700))wake.Dispose();
        }
        void Queue(Action a)
        {
            if(exit)return;
            commands.Enqueue(a);wake.Set();
        }
        Mutex previousDesk;
        void Close()
        {
            if(hid!=null){hid.Dispose();hid=null;}
            if(audio!=null){audio.Dispose();audio=null;}
            if(previousDesk!=null){previousDesk.Dispose();previousDesk=null;}
            lastStage=-1;
        }
        static string Friendly(Exception ex)
        {
            if(ex is IOException||ex is InvalidDataException||ex is InvalidOperationException)return ex.Message;
            return "无法读取设备，请检查 USB 连接和 Windows 录音端点 ("+ex.HResult.ToString("X8")+")";
        }
        void Connect()
        {
            Close();
            bool first;
            previousDesk=new Mutex(false,@"Local\NT1Desk.Usb.19F7.0054",out first);
            if(!first)throw new IOException("请先从托盘退出 NT1 Desk，再打开麦克风。");
            hid=Hid.Open();
            audio=new Audio();
            info=audio.Read();
            state=State.Read(hid);
            var simple=hid.ReadSimple();
            var s=new Session{Current=new Setup(state.Copy(),info.Gain),Simple=simple,Info=info.Copy(),Identity=hid.Path};
            retry=nextInfo=nextEditor=Clock.Now+1.5;
            lastError=null;
            post(delegate{if(Connected!=null)Connected(s);});
        }
        public void Park()
        {
            // Release COM and USB handles on the owning device thread. Queueing
            // also guarantees a new session after a very quick hide / restore.
            Sleeping=true;
            Queue(delegate{Close();retry=nextSample=0;lastError=null;});
        }
        public void Refresh(){Queue(delegate{lastError=null;Connect();});}
        public void Mute(bool muted,Action<string> done)
        {
            Queue(delegate{
                try
                {
                    if(audio==null) throw new IOException("麦克风未连接");
                    info=audio.Mute(muted);
                    NotifyInfo();
                    post(delegate{done(null);});
                }
                catch(Exception ex){var msg=Friendly(ex);post(delegate{done(msg);});throw;}
            });
        }
        public void Apply(Setup before,Setup requested,Action<Setup,string> done)
        {
            Queue(delegate{
                try
                {
                    if(hid==null||audio==null)throw new IOException("麦克风未连接");
                    string first=Path.Combine(Profiles.Recovery,"初次调音前.nt1");
                    if(!File.Exists(first))Profiles.Save(first,before);
                    string backup=Path.Combine(Profiles.Recovery,"上次写入前.nt1");
                    var result=Transaction.Apply(hid,audio,before,requested,backup);
                    state=result.Dsp.Copy();lastStage=-1;
                    info=audio.Read();
                    post(delegate{done(result,null);});
                    NotifyInfo();
                }
                catch(Exception ex)
                {
                    var msg=Friendly(ex);
                    post(delegate{done(null,msg);});
                    throw;
                }
            });
        }
        void NotifyInfo()
        {
            var a=info.Copy();
            post(delegate{if(Endpoint!=null)Endpoint(a);});
        }
        void Tick()
        {
            if(hid==null)
            {
                if(Clock.Now>=retry)Connect();
                return;
            }
            if(Clock.Now>=nextEditor)
            {
                nextEditor=Clock.Now+(listen?3:8);
                if(Hid.OtherEditor()) throw new IOException("其他 RØDE 调音软件正在运行，退出后将自动重连");
            }
            if(Clock.Now>=nextInfo)
            {
                nextInfo=Clock.Now+(listen?1:3);
                var newInfo=audio.Read();
                if(newInfo.Muted!=info.Muted||newInfo.Gain!=info.Gain||newInfo.Format!=info.Format)
                {
                    info=newInfo;NotifyInfo();lastStage=-1;
                }
            }
            if(!listen||info.Muted){lastStage=-1;return;}
            int stage=info.Compatible ? MeterSource.Select(state,preferred) : 4;
            Sample p=stage==4?audio.Peak():hid.Meter(stage);
            // GET meter returns a maximum since the previous query. Ignore stale startup peaks.
            if(stage!=lastStage){lastStage=stage;return;}
            post(delegate{if(Meter!=null)Meter(p);});
        }
        void Run()
        {
            try
            {
                while(!exit)
                {
                    double start=Clock.Now;
                    try
                    {
                        Action command;
                        while(!exit&&commands.TryDequeue(out command))command();
                        if(!exit && sleeping)
                        {
                            lastStage=-1;nextSample=0;
                            wake.WaitOne();
                            continue;
                        }
                        if(!exit)Tick();
                    }
                    catch(Exception ex)
                    {
                        Close();
                        string msg=Friendly(ex);retry=Clock.Now+2.5;
                        if(msg!=lastError)
                        {
                            lastError=msg;
                            post(delegate{if(Offline!=null)Offline(msg);});
                        }
                    }
                    int delay;
                    if(hid==null||!listen||info.Muted)
                    {
                        nextSample=0;
                        delay=hid==null?1300:1000;
                    }
                    else
                    {
                        // Keep cadence on the monotonic clock. Do not change global timer resolution.
                        double span=interval/1000.0;
                        double now=Clock.Now;
                        if(nextSample<=0||start-nextSample>span*.65||nextSample-start>span*.65)nextSample=start;
                        nextSample+=span;
                        if(nextSample<=now)nextSample=now+span;
                        delay=Math.Max(1,(int)Math.Ceiling((nextSample-now)*1000));
                    }
                    if(!exit)wake.WaitOne(delay);
                }
            }
            finally{Close();}
        }
    }
}
