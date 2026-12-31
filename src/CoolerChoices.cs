using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    // A fallback preview is never evidence that the user sent anything.
    internal sealed class CoolerMemory
    {
        internal CoolerScene Scene;
        internal string Binding,Revision;
        internal bool Paused;
        internal bool Matches(CoolerIdentity id)
        {
            return id!=null&&Scene.Panel==id.Panel&&(Binding==null?id.Panel.Tested:Binding==id.Binding);
        }
    }

    internal static class CoolerChoices
    {
        // The original file name is part of the installed/portable data contract.
        internal static string FileName{get{return Path.Combine(DeviceFiles.Root,"MythCool.display");}}
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        static int Number(string s){return Int32.Parse(s,NumberStyles.None,Invariant);}
        static bool Bit(string s)
        {
            if(s!="0"&&s!="1")throw new InvalidDataException();
            return s=="1";
        }
        internal static CoolerMemory Read()
        {
            try
            {
                var info=new FileInfo(FileName);
                if(!info.Exists||info.Length>8192||(info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
                var rows=File.ReadAllLines(FileName,new UTF8Encoding(false,true));
                var state=new CoolerScene();
                var memory=new CoolerMemory{Scene=state};
                string source;
                if(rows.Length==8&&rows[0]=="MCVKA03-1")
                {
                    // Beta 5 only wrote this record after sending to its sole
                    // supported panel. Bind it on the first confirmed replay.
                    state.Mode=(CoolerMode)Number(rows[1]);state.Turn=Number(rows[2]);
                    state.Palette=Number(rows[3]);state.Brightness=Number(rows[4]);
                    state.Fit=(CoolerFit)Number(rows[5]);state.Fps=Number(rows[6]);
                    source=rows[7];
                    if(state.Palette>2||state.Mode!=CoolerMode.Media&&source.Length!=0)return null;
                }
                else if(rows.Length==6&&rows[0]=="POLARDECK-LCD-2"||rows.Length==7&&rows[0]=="POLARDECK-LCD-3")
                {
                    state.Panel=CoolerPanel.Find(rows[1]);
                    byte[] token=Convert.FromBase64String(rows[2]);
                    if(token.Length!=32||Convert.ToBase64String(token)!=rows[2])return null;
                    memory.Binding=rows[2];memory.Paused=Bit(rows[3]);
                    var values=rows[4].Split(',');
                    if(values.Length!=(rows[0]=="POLARDECK-LCD-2"?15:18))return null;
                    state.Mode=(CoolerMode)Number(values[0]);state.Turn=Number(values[1]);
                    state.Palette=Number(values[2]);state.Brightness=Number(values[3]);
                    state.Fit=(CoolerFit)Number(values[4]);state.Fps=Number(values[5]);
                    state.ClockStyle=Number(values[6]);state.SystemStyle=Number(values[7]);
                    state.Typeface=Number(values[8]);state.Shade=Number(values[9]);
                    state.BackgroundFit=(CoolerFit)Number(values[10]);state.CustomColor=Number(values[11]);
                    state.Seconds=Bit(values[12]);state.TwelveHour=Bit(values[13]);
                    if(values.Length==18)
                    {
                        state.Zoom=Number(values[15]);state.PanX=Number(values[16]);state.PanY=Number(values[17]);
                    }
                    source=rows[5];
                    if(Bit(values[14])!=(source.Length!=0))return null;
                    if(rows.Length==7)
                    {
                        memory.Revision=rows[6];
                        if(!ValidRevision(source,memory.Revision))return null;
                    }
                }
                else return null;
                state.Validate();
                if(source.Length!=0)
                {
                    if(!ValidSource(state,source))return null;
                    if(state.Mode==CoolerMode.Media)state.File=source;else state.Background=source;
                }
                else if(state.Mode==CoolerMode.Media)return null;
                return memory;
            }
            catch(Exception){return null;}
        }
        internal static CoolerScene Load()
        {
            var memory=Read();return memory==null?new CoolerScene():memory.Scene;
        }
        static bool ValidSource(CoolerScene state,string source)
        {
            return state.Mode!=CoolerMode.Media&&source==CoolerPicture.Aurora||CoolerDriver.LocalPath(source);
        }
        // A replaced file at the same path has never been previewed by its
        // owner. Keep the size and timestamp seen by the actual decoder.
        internal static string RevisionOf(string source)
        {
            if(String.IsNullOrEmpty(source)||source==CoolerPicture.Aurora)return "";
            if(!CoolerDriver.LocalPath(source))throw new IOException("请从本机固定磁盘选择素材。");
            var info=new FileInfo(source);
            if(!info.Exists)throw new IOException("找不到上次选择的素材，请重新选择文件。");
            return info.Length.ToString(Invariant)+","+info.LastWriteTimeUtc.Ticks.ToString(Invariant);
        }
        static bool ValidRevision(string source,string revision)
        {
            if(String.IsNullOrEmpty(source)||source==CoolerPicture.Aurora)return revision=="";
            long size,stamp;
            var fields=revision.Split(',');
            return fields.Length==2&&Int64.TryParse(fields[0],NumberStyles.None,Invariant,out size)&&size>0&&
                Int64.TryParse(fields[1],NumberStyles.None,Invariant,out stamp)&&stamp>0&&stamp<=DateTime.MaxValue.Ticks;
        }
        internal static bool Save(CoolerScene state,CoolerIdentity id,bool paused=false,string revision=null)
        {
            if(id==null||state==null||id.Panel!=state.Panel)return false;
            string temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                state.Validate();
                string source=state.Source??"";
                if(source.Length>1024||(source.Length==0?state.Mode==CoolerMode.Media:!ValidSource(state,source)))return false;
                revision=revision??RevisionOf(source);
                if(!ValidRevision(source,revision))return false;
                var values=new[]{(int)state.Mode,state.Turn,state.Palette,state.Brightness,(int)state.Fit,state.Fps,
                    state.ClockStyle,state.SystemStyle,state.Typeface,state.Shade,(int)state.BackgroundFit,state.CustomColor,
                    state.Seconds?1:0,state.TwelveHour?1:0,source.Length==0?0:1,state.Zoom,state.PanX,state.PanY};
                Directory.CreateDirectory(DeviceFiles.Root);
                File.WriteAllLines(temp,new[]{"POLARDECK-LCD-3",state.Panel.Code,id.Binding,paused?"1":"0",
                    String.Join(",",values.Select(v=>v.ToString(Invariant))),source,revision},Encoding.UTF8);
                if(File.Exists(FileName))File.Replace(temp,FileName,null);else File.Move(temp,FileName);
                return true;
            }
            catch(Exception){return false;}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch(Exception){}}
        }
    }
}
