using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    internal enum CoolerMode { Clock, System, Media }
    internal enum CoolerFit { Cover, Contain, Stretch }

    internal sealed class CoolerScene
    {
        internal CoolerMode Mode;
        internal CoolerFit Fit;
        internal int Palette,Turn,Brightness=100,Fps=24;
        internal string File;
        // An editor can replace the file on disk while the old image is live.
        // An explicit selection opens the new content even at the same path.
        internal int Selection;
        internal CoolerScene Copy(){return (CoolerScene)MemberwiseClone();}
        internal bool SameSource(CoolerScene other)
        {
            return other!=null&&Mode==other.Mode&&(Mode!=CoolerMode.Media||File==other.File&&Selection==other.Selection);
        }
        internal bool Same(CoolerScene other)
        {
            return SameSource(other)&&other.Turn==Turn&&other.Brightness==Brightness&&
                (Mode==CoolerMode.Media?Fit==other.Fit&&Fps==other.Fps:other.Palette==Palette);
        }
        internal void Validate()
        {
            if((uint)Mode>2||(uint)Fit>2||(uint)Palette>2||(uint)Turn>3||Brightness<5||Brightness>100||
                (Fps!=12&&Fps!=24&&Fps!=30))throw new ArgumentException("水冷屏显示选项超出范围。");
        }
    }

    // One native-sized BGRA canvas per running show. Rotation is done before
    // encoding so that the USB raster and timing stay 320 x 240 at all times.
    internal sealed class CoolerCanvas : IDisposable
    {
        const int W=CoolerProtocol.Width,H=CoolerProtocol.Height;
        readonly Bitmap target=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        readonly Graphics g;
        static readonly Color[] Accent={Rgb(0x60eaff),Rgb(0xffba78),Rgb(0xecf0ff)};
        static readonly Color[] Horizon={Rgb(0x195ef8),Rgb(0xe33e69),Rgb(0x69728d)};
        static readonly Color[] Ground={Rgb(0x07122c),Rgb(0x260e21),Rgb(0x15171f)};
        static Color Rgb(int value){return Color.FromArgb(255,(value>>16)&255,(value>>8)&255,value&255);}
        static readonly Color White=Color.White,Soft=Rgb(0xc4cee3);
        static readonly CultureInfo Chinese=CultureInfo.GetCultureInfo("zh-CN");
        int width,height;
        bool tall;
        Color accent,horizon,ground;
        internal CoolerCanvas()
        {
            g=Graphics.FromImage(target);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        }
        void Text(string text,float x,float y,float size,Color color,bool bold=false,bool chinese=false,bool right=false)
        {
            using(var type=new Font(chinese?"Microsoft YaHei UI":bold?"Segoe UI Semibold":"Segoe UI",size,
                FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(color))
            using(var format=(StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.Alignment=right?StringAlignment.Far:StringAlignment.Near;
                format.LineAlignment=StringAlignment.Center;format.FormatFlags|=StringFormatFlags.NoWrap;
                g.DrawString(text,type,brush,new PointF(x,y),format);
            }
        }
        void Line(float x,float y,float length,Color color,float stroke)
        {
            if(length<=0)return;
            using(var p=new Pen(color,stroke))
            {
                p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,x,y,x+length,y);
            }
        }
        void ClockFace(DateTime time)
        {
            int day=tall?47:37,center=tall?130:102;
            int baseline=tall?255:208;
            using(var sky=new LinearGradientBrush(new Rectangle(0,0,width,height),Rgb(0x060b19),ground,90f))
                g.FillRectangle(sky,0,0,width,height);
            // Low, overlapping ridges. Keep fine detail below the digits.
            for(int i=0;i<4;i++)
            {
                int level=baseline+i*14;
                using(var ridge=new GraphicsPath())
                {
                    ridge.AddBezier(-4,level-15+i*12,width*.24f,level+62-i*7,width*.58f,level-95+i*8,width+4,level-18+i*7);
                    ridge.AddLine(width+4,height+3,-4,height+3);
                    ridge.CloseFigure();
                    using(var brush=new LinearGradientBrush(new Point(0,level-47),new Point(0,level+72),
                        i==0?accent:i==1?horizon:ground,i==2?horizon:ground))
                        g.FillPath(brush,ridge);
                    using(var edge=new Pen(Color.FromArgb(i==0?180:85,accent),1f))g.DrawPath(edge,ridge);
                }
            }
            Text(time.ToString("MM 月 dd 日   dddd",Chinese),20,day,tall?17:18,accent,true,true);
            Text(time.ToString("HH:mm",CultureInfo.InvariantCulture),16,center,tall?72:91,White,true);
            if(tall)Text(time.ToString("ss",CultureInfo.InvariantCulture),width-20,day,24,White,true,false,true);
            else Text(time.ToString("ss",CultureInfo.InvariantCulture),width-18,center+14,32,accent,true,false,true);
            float baselineTicks=tall?198:161;
            for(int tick=0;tick<60;tick++)
            {
                float x=21+(width-42)*tick/59f;
                using(var pen=new Pen(tick<=time.Second?accent:Color.FromArgb(84,White),2))
                    g.DrawLine(pen,x,baselineTicks-((tick%5==0)?8:4),x,baselineTicks);
            }
        }
        internal static string Value(int n,string unit){return n<0?"—":n.ToString(CultureInfo.InvariantCulture)+unit;}
        void Meter(string label,int value,int x,int y,int length)
        {
            Text(label,x,y,18,Soft,true);
            Text(Value(value,"%"),x+length,y,24,White,true,false,true);
            Line(x+2,y+24,length-4,Color.FromArgb(42,White),6);
            if(value>0)Line(x+2,y+24,(length-4)*Math.Min(100,value)/100f,accent,6);
        }
        void SystemFace(DateTime time,CoolerStats stats)
        {
            using(var bg=new LinearGradientBrush(new Rectangle(0,0,width,height),ground,Rgb(0x050a12),50f))
                g.FillRectangle(bg,0,0,width,height);
            int margin=tall?17:20;
            Text("GPU",margin,26,17,accent,true);
            Text(time.ToString("HH:mm:ss",CultureInfo.InvariantCulture),width-margin,26,18,Soft,true,false,true);
            Text(Value(stats.Degrees,"°C"),margin-3,tall?80:78,tall?56:63,White,true);
            if(tall)Meter("GPU",stats.Gpu,margin,139,width-2*margin);
            else
            {
                int x=238,y=92;
                for(int i=0;i<14;i++)
                {
                    int h=6+i*3;
                    using(var b=new SolidBrush(stats.Gpu>=0&&i*100<stats.Gpu*14?accent:Color.FromArgb(50,White)))
                        g.FillRectangle(b,x+i*5,y-h,3,h);
                }
                Text(Value(stats.Gpu,"%"),width-margin,y+17,16,accent,true,false,true);
            }
            Meter("CPU",stats.Cpu,margin,tall?200:139,width-2*margin);
            Meter("RAM",stats.Ram,margin,tall?263:198,width-2*margin);
        }
        internal static Rectangle Destination(int w,int h,int sourceW,int sourceH,CoolerFit fit)
        {
            if(w<=0||h<=0||sourceW<=0||sourceH<=0)throw new ArgumentException("无效的图片尺寸。");
            if(fit==CoolerFit.Stretch)return new Rectangle(0,0,w,h);
            double a=(double)w/sourceW,b=(double)h/sourceH;
            double factor=fit==CoolerFit.Cover?Math.Max(a,b):Math.Min(a,b);
            int dw=Math.Max(1,(int)Math.Round(sourceW*factor)),dh=Math.Max(1,(int)Math.Round(sourceH*factor));
            return new Rectangle((w-dw)/2,(h-dh)/2,dw,dh);
        }
        void Picture(Image picture,CoolerFit fit,bool moving)
        {
            if(picture==null)throw new ArgumentException("请先选择图片或视频。");
            var dest=Destination(width,height,picture.Width,picture.Height,fit);
            g.InterpolationMode=moving?InterpolationMode.Bilinear:InterpolationMode.HighQualityBicubic;
            using(var attrs=new ImageAttributes())
            {
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(picture,dest,0,0,picture.Width,picture.Height,GraphicsUnit.Pixel,attrs);
            }
        }
        internal void Render(CoolerScene scene,DateTime time,CoolerStats stats,Image media,bool moving,byte[] result)
        {
            scene.Validate();
            if(result==null||result.Length!=W*H*4)throw new ArgumentException("画布大小错误。");
            tall=(scene.Turn&1)!=0;width=tall?H:W;height=tall?W:H;
            accent=Accent[scene.Palette];horizon=Horizon[scene.Palette];ground=Ground[scene.Palette];
            g.ResetTransform();g.Clear(Color.Black);
            switch(scene.Turn)
            {
                case 1:g.TranslateTransform(W,0);g.RotateTransform(90);break;
                case 2:g.TranslateTransform(W,H);g.RotateTransform(180);break;
                case 3:g.TranslateTransform(0,H);g.RotateTransform(270);break;
            }
            if(scene.Mode==CoolerMode.Clock)ClockFace(time);
            else if(scene.Mode==CoolerMode.System)SystemFace(time,stats??new CoolerStats());
            else Picture(media,scene.Fit,moving);
            if(scene.Brightness!=100)
                using(var shade=new SolidBrush(Color.FromArgb((100-scene.Brightness)*255/100,Color.Black)))
                    g.FillRectangle(shade,0,0,width,height);
            g.Flush();
            var data=target.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{Marshal.Copy(data.Scan0,result,0,result.Length);}
            finally{target.UnlockBits(data);}
        }
        public void Dispose(){g.Dispose();target.Dispose();}
    }
}
