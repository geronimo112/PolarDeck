using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NT1Desk;

namespace NT1Desk
{
    internal sealed class SimCooler : ICoolerWire
    {
        internal const string Path=@"\\?\hid#vid_345f&pid_9132&mi_00#fake";
        internal const string Id="MCVKA030320*0240S000000001";
        internal string Model=Id;
        internal bool Swap,Occupied,BadEdid,WrongEcho,Truncated,ShortWrite,Disconnected,Unconfirmed;
        internal int Reads,Writes,Frames,Claims,Releases;
        internal readonly List<string> Actions=new List<string>();
        internal bool claimed;
        internal byte[] Last;
        internal CoolerIdentity Identity{get{return new CoolerIdentity(Path,Id);}}
        public byte[] Feature(byte[] b,bool read)
        {
            if(b.Length!=9||b[0]!=0)throw new Exception("bad HID payload");
            if(!read)
            {
                if(!claimed||b[1]!=0xa6&&b[1]!=0xb6)throw new Exception("unclaimed or unknown command");
                Actions.Add(BitConverter.ToString(b,1));Writes++;return null;
            }
            Reads++;
            if(Truncated)return new byte[7];
            byte[] result=new byte[9];
            if(b[1]==0xf5)
            {
                if(b[2]!=0||b[3]!=31||b[4]<0xe0||(b[4]&7)!=0)throw new Exception("unexpected metadata address");
                byte[] data=new byte[32];data[0]=0x5a;data[1]=0xa5;data[2]=26;
                Encoding.ASCII.GetBytes(Model).CopyTo(data,3);Buffer.BlockCopy(data,b[4]-224,result,1,8);
            }
            else if(b[1]==0xb5)
            {
                Buffer.BlockCopy(b,1,result,1,3);
                int address=b[2]*256+b[3];
                if(address==0x32)result[4]=(byte)(Disconnected?0:1);
                if(address==0xc557&&Unconfirmed)result[4]=1;
                if(address==0xf004)result[4]=0xed;
                if(address>=0xc000&&address<0xc080)
                {
                    byte[] edid=new byte[128];for(int i=1;i<=6;i++)edid[i]=255;
                    edid[127]=(byte)(BadEdid?4:6);
                    Buffer.BlockCopy(edid,address-0xc000,result,4,4);
                }
                if(WrongEcho)result[3]++;
            }
            else throw new Exception("unknown request");
            return result;
        }
        public void OpenVideo(CoolerIdentity identity)
        {
            if(Occupied)throw new IOException("屏幕被占用");
            if(Swap)Model="MCVKA030320*0240S000000002";
            claimed=true;Claims++;
        }
        public int WriteFrame(byte[] data)
        {
            if(!claimed)throw new Exception("frame before claim");
            Actions.Add("frame");Last=(byte[])data.Clone();Interlocked.Increment(ref Frames);
            return ShortWrite?data.Length-1:data.Length;
        }
        public void Dispose(){claimed=false;Releases++;}
    }
}

