using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    internal sealed partial class Made68
    {
        static string SlotText(byte[] bytes,int at)
        {
            int n=0;
            while(n<16&&bytes[at+n]!=0)n++;
            return Encoding.UTF8.GetString(bytes,at,n);
        }
        static void PutWord(byte[] data,int offset,int value)
        {data[offset]=(byte)value;data[offset+1]=(byte)(value>>8);}
        static void PutAction(byte[] data,int offset,int key,int flag)
        {data[offset]=(byte)flag;data[offset+1]=(byte)Tag(key);PutWord(data,offset+2,key);}
        internal static SuperKey DecodeProgram(int family,int slot,byte[] data)
        {
            var item=new SuperKey(family,slot);
            Require(data.Length>=(family==0?49:family==1?44:31),"返回的超级键数据不完整。");
            item.Name=SlotText(data,family==2?1:0);
            if(family==0)
            {
                item.First=Word(data,16);item.Second=Word(data,18);item.Style=data[20];
                item.Min=Word(data,21);item.Max=Word(data,23);
                for(int i=0;i<8;i++)
                {
                    int pos=25+2*i;
                    if(data[pos]==0&&data[pos+1]==0)continue;
                    item.Steps.Add(new Stroke(Usage(data[pos],data[pos+1]),data[41+i]));
                }
            }
            else if(family==1)
            {
                item.Style=data[16]&7;
                int start=20;
                if(item.Style==4||item.Style==5){item.First=Word(data,start);start+=4;}
                if(item.Style==6){item.First=Word(data,32);item.Second=Word(data,34);item.Third=Word(data,36);}
                for(int i=0;i<item.Capacity;i++)
                {
                    int pos=start+4*i;
                    if(data[pos]==0)continue;
                    item.Steps.Add(new Stroke(Usage(data[pos+1],Word(data,pos+2))));
                }
            }
            else
            {
                Require(data[0]<=80&&data.Length>=31+6*data[0],"宏数据不完整。");
                item.Style=data[18];item.Min=Word(data,19);item.Max=Word(data,21);
                item.Repeat=Word(data,23);item.Trigger=data[26];item.Interval=Word(data,28);
                for(int i=0;i<data[0];i++)
                {
                    int p=31+i*6;
                    item.Steps.Add(new Stroke(Usage(data[p+1],Word(data,p+2)),data[p]>>1,Word(data,p+4)));
                }
            }
            return item;
        }
        internal static byte[] EncodeProgram(SuperKey item)
        {
            item.CheckForWrite();
            var steps=item.Steps;
            int style=item.Style;
            byte[] bytes=new byte[item.Family==0?49:item.Family==2?31+6*steps.Count:
                style==4?32:style==5?28:style==6?38:44];
            Encoding.UTF8.GetBytes(item.Name).CopyTo(bytes,item.Family==2?1:0);
            if(item.Family==0)
            {
                PutWord(bytes,16,item.First);PutWord(bytes,18,item.Second);bytes[20]=(byte)item.Style;
                PutWord(bytes,21,item.Min);PutWord(bytes,23,item.Max);
                for(int i=0;i<steps.Count;i++)
                {
                    bytes[25+2*i]=(byte)Tag(steps[i].Key);bytes[26+2*i]=(byte)steps[i].Key;
                    bytes[41+i]=(byte)steps[i].State;
                }
            }
            else if(item.Family==1)
            {
                bytes[16]=(byte)(item.Slot<<3|style);
                int start=20;
                if(style==4||style==5){PutWord(bytes,20,item.First);start+=4;}
                if(style==6){PutWord(bytes,32,item.First);PutWord(bytes,34,item.Second);PutWord(bytes,36,item.Third);}
                for(int i=0;i<steps.Count;i++)PutAction(bytes,start+4*i,steps[i].Key,1);
            }
            else
            {
                bytes[0]=bytes[25]=(byte)steps.Count;
                bytes[18]=(byte)item.Style;PutWord(bytes,19,item.Min);PutWord(bytes,21,item.Max);
                PutWord(bytes,23,item.Repeat);bytes[26]=(byte)item.Trigger;
                PutWord(bytes,28,item.Interval);
                for(int i=0;i<steps.Count;i++)
                {
                    int p=31+6*i;PutAction(bytes,p,steps[i].Key,steps[i].State*2+1);
                    PutWord(bytes,p+4,steps[i].Delay);
                }
            }
            return bytes;
        }
        void ReadPrograms(DeviceSettings s)
        {
            for(int family=0;family<3;family++)
            {
                var meta=SuperMeta(family);
                int used=meta[1]-meta[2];
                Require(used==Enumerable.Range(0,meta[1]).Count(i=>Occupied(meta,i)),"超级键目录不一致。");
                if(used==0)continue;
                if(family==2)
                {
                    for(int slot=0;slot<8;slot++)if(Occupied(meta,slot))
                    {
                        var body=new List<byte>();
                        for(int part=0;part<10;part++)
                        {
                            var row=Get(4,0x85,56,(byte)part,(byte)slot);
                            Require(row[0]<=1&&row[1]==part,"宏分段读取失败，请重新读取。");
                            body.AddRange(row.Skip(2));
                            if(body.Count>=31+body[0]*6)break;
                        }
                        var macro=DecodeProgram(family,slot,body.ToArray());
                        s.Programs.Add(macro.Id,macro.Text());
                    }
                    continue;
                }
                // DKS enumerates all 8 positions, high-level keys only used positions.
                int count=family==0?8:used;
                for(int n=0;n<count;n++)
                {
                    var row=Get(4,family==0?0x81:0x83,family==0?52:56,1,(byte)(n==0?0:128));
                    Require(row[0]==count-1-n&&row[1]==1&&row[2]<meta[1],"超级键列表在读取期间发生变化。");
                    if(!Occupied(meta,row[2]))continue;
                    var item=DecodeProgram(family,row[2],row.Skip(3).ToArray());
                    Require(!s.Programs.ContainsKey(item.Id),"超级键重复。");
                    s.Programs.Add(item.Id,item.Text());
                }
                Require(s.Programs.Keys.Count(k=>k[0]=="DAM"[family])==used,"超级键目录不完整。");
            }
        }
        static IEnumerable<string> ProgramChanges(DeviceSettings a,DeviceSettings b)
        {
            return a.Programs.Keys.Union(b.Programs.Keys).Where(k=>!a.Programs.ContainsKey(k)||
                !b.Programs.ContainsKey(k)||a.Programs[k]!=b.Programs[k]);
        }
        static void ValidatePrograms(DeviceSettings a,DeviceSettings b)
        {
            foreach(var id in ProgramChanges(a,b))
            {
                if(a.Programs.ContainsKey(id))SuperKey.Parse(id,a.Programs[id]).CheckForWrite();
                if(b.Programs.ContainsKey(id))
                {
                    var item=SuperKey.Parse(id,b.Programs[id]);item.CheckForWrite();
                    if(item.Family==0)VerifyDks(b,item);
                }
            }
        }
        void WritePrograms(DeviceSettings a,DeviceSettings b,bool deleting)
        {
            foreach(string id in ProgramChanges(a,b))
            {
                if(b.Programs.ContainsKey(id)==deleting)continue;
                var item=SuperKey.Empty(id);
                bool used=a.Programs.ContainsKey(id);
                Require(Slot()==a.Slot&&Occupied(SuperMeta(item.Family),item.Slot)==used,
                    "超级键槽位已在别处改变。");
                byte action=(byte)(deleting?0:used?2:1),slot=(byte)item.Slot;
                byte[] data=deleting?new byte[item.Family==0?37:item.Family==1?46:30]:EncodeProgram(SuperKey.Parse(id,b.Programs[id]));
                if(item.Family<2)
                {
                    Set(4,item.Family==0?0x82:0x84,new byte[]{slot,action}.Concat(data).ToArray());
                }
                else
                {
                    for(int p=0;p<data.Length;p+=54)
                    {
                        int index=p/54;
                        var header=index==0?new byte[]{action,slot}:new byte[]{3,(byte)index};
                        Wire.Pause(20);
                        var ack=Exchange(4,0x86,true,header.Concat(data.Skip(p).Take(54)).ToArray());
                        Require(ack.Length==2&&ack[0]==0&&ack[1]==index,"键盘未确认宏的第 "+(index+1)+" 段。");
                    }
                    Wire.Pause(28);
                }
            }
        }
    }
}
