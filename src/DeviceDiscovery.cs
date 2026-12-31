using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace NT1Desk
{
    internal sealed class DiscoveryResult
    {
        internal readonly List<Attached> Devices=new List<Attached>();
        internal readonly List<Peripheral> Unavailable=new List<Peripheral>();
        internal bool? Headset;
        internal string Warning
        {
            get
            {
                if(Unavailable.Count==0)return "";
                return String.Join("、",Unavailable.Select(Attached.Category))+"暂未响应，按 F5 重试。";
            }
        }
    }

    // Each family owns at most one native probe. Windows may block a HID
    // descriptor request well beyond the gallery deadline. Never pile up
    // retries or publish the result of an expired probe into a later scan.
    internal sealed class DeviceDiscovery
    {
        readonly Dictionary<Peripheral,Task<DiscoveryResult>> workers=new Dictionary<Peripheral,Task<DiscoveryResult>>();
        readonly Func<Peripheral,bool,bool,DiscoveryResult> probe;
        readonly int deadline;
        internal DeviceDiscovery(Func<Peripheral,bool,bool,DiscoveryResult> read,int milliseconds=1500)
        {probe=read;deadline=milliseconds;}

        internal static DiscoveryResult Read(Peripheral kind,bool queryMouse,bool checkHeadset,object gate)
        {
            var result=new DiscoveryResult();
            result.Devices.AddRange(Attached.Discover(kind,queryMouse,gate));
            if(kind==Peripheral.Razer&&checkHeadset&&result.Devices.Any(x=>x.Ready))
            {
                try
                {
                    using(var shark=new BlackShark(new DeviceWire(kind)))
                        lock(gate)shark.VerifyModel();
                    result.Headset=true;
                }
                catch(Exception){result.Headset=false;}
            }
            return result;
        }
        DiscoveryResult Probe(Peripheral kind,bool queryMouse,bool checkHeadset)
        {
            try{return probe(kind,queryMouse,checkHeadset);}
            catch(Exception){return null;}
        }
        internal bool Pending(Peripheral kind)
        {
            Task<DiscoveryResult> previous;
            return workers.TryGetValue(kind,out previous)&&!previous.IsCompleted;
        }
        // Desk coalesces refreshes and runs a single collection at a time.
        internal async Task<DiscoveryResult> Collect(bool queryMouse,bool checkHeadset)
        {
            var jobs=new Dictionary<Peripheral,Task<DiscoveryResult>>();
            foreach(var kind in KnownProducts.Order)
            {
                if(Pending(kind))continue;
                workers[kind]=jobs[kind]=Task.Run(()=>Probe(kind,queryMouse,checkHeadset));
            }
            var finished=Task.WhenAll(jobs.Values);
            await Task.WhenAny(finished,Task.Delay(deadline)).ConfigureAwait(false);
            var result=new DiscoveryResult();
            foreach(var kind in KnownProducts.Order)
            {
                Task<DiscoveryResult> job;
                if(!jobs.TryGetValue(kind,out job)||job.Status!=TaskStatus.RanToCompletion||job.Result==null)
                {
                    result.Unavailable.Add(kind);
                    continue;
                }
                result.Devices.AddRange(job.Result.Devices);
                if(kind==Peripheral.Razer)result.Headset=job.Result.Headset;
            }
            return result;
        }
    }
}
