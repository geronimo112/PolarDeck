using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace NT1Desk
{
    internal interface ICoolerMedia : IDisposable
    {
        Image Current{get;}
        bool Moving{get;}
        // Milliseconds until the next frame. A still image needs no redraw.
        int Advance(long elapsed);
    }

    internal sealed class CoolerPicture : ICoolerMedia
    {
        internal const string Aurora="@polardeck-aurora";
        readonly Stream input;
        readonly Image image;
        readonly int[] ends;
        int shown=-1;
        public Image Current{get{return image;}}
        public bool Moving{get{return ends!=null;}}
        internal static bool Video(string file)
        {
            string ext=Path.GetExtension(file);
            return ".mp4".Equals(ext,StringComparison.OrdinalIgnoreCase)||".m4v".Equals(ext,StringComparison.OrdinalIgnoreCase);
        }
        internal static ICoolerMedia Open(string file,CoolerPanel panel=null)
        {
            if(file==Aurora)return new CoolerPicture(file);
            if(!CoolerDriver.LocalPath(file))throw new IOException("请选择本机磁盘上的图片、GIF 或 MP4 文件。");
            if(!File.Exists(file))throw new IOException("找不到这个文件，请重新选择素材。");
            if(Video(file))return new CoolerVideo(file,panel??CoolerPanel.Default);
            return new CoolerPicture(file);
        }
        internal CoolerPicture(string file)
        {
            try
            {
                input=file==Aurora?typeof(CoolerPicture).Assembly.GetManifestResourceStream("Aurora.png"):
                    new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                if(input.Length<8||input.Length>64*1024*1024)throw new InvalidDataException("图片或 GIF 需在 64 MB 以内。");
                image=Image.FromStream(input,false,false);
                if(!new[]{ImageFormat.Png,ImageFormat.Jpeg,ImageFormat.Gif,ImageFormat.Bmp}.Any(f=>f.Guid==image.RawFormat.Guid))
                    throw new InvalidDataException("请选择 PNG、JPEG、BMP、GIF 图片或 MP4 视频。");
                if(image.Width>12000||image.Height>12000||(long)image.Width*image.Height>32000000)
                    throw new InvalidDataException("图片太大，请先缩小到 3200 万像素以内。");
                if(image.RawFormat.Guid==ImageFormat.Gif.Guid)
                {
                    int count=image.GetFrameCount(FrameDimension.Time);
                    if(count<=1)return;
                    if(count>2400||(long)image.Width*image.Height*count>200000000)
                        throw new InvalidDataException("GIF 太长或分辨率太高，请缩小画布或转换为 MP4。");
                    byte[] delays=image.PropertyIdList.Contains(0x5100)?image.GetPropertyItem(0x5100).Value:null;
                    ends=Timeline(count,delays);
                }
                else if(image.PropertyIdList.Contains(0x112))
                {
                    var orientation=image.GetPropertyItem(0x112).Value;
                    int[] rotation={0,0,4,2,6,5,1,7,3};
                    if(orientation.Length>0&&orientation[0]<rotation.Length)
                        image.RotateFlip((RotateFlipType)rotation[orientation[0]]);
                }
            }
            catch(Exception e)
            {
                Dispose();
                if(e is InvalidDataException)throw;
                throw new InvalidDataException("无法打开图片。请检查文件内容或换用 PNG、JPEG、GIF。",e);
            }
        }
        internal static int[] Timeline(int count,byte[] delays)
        {
            var result=new int[count];int at=0;
            for(int i=0;i<count;i++)
            {
                int delay=delays!=null&&delays.Length>=(i+1)*4?BitConverter.ToInt32(delays,i*4):10;
                at+=delay<2?100:Math.Min(delay,65535)*10;
                result[i]=at;
            }
            return result;
        }
        public int Advance(long elapsed)
        {
            if(ends==null)return Timeout;
            int offset=(int)(elapsed%ends[ends.Length-1]);
            int frame=Array.BinarySearch(ends,offset);
            frame=frame<0?~frame:frame+1;
            if(shown!=frame){image.SelectActiveFrame(FrameDimension.Time,frame);shown=frame;}
            return ends[frame]-offset;
        }
        internal const int Timeout=-1;
        public void Dispose()
        {
            if(image!=null)image.Dispose();
            if(input!=null)input.Dispose();
        }
    }
}
