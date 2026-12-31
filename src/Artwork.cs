using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace NT1Desk
{
    internal static class Mark
    {
        static void DrawMark(DrawingContext c,int size)
        {
            var face=new Rect(1.5,1.5,97,97);
            const double radius=23;
            var field=new LinearGradientBrush(Color.FromRgb(35,35,35),Color.FromRgb(9,9,9),65);
            c.DrawRoundedRectangle(field,null,face,radius,radius);
            c.PushClip(new RectangleGeometry(face,radius,radius));
            DrawBars(c,size);
            c.Pop();
            if(size>=40)c.DrawRoundedRectangle(null,new Pen(new SolidColorBrush(Color.FromArgb(43,255,255,255)),1),face,radius,radius);
        }
        internal static void DrawBars(DrawingContext c,int size)
        {
            // At tray sizes keep the negative space between bars and omit the halo.
            bool tiny=size<24,small=size<40;
            double width=tiny?8.3:small?7.9:7.6;
            // The opening and longer north-east stroke are part of the silhouette.
            double[] lengths={7,10,14,17,18,18,17,14,10,5};
            for(int n=small?0:18;n>=0;n--)
            {
                var color=n==0?Colors.White:Color.FromArgb((byte)(1+12*Math.Exp(-n/4.0)),255,255,255);
                var pen=new Pen(new SolidColorBrush(color),width+n*1.04);
                pen.StartLineCap=pen.EndLineCap=PenLineCap.Round;
                pen.Freeze();
                for(int i=0;i<lengths.Length;i++)
                {
                    double angle=76+i*29;
                    double length=lengths[i]*(tiny?.86:1);
                    const double mid=22;
                    c.PushTransform(new RotateTransform(angle,50,50));
                    c.PushTransform(new RotateTransform(12,50,mid));
                    c.DrawLine(pen,new Point(50,mid-length/2),new Point(50,mid+length/2));
                    c.Pop();c.Pop();
                }
                c.DrawLine(pen,new Point(53,45),new Point(74,20));
            }
        }
        public static RenderTargetBitmap Bitmap(int size)
        {
            var dv=new DrawingVisual();
            using(var c=dv.RenderOpen())
            {
                c.PushTransform(new ScaleTransform(size/100.0,size/100.0));
                DrawMark(c,size);
                c.Pop();
            }
            var b=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);b.Render(dv);b.Freeze();return b;
        }
        // Embed DIB frames for small shell/installer icons and PNG for high-DPI surfaces.
        static byte[] Frame(int n)
        {
            var pixels=Bitmap(n);
            using(var m=new MemoryStream())
            {
                if(n>64)
                {
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(pixels));png.Save(m);
                }
                else
                {
                    var rgba=new FormatConvertedBitmap(pixels,PixelFormats.Bgra32,null,0);
                    int stride=n*4,maskStride=((n+31)/32)*4;
                    byte[] data=new byte[n*stride],mask=new byte[n*maskStride];
                    rgba.CopyPixels(data,stride,0);
                    using(var dib=new BinaryWriter(m))
                    {
                        dib.Write(40);dib.Write(n);dib.Write(n*2);dib.Write((ushort)1);dib.Write((ushort)32);
                        dib.Write(0);dib.Write(data.Length);dib.Write(0);dib.Write(0);dib.Write(0);dib.Write(0);
                        for(int y=0;y<n;y++)
                        {
                            int index=(n-1-y)*stride;
                            dib.Write(data,index,stride);
                            for(int x=0;x<n;x++)
                                if(data[index+4*x+3]==0)mask[y*maskStride+x/8]|=(byte)(128>>(x%8));
                        }
                        dib.Write(mask);
                    }
                }
                return m.ToArray();
            }
        }
        public static void SaveIcon(string path)
        {
            var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
            using(var writer=new BinaryWriter(File.Create(path)))
            {
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                int offset=6+sizes.Length*16;
                var images=new System.Collections.Generic.List<byte[]>();
                foreach(int n in sizes)
                {
                    byte[] data=Frame(n);images.Add(data);
                    writer.Write((byte)n);writer.Write((byte)n);
                    writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)32);
                    writer.Write(data.Length);writer.Write(offset);offset+=data.Length;
                }
                foreach(var image in images)writer.Write(image);
            }
        }
    }

    internal sealed class Microphone : FrameworkElement
    {
        static readonly BitmapImage source=Load();
        static BitmapImage Load()
        {
            using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("NT1.png"))
            {
                var b=new BitmapImage();
                b.BeginInit();b.StreamSource=stream;b.CacheOption=BitmapCacheOption.OnLoad;b.EndInit();b.Freeze();
                return b;
            }
        }
        protected override void OnRender(DrawingContext c)
        {
            double scale=Math.Min(ActualWidth/250,ActualHeight/260);
            if(scale<.30)return;
            c.DrawImage(source,new Rect((ActualWidth-250*scale)/2,(ActualHeight-260*scale)/2,250*scale,260*scale));
        }
    }
}
