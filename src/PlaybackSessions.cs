using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NT1Desk
{
    // These objects live only while the playback page is visible. Instance IDs
    // belong to Windows, may contain an app path and never enter a profile or log.
    internal sealed class SessionLevel
    {
        internal string Endpoint,Instance,Name,DeviceName;
        internal bool OtherOutput,SystemSounds;
        internal uint ProcessId;
        internal float Volume;
        internal bool Muted,Active;
        internal bool SameSession(SessionLevel other)
        {
            return other!=null&&Endpoint==other.Endpoint&&Instance==other.Instance&&ProcessId==other.ProcessId;
        }
    }
    internal static class PlaybackSessions
    {
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Manager
        {
            void GetAudioSessionControl();void GetSimpleAudioVolume();
            void GetSessionEnumerator(out SessionList sessions);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface SessionList
        {
            void GetCount(out int count);
            void GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)] out object session);
        }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface SessionInfo
        {
            void GetState(out int state);void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();
            void GetGroupingParam();void SetGroupingParam();void RegisterAudioSessionNotification();void UnregisterAudioSessionNotification();
            void GetSessionIdentifier();
            void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string instance);
            void GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Volume
        {
            void SetMasterVolume(float value,ref Guid who);
            void GetMasterVolume(out float value);
            void SetMute([MarshalAs(UnmanagedType.Bool)]bool muted,ref Guid who);
            void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
        }
        static string Title(SessionInfo session,uint pid)
        {
            if(session.IsSystemSoundsSession()==0)return "系统声音";
            if(pid==0||pid>int.MaxValue)return null;
            try
            {
                using(var process=Process.GetProcessById((int)pid))return process.ProcessName;
            }
            catch(ArgumentException){return null;}
            catch(InvalidOperationException){return null;}
            catch(System.ComponentModel.Win32Exception){return "应用 "+pid;}
        }
        static SessionLevel Snapshot(string endpoint,object raw)
        {
            var info=(SessionInfo)raw;
            int state;info.GetState(out state);
            if(state!=0&&state!=1)return null;
            var level=new SessionLevel{Endpoint=endpoint,Active=state==1};
            info.GetSessionInstanceIdentifier(out level.Instance);
            info.GetProcessId(out level.ProcessId);
            level.SystemSounds=info.IsSystemSoundsSession()==0;
            level.Name=Title(info,level.ProcessId);
            if(String.IsNullOrWhiteSpace(level.Instance)||String.IsNullOrWhiteSpace(level.Name))return null;
            var gain=(Volume)raw;
            gain.GetMasterVolume(out level.Volume);gain.GetMute(out level.Muted);
            return level.Volume>=0&&level.Volume<=1?level:null;
        }
        static void Visit(string expected,bool other,Func<SessionLevel,object,bool> action)
        {
            string endpoint=expected;
            Audio.IDevice device=other?Audio.OutputById(endpoint):Audio.Find(AudioTarget.SystemPlayback,out endpoint);
            object manager=null;SessionList list=null;
            try
            {
                if(expected!=null&&expected!=endpoint)throw new IOException("默认播放设备已更换，请重新调节。");
                var id=typeof(Manager).GUID;
                device.Activate(ref id,23,IntPtr.Zero,out manager);
                ((Manager)manager).GetSessionEnumerator(out list);
                int count;list.GetCount(out count);
                for(int i=0;i<count;i++)
                {
                    object entry=null;
                    try
                    {
                        SessionLevel level;
                        try{list.GetSession(i,out entry);level=Snapshot(endpoint,entry);}
                        catch(COMException){continue;}
                        catch(InvalidCastException){continue;}
                        if(level!=null&&action(level,entry))return;
                    }
                    finally{if(entry!=null)Marshal.ReleaseComObject(entry);}
                }
            }
            finally
            {
                if(list!=null)Marshal.ReleaseComObject(list);
                if(manager!=null)Marshal.ReleaseComObject(manager);
                Marshal.ReleaseComObject(device);
            }
        }
        internal static SessionLevel[] Read(string endpoint)
        {
            var rows=new List<SessionLevel>();
            Visit(endpoint,false,delegate(SessionLevel row,object entry){rows.Add(row);return false;});
            return rows.OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.ProcessId)
                .ThenBy(r=>r.Instance,StringComparer.Ordinal).ToArray();
        }
        internal static SessionLevel[] ReadAll(SoundList outputs)
        {
            if(outputs==null||outputs.Capture)return null;
            var levels=new List<SessionLevel>();
            int failed=0;
            foreach(var item in outputs.Devices)
            {
                bool other=item.Id!=outputs.Defaults[0];
                try
                {
                    Visit(item.Id,other,delegate(SessionLevel row,object raw){
                        if(other&&row.SystemSounds&&!row.Active)return false;
                        row.DeviceName=item.Name;row.OtherOutput=other;
                        levels.Add(row);
                        return false;
                    });
                }
                catch(COMException){failed++;}
                catch(IOException){failed++;}
            }
            if(failed!=0&&failed==outputs.Devices.Length)return null;
            // Do not reorder the list every time an app temporarily stops playback.
            return levels.OrderByDescending(x=>x.SystemSounds)
                .ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x=>x.Endpoint,StringComparer.Ordinal).ThenBy(x=>x.ProcessId)
                .ThenBy(x=>x.Instance,StringComparer.Ordinal).ToArray();
        }
        internal static void Check(SessionLevel expected,SessionLevel actual,float? scalar,bool? mute)
        {
            if(expected==null||!expected.SameSession(actual)||String.IsNullOrEmpty(expected.Instance))
                throw new IOException("播放会话已更新，请重新调节。");
            if(scalar.HasValue==mute.HasValue||scalar.HasValue&&!(scalar.Value>=0&&scalar.Value<=1))
                throw new InvalidDataException("音量值无效。");
            if(scalar.HasValue&&Math.Abs(actual.Volume-expected.Volume)>.002f||mute.HasValue&&actual.Muted!=expected.Muted)
                throw new IOException("Windows 已改变此应用的声音设置，已重新读取。");
        }
        internal static SessionLevel Change(SessionLevel expected,float? scalar,bool? mute)
        {
            SessionLevel result=null;
            Visit(expected.Endpoint,expected.OtherOutput,delegate(SessionLevel actual,object entry){
                if(!expected.SameSession(actual))return false;
                Check(expected,actual,scalar,mute);
                var context=new Guid("2561AD77-514E-4D4C-9B7B-A15387AE086C");
                var level=(Volume)entry;
                if(scalar.HasValue)level.SetMasterVolume(scalar.Value,ref context);
                else level.SetMute(mute.Value,ref context);
                result=Snapshot(actual.Endpoint,entry);
                if(result!=null){result.DeviceName=expected.DeviceName;result.OtherOutput=expected.OtherOutput;}
                return true;
            });
            if(!expected.SameSession(result))throw new IOException("所选的应用已停止播放或更换输出。");
            if(scalar.HasValue&&Math.Abs(result.Volume-scalar.Value)>.006f||mute.HasValue&&mute.Value!=result.Muted)
                throw new IOException("应用音量已改变，正在刷新。");
            return result;
        }
    }
}
