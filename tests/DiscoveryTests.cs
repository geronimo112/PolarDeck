using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Controls;

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CheckDiscovery()
        {
            var text=Encoding.Unicode.GetBytes("Wireless mouse 8k dongle-H\0");
            uint size=(uint)text.Length;
            var mouse=new HidInfo{Vid=0x373b,Pid=0x11d8,Version=0x301,Page=0xff02,Usage=2,
                Input=17,Output=17,Maker="compx",ProductName=ReceiverName.Property(text,size,0x12)};
            AssertHub(mouse.MouseChannel&&DeviceWire.Match(Peripheral.Atk,mouse),"ATK receiver bus product and live manufacturer");
            AssertHub(ReceiverName.Property(text,size-1,0x12)==null&&ReceiverName.Property(text,size+2,0x12)==null&&
                ReceiverName.Property(text,size,0x13)==null&&ReceiverName.Property(text,size-2,0x12)==null,"invalid PnP property rejected");
            text[2]=0;
            AssertHub(ReceiverName.Property(text,size,0x12)==null,"embedded null in receiver name rejected");
            mouse.Maker="other";AssertHub(!DeviceWire.Match(Peripheral.Atk,mouse),"manufacturer required");
            mouse.Maker="compx";mouse.ProductName+=" SE";
            AssertHub(!DeviceWire.Match(Peripheral.Atk,mouse),"full product string required");
            foreach(int page in new[]{1,12,0xff03,0xff04,0xff05})
            {
                mouse.Page=page;
                AssertHub(!mouse.MouseChannel,"skip unrelated ATK collection before string queries "+page);
            }

            var original=probes;var saved=attached;var previous=known;
            bool ready=scanned;
            int requests=0;
            using(var wait=new ManualResetEventSlim(false))
            try
            {
                started=true;scanned=false;attached=new List<Attached>();known=new KnownProducts();
                probes=new DeviceDiscovery(delegate(Peripheral kind,bool checkMouse,bool checkHeadset){
                    var r=new DiscoveryResult();
                    if(kind==Peripheral.Razer)return r;
                    if(kind==Peripheral.Atk)
                    {
                        int attempt=Interlocked.Increment(ref requests);
                        if(attempt==1)wait.Wait(6000);
                        r.Devices.Add(new Attached{Kind=kind,Receiver=attempt==1?"expired":"fresh",
                            Ready=true,Recognized=true,State="2.4 GHz 已连接",Model=DeviceModel.Duck});
                    }
                    else r.Devices.Add(new Attached{Kind=kind,Receiver="simulated",Ready=true,Recognized=true,State="USB 已连接"});
                    return r;
                },250);
                DrawHub();Scan(false);
                PumpUntil(()=>scanned&&!scanning);
                LayoutAt(904,610);
                AssertHub(attached.Count==3&&attached.Any(x=>x.Kind==Peripheral.MythCool)&&hubStatus.Text.Contains("鼠标")&&
                    !TooltipTests.Elements(hubHost).OfType<TextBlock>().Any(x=>x.Text=="正在检测设备…"),"stalled receiver does not block first gallery");
                Scan(true);Scan(true);Scan(true);
                PumpUntil(()=>!scanning&&!pendingScan);
                AssertHub(requests==1&&attached.Count==3&&hubStatus.Text.Contains("F5"),"refresh coalesces and never duplicates stalled probe");
                wait.Set();
                PumpUntil(()=>!probes.Pending(Peripheral.Atk));
                AssertHub(attached.Count==3,"expired USB result not applied");
                Scan(true);PumpUntil(()=>!scanning);
                AssertHub(requests==2&&attached.Single(x=>x.Kind==Peripheral.Atk).Receiver=="fresh"&&
                    scanWarning==""&&hubStatus.Text=="设备列表已更新","fresh retry after timeout");

                probes=new DeviceDiscovery(delegate(Peripheral kind,bool a,bool b){
                    if(kind==Peripheral.MythCool)throw new IOException("unavailable");
                    var r=new DiscoveryResult();
                    if(kind==Peripheral.MelGeek)r.Devices.Add(new Attached{Kind=kind,Ready=true,State="USB 已连接"});
                    return r;
                });
                active=Peripheral.MythCool;activePath="simulated";Scan(false);PumpUntil(()=>!scanning);
                AssertHub(active==Peripheral.MythCool&&!hubMissing&&ActiveCard!=null,"failed read cannot close a live device page");
                active=null;activePath=null;Scan(false);PumpUntil(()=>!scanning);
                AssertHub(attached.Count==1&&attached[0].Kind==Peripheral.MelGeek&&hubStatus.Text.Contains("水冷屏"),"one failing category isolated");
                probes=new DeviceDiscovery(delegate{throw new IOException("all unavailable");});
                known=new KnownProducts();scanned=false;Scan(true);PumpUntil(()=>!scanning);
                LayoutAt(904,610);
                AssertHub(scanned&&attached.Count==0&&hubStatus.Text.Contains("F5")&&
                    TooltipTests.Elements(hubHost).OfType<Button>().Any(b=>Object.Equals(b.Content,"重新检测")),"failed initial discovery still permits retry");
                probes=new DeviceDiscovery(delegate{return new DiscoveryResult();});
                Scan(false);PumpUntil(()=>!scanning);
                AssertHub(hubStatus.Text=="0 台已连接"&&scanWarning=="","healthy empty scan clears previous warning");
            }
            finally
            {
                wait.Set();started=false;active=null;activePath=null;hubMissing=false;scanned=ready;
                probes=original;attached=saved;known=previous;scanWarning=hubNotice="";hubColor="Dim";DrawHub();
            }
            Console.WriteLine("PASS gallery startup, slow HID, failed probes, receiver checks, refresh coalescing, delayed results and recovery");
        }
    }
}