internal static class CoolerTests
{
    static void Check(bool value,string name){Tests.Check(value,"Valkyrie "+name);}
    static void Reject(Action action,string name)
    {
        bool caught=false;
        try{action();}
        catch(InvalidDataException){caught=true;}
        catch(IOException){caught=true;}
        catch(ArgumentException){caught=true;}
        Check(caught,name);
    }
    static CoolerProtocol Protocol(SimCooler d)
    {return new CoolerProtocol(d,SimCooler.Path,CancellationToken.None);}
    static void Link()
    {
        var h=new HidInfo{Vid=0x345f,Pid=0x9132,Version=0x110,Path=SimCooler.Path,Maker="USB Display",
            ProductName="usb extscreen",Page=0xff00,Usage=1,Feature=9};
        Check(CoolerUsb.Match(h)&&!DeviceWire.Match(Peripheral.MythCool,h),"feature-only transport");
        h.Version++;Check(!CoolerUsb.Match(h),"different revision");h.Version--;
        h.Output=9;Check(!CoolerUsb.Match(h),"different shape");h.Output=0;
        h.Path=h.Path.Replace("mi_00","mi_01");Check(!CoolerUsb.Match(h),"no audio function");
        byte[] device={18,1,0,2,239,2,1,64,95,52,50,145,16,1,1,5,3,1};
        byte[] config={9,2,25,0,1,1,0,128,250,9,4,3,0,1,255,0,0,5,7,5,4,2,0,2,0};
        Check(CoolerUsb.SamePanelVideo(device,config,"synthetic","synthetic"),"matched bulk interface");
        Check(!CoolerUsb.SamePanelVideo(device,config,"synthetic","other")&&!CoolerUsb.SamePanelVideo(device,config,"",""),"serial match required");
        foreach(int i in new[]{2,4,11,12,13,14,20,21,23})
        {config[i]++;Check(!CoolerUsb.SamePanelVideo(device,config,"abc","abc"),"USB video field "+i);config[i]--;}
        var data=new byte[CoolerFrame.Length];
        CoolerFrame.Encode(new byte[CoolerFrame.Pixels*4],data);
        var fake=new SimCooler();
        var wire=Protocol(fake);Check(fake.Identity.Same(wire.Identify())&&fake.Writes==0&&fake.Claims==0,"read-only identification");
        wire.Start(fake.Identity,data);
        Check(fake.Frames==1&&fake.Claims==1,"first frame before enabling output");
        Check(fake.Actions.Contains("A6-01-01-40-00-F0-22-00")&&fake.Actions.Contains("A6-02-94-00-01-40-00-F0"),"320 x 240 UYVY timing");
        Check(fake.Actions.IndexOf("A6-05-01-00-00-00-00-00")>fake.Actions.IndexOf("frame"),"enable after bulk");
        wire.Send(data);wire.KeepAlive();wire.Stop();
        Check(fake.Frames==2&&fake.Actions.Last()=="A6-04-00-00-00-00-00-00","verified stop");
        int done=fake.Writes;wire.Stop();Check(fake.Writes==done,"idempotent stop");
        foreach(var bad in new[]{new SimCooler{Model="MCVKA060640*0480S000000001"},new SimCooler{Model="MCVKA010480*0480S000000001"},new SimCooler{Truncated=true},
            new SimCooler{Model="MCVKA030320*0240S0000000!1"},new SimCooler{Swap=true},new SimCooler{Occupied=true}})
        {
            Reject(()=>Protocol(bad).Start(bad.Identity,data),"unknown size, unreadable, identity change or busy");
            Check(bad.Writes==0&&bad.Frames==0,"no initialization before identity and claim");
        }
        foreach(var bad in new[]{new SimCooler{BadEdid=true},new SimCooler{WrongEcho=true},new SimCooler{Unconfirmed=true},new SimCooler{Disconnected=true},new SimCooler{ShortWrite=true}})
        {
            Reject(()=>Protocol(bad).Start(bad.Identity,data),"checksum, acknowledgment, timeout, unplug or short transfer");
            Check(!bad.Actions.Contains("A6-05-01-00-00-00-00-00"),"no partial picture enabled");
        }
        fake=new SimCooler();wire=Protocol(fake);wire.Start(fake.Identity,data);done=fake.Writes;
        fake.Model="MCVKA030320*0240S000000002";
        Reject(()=>wire.Send(data,true),"refuse changed picture on replacement");
        Check(fake.Frames==1,"no frame before replacement identity check");
        Reject(wire.Stop,"refuse stop on replacement");
        Check(fake.Writes==done,"no blind recovery");
    }
    static void Pixels()
    {
        var pixels=new byte[CoolerFrame.Pixels*4];var block=new byte[CoolerFrame.Length];
        for(int i=0;i<8;i++)pixels[8+i]=255;
        pixels[18]=pixels[22]=255;
        CoolerFrame.Encode(pixels,block);
        Check(block.Length==153616&&BitConverter.ToString(block,0,8)=="FF-00-00-00-00-14-00-F0"&&
            BitConverter.ToString(block,block.Length-8)=="FF-C0-00-00-00-00-00-00","packet bounds");
        Check(BitConverter.ToString(block,8,12)=="80-10-80-10-80-EB-80-EB-5A-52-F0-52","BT.601 black, white, red");
        block[0]=0;Reject(()=>CoolerFrame.Validate(block),"bad header");
        Reject(()=>CoolerFrame.Encode(new byte[4],block),"wrong frame length");
        Check(CoolerCanvas.Destination(320,240,800,400,CoolerFit.Contain)==new Rectangle(0,40,320,160),"letterbox");
        Check(CoolerCanvas.Destination(320,240,800,400,CoolerFit.Cover)==new Rectangle(-80,0,480,240),"crop");
        Check(CoolerPicture.Timeline(3,new byte[]{5,0,0,0,0,0,0,0,15,0,0,0}).SequenceEqual(new[]{50,150,300}),"GIF frame delays");
        using(var canvas=new CoolerCanvas())
        using(var img=new Bitmap(160,120))
        {
            using(var g=Graphics.FromImage(img)){g.Clear(Color.Blue);g.FillRectangle(Brushes.Red,0,0,80,60);}
            var opt=new CoolerScene{Mode=CoolerMode.Media,Fit=CoolerFit.Stretch};
            foreach(int turn in new[]{0,1,2,3})
            {
                opt.Turn=turn;canvas.Render(opt,DateTime.Now,null,img,false,pixels);
                int index=((turn==1||turn==2?298:21)+320*(turn>1?219:20))*4;
                Check(pixels[index+2]>245&&pixels[index]<10&&pixels[index+3]==255,"orientation "+turn);
                foreach(var mode in new[]{CoolerMode.Clock,CoolerMode.System})
                {
                    var s=new CoolerScene{Mode=mode,Turn=turn,Palette=turn%3};
                    canvas.Render(s,new DateTime(2026,1,1,23,59,59),new CoolerStats{Degrees=55,Gpu=31,Cpu=28,Ram=46},null,false,pixels);
                    Check(pixels.Where((v,i)=>i%4==1&&v>170).Count()>200,"legible display "+mode+turn);
                }
            }
            opt.Turn=0;opt.Brightness=50;canvas.Render(opt,DateTime.Now,null,img,false,pixels);
            Check(Math.Abs(128-pixels[(30+30*320)*4+2])<=1,"software brightness");
            opt.Brightness=-1;Reject(()=>opt.Validate(),"brightness limit");
        }
        Check(CoolerSensors.Percent(25,100)==75&&CoolerSensors.Percent(1,0)<0&&CoolerCanvas.Value(-1,"%")=="—","no made up sensor values");
    }
    static void Files()
    {
        string folder=Path.Combine(DeviceFiles.Root,"bad-driver");Directory.CreateDirectory(folder);
        var inf=Path.Combine(folder,"msusbdisplay.inf");
        File.WriteAllText(inf,"synthetic");
        Check(!CoolerDriver.CheckBackup(folder)&&!CoolerDriver.LocalPath(@"\\network\share\test.mp4"),"no incomplete driver or remote path");
        Reject(()=>CoolerDriver.RestoreCommand(inf),"unsigned or corrupt backup");
        Reject(()=>CoolerPicture.Open(inf),"bad image");
        var mp=Path.Combine(folder,"bad.mp4");File.Copy(inf,mp,true);
        Reject(()=>CoolerPicture.Open(mp),"bad video");
        using(var broken=new CoolerFeed(new CoolerScene{Mode=CoolerMode.Media,File=mp}))
        {
            broken.Begin();
            Check(broken.Join(4000)&&broken.Error!=null,"decoder error reported");
            var dummy=new SimCooler();string failure=null;bool opened=false;
            using(var player=new CoolerPlayer(dummy.Identity,broken,path=>{opened=true;return dummy;},
                (sender,source,problem)=>failure=problem))
            {
                player.Begin();
                Check(player.Join(2000)&&failure==broken.Error&&!opened,"failed decoder cannot open USB after click");
            }
        }
        var scene=new CoolerScene{Palette=2,Turn=3,Brightness=40};
        Check(CoolerChoices.Save(scene,new SimCooler().Identity)&&scene.Same(CoolerChoices.Load()),"local choices");
        File.WriteAllText(Path.Combine(DeviceFiles.Root,"MythCool.display"),"MCVKA03-1\n9\n8\n999\n-1\n-1\n80\nx");
        Check(CoolerChoices.Load().Same(new CoolerScene()),"invalid choices discarded");
    }
    internal static void Run()
    {
        Link();Pixels();Files();
        Console.WriteLine("PASS Valkyrie MCVKA03 HID + bulk guards, UYVY, EDID and readback, disconnect, timing, rotation, local file and driver checks");
    }
}
