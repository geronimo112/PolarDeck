using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NT1Desk;

class BuildIcon
{
    static void Export(BitmapEncoder encoder,BitmapSource bitmap,string path)
    {
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path))encoder.Save(stream);
    }
    static BitmapSource Welcome()
    {
        var visual=new DrawingVisual();
        using(var c=visual.RenderOpen())
        {
            c.PushTransform(new ScaleTransform(3,3));
            var center=new Point(82,128);
            var glow=new RadialGradientBrush(Color.FromRgb(40,40,42),Color.FromRgb(11,11,12));
            glow.Center=glow.GradientOrigin=new Point(.5,.41);glow.RadiusX=1.15;glow.RadiusY=.64;
            c.DrawRectangle(glow,null,new Rect(0,0,164,314));
            var hairline=new Pen(new SolidColorBrush(Color.FromArgb(26,255,255,255)),.55);
            foreach(double radius in new[]{109.0,123,140,160,184,212})
                c.DrawEllipse(null,hairline,center,radius,radius);
            for(int i=0;i<60;i++)
            {
                c.PushTransform(new RotateTransform(i*6,82,128));
                c.DrawLine(hairline,new Point(82,70),new Point(82,i%5==0?63:67));
                c.Pop();
            }
            c.PushTransform(new TranslateTransform(32,78));Mark.DrawBars(c,300);c.Pop();
            var word=new FormattedText(ReleaseInfo.Product,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),
                19,Brushes.White,3);
            c.DrawText(word,new Point(82-word.Width/2,194));
            c.Pop();
        }
        var bitmap=new RenderTargetBitmap(492,942,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
        return new FormatConvertedBitmap(bitmap,PixelFormats.Bgr24,null,0);
    }
    [STAThread]static void Main(string[] args)
    {
        Mark.SaveIcon(args[0]);
        if(args.Length>1)Export(new BmpBitmapEncoder(),Welcome(),args[1]);
        if(args.Length>2)Export(new PngBitmapEncoder(),Mark.Bitmap(256),args[2]);
    }
}
