using System;
using System.IO;
using System.Text;
using System.Threading;

namespace NT1Desk
{
    // MI_00 is a feature-only HID, MI_03 is the video interface. There are no
    // pump, fan, persistent settings, firmware or audio operations in this API.
    internal interface ICoolerWire : IDisposable
    {
        byte[] Feature(byte[] request,bool read);
        void OpenVideo();
        int WriteFrame(byte[] frame);
    }

    internal sealed class CoolerIdentity
    {
        internal readonly string Path;
        readonly string panel;
        internal CoolerIdentity(string path,string identity){Path=path;panel=identity;}
        internal bool Same(CoolerIdentity other)
        {
            return other!=null&&String.Equals(Path,other.Path,StringComparison.OrdinalIgnoreCase)&&panel==other.panel;
        }
    }

    internal sealed class CoolerProtocol
    {
        internal const int Width=320,Height=240;
        const string Prefix="MCVKA030320*0240S";
        readonly ICoolerWire port;
        readonly string path;
        readonly CancellationToken cancel;
        CoolerIdentity active;
        bool running;
        internal CoolerProtocol(ICoolerWire wire,string device,CancellationToken token)
        {port=wire;path=device;cancel=token;}

        // HID report 0 includes the leading Windows report number.
        byte[] Query(params byte[] bytes)
        {
            var report=new byte[9];bytes.CopyTo(report,1);
            var reply=port.Feature(report,true);
            if(reply==null||reply.Length!=9||reply[0]!=0||
                (bytes[0]==0xb5&&(reply[1]!=0xb5||reply[2]!=bytes[1]||reply[3]!=bytes[2])))
                throw new InvalidDataException("屏幕控制接口回包不匹配，请重新检测。");
            return reply;
        }
        byte[] Read(int address){return Query(0xb5,(byte)(address>>8),(byte)address);}
        void Write(params byte[] bytes)
        {
            var report=new byte[9];bytes.CopyTo(report,1);port.Feature(report,false);
        }
        void Register(int address,byte value)
        {
            Write(0xb6,(byte)(address>>8),(byte)address,value);
        }
        void Video(int status,params byte[] body)
        {
            Write(body);
            Thread.Sleep(body[1]==7?100:10);
            for(int n=0;n<20;n++)
            {
                if(Read(status)[4]==0)return;
                Thread.Sleep(10);
            }
            throw new IOException("屏幕未确认视频模式，请先退出其他屏幕软件再试。");
        }
        internal CoolerIdentity Identify()
        {
            var block=new byte[32];
            for(int i=0;i<32;i+=8)
                Buffer.BlockCopy(Query(0xf5,0,0x1f,(byte)(0xe0+i)),1,block,i,8);
            bool valid=block[0]==0x5a&&block[1]==0xa5&&block[2]==26&&
                Encoding.ASCII.GetString(block,3,Prefix.Length)==Prefix;
            for(int i=20;i<29;i++)valid&=block[i]>='0'&&block[i]<='9';
            if(!valid)throw new InvalidDataException("这块屏幕不是已适配的 MCVKA03 320 × 240，已停止通信。");
            return new CoolerIdentity(path,Encoding.ASCII.GetString(block,3,26));
        }
        void Verify(CoolerIdentity expected)
        {
            if(expected==null||!expected.Same(Identify()))throw new IOException("水冷屏已更换，请重新检测。");
        }
        void ReadEdid()
        {
            var block=new byte[128];
            for(int i=0;i<128;i+=4)
            {
                cancel.ThrowIfCancellationRequested();
                Buffer.BlockCopy(Read(0xc000+i),4,block,i,4);
            }
            int sum=0;
            for(int i=0;i<128;i++)
            {
                if(i<8&&block[i]!=(i==0||i==7?0:255))throw new InvalidDataException("屏幕 EDID 标识不匹配。");
                sum+=block[i];
            }
            if((sum&255)!=0)throw new InvalidDataException("屏幕 EDID 校验未通过。");
        }
        internal void KeepAlive()
        {
            if(Read(0x0032)[4]!=1)throw new IOException("水冷屏未就绪或已经断开。");
        }
        internal void Start(CoolerIdentity expected,byte[] first)
        {
            if(active!=null)throw new InvalidOperationException();
            CoolerFrame.Validate(first);
            cancel.ThrowIfCancellationRequested();
            Verify(expected);
            // Claim and check both functions before changing any display state.
            port.OpenVideo();
            Verify(expected);
            cancel.ThrowIfCancellationRequested();
            active=expected;
            Video(0xc558,0xa6,3,3);
            Register(0xdeee,1);
            Video(0xc454,0xa6,7,1,2);
            Video(0xc555,0xa6,5,0);
            // Change only the gate bit, preserving the other GPIO lines.
            byte power=Read(0xf004)[4];
            Register(0xf004,(byte)(power&0x7f));
            Verify(expected);
            foreach(int address in new[]{0xc424,0xc650,0xc30f,0xff00,0xf000,0x0031,0x0030})Read(address);
            KeepAlive();KeepAlive();
            ReadEdid();Verify(expected);KeepAlive();
            cancel.ThrowIfCancellationRequested();
            Video(0xc555,0xa6,5,0);
            Register(0xf507,(byte)(Read(0xf507)[4]|2));
            Video(0xc555,0xa6,4,0);
            KeepAlive();
            Video(0xc558,0xa6,3,3);
            // UYVY input, panel timing VIC 148. Never infer timing from PID.
            Video(0xc555,0xa6,1,1,0x40,0,0xf0,0x22,0);
            Video(0xc557,0xa6,2,0x94,0,1,0x40,0,0xf0);
            Video(0xc555,0xa6,4,1,0);
            Register(0xf24e,0);
            KeepAlive();Read(0xf242);
            cancel.ThrowIfCancellationRequested();
            Transfer(first);
            cancel.ThrowIfCancellationRequested();
            Register(0xf507,(byte)(Read(0xf507)[4]&~2));
            Video(0xc555,0xa6,5,1,0);
            KeepAlive();
            running=true;
        }
        void Transfer(byte[] frame)
        {
            if(port.WriteFrame(frame)!=frame.Length)throw new IOException("水冷屏画面传输不完整，已停止发送。");
        }
        internal void Send(byte[] frame)
        {
            if(!running)throw new InvalidOperationException();
            CoolerFrame.Validate(frame);
            cancel.ThrowIfCancellationRequested();
            Transfer(frame);
        }
        internal void Stop()
        {
            var identity=active;
            running=false;active=null;
            if(identity==null)return;
            // Stop transient scan-out only on the same, still responding panel.
            Verify(identity);
            Video(0xc555,0xa6,5,0);
            Video(0xc555,0xa6,4,0);
        }
    }

