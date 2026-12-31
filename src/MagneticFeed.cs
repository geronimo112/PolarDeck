using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace NT1Desk
{
    // One snapshot, in memory only. Filter before keeping any sensor readings.
    // The stream is from the vendor HID collection, not Windows keyboard input.
    internal sealed class MagneticFeed
    {
        readonly object sync=new object();
        readonly bool[] selected=new bool[Made68.Count];
        readonly byte[] depth=new byte[Made68.Count];
        readonly int[] analog=new int[Made68.Count];
        readonly bool[] calibrated=new bool[Made68.Count];
        readonly double[] seen=new double[Made68.Count];
        readonly SwitchMotion[] motion=new SwitchMotion[Made68.Count];
        // A held key must not hide a second, shallower press. Only a press or
        // a fresh RT actuation transfers focus, never a packet for a resting key.
        readonly long[] order=new long[Made68.Count];
        readonly SwitchMotion[] pendingPeak=new SwitchMotion[Made68.Count];
        readonly byte[] peakLevel=new byte[Made68.Count];
        long pressOrder;
        internal readonly bool CalibrationPage;
        internal volatile bool Stop,Begin,Save,Ready,Calibrating,Confirmed,Started,Cancelled;
        internal double Since;
        internal string Problem,RestoreProblem;
        internal bool ShowReady{get{return Calibrating&&Clock.Now-Since>=2;}}
        internal MagneticFeed(bool calibrationPage){CalibrationPage=calibrationPage;}
        internal void Select(int[] keys,DeviceSettings settings=null)
        {
            lock(sync)
            {
                Array.Clear(selected,0,selected.Length);
                foreach(int i in keys)if(i>=0&&i<Made68.Count)selected[i]=true;
                for(int i=0;i<Made68.Count;i++)
                {
                    if(!selected[i]){depth[i]=0;analog[i]=0;seen[i]=0;motion[i]=null;order[i]=0;pendingPeak[i]=null;peakLevel[i]=0;}
                    else if(settings!=null&&!CalibrationPage)
                    {
                        var next=new SwitchMotion(settings,i);
                        if(!next.Matches(motion[i]))
                        {
                            if(motion[i]!=null&&Clock.Now-seen[i]<.28)
                                next.Advance(Made68.DepthHundredths(depth[i],next.Max));
                            if(next.Depth==0)order[i]=0;
                            motion[i]=next;pendingPeak[i]=null;peakLevel[i]=0;
                        }
                    }
                }
            }
        }
        internal SwitchMotion MotionAt(int index)
        {
            lock(sync)
            {
                if(motion[index]==null)return null;
                if(Clock.Now-seen[index]>=.28)motion[index].Advance(0);
                return motion[index].Copy();
            }
        }
        internal SwitchMotion SelectedMotion(int previous,byte[] levels,SwitchMotion visible=null)
        {
            lock(sync)
            {
                int active=-1;
                long newest=0;
                double now=Clock.Now;
                for(int i=0;i<Made68.Count;i++)
                {
                    var m=motion[i];
                    bool recent=m!=null&&now-seen[i]<.28;
                    levels[i]=recent?depth[i]:(byte)0;
                    if(!recent)
                    {
                        if(m!=null&&m.Depth!=0)m.Advance(0);
                        order[i]=0;pendingPeak[i]=null;continue;
                    }
                    if((m.Depth>0||pendingPeak[i]!=null)&&order[i]>newest){active=i;newest=order[i];}
                }
                int index=active>=0?active:previous;
                var sample=index<0||index>=motion.Length?null:motion[index];
                // A tap may start and end between two UI ticks. Show its actual
                // peak for this frame only, then follow the current reading.
                if(sample!=null&&sample.Depth==0&&pendingPeak[index]!=null)
                {
                    sample=pendingPeak[index];
                    levels[index]=peakLevel[index];
                }
                Array.Clear(pendingPeak,0,pendingPeak.Length);
                Array.Clear(peakLevel,0,peakLevel.Length);
                return sample==null?null:sample.SameFrame(visible)?visible:sample.Copy();
            }
        }
        internal bool Receive(byte[] report)
        {
            if(report==null||report.Length!=65||report[0]!=0||report[1]!=8||
                (report[2]!=9&&report[2]!=11)||report[3]==0||report[3]>56||report[4]!=0||report[5]!=0||report[6]!=0||
                BitConverter.ToUInt16(report,7)!=Made68.Crc(report.Skip(9).Take(report[3]).ToArray()))return false;
            lock(sync)
            {
                if(report[2]==11)
                {
                    if(!Calibrating||report[3]<(Made68.Count+7)/8)return false;
                    for(int i=0;i<Made68.Count;i++)calibrated[i]=(report[9+i/8]&(1<<(i%8)))!=0;
                    return true;
                }
                if(report[3]%4!=0)return false;
                double now=Clock.Now;
                for(int p=9;p<9+report[3];p+=4)
                {
                    int i=report[p];
                    if(i>=Made68.Count||!selected[i])continue;
                    depth[i]=report[p+1];
                    // Process every sample, including fast reversals that occur
                    // between two WPF frames. Each selected switch has its own RT state.
                    if(motion[i]!=null)
                    {
                        var m=motion[i];
                        if(now-seen[i]>=.28){m.Advance(0);pendingPeak[i]=null;}
                        bool atRest=m.Depth==0,pressed=m.Pressed;
                        m.Advance(Made68.DepthHundredths(depth[i],m.Max));
                        if(m.Depth>0&&(atRest||!pressed&&m.Pressed))
                        {
                            order[i]=++pressOrder;
                            pendingPeak[i]=m.Copy();peakLevel[i]=depth[i];
                        }
                        else if(pendingPeak[i]!=null&&pendingPeak[i].Depth<m.Depth)
                        {
                            pendingPeak[i]=m.Copy();peakLevel[i]=depth[i];
                        }
                    }
                    seen[i]=now;
                    if(CalibrationPage)analog[i]=BitConverter.ToUInt16(report,p+2);
                }
                return true;
            }
        }
        internal int Snapshot(byte[] levels,int[] adc,bool[] done)
        {
            lock(sync)
            {
                double now=Clock.Now;
                int count=0;
                for(int i=0;i<Made68.Count;i++)
                {
                    bool recent=selected[i]&&now-seen[i]<.28;
                    levels[i]=recent?depth[i]:(byte)0;
                    if(adc!=null)adc[i]=recent?analog[i]:0;
                    if(done!=null)done[i]=calibrated[i];
                    if(calibrated[i])count++;
                }
                return count;
            }
        }
        internal bool CanSave
        {get{lock(sync)return ShowReady&&calibrated.Any(v=>v);}}
        internal void Forget()
        {
            lock(sync)
            {
                Ready=false;
                Array.Clear(depth,0,depth.Length);Array.Clear(analog,0,analog.Length);
                Array.Clear(seen,0,seen.Length);Array.Clear(calibrated,0,calibrated.Length);
                Array.Clear(motion,0,motion.Length);
                Array.Clear(order,0,order.Length);Array.Clear(pendingPeak,0,pendingPeak.Length);
                Array.Clear(peakLevel,0,peakLevel.Length);pressOrder=0;
            }
        }
    }

    internal sealed partial class Made68
    {
        int ReportMode(){return Get(10,0x94,1)[0];}
        int CalibrationState(){return Get(10,0x96,1)[0];}
        void SetReporting(int mode)
        {
            Set(10,0x93,(byte)mode);
            Require(ReportMode()==mode,"没有确认键盘的行程上报模式。");
        }
        void SetCalibration(int state)
        {
            Set(10,0x95,(byte)state);
            int confirmed=CalibrationState();
            Require(confirmed==state||state==2&&confirmed==0,"键盘没有确认校准状态，请重新读取。");
        }
        internal void Watch(MagneticFeed feed,DeviceSettings basis)
        {
            bool reporting=false,calibratingNow=false;
            try
            {
                if(feed.Stop)return;
                Expect(basis);
                Require(basis.Kind==Peripheral.MelGeek&&Slot()==basis.Slot,
                    "键盘或板载配置已变更，请重新读取。");
                Require(ReportMode()==0&&CalibrationState()!=1,"其他程序正在读取行程或进行校准，请关闭后重新读取。");
                if(feed.Stop)return;
                reporting=true;SetReporting(2);
                feed.Ready=true;
                double last=Clock.Now;
                while(!feed.Stop)
                {
                    if(feed.Begin&&!feed.Started&&feed.CalibrationPage)
                    {
                        Require(Slot()==basis.Slot&&CalibrationState()!=1&&ReportMode()==2,"校准前键盘状态已改变，请重新读取。");
                        if(feed.Stop)break;
                        calibratingNow=true;
                        SetCalibration(1);
                        last=feed.Since=Clock.Now;
                        feed.Started=true;feed.Calibrating=true;
                    }
                    if(feed.Save&&calibratingNow&&feed.CanSave)
                    {
                        Require(Slot()==basis.Slot&&CalibrationState()==1,"校准状态已经变化，未发送保存请求。");
                        if(feed.Stop)break;
                        SetCalibration(2);
                        calibratingNow=false;feed.Confirmed=true;break;
                    }
                    var frame=Wire.Wait(r=>r.Length==65&&r[1]==8&&(r[2]==9||r[2]==11),80);
                    if(feed.Receive(frame))last=Clock.Now;
                    else if(Clock.Now-last>2.5)throw new IOException("键盘暂时没有返回有效的行程数据。");
                }
            }
            finally
            {
                if(calibratingNow)
                {
                    try
                    {
                        if(CalibrationState()==1)SetCalibration(0);
                        feed.Cancelled=true;
                    }
                    catch(Exception){feed.RestoreProblem="校准退出状态未确认，请重新连接键盘后检查。";}
                }
                feed.Calibrating=false;
                if(reporting)
                {
                    // A lost acknowledgement can still mean the command was processed.
                    // Do not disturb a different report mode chosen in the meantime.
                    try{if(ReportMode()==2)SetReporting(0);}
                    catch(Exception)
                    {
                        try{if(ReportMode()==2)SetReporting(0);}
                        catch(Exception){feed.RestoreProblem="没有确认退出行程监测，请重新连接键盘后检查。";}
                    }
                }
                feed.Forget();
            }
        }
    }
}
