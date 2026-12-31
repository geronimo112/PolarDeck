using System;
using System.Drawing;
using System.IO;
using System.Threading;
using NT1Desk;

internal static class CoolerMediaTests
{
    static void Check(bool pass,string name){Tests.Check(pass,"wallpaper "+name);}
    internal static void MakeGif(string path)
    {
        // Two synthetic 16px solid frames, each visible for 120 ms. The WPF
        // GIF encoder drops frame delays on some Windows versions.
        using(var writer=new BinaryWriter(File.Create(path)))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"));
            writer.Write(new byte[]{16,0,16,0,0x70,0,0,0x21,0xff,11});
            writer.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            writer.Write(new byte[]{3,1,0,0,0});
            foreach(bool red in new[]{true,false})
            {
                writer.Write(new byte[]{0x21,0xf9,4,0,12,0,0,0,0x2c,0,0,0,0,16,0,16,0,0x81});
                writer.Write(red?new byte[]{255,0,0}:new byte[]{0,0,255});
                writer.Write(new byte[9]);
                writer.Write(new byte[]{2,14,0x84,0x8f,0xa9,0xcb,0xed,0x0f,0xa3,0x9c,0xb4,0xda,0x8b,0xb3,0x3e,5,0});
            }
            writer.Write((byte)0x3b);
        }
    }
    static void Animated(string path)
    {
        MakeGif(path);
        using(var gif=CoolerPicture.Open(path))
        {
            int t=gif.Advance(0);
            Check(gif.Moving&&t>0&&((Bitmap)gif.Current).GetPixel(0,0).R>230,"GIF red first frame");
            int t2=gif.Advance(t);
            Check(t2>0&&((Bitmap)gif.Current).GetPixel(0,0).B>230,"GIF blue second frame");
            gif.Advance(t+t2);
            Check(((Bitmap)gif.Current).GetPixel(0,0).R>230,"GIF loop");
        }
        int samples=0,frames=0;
        var scene=new CoolerScene{Mode=CoolerMode.System,Background=path,Shade=0,Fps=30,Zoom=175,PanX=23,PanY=39};
        using(var drawn=new AutoResetEvent(false))
        using(var feed=new CoolerFeed(scene,()=>{Interlocked.Increment(ref samples);return new CoolerStats{Cpu=39,Gpu=66};}))
        {
            feed.Changed+=delegate{Interlocked.Increment(ref frames);drawn.Set();};
            feed.Begin();
            var pixels=new byte[CoolerFrame.Pixels*4];long seq=0;
            bool sawRed=false,sawBlue=false;
            try
            {
                for(int n=0;n<8&&(!sawRed||!sawBlue);n++)
                {
                    Check(drawn.WaitOne(1500),"frame arrives");
                    if(!feed.Copy(pixels,ref seq))continue;
                    sawRed|=pixels[2]>225&&pixels[0]<10;sawBlue|=pixels[0]>225&&pixels[2]<10;
                }
                Check(sawRed&&sawBlue&&frames>samples&&feed.SourceSize==new Size(16,16),"moving image uses independent sensor cadence");
                var next=scene.Copy();next.Shade=75;next.Zoom=230;next.Turn=1;
                Check(feed.Restyle(next)&&feed.Options.Same(next),"restyle without a new decoder");
                bool changed=false;
                for(int n=0;n<5&&!changed;n++)
                {
                    Check(drawn.WaitOne(1500),"restyled frame arrives");
                    changed=feed.Copy(pixels,ref seq)&&Math.Max(pixels[0],pixels[2])<=68;
                }
                Check(changed,"animated frame updates dim and zoom");
            }
            finally{feed.Dispose();Check(feed.Join(1700),"animated decoder exits");}
        }
        var id=new SimCooler().Identity;
        Check(CoolerChoices.Save(scene,id)&&CoolerChoices.Load().Same(scene),"animation and zoom saved");
        var previous=File.ReadAllLines(CoolerChoices.FileName);
        Array.Resize(ref previous,6);
        previous[0]="POLARDECK-LCD-2";previous[4]=previous[4].Substring(0,previous[4].LastIndexOf(",175,23,39",StringComparison.Ordinal));
        File.WriteAllLines(CoolerChoices.FileName,previous);
        CoolerCrop.Reset(scene);
        Check(CoolerChoices.Load().Same(scene),"earlier test revision defaults to centered crop");
        File.Delete(CoolerChoices.FileName);File.Delete(path);
    }
    static void Position()
    {
        var s=new CoolerScene{Background="synthetic",Shade=0,Zoom=200};
        for(int turn=0;turn<4;turn++)
        {
            s.Turn=turn;
            Size source=new Size(800,800);
            var area=CoolerCrop.Area(s,source.Width,source.Height);
            Check(area.Width==(turn%2==0?400:300)&&area.Height==(turn%2==0?300:400)&&
                area.X+area.Width*.5==400&&area.Y+area.Height*.5==400,"centered viewport "+turn);
            var result=s.Copy();
            CoolerCrop.Pan(result,s,source,.25,0);
            Check(result.PanX==new[]{25,50,75,50}[turn]&&result.PanY==new[]{50,75,50,25}[turn],
                "drag right in display coordinates "+turn);
            CoolerCrop.Pan(result,s,source,0,50);
            Check(result.PanX==new[]{50,0,50,100}[turn]&&result.PanY==new[]{0,50,100,50}[turn],
                "drag clamped on all orientations "+turn);
        }
        s.Turn=0;
        using(var picture=new Bitmap(320,240))
        using(var canvas=new CoolerCanvas())
        {
            using(var g=Graphics.FromImage(picture))
            {
                g.Clear(System.Drawing.Color.Red);
                g.FillRectangle(System.Drawing.Brushes.Blue,160,0,160,240);
            }
            var pixels=new byte[CoolerFrame.Pixels*4];
            s.PanX=0;canvas.Render(s,DateTime.Now,null,picture,false,pixels);
            Check(pixels[2]>245&&pixels[0]<5,"crop left");
            s.PanX=100;canvas.Render(s,DateTime.Now,null,picture,false,pixels);
            // Bicubic interpolation mixes the boundary with the preceding
            // red column. The interior should be pure blue immediately.
            Check(pixels[0]>200&&pixels[2]<55&&pixels[32]>245&&pixels[34]<5,"same still image, crop cache invalidated");
            CoolerCrop.Reset(s);
            Check(s.Zoom==100&&s.PanX==50&&s.PanY==50,"reset");
            s.PanX=101;bool rejected=false;
            try{s.Validate();}catch(ArgumentException){rejected=true;}
            Check(rejected,"bounds");
        }
    }
    internal static void Run()
    {
        Position();
        var scene=new CoolerScene{Background=CoolerPicture.Aurora,Zoom=136,PanX=73,PanY=28};
        var id=new SimCooler().Identity;
        Check(CoolerChoices.Save(scene,id)&&CoolerChoices.Read().Scene.Same(scene),"built-in art and crop saved without a file path");
        Check(!CoolerChoices.Save(new CoolerScene{Mode=CoolerMode.Media,File=CoolerPicture.Aurora},id),"reserved art cannot replace local file validation");
        Animated(Path.Combine(DeviceFiles.Root,"synthetic-loop.gif"));
        Console.WriteLine("PASS animated GIF loop, sensor sampling, rotated wallpaper drag, zoom, cache invalidation and recovery");
    }
}
