using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using NT1Desk;

internal static class CoolerPanelTests
{
    static void Check(bool ok,string label){Tests.Check(ok,"Valkyrie "+label);}
    static void Reject(Action work,string label)
    {
        try{work();}
        catch(InvalidDataException){return;}
        catch(ArgumentException){return;}
        catch(IOException){return;}
        Check(false,label);
    }
    static void Wire(string record,string header,string timing)
    {
        var mock=new SimCooler{Model=record+"000000009"};
        var protocol=new CoolerProtocol(mock,SimCooler.Path,CancellationToken.None);
        var id=protocol.Identify();
        var panel=id.Panel;
        Check(panel.Prefix==record&&DeviceModel.ForPanel(panel).Panel==panel&&!mock.claimed&&mock.Writes==0,record+" identity");
        var frame=new byte[panel.FrameSize];var pixels=new byte[panel.Pixels*4];
        CoolerFrame.Encode(pixels,frame,panel);
        Check(BitConverter.ToString(frame,5,3)==header&&frame.Length==panel.Width*panel.Height*2+16,record+" frame packing");
        frame[6]^=1;Reject(()=>protocol.Start(id,frame),record+" header before claim");frame[6]^=1;
        frame[frame.Length-1]++;Reject(()=>protocol.Start(id,frame),record+" tail before claim");frame[frame.Length-1]--;
        Reject(()=>CoolerFrame.Encode(new byte[100],frame,panel),"undersized BGRA buffer");
        Check(mock.Claims==0&&mock.Writes==0,record+" rejected before claim");
        protocol.Start(id,frame);
        Check(mock.Actions.Contains("A6-02-"+timing)&&mock.Actions.Contains("A6-01-"+timing.Substring(6)+"-22-00"),record+" exact mode");
        Check(mock.Claims==1&&mock.Frames==1&&mock.Last.SequenceEqual(frame),record+" single USB stream");
        protocol.Stop();
        mock.Model=record+"000000008";
        Reject(()=>protocol.Start(id,frame),record+" same SKU replacement");
        Check(mock.Claims==1&&mock.Frames==1,record+" no traffic to replacement");
        mock.Dispose();
    }
    static void Profiles()
    {
        Check(CoolerPanel.All.Length==8&&CoolerPanel.All.Count(p=>p.Tested)==1,"hardware scope");
        Wire("MCVKA030320*0240S","14-00-F0","94-00-01-40-00-F0");
        foreach(var sku in new[]{"01","05","12"})Wire("MCVKA"+sku+"0480*0480S","1E-01-E0","8F-00-01-E0-01-E0");
        foreach(var sku in new[]{"02","08","09"})Wire("MCVKA"+sku+"0240*0320S","0F-01-40","93-00-00-F0-01-40");
        Wire("MCVKA070480*0272S","1E-01-10","9F-00-01-E0-01-10");
        foreach(var bogus in new[]{null,"","MCVKA030240*0320S000000001","MCVKA030320*0240S00000001",
            "MCVKA050480*0272S000000001","MCVKA030320*0240S00000000９","MCVKA110320*0240S000000001",
            "MCVKA060640*0480S000000001","MCVKA030320*0240S0000000001"})
            Check(CoolerPanel.Match(bogus)==null,"unlisted panel or malformed serial");
    }

