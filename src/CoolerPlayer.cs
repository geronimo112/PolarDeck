using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace NT1Desk
{
    // A preview owns its decoder. Sending attaches the USB worker to that same
    // decoded stream. A new draft cannot replace it until the user presses Send.
    internal sealed class CoolerFeed : IDisposable
    {
        readonly object gate=new object();
        readonly AutoResetEvent changed=new AutoResetEvent(false);
        readonly byte[] latest=new byte[CoolerFrame.Pixels*4];
        readonly Thread worker;
        CoolerScene options;
        long sequence;
        bool closed,disposed;
        string error;
        internal event Action Changed;
        internal CoolerScene Options{get{lock(gate)return options.Copy();}}
        internal bool Ready{get{lock(gate)return sequence!=0&&error==null&&!disposed;}}
        internal string Error{get{lock(gate)return error;}}
        internal CoolerFeed(CoolerScene scene)
        {
            scene.Validate();options=scene.Copy();
            worker=new Thread(Render){Name="PolarDeck LCD canvas",IsBackground=true,Priority=ThreadPriority.BelowNormal};
        }
        internal void Begin(){worker.Start();}
        internal bool Restyle(CoolerScene scene)
        {
            scene.Validate();
            lock(gate)
            {
                if(closed||disposed||error!=null||!options.SameSource(scene))return false;
                if(options.Same(scene))return true;
                options=scene.Copy();sequence=0;changed.Set();return true;
            }
        }
        internal bool Copy(byte[] destination,ref long prior)
        {
            lock(gate)
            {
                if(error!=null)throw new IOException(error);
                if(sequence==0||sequence==prior||disposed)return false;
                Buffer.BlockCopy(latest,0,destination,0,latest.Length);
                prior=sequence;return true;
            }
        }
        void Notify(){var handler=Changed;if(handler!=null)handler();}
        void Render()
        {
            try
            {
                var initial=Options;
                using(var canvas=new CoolerCanvas())
                using(var sensors=initial.Mode==CoolerMode.System?new CoolerSensors():null)
                using(var media=initial.Mode==CoolerMode.Media?CoolerPicture.Open(initial.File):null)
                {
                    long number=0;
                    double nextFrame=0;
                    var pixels=new byte[latest.Length];
                    var clock=Stopwatch.StartNew();
                    while(true)
                    {
                        CoolerScene scene;
                        lock(gate){if(disposed)break;scene=options;}
                        long at=clock.ElapsedMilliseconds;
                        DateTime now=DateTime.Now;
                        int delay=media!=null?media.Advance(at):sensors!=null?1000:1000-now.Millisecond;
                        if(media!=null&&media.Moving)
                        {
                            // Use accumulated deadlines, not a fixed delay after
                            // each frame. Do not raise the Windows timer rate.
                            double step=1000.0/scene.Fps;
                            if(Math.Abs(nextFrame-at)>=step)nextFrame=at;
                            nextFrame+=step;
                            delay=Math.Max(delay,(int)Math.Ceiling(nextFrame-at));
                        }
                        canvas.Render(scene,now,sensors==null?null:sensors.Read(),media==null?null:media.Current,
                            media!=null&&media.Moving,pixels);
                        lock(gate)
                        {
                            if(disposed)break;
                            if(options!=scene)continue;
                            Buffer.BlockCopy(pixels,0,latest,0,pixels.Length);
                            sequence=++number;
                        }
                        Notify();
                        changed.WaitOne(delay<0?Timeout.Infinite:Math.Max(1,delay-(int)(clock.ElapsedMilliseconds-at)));
                    }
                }
            }
            catch(Exception ex)
            {
                lock(gate)error=ex is InvalidDataException||ex is IOException?ex.Message:"画面生成失败，请更换素材后重试。";
                Notify();
            }
            finally{lock(gate){closed=true;changed.Dispose();}}
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(disposed)return;
                disposed=true;
                if(!closed)changed.Set();
            }
        }
        internal bool Join(int timeout){return worker.Join(timeout);}
    }

    internal sealed class CoolerPlayer : IDisposable
    {
        readonly object gate=new object();
        readonly CoolerIdentity identity;
        readonly Func<string,ICoolerWire> open;
        readonly Thread thread;
        readonly AutoResetEvent update=new AutoResetEvent(false);
        readonly CancellationTokenSource cancel=new CancellationTokenSource();
        CoolerFeed feed;
        bool ended,stopping;
        internal readonly Action<CoolerPlayer,CoolerFeed,string> Notify;
        internal CoolerPlayer(CoolerIdentity id,CoolerFeed source,Func<string,ICoolerWire> factory,
            Action<CoolerPlayer,CoolerFeed,string> notify)
        {
            if(id==null||source==null)throw new ArgumentException("请先连接屏幕并选择显示内容。");
            identity=id;feed=source;open=factory;Notify=notify;
            thread=new Thread(Play){IsBackground=true,Name="PolarDeck LCD USB"};
        }
        internal void Begin(){feed.Changed+=Wake;thread.Start();}
        void Wake(){lock(gate)if(!ended)update.Set();}
        internal bool Replace(CoolerFeed source)
        {
            lock(gate)
            {
                if(ended||stopping||source==null||!source.Ready||source==feed)return false;
                feed.Changed-=Wake;feed=source;feed.Changed+=Wake;update.Set();return true;
            }
        }
        void Play()
        {
            string problem=null;
            try
            {
                // A decoder may fail between the click and this thread starting.
                // Handle it here, before opening USB, without throwing on the UI.
                if(!feed.Ready)throw new IOException(feed.Error??"请等预览加载完成。");
                using(var connection=open(identity.Path))
                {
                    var protocol=new CoolerProtocol(connection,identity.Path,cancel.Token);
                    try{SendLoop(protocol);}
                    finally{protocol.Stop();}
                }
            }
            catch(OperationCanceledException){}
            catch(Exception e)
            {
                problem=e is IOException||e is InvalidDataException?e.Message:"水冷屏通信中断，请重新检测。";
            }
            finally
            {
                lock(gate)
                {
                    ended=true;feed.Changed-=Wake;update.Dispose();cancel.Dispose();
                }
                Notify(this,null,problem);
            }
        }
        void SendLoop(CoolerProtocol device)
        {
            var raw=new byte[CoolerFrame.Pixels*4];
            var frame=new byte[CoolerFrame.Length];
            long prior=0;
            var lastFrame=new Stopwatch();var lastCheck=new Stopwatch();
            CoolerFeed selected=null;
            while(!cancel.IsCancellationRequested)
            {
                CoolerFeed current;
                lock(gate)current=feed;
                bool switched=selected!=current;
                if(switched)prior=0;
                bool fresh=current.Copy(raw,ref prior);
                if(fresh)CoolerFrame.Encode(raw,frame);
                if(switched&&!fresh)throw new IOException("画面尚未准备好，已停止发送。");
                if(selected==null)
                {
                    device.Start(identity,frame);lastCheck.Restart();lastFrame.Restart();
                }
                else if(fresh||lastFrame.ElapsedMilliseconds>=1100)
                {
                    // Keep a static panel alive without rendering or re-encoding.
                    device.Send(frame);lastFrame.Restart();
                }
                if(switched)
                {
                    selected=current;
                    if(!cancel.IsCancellationRequested)Notify(this,current,null);
                }
                if(lastCheck.ElapsedMilliseconds>=140){device.KeepAlive();lastCheck.Restart();}
                int pause=Math.Max(1,Math.Min(140-(int)lastCheck.ElapsedMilliseconds,1100-(int)lastFrame.ElapsedMilliseconds));
                update.WaitOne(pause);
            }
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(ended||stopping)return;
                stopping=true;cancel.Cancel();update.Set();
            }
        }
        internal bool Join(int timeout){return thread.Join(timeout);}
    }
}
