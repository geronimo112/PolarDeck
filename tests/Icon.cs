using System;
using System.IO;
using System.Windows.Media.Imaging;
using NT1Desk;

class BuildIcon
{
    static void Export(BitmapEncoder encoder,BitmapSource bitmap,string path)
    {
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path))encoder.Save(stream);
    }

    [STAThread]static void Main(string[] args)
    {
        Mark.SaveIcon(args[0]);
        if(args.Length>1)Export(new PngBitmapEncoder(),Mark.Bitmap(256),args[1]);
    }
}