    internal static class CoolerFrame
    {
        internal const int Pixels=CoolerProtocol.Width*CoolerProtocol.Height;
        internal const int Length=16+Pixels*2;
        static readonly byte[] Head={255,0,0,0,0,0x14,0,0xf0};
        static readonly byte[] Tail={255,0xc0,0,0,0,0,0,0};
        internal static void Validate(byte[] data)
        {
            if(data==null||data.Length!=Length)throw new InvalidDataException("水冷屏画面大小不符。");
            for(int i=0;i<8;i++)if(data[i]!=Head[i]||data[Length-8+i]!=Tail[i])
                throw new InvalidDataException("水冷屏画面格式不符。");
        }
        // Pre-composited, top-down BGRA -> BT.601 limited range 4:2:2.
        // Average the two chroma samples before rounding. Reuse the USB buffer.
        internal static void Encode(byte[] bgra,byte[] packet)
        {
            if(bgra==null||bgra.Length!=Pixels*4||packet==null||packet.Length!=Length)
                throw new InvalidDataException("水冷屏画面需要 320 × 240 像素。");
            Head.CopyTo(packet,0);Tail.CopyTo(packet,Length-8);
            for(int i=0,j=8;i<bgra.Length;i+=8,j+=4)
            {
                int b=bgra[i],g=bgra[i+1],r=bgra[i+2],b1=bgra[i+4],g1=bgra[i+5],r1=bgra[i+6];
                int rs=r+r1,gs=g+g1,bs=b+b1;
                packet[j]=(byte)(128+((-38*rs-74*gs+112*bs+256)>>9));
                packet[j+1]=(byte)(16+((66*r+129*g+25*b+128)>>8));
                packet[j+2]=(byte)(128+((112*rs-94*gs-18*bs+256)>>9));
                packet[j+3]=(byte)(16+((66*r1+129*g1+25*b1+128)>>8));
            }
        }
    }
}
