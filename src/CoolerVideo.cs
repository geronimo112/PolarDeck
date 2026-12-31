using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    // Windows Media Foundation. Open a local byte stream, select only the first
    // video track and retain a single locked RGB frame for the drawing pass.
    internal sealed class CoolerVideo : ICoolerMedia
    {
        const int Video=-4,All=-2;
        const string Failed="无法解码这段视频。请使用本机支持的 H.264 MP4。";
        static Guid Processing=new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
        static Guid Major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static Guid Subtype=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static Guid SizeKey=new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        static Guid StrideKey=new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        static Guid VideoType=new Guid("73646976-0000-0010-8000-00aa00389b71");
        static Guid Rgb32=new Guid("00000016-0000-0010-8000-00aa00389b71");
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Position{[FieldOffset(0)]internal short Type;[FieldOffset(8)]internal long Time;}
        // The reserved slots retain the SDK ordering in IMFAttributes,
        // IMFSourceReader and IMFSample. Only the declared typed calls are used.
        [ComImport,Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Attributes
        {
            void GetItem();void GetItemType();void CompareItem();void Compare();
            [PreserveSig]int Get32(ref Guid name,out int value);
            void Get64(ref Guid name,out long value);
            void GetDouble();void GetGuid(ref Guid name,out Guid value);
            void GetStringLength();void GetString();void GetAllocatedString();void GetBlobSize();void GetBlob();
            void GetAllocatedBlob();void GetUnknown();void SetItem();void DeleteItem();void DeleteAllItems();
            void Set32(ref Guid key,int value);void Set64(ref Guid key,long value);void SetDouble();
            void SetGuid(ref Guid key,ref Guid value);
        }
        [ComImport,Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface MediaType{}
        [ComImport,Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Reader
        {
            void GetStreamSelection();
            void Select(int stream,int enabled);
            void Native(int stream,int index,out MediaType type);
            void Current(int stream,out MediaType type);
            void SetType(int stream,IntPtr reserved,MediaType type);
            void Seek(ref Guid timeFormat,ref Position position);
            void Read(int stream,int options,out int actual,out int flags,out long timestamp,out Sample sample);
        }
        [ComImport,Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Sample
        {
            void Attr01();void Attr02();void Attr03();void Attr04();void Attr05();void Attr06();void Attr07();void Attr08();
            void Attr09();void Attr10();void Attr11();void Attr12();void Attr13();void Attr14();void Attr15();void Attr16();
            void Attr17();void Attr18();void Attr19();void Attr20();void Attr21();void Attr22();void Attr23();void Attr24();
            void Attr25();void Attr26();void Attr27();void Attr28();void Attr29();void Attr30();
            void GetFlags();void SetFlags();void GetTime();void SetTime();
            [PreserveSig]int Duration(out long duration);
            void SetDuration();void Count();void GetAt();
            void Contiguous(out MediaBuffer buffer);
        }
        [ComImport,Guid("045fa593-8799-42b8-bc8d-8968c6453507"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface MediaBuffer
        {
            void Lock(out IntPtr data,out int capacity,out int used);
            void Unlock();
        }
        [ComImport,Guid("33ae5ea6-4316-436f-8ddd-d73d22f829ec"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Buffer2D
        {
            void Lock2D();void Unlock2D();void GetScanline0AndPitch();void IsContiguousFormat();
            void GetContiguousLength();void ContiguousCopyTo();void ContiguousCopyFrom();
            void Lock2DSize(int flags,out IntPtr top,out int pitch,out IntPtr start,out int size);
        }
        [DllImport("mfplat.dll",PreserveSig=false)]static extern void MFStartup(int version,int flags);
        [DllImport("mfplat.dll")]static extern int MFShutdown();
        [DllImport("mfplat.dll",PreserveSig=false)]static extern void MFCreateAttributes(out Attributes attributes,int capacity);
        [DllImport("mfplat.dll",PreserveSig=false)]static extern void MFCreateMediaType(out MediaType type);
        [DllImport("mfplat.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void MFCreateFile(int access,int open,int flags,string path,out IntPtr stream);
        [DllImport("mfreadwrite.dll",PreserveSig=false)]
        static extern void MFCreateSourceReaderFromByteStream(IntPtr stream,Attributes options,out Reader reader);

        bool started,locked;
        Reader reader;
        MediaBuffer buffer;
        Buffer2D surface;
        Bitmap frame;
        int width,height,stride;
        long origin=-1,firstStamp,next;
        internal CoolerVideo(string file,CoolerPanel panel)
        {
            try
            {
                using(var f=File.OpenRead(file))
                {
                    var bytes=new byte[12];
                    if(f.Read(bytes,0,12)!=12||bytes[4]!='f'||bytes[5]!='t'||bytes[6]!='y'||bytes[7]!='p')
                        throw new InvalidDataException("文件内容不是标准 MP4。");
                }
                MFStartup(0x20070,1);started=true;
                IntPtr stream=IntPtr.Zero;Attributes options=null;MediaType native=null,output=null;
                try
                {
                    MFCreateAttributes(out options,1);
                    options.Set32(ref Processing,1);
                    MFCreateFile(1,0,0,file,out stream);
                    MFCreateSourceReaderFromByteStream(stream,options,out reader);
                    reader.Select(All,0);reader.Select(Video,1);
                    reader.Native(Video,0,out native);
                    int w,h;Dimensions((Attributes)native,out w,out h);
                    MFCreateMediaType(out output);
                    var attrs=(Attributes)output;
                    attrs.SetGuid(ref Major,ref VideoType);attrs.SetGuid(ref Subtype,ref Rgb32);
                    // Resize in the video processor. Preserve enough detail for
                    // both portrait and landscape crops, without upscaling.
                    double scale=Math.Min(1,Math.Min(960.0/Math.Max(w,h),Math.Max(panel.Width,panel.Height)/(double)Math.Min(w,h)));
                    if(scale<1)
                    {
                        int dw=Math.Max(2,(int)(w*scale)&~1),dh=Math.Max(2,(int)(h*scale)&~1);
                        attrs.Set64(ref SizeKey,((long)dw<<32)|(uint)dh);
                    }
                    reader.SetType(Video,IntPtr.Zero,output);
                    CheckFormat();
                }
                finally
                {
                    Release(output);Release(native);Release(options);
                    if(stream!=IntPtr.Zero)Marshal.Release(stream);
                }
            }
            catch(Exception e)
            {
                Dispose();
                if(e is InvalidDataException)throw;
                throw new InvalidDataException(Failed,e);
            }
        }
        static void Dimensions(Attributes attrs,out int w,out int h)
        {
            long size;attrs.Get64(ref SizeKey,out size);
            w=(int)(size>>32);h=(int)size;
            if(w<2||h<2||w>4096||h>4096||(long)w*h>8847360)
                throw new InvalidDataException("视频分辨率不支持，请使用 4K 以内的 MP4。");
        }
        void CheckFormat()
        {
            MediaType actual;reader.Current(Video,out actual);
            try
            {
                var attrs=(Attributes)actual;
                Guid format;attrs.GetGuid(ref Subtype,out format);
                if(format!=Rgb32)throw new InvalidDataException(Failed);
                Dimensions(attrs,out width,out height);
                if(attrs.Get32(ref StrideKey,out stride)<0)stride=-width*4;
                if(Math.Abs((long)stride)<width*4||Math.Abs((long)stride)>65536||(stride&3)!=0)
                    throw new InvalidDataException("视频行宽异常。");
            }
            finally{Release(actual);}
        }
        static void Release(object value){if(value!=null)Marshal.ReleaseComObject(value);}
        public Image Current{get{return frame;}}
        public bool Moving{get{return true;}}
        void ReleaseFrame()
        {
            if(frame!=null){frame.Dispose();frame=null;}
            if(buffer==null)return;
            try{if(locked){if(surface!=null)surface.Unlock2D();else buffer.Unlock();}}
            finally{locked=false;surface=null;Release(buffer);buffer=null;}
        }
        void Load(Sample sample)
        {
            sample.Contiguous(out buffer);
            IntPtr data,start;int used,pitch=stride;
            surface=buffer as Buffer2D;
            if(surface!=null)
            {
                // The processor may return a top-down GPU surface even when
                // MF_MT_DEFAULT_STRIDE describes a bottom-up contiguous DIB.
                surface.Lock2DSize(1,out data,out pitch,out start,out used);locked=true;
            }
            else
            {
                int max;buffer.Lock(out start,out max,out used);locked=true;
                if(used>max)throw new InvalidDataException("视频缓冲区无效。");
                data=pitch<0?IntPtr.Add(start,-pitch*(height-1)):start;
            }
            long offset=data.ToInt64()-start.ToInt64(),last=offset+(long)pitch*(height-1);
            if(start==IntPtr.Zero||Math.Abs((long)pitch)<width*4||(pitch&3)!=0||
                Math.Min(offset,last)<0||Math.Max(offset,last)+width*4>used)throw new InvalidDataException("视频帧被截断。");
            frame=new Bitmap(width,height,pitch,PixelFormat.Format32bppRgb,data);
        }
        public int Advance(long elapsed)
        {
            if(frame!=null&&elapsed<next)return (int)Math.Min(1000,next-elapsed);
            ReleaseFrame();
            try
            {
                for(int attempt=0;attempt<32;attempt++)
                {
                    int actual,flags;long timestamp;Sample sample;
                    reader.Read(Video,0,out actual,out flags,out timestamp,out sample);
                    try
                    {
                        if((flags&1)!=0)throw new InvalidDataException(Failed);
                        if((flags&2)!=0)
                        {
                            if(origin<0)throw new InvalidDataException("没有找到可播放的视频帧。");
                            var format=Guid.Empty;var start=new Position{Type=20};
                            reader.Seek(ref format,ref start);origin=-1;continue;
                        }
                        if((flags&32)!=0)CheckFormat();
                        if(sample==null)continue;
                        if(origin<0){origin=elapsed;firstStamp=timestamp;}
                        long duration;
                        if(sample.Duration(out duration)<0||duration<10000||duration>100000000)duration=333333;
                        next=origin+(timestamp-firstStamp+duration)/10000;
                        if(next<elapsed-500||next>elapsed+10000)
                        {origin=elapsed;firstStamp=timestamp;next=elapsed+duration/10000;}
                        if(next<=elapsed&&attempt<12)continue;
                        Load(sample);
                        return (int)Math.Max(1,Math.Min(1000,next-elapsed));
                    }
                    finally{Release(sample);}
                }
                throw new InvalidDataException(Failed);
            }
            catch(COMException e){throw new InvalidDataException(Failed,e);}
        }
        public void Dispose()
        {
            try{ReleaseFrame();}
            finally
            {
                Release(reader);reader=null;
                if(started){MFShutdown();started=false;}
            }
        }
    }
}
