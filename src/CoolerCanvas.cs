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
        internal CoolerPanel Panel=CoolerPanel.Default;
        internal CoolerMode Mode;
        internal CoolerFit Fit,BackgroundFit;
        internal int Palette,Turn,Brightness=100,Fps=24;
        internal int ClockStyle,SystemStyle,Typeface,Shade=46,CustomColor=0x75e6ff;
        internal int Zoom=100,PanX=50,PanY=50;
        internal bool Seconds=true,TwelveHour;
        internal string File,Background;
        internal string Source{get{return Mode==CoolerMode.Media?File:Background;}}
        internal int Style{get{return Mode==CoolerMode.Clock?ClockStyle:SystemStyle;}
            set{if(Mode==CoolerMode.Clock)ClockStyle=value;else SystemStyle=value;}}
        // An editor can replace the file on disk while the old image is live.
        // An explicit selection opens the new content even at the same path.
        internal int Selection,BackgroundSelection;
        internal CoolerScene Copy(){return (CoolerScene)MemberwiseClone();}
        internal bool SameSource(CoolerScene other)
        {
            return other!=null&&Panel==other.Panel&&Mode==other.Mode&&Source==other.Source&&
                (Mode==CoolerMode.Media?Selection==other.Selection:BackgroundSelection==other.BackgroundSelection);
        }
        internal bool Same(CoolerScene other)
        {
            return SameSource(other)&&other.Turn==Turn&&other.Brightness==Brightness&&
                Fps==other.Fps&&(Mode==CoolerMode.Media?Fit==other.Fit:
                Style==other.Style&&Typeface==other.Typeface&&other.Palette==Palette&&
                (Palette!=CoolerTheme.Custom||CustomColor==other.CustomColor)&&
                (String.IsNullOrEmpty(Background)||BackgroundFit==other.BackgroundFit&&Shade==other.Shade&&
                    (BackgroundFit!=CoolerFit.Cover||Zoom==other.Zoom&&PanX==other.PanX&&PanY==other.PanY))&&
                (Mode!=CoolerMode.Clock||other.Seconds==Seconds&&other.TwelveHour==TwelveHour));
        }
        internal void Validate()
        {
            if(Panel==null||(uint)Mode>2||(uint)Fit>2||(uint)BackgroundFit>2||(uint)Palette>CoolerTheme.Custom||
                (uint)ClockStyle>=CoolerTheme.Clocks.Length||(uint)SystemStyle>=CoolerTheme.Meters.Length||
                (uint)Typeface>=CoolerTheme.Fonts.Length||(uint)Shade>90||(uint)CustomColor>0xffffff||
                (uint)PanX>100||(uint)PanY>100||Zoom<100||Zoom>250||
                (uint)Turn>3||Brightness<5||Brightness>100||
                (Fps!=12&&Fps!=24&&Fps!=30))throw new ArgumentException("水冷屏显示选项超出范围。");
        }
    }

    // Render in native pixels. The logical scale and safe rectangle change with
    // orientation and the physical mask; the USB raster never changes on rotation.
    internal sealed partial class CoolerCanvas : IDisposable
    {
        readonly CoolerPanel panel;
        readonly int W,H;
        readonly Bitmap target;
        readonly Graphics g;
        readonly StringFormat format=(StringFormat)StringFormat.GenericTypographic.Clone();
        readonly System.Collections.Generic.Dictionary<string,Font> fonts=new System.Collections.Generic.Dictionary<string,Font>();
        static Color Rgb(int value){return Color.FromArgb(255,(value>>16)&255,(value>>8)&255,value&255);}
        static Color Mix(Color a,Color b,float t)
        {return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
        static readonly Color White=Color.White,Soft=Rgb(0xc4cee3),Dark=Rgb(0x050a12);
        static readonly CultureInfo Chinese=CultureInfo.GetCultureInfo("zh-CN"),Inv=CultureInfo.InvariantCulture;
        int width,height;
        bool tall,wall;
        Color accent,horizon,ground;
        CoolerScene scene;
        internal CoolerCanvas(CoolerPanel screen=null)
        {
            panel=screen??CoolerPanel.Default;
            W=panel.Width;H=panel.Height;
            target=new Bitmap(W,H,PixelFormat.Format32bppArgb);
            g=Graphics.FromImage(target);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            format.LineAlignment=StringAlignment.Center;format.FormatFlags|=StringFormatFlags.NoWrap;
        }
        Font Type(string family,float size,FontStyle weight)
        {
            string key=family+":"+size.ToString("0.##",Inv)+":"+(int)weight;
            Font result;
            if(!fonts.TryGetValue(key,out result))
            {
                // Data-dependent width fitting may request several sizes. Bound
                // native GDI resources even if the editor stays open for days.
                if(fonts.Count>=90)ClearFonts();
                try{result=new Font(family,size,weight,GraphicsUnit.Pixel);}
                catch(ArgumentException){result=new Font(FontFamily.GenericSansSerif,size,FontStyle.Regular,GraphicsUnit.Pixel);}
                fonts[key]=result;
            }
            return result;
        }
        void ClearFonts(){foreach(var font in fonts.Values)font.Dispose();fonts.Clear();}
        // Numeric typography is selectable, labels stay easy to read. Fit the
        // measured glyphs into each allocation, including 100% and 125°C.
        void Label(string value,float x,float y,float size,Color color,float limit=0,int align=0,bool number=false,bool chinese=false)
        {
            if(String.IsNullOrEmpty(value))return;
            var family=chinese?"Microsoft YaHei UI":number?CoolerTheme.Families[scene.Typeface]:"Segoe UI Semibold";
            var weight=number&&scene.Typeface==2?FontStyle.Bold:FontStyle.Regular;
            var type=Type(family,size,weight);
            format.Alignment=align<0?StringAlignment.Near:align>0?StringAlignment.Far:StringAlignment.Center;
            if(limit>0)
            {
                var measured=g.MeasureString(value,type,Int32.MaxValue,format).Width;
                if(measured>limit)type=Type(family,Math.Max(6,(float)Math.Floor(size*limit/measured)),weight);
            }
            if(wall)
                using(var shadow=new SolidBrush(Color.FromArgb(175,Color.Black)))g.DrawString(value,type,shadow,new PointF(x+1,y+1.5f),format);
            using(var brush=new SolidBrush(color))g.DrawString(value,type,brush,new PointF(x,y),format);
        }
        void Number(string value,float x,float y,float size,Color color,float limit,int align=0)
        {Label(value,x,y,size,color,limit,align,true);}
        void Stroke(float x,float y,float endX,float endY,Color color,float weight)
        {
            using(var p=new Pen(color,weight))
            {
                p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,x,y,endX,endY);
            }
        }
        void Line(float x,float y,float length,Color color,float thickness)
        {if(length>0)Stroke(x,y,x+length,y,color,thickness);}
        void Fill(float x,float y,float w,float h,Color c,float r=0)
        {
            if(w<=0||h<=0)return;
            using(var brush=new SolidBrush(c))
            {
                if(r<=0){g.FillRectangle(brush,x,y,w,h);return;}
                using(var path=new GraphicsPath())
                {
                    float d=Math.Min(r*2,Math.Min(w,h));
                    path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
                    path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
                    path.CloseFigure();g.FillPath(brush,path);
                }
            }
        }
        void Circle(float x,float y,float radius,Color color)
        {using(var b=new SolidBrush(color))g.FillEllipse(b,x-radius,y-radius,radius*2,radius*2);}
        void Arc(float x,float y,float radius,float start,float amount,Color color,float thickness)
        {
            if(amount<=0)return;
            using(var p=new Pen(color,thickness))
            {
                p.StartCap=p.EndCap=LineCap.Round;
                g.DrawArc(p,x-radius,y-radius,radius*2,radius*2,start,Math.Min(360,amount));
            }
        }
        void Radial(float x,float y,float r1,float r2,double fraction,Color color,float thickness)
        {
            float dx=(float)Math.Sin(fraction*Math.PI*2),dy=-(float)Math.Cos(fraction*Math.PI*2);
            Stroke(x+dx*r1,y+dy*r1,x+dx*r2,y+dy*r2,color,thickness);
        }
        internal static string Value(int n,string unit){return n<0?"—":n.ToString(Inv)+unit;}
        internal static Rectangle Destination(int w,int h,int sourceW,int sourceH,CoolerFit fit)
        {
            if(w<=0||h<=0||sourceW<=0||sourceH<=0)throw new ArgumentException("无效的图片尺寸。");
            if(fit==CoolerFit.Stretch)return new Rectangle(0,0,w,h);
            double a=(double)w/sourceW,b=(double)h/sourceH;
            double factor=fit==CoolerFit.Cover?Math.Max(a,b):Math.Min(a,b);
            int dw=Math.Max(1,(int)Math.Round(sourceW*factor)),dh=Math.Max(1,(int)Math.Round(sourceH*factor));
            return new Rectangle((w-dw)/2,(h-dh)/2,dw,dh);
        }
        static void DrawPicture(Graphics graphics,Image picture,int w,int h,CoolerFit fit,bool moving,RectangleF crop=default(RectangleF))
        {
            if(picture==null)throw new ArgumentException("请先选择图片或视频。");
            var dest=Destination(w,h,picture.Width,picture.Height,fit);
            graphics.InterpolationMode=moving?InterpolationMode.Bilinear:InterpolationMode.HighQualityBicubic;
            using(var attrs=new ImageAttributes())
            {
                attrs.SetWrapMode(WrapMode.TileFlipXY);
                if(!crop.IsEmpty)
                    graphics.DrawImage(picture,new Rectangle(0,0,w,h),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attrs);
                else graphics.DrawImage(picture,dest,0,0,picture.Width,picture.Height,GraphicsUnit.Pixel,attrs);
            }
        }
        Image cachedSource;
        Bitmap background;
        CoolerFit cachedFit;
        RectangleF cachedCrop;
        void Backdrop(Image media,int w,int h,bool moving)
        {
            if(wall)
            {
                var crop=scene.BackgroundFit==CoolerFit.Cover?CoolerCrop.Area(scene,media.Width,media.Height):RectangleF.Empty;
                if(moving)DrawPicture(g,media,w,h,scene.BackgroundFit,true,crop);
                else
                {
                    if(background==null||cachedSource!=media||cachedFit!=scene.BackgroundFit||cachedCrop!=crop||background.Width!=w||background.Height!=h)
                    {
                        if(background!=null)background.Dispose();
                        background=new Bitmap(w,h,PixelFormat.Format32bppArgb);
                        using(var graphics=Graphics.FromImage(background))
                        {graphics.Clear(Color.Black);DrawPicture(graphics,media,w,h,scene.BackgroundFit,false,crop);}
                        cachedSource=media;cachedFit=scene.BackgroundFit;cachedCrop=crop;
                    }
                    g.DrawImageUnscaled(background,0,0);
                }
                if(scene.Shade>0)Fill(0,0,w,h,Color.FromArgb(scene.Shade*255/100,Color.Black));
                return;
            }
            using(var bg=new LinearGradientBrush(new Rectangle(0,0,w,h),ground,Dark,55f))g.FillRectangle(bg,0,0,w,h);
        }
        void Layout(int w,int h)
        {
            // Use more of the circle for round dials; keep rectangular faces
            // in an inscribed square so the bezel never cuts off a label.
            float safe=panel.Round&&!(scene.Mode==CoolerMode.Clock&&(scene.Style==1||scene.Style==5))?.704f:1;
            float scale=safe*Math.Min(w,h)/(w==h?288f:240f);
            width=(int)Math.Round(safe*w/scale);height=(int)Math.Round(safe*h/scale);
            g.TranslateTransform(w*(1-safe)/2,h*(1-safe)/2);
            g.ScaleTransform(scale,scale);
            tall=height>width;
        }
        internal void Render(CoolerScene options,DateTime time,CoolerStats stats,Image media,bool moving,byte[] result)
        {
            options.Validate();scene=options;
            if(scene.Panel!=panel||result==null||result.Length!=W*H*4)throw new ArgumentException("画布大小错误。");
            int w=(scene.Turn&1)==0?W:H,h=(scene.Turn&1)==0?H:W;
            accent=Rgb(CoolerTheme.ColorOf(scene));
            if(scene.Palette==CoolerTheme.Custom)
            {
                horizon=Mix(accent,Dark,.36f);ground=Mix(accent,Dark,.86f);
                // Keep even a near-black selection legible on dark screens.
                if(accent.GetBrightness()<.32f)accent=Mix(accent,White,.46f);
            }
            else {horizon=Rgb(CoolerTheme.Horizon[scene.Palette]);ground=Rgb(CoolerTheme.Ground[scene.Palette]);}
            g.ResetTransform();g.Clear(Color.Black);
            switch(scene.Turn)
            {
                case 1:g.TranslateTransform(W,0);g.RotateTransform(90);break;
                case 2:g.TranslateTransform(W,H);g.RotateTransform(180);break;
                case 3:g.TranslateTransform(0,H);g.RotateTransform(270);break;
            }
            if(scene.Mode==CoolerMode.Media)DrawPicture(g,media,w,h,scene.Fit,moving);
            else
            {
                wall=media!=null;
                if(!wall&&!String.IsNullOrEmpty(scene.Background))throw new ArgumentException("无法读取底图。");
                Backdrop(media,w,h,moving);
                var state=g.Save();
                Layout(w,h);
                if(scene.Mode==CoolerMode.Clock)ClockFace(time);else SystemFace(time,stats??new CoolerStats());
                g.Restore(state);
            }
            if(scene.Brightness!=100)Fill(0,0,w,h,Color.FromArgb((100-scene.Brightness)*255/100,Color.Black));
            g.Flush();
            var data=target.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{Marshal.Copy(data.Scan0,result,0,result.Length);}
            finally{target.UnlockBits(data);}
        }
        public void Dispose()
        {ClearFonts();format.Dispose();if(background!=null)background.Dispose();g.Dispose();target.Dispose();}
    }
}
