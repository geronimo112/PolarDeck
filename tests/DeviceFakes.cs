using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    internal static partial class DeviceFiles
    {
        internal static void Scratch(string folder){Root=folder;}
    }
    internal abstract class SimWire : IDeviceWire
    {
        internal byte[] reply;
        internal int writes,failOn;
        internal bool offline,corrupt,permanent;
        internal Action OnWrite;
        internal bool direct;
        internal int pid=0x11a6;
        public string Path{get{return direct?@"\\?\hid#vid_373b&pid_"+pid.ToString("x4")+"&mi_02&col03#test":"simulated-device";}}
        public void Pause(int ms){}
        public void Dispose(){}
        public void Send(byte[] frame)
        {
            if(offline)throw new IOException("模拟拔线");
            reply=Respond(frame);
            if(corrupt&&reply!=null){reply[reply.Length==65?7:16]^=1;corrupt=false;}
        }
        public byte[] Wait(Predicate<byte[]> predicate,int timeout)
        {
            var frame=reply;reply=null;
            return frame!=null&&predicate(frame)?frame:null;
        }
        protected void Wrote()
        {
            writes++;
            if(OnWrite!=null)OnWrite();
            if(writes==failOn)
            {
                offline=permanent;
                throw new IOException("模拟设备已经处理设置，但确认中断");
            }
        }
        protected abstract byte[] Respond(byte[] frame);
    }
    internal sealed class SimMade:SimWire,IProfiledWire
    {
        public DeviceModel Profile{get;set;}
        internal byte keyCount=68,protocol=1;
        internal int resetRequests;
        internal bool allowReset;
        internal readonly byte[][] map=new byte[68][],rt=new byte[68][],ap=new byte[68][],dead=new byte[68][],led=new byte[11][];
        internal byte mode=7,nkro=1,profile,bar,report,calState,automatic=1,split;
        internal readonly byte[] switches=Enumerable.Repeat((byte)17,68).ToArray();
        internal readonly string[] names=Enumerable.Range(1,4).Select(i=>"Onboard Profile "+i).ToArray();
        internal readonly byte[][] colors=new byte[68][],bars=new byte[12][];
        internal readonly byte[][] pairs={new byte[32],new byte[40],new byte[16]};
        internal readonly byte[][][] layers=new byte[4][][];
        internal readonly Dictionary<int,byte[]> programs=new Dictionary<int,byte[]>();
        List<byte> macro;
        int macroId;
        int cursor;
        internal SimMade()
        {
            Profile=DeviceModel.GL;
            layers[0]=map;
            for(int layer=1;layer<4;layer++)layers[layer]=Enumerable.Range(0,68).Select(n=>new byte[]{1,1,1,0}).ToArray();
            for(int i=0;i<8;i++){pairs[0][4*i]=pairs[0][4*i+1]=255;pairs[1][5*i]=255;pairs[2][2*i]=pairs[2][2*i+1]=255;}
            for(int i=0;i<68;i++)
            {
                map[i]=new byte[]{1,1,Made68.Defaults[i],0};
                colors[i]=new byte[]{255,255,255,(byte)(i==33?8:0)};
                bool move=i==17||i==31||i==32||i==33;
                ap[i]=move?new byte[]{100,0,90,0}:new byte[]{150,0,140,0};
                rt[i]=move?new byte[]{10,10,1,0,0}:new byte[]{50,50,0,0,0};
                dead[i]=new byte[]{0,(byte)(move?1:4)};
            }
            map[0]=new byte[]{1,6,0,0};map[63]=new byte[]{1,4,241,0};rt[14][2]=8;
            for(int i=0;i<12;i++)bars[i]=new byte[]{0,(byte)(i==11?255:0),200,6};
            for(int i=0;i<11;i++)led[i]=new byte[]{(byte)(i+64*i),(byte)(i==7?205:1),4,4,0,20,0,0,0,0,15,0};
        }
        static byte[] Slice(byte[] raw,int at,int length){return raw.Skip(at).Take(length).ToArray();}
        protected override byte[] Respond(byte[] p)
        {
            if(p.Length!=65||p[0]!=0||p[3]>56)throw new Exception("bad keyboard frame");
            int k=p[1]*256+p[2];
            byte[] v=Slice(p,9,p[3]);
            if(k!=0x192&&Made68.Crc(v)!=BitConverter.ToUInt16(p,7))throw new Exception("CRC");
            byte[] result;
            switch(k)
            {
                case 0x182:
                    if(!allowReset||v.Length!=0||p[7]!=255||p[8]!=255||profile>3)throw new Exception("unexpected factory reset");
                    resetRequests++;Wrote();return null;
                case 0x192:result=new byte[]{protocol,1};break;
                case 0x187:result=new byte[28];result[0]=186;result[2]=101;break;
                case 0x193:result=new byte[]{profile};break;
                case 0x194:profile=v.Single();Wrote();result=new byte[4];break;
                case 0x197:result=new byte[20];Encoding.UTF8.GetBytes(names[v.Single()]).CopyTo(result,0);break;
                case 0x198:
                    if(v.Length<2||v.Length>21||v[0]>3)throw new Exception("invalid name");
                    names[v[0]]=Encoding.UTF8.GetString(v,1,v.Length-1);Wrote();result=new byte[4];break;
                case 0x280:result=new byte[]{4,keyCount};break;
                case 0x281:result=new byte[]{0};break;
                case 0x283:
                    result=v.Concat(layers[v[0]].Skip(v[1]).Take(v[2]-v[1]+1).SelectMany(r=>r)).ToArray();break;
                case 0x284:
                    if(v.Length!=8||v[1]!=v[2])throw new Exception("invalid map");
                    layers[v[0]][v[1]]=Slice(v,4,4);Wrote();result=new byte[4].Concat(v.Take(4)).ToArray();break;
                case 0x380:result=new byte[]{1,68};break;
                case 0x480:
                    result=new byte[12];result[0]=v[0];result[1]=result[2]=8;
                    if(v[0]<3)
                    {
                        if(v[0]==1)result[1]=result[2]=16;
                        for(int j=0;j<result[1];j++)
                            if(programs.ContainsKey(v[0]*100+j)){result[2]--;result[4+j/8]|=(byte)(1<<(j%8));}
                        break;
                    }
                    for(int j=0;j<8;j++)
                        if(pairs[v[0]-3][j*(pairs[v[0]-3].Length/8)]!=255){result[2]--;result[4]|=(byte)(1<<j);}
                    break;
                case 0x481:case 0x483:
                    if(v[1]==0)cursor=0;
                    var positions=k==0x481?Enumerable.Range(0,8).ToArray():programs.Keys.Where(n=>n>=100&&n<116).OrderBy(n=>n).ToArray();
                    int id=positions[cursor++];
                    result=new byte[k==0x481?52:56];result[0]=(byte)(positions.Length-cursor);result[1]=1;result[2]=(byte)(id%100);
                    if(programs.ContainsKey(id))programs[id].CopyTo(result,3);
                    break;
                case 0x482:case 0x484:
                    int position=v[0]+(k==0x482?0:100);
                    if((v[1]!=1)!=programs.ContainsKey(position))throw new IOException("wrong change type");
                    if(v[1]==0)programs.Remove(position);else programs[position]=v.Skip(2).ToArray();
                    Wrote();result=new byte[k==0x482?1:4];break;
                case 0x485:
                    result=new byte[56];result[1]=v[0];result[0]=(byte)(v[0]==0?0:1);
                    programs[200+v[1]].Skip(54*v[0]).Take(54).ToArray().CopyTo(result,2);break;
                case 0x486:
                    if(v[0]!=3){macroId=200+v[1];macro=new List<byte>();}
                    else if(macro.Count!=54*v[1])throw new IOException("macro segment mismatch");
                    if(v[0]==0)programs.Remove(macroId);
                    else
                    {
                        macro.AddRange(v.Skip(2));
                        if(macro.Count>=31+6*macro[0])programs[macroId]=macro.ToArray();
                    }
                    Wrote();result=new byte[]{0,(byte)(v[0]==3?v[1]:0)};break;
                case 0x48a:case 0x48c:case 0x48e:result=pairs[(k-0x48a)/2];break;
                case 0x489:case 0x48b:case 0x48d:
                    var bank=pairs[(k-0x489)/2];int width=bank.Length/8,at=width*v[0];
                    if(v.Length!=2+width||v[0]>7||v[1]>2||(bank[at]==255)!=(v[1]==1))throw new IOException("invalid pair");
                    if(v[1]==0){Array.Clear(bank,at,width);bank[at]=255;if(width!=5)bank[at+1]=255;}
                    else Array.Copy(v,2,bank,at,width);
                    Wrote();result=new byte[1];break;
                case 0x381:result=new byte[]{0};break;
                case 0x383:result=v.Concat(colors.Skip(v[1]).Take(v[2]-v[1]+1).SelectMany(r=>r)).ToArray();break;
                case 0x384:
                    if(v.Length!=8||v[1]!=v[2]||v[0]!=0||v[3]!=0)throw new Exception("invalid color");
                    colors[v[1]]=Slice(v,4,4);Wrote();result=new byte[4].Concat(v.Take(4)).ToArray();break;
                case 0x780:result=new byte[]{(byte)(bar==0?0:1)};break;
                case 0x781:bar=(byte)(v[0]==0?0:11);Wrote();result=new byte[4];break;
                case 0x782:result=new byte[]{12,bar,1,0}.Concat(bars.SelectMany(r=>r)).ToArray();break;
                case 0x783:
                    if(v.Length!=5||v[0]==0||v[0]>11)throw new Exception("invalid lightbar");
                    bar=v[0];bars[bar]=Slice(v,1,4);Wrote();result=new byte[4];break;
                case 0x784:result=Enumerable.Range(0,12).Select(i=>(byte)i).ToArray();break;
                case 0xa81:
                    var range=new List<byte>{(byte)(v[1]-v[0]+1)};
                    for(int j=v[0];j<=v[1];j++){range.Add((byte)j);range.AddRange(ap[j]);}
                    result=range.ToArray();break;
                case 0xa83:case 0xa9a:case 0xa97:
                    if(v[0]!=0)throw new Exception("unexpected key selection");
                    if(v[1]==0)cursor=0;
                    int count=Math.Min(68-cursor,k==0xa97?4:k==0xa83?9:18);
                    var table=new List<byte>{(byte)(68-cursor-count),(byte)count};
                    for(int j=0;j<count;j++,cursor++)
                    {
                        table.Add((byte)cursor);
                        table.AddRange(k==0xa97?new byte[]{switches[cursor],74,1,10,1,240,1,10,1,7}:k==0xa83?rt[cursor]:dead[cursor]);
                    }
                    result=table.ToArray();break;
                case 0xa94:result=new byte[]{report};break;
                case 0xa96:result=new byte[]{calState};break;
                case 0xaa1:result=new byte[]{automatic};break;
                case 0xaa3:result=new byte[]{17,23,3,21,22,23,2,6,7,8,5,10,11,12,13,14,15,16,17,18,19,20,24,25,26};break;
                case 0xaa2:
                    if(v[0]<1||v[0]>13||v.Length!=2*v[0]+1)throw new IOException("unexpected switch length");
                    for(int n=1;n<v.Length;n+=2)switches[v[n]]=v[n+1];
                    Wrote();result=new byte[4];break;
                case 0xaa6:result=new byte[]{split};break;
                case 0xa93:report=v.Single();Wrote();result=new byte[1];break;
                case 0xa95:calState=v.Single();Wrote();result=new byte[1];break;
                case 0xaa0:automatic=v.Single();Wrote();result=new byte[1];break;
                case 0xaa5:split=v.Single();Wrote();result=new byte[4];break;
                case 0xa9e:result=new byte[]{nkro};break;
                case 0x680:result=new byte[]{11,68};break;
                case 0x681:result=new byte[]{mode};break;
                case 0x686:result=led[v[0]];break;
                case 0xa80:
                    if(v[0]*5+1!=v.Length)throw new Exception("bad AP length");
                    for(int n=1;n<v.Length;n+=5)ap[v[n]]=Slice(v,n+1,4);
                    Wrote();result=new byte[1];break;
                case 0xa82:
                    if(v[0]*2+5!=v.Length)throw new Exception("bad RT length");
                    for(int n=5;n<v.Length;n+=2)rt[v[n]]=new byte[]{v[1],v[2],v[n+1],v[3],v[4]};
                    Wrote();result=new byte[1];break;
                case 0xa99:
                    if(v[0]*3+1!=v.Length)throw new Exception("bad dead zone length");
                    for(int n=1;n<v.Length;n+=3)dead[v[n]]=Slice(v,n+1,2);
                    Wrote();result=new byte[1];break;
                case 0xa9d:nkro=v[0];Wrote();result=new byte[4];break;
                case 0x682:mode=v[0];Wrote();result=new byte[4];break;
                case 0x687:
                    int idx=v[0]&31;
                    int level=((v[1]+v[2]*256)>>6)&63;
                    if(level>0)
                    {
                        level--;
                        v[1]=(byte)((v[1]&63)|(level<<6));v[2]=(byte)((v[2]&240)|(level>>2));
                    }
                    led[idx]=v;Wrote();result=new byte[4];break;
                default:throw new Exception("unexpected keyboard command "+k);
            }
            var response=Made68.Report(p[1],p[2]&127,result);
            return response;
        }
    }

    internal sealed class SimMouse:SimWire
    {
        internal readonly byte[] storage=Enumerable.Repeat((byte)255,7020).ToArray();
        internal byte receiverLed=2,far;
        internal bool sleeping,wrongModel;
        internal byte mid=2,cid=1;
        internal DeviceModel expected=null;
        internal byte slot;
        static byte[] Hex(string value){return value.Split(' ').Select(s=>Convert.ToByte(s,16)).ToArray();}
        internal SimMouse()
        {
            Hex("20 35 02 53 00 55 00 55 00 55 04 51").CopyTo(storage,0);
            Hex("9F 9F 00 17 4F 4F 00 B7").CopyTo(storage,12);
            Hex("00 00 FF 56 00 00 FF 56").CopyTo(storage,44);
            for(int i=0;i<4;i++){Hex("3F 3F 44 93").CopyTo(storage,20+4*i);Hex("FF 00 FF 57").CopyTo(storage,52+4*i);}
            Hex("02 53 80 D5 03 52 00 55").CopyTo(storage,76);
            Hex("01 01 00 53 01 02 00 52 01 04 00 50 01 08 00 4C 01 10 00 44 02 01 00 52").CopyTo(storage,96);
            Hex("00 55 00 55 06 4F 00 55 00 55 00 55 00 55 06 4F 02 53 0A 4B 00 55 00 55").CopyTo(storage,169);
        }
        protected override byte[] Respond(byte[] p)
        {
            if(p.Length!=17||p[0]!=8||p[2]!=0||p[5]>10||p.Sum(b=>(int)b)%256!=85)throw new Exception("bad mouse report");
            if(direct&&new int[]{3,20,21,22,23,29}.Contains(p[1]))throw new Exception("receiver command on cable");
            int address=p[3]*256+p[4];
            if(expected!=null&&(p[1]==7||p[1]==8))
            {
                if(!expected.BottomButton&&address<120&&address+p[5]>116)throw new Exception("touched missing bottom button");
                if(!expected.DpiLight&&address<84&&address+p[5]>44)throw new Exception("touched missing LED block");
            }
            byte[] value;
            switch(p[1])
            {
                case 3:value=new byte[]{(byte)(sleeping?0:1)};break;
                case 16:value=new byte[]{cid,(byte)(wrongModel?3:mid),82};break;
                case 14:value=new byte[]{slot};break;
                case 15:if(p[5]!=1||p[6]>3)throw new Exception("bad profile selector");slot=p[6];Wrote();return null;
                case 4:value=new byte[]{98,0};break;
                case 18:value=new byte[]{3,0};break;
                case 29:value=new byte[]{3,1};break;
                case 21:case 23:value=new byte[10];value[0]=p[1]==21?receiverLed:far;break;
                case 20:case 22:
                    if(p[5]!=10||p.Skip(7).Take(9).Any(b=>b!=0))throw new Exception("unexpected mode data");
                    if(p[1]==20)receiverLed=p[6];else far=p[6];
                    Wrote();return p;
                case 8:value=storage.Skip(address).Take(p[5]).ToArray();break;
                case 7:
                    if(address==181&&p[5]!=6)throw new Exception("incomplete performance block");
                    if(!new int[]{0,10,12,20,28,44,52,60,76,96,100,104,108,112,116,169,171,173,175,177,179,181,183,185,189}.Contains(address)&&
                        !(address>=256&&address+p[5]<=448||address>=768&&address+p[5]<=5376))throw new Exception("unknown write");
                    Array.Copy(p,6,storage,address,p[5]);Wrote();return p;
                default:throw new Exception("unknown mouse command");
            }
            return Duckbill.Report(p[1],address,value.Length,value);
        }
    }
    internal sealed class SimShark:SimWire
    {
        internal bool ready=true,remote,wrongModel,packed,ignoreGroup,ignorePreset;
        internal int eqWrites;
        internal byte[] bands=new byte[10];
        internal readonly Dictionary<int,byte> state=new Dictionary<int,byte>{
            {0x21,72},{0x2a,0},{0x55,0},{0x18,0},{0x19,4},{0x27,0},{0x2c,15},{0x13,7},{0x1d,1},{0x1e,1}};
        protected override byte[] Respond(byte[] p)
        {
            if(p.Length!=64||p[0]!=2||p[1]!=128||p[5]!=80||p[6]!=65)throw new Exception("invalid headset header");
            int op=p[10];
            if(op==225)
            {
                if(p[7]!=14||p[2]!=7||p[9]!=2)throw new Exception("bad remote mode");
                remote=p[11]==1;return null;
            }
            if(!ready)return null;
            if(!remote||p[7]!=8||p[2]!=8+p[12]||p[9]!=3+p[12])throw new Exception("bad remote state");
            if(op>=128)
            {
                if(op==0x95)
                {
                    if(state[0x13]!=255||p[12]!=10)throw new Exception("unsafe EQ write");
                    eqWrites++;bands=p.Skip(13).Take(10).ToArray();
                }
                else if(op==0x9d){if(!ignoreGroup)state[0x1d]=p[13];}
                else if(op==0x93&&ignorePreset){}
                else if(new[]{0x93,0x98,0x99,0xa7,0xac}.Contains(op))state[op-128]=p[13];
                else throw new Exception("unknown audio command");
                Wrote();return null;
            }
            byte[] value;
            if(op==3)value=new byte[]{5,(byte)(wrongModel?0:0x56)};
            else if(op==2)value=new byte[]{2,5};
            else if(op==0x15)value=bands;
            else value=new byte[]{state[op]};
            var r=new byte[64];r[0]=2;r[1]=(byte)(13+value.Length);
            r[2]=80;r[3]=73;r[4]=8;r[10]=(byte)(3+value.Length);r[12]=(byte)op;
            r[13]=1;r[14]=(byte)value.Length;value.CopyTo(r,15);
            if(packed)
            {
                // An unrelated receiver status and a battery event precede the answer.
                Array.Copy(r,2,r,28,r[1]);
                new byte[]{80,73,14,0,0,0,0,0,2,0,227,1,80,73,8,0,0,0,0,0,4,0,33,2,1,66}.CopyTo(r,2);
                r[1]+=26;
            }
            return r;
        }
    }
}