    static void Faces(CoolerPanel panel)
    {
        var pixels=new byte[panel.Pixels*4];
        var now=new DateTime(2026,11,30,23,59,59);
        using(var canvas=new CoolerCanvas(panel))
        {
            var full=new CoolerStats{Cpu=100,Ram=100,Gpu=100,Degrees=125};
            for(int i=0;i<33;i++)canvas.Remember(new CoolerStats{Cpu=i%4==0?-1:i*2,Gpu=100-i*2});
            foreach(var mode in new[]{CoolerMode.Clock,CoolerMode.System})
            for(int turn=0;turn<4;turn++)
            {
                var distinct=new HashSet<int>();
                for(int style=0;style<6;style++)
                {
                    var s=new CoolerScene{Panel=panel,Mode=mode,Turn=turn,Style=style,Typeface=(style+turn)%6,
                        Palette=turn==3?CoolerTheme.Custom:turn,CustomColor=0,Seconds=turn%2==0,TwelveHour=turn==2};
                    canvas.Render(s,now,turn==1?new CoolerStats():full,null,false,pixels);
                    int bright=0,checksum=0;
                    for(int j=0;j<pixels.Length;j+=4)
                    {
                        if(pixels[j+1]>170)bright++;
                        checksum=unchecked(checksum*31+pixels[j+1]);
                    }
                    Check(bright>80&&distinct.Add(checksum),panel.Code+" distinct, legible "+mode+" "+turn+" "+style);
                }
            }
            var opts=new CoolerScene{Panel=panel,Mode=CoolerMode.Clock,Background="wall",Shade=0,BackgroundFit=CoolerFit.Stretch};
            Reject(()=>canvas.Render(opts,now,null,null,false,pixels),"missing wallpaper");
            using(var solid=new Bitmap(12,8))
            {
                using(var g=Graphics.FromImage(solid))g.Clear(Color.Red);
                canvas.Render(opts,now,null,solid,false,pixels);
                Check(pixels[2]>240&&pixels[0]<5,"wallpaper replaces gradient");
                opts.Shade=70;canvas.Render(opts,now,null,solid,false,pixels);
                Check(pixels[2]>=75&&pixels[2]<=78&&pixels[0]<5,"wallpaper shade");
                opts.Mode=CoolerMode.System;opts.Turn=1;opts.Shade=90;
                canvas.Render(opts,now,full,solid,true,pixels);
                Check(pixels[2]>=24&&pixels[2]<=28&&pixels[0]<5,"moving rotated wallpaper shade");
                opts.Mode=CoolerMode.Media;opts.File="art";
                canvas.Render(opts,now,null,solid,true,pixels);
                Check(pixels[2]>240,"wallpaper shade does not dim standalone media");
            }
        }
    }
    static void Storage()
    {
        Directory.CreateDirectory(DeviceFiles.Root);
        var id=new SimCooler().Identity;
        var other=new CoolerIdentity(SimCooler.Path,"MCVKA030320*0240S000000002");
        var square=new CoolerIdentity(SimCooler.Path,"MCVKA050480*0480S000000002");
        string source=Path.Combine(DeviceFiles.Root,"示例 图.gif");
        CoolerMediaTests.MakeGif(source);
        var s=new CoolerScene{Mode=CoolerMode.System,Turn=2,Palette=8,CustomColor=0xf1135a,ClockStyle=5,SystemStyle=4,
            Typeface=3,Fps=12,Seconds=false,TwelveHour=true,Brightness=78,Background=source,Shade=65,BackgroundFit=CoolerFit.Contain};
        Check(CoolerChoices.Save(s,id),"save full style");
        var memory=CoolerChoices.Read();
        Check(memory!=null&&memory.Matches(id)&&!memory.Matches(other)&&!memory.Matches(square)&&!memory.Paused&&
            s.Same(memory.Scene)&&memory.Scene.ClockStyle==5&&memory.Scene.TwelveHour&&!memory.Scene.Seconds,"style and identity round trip");
        var contents=File.ReadAllText(CoolerChoices.FileName);
        Check(!contents.Contains(SimCooler.Id)&&!contents.Contains(SimCooler.Path),"no raw identity saved");
        Check(!CoolerChoices.Save(s,square)&&contents==File.ReadAllText(CoolerChoices.FileName),"incompatible save leaves previous choice");
        var bad=s.Copy();bad.Shade=91;
        Check(!CoolerChoices.Save(bad,id)&&contents==File.ReadAllText(CoolerChoices.FileName),"invalid save preserves last send");
        foreach(var path in new[]{@"\\server\share\photo.jpg",@"Z:relative.gif",@"C:\file.jpg:stream","local.jpg","a\nb"})
        {bad=s.Copy();bad.Background=path;Check(!CoolerChoices.Save(bad,id),"local source required");}
        var rows=File.ReadAllLines(CoolerChoices.FileName);
        foreach(int i in new[]{0,1,2,3,4,5,6})
        {
            var corrupt=(string[])rows.Clone();corrupt[i]="!";
            File.WriteAllLines(CoolerChoices.FileName,corrupt);
            Check(CoolerChoices.Read()==null,"malformed field "+i);
        }
        File.WriteAllLines(CoolerChoices.FileName,rows.Take(5).ToArray());
        Check(CoolerChoices.Read()==null,"truncated source");
        File.WriteAllLines(CoolerChoices.FileName,new[]{"MCVKA03-1","0","0","0","100","0","24",""});
        memory=CoolerChoices.Read();
        Check(memory!=null&&memory.Matches(id)&&!memory.Matches(square)&&memory.Binding==null&&
            memory.Scene.Same(new CoolerScene()),"original successful clock record");
        Check(CoolerChoices.Save(memory.Scene,id,true)&&CoolerChoices.Read().Paused,"intentional stop is durable");
        File.Delete(CoolerChoices.FileName);
        Check(CoolerChoices.Read()==null&&CoolerChoices.Load().Same(new CoolerScene()),"blank preview never authorizes playback");
        var title=CoolerLook.All.Single(x=>x.Key=="V360W");
        Check(title.Title=="瓦尔基里 V360 LCD 白色款"&&CoolerLook.All.Select(x=>x.Key).Distinct().Count()==CoolerLook.All.Length,"catalog identity");
        CoolerLook.Save(id.Panel,id.Binding,title);
        Check(CoolerLook.Read(id.Panel,id.Binding)==title&&CoolerLook.Read(id.Panel,other.Binding)==null&&
            CoolerLook.Read(square.Panel,id.Binding)==null&&CoolerLook.Read(id.Panel,null)==title,"appearance scoped to physical screen");
        CoolerLook.Save(id.Panel,other.Binding,null);
        Check(CoolerLook.Read(id.Panel,id.Binding)==title,"cannot clear a different screen");
        CoolerLook.Save(id.Panel,id.Binding,null);
        Check(CoolerLook.Read(id.Panel,id.Binding)==null&&CoolerChoices.Read()==null,"clearing appearance has no playback effects");
    }
    internal static void Run()
    {
        Profiles();
        Check(CoolerTheme.Clock(new DateTime(2026,2,1,0,1,12),true,true)=="12:01:12"&&
              CoolerTheme.Clock(new DateTime(2026,2,1,23,1,12),false,false)=="23:01","clock formats");
        foreach(var panel in CoolerPanel.All.GroupBy(p=>new{p.Width,p.Height,p.Round}).Select(x=>x.First()))Faces(panel);
        Storage();
        Console.WriteLine("PASS Valkyrie 8 panel records, independent identity and appearance, UYVY timings, 12 layouts, 4 rotations, wallpapers and saved state");
    }
}
