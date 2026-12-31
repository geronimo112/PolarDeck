using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NT1Desk
{
    // Native code lives for a single request. Redirected anonymous pipes are
    // inherited from the caller; no sockets, service or configuration replay.
    internal static class BoomWorker
    {
        internal const string Flag="--capture-0555";
        const int Magic=0x31444d42;
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);

        internal static int Run()
        {
            SetErrorMode(0x8003);
            try
            {
                if(!Console.IsInputRedirected||!Console.IsOutputRedirected)return 2;
                using(var reader=new BinaryReader(Console.OpenStandardInput()))
                using(var writer=new BinaryWriter(Console.OpenStandardOutput()))
                {
                    if(reader.ReadInt32()!=Magic)return 2;
                    int op=reader.ReadByte();
                    if(op>1)return 2;
                    var expected=op==1?BoomSettings.Receive(reader):null;
                    var next=op==1?BoomSettings.Receive(reader):null;
                    if(reader.BaseStream.ReadByte()!=-1)return 2;
                    bool com=CoInitializeEx(IntPtr.Zero,0)>=0;
                    try
                    {
                        if(!com)throw new IOException("无法初始化耳麦接口。");
                        BoomSettings result;
                        using(var api=new BoomNative())
                            result=expected==null?api.Read():BoomTransaction.Apply(api,expected,next,s=>s.Backup());
                        writer.Write(Magic);writer.Write(true);result.Send(writer);
                    }
                    catch(Exception ex)
                    {
                        writer.Write(Magic);writer.Write(false);
                        writer.Write(ex.GetType()==typeof(IOException)||ex is InvalidDataException?
                            ex.Message:"本机耳麦处理组件暂时不可用，请重新读取。");
                    }
                    finally{if(com)CoUninitialize();}
                }
                return 0;
            }
            catch{return 3;}
        }
        internal static BoomSettings Call(BoomSettings before=null,BoomSettings next=null,string executable=null)
        {
            if((before==null)!=(next==null))throw new ArgumentException("耳麦设置不完整。");
            if(before!=null){before.Validate();next.Validate();}
            if(executable==null)executable=Assembly.GetExecutingAssembly().Location;
            if(String.IsNullOrEmpty(executable)||!Path.IsPathRooted(executable))throw new IOException("耳麦助手不可用。");
            var start=new ProcessStartInfo(executable,Flag){UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=Environment.SystemDirectory,StandardOutputEncoding=Encoding.ASCII};
            using(var helper=Process.Start(start))
            {
                var stderr=helper.StandardError.ReadToEndAsync();
                using(var writer=new BinaryWriter(helper.StandardInput.BaseStream))
                {
                    writer.Write(Magic);writer.Write(before==null?(byte)0:(byte)1);
                    if(before!=null){before.Send(writer);next.Send(writer);}
                }
                if(!helper.WaitForExit(12000))
                {
                    try{helper.Kill();}catch(InvalidOperationException){}
                    throw new IOException("耳麦接口超时，请重新读取并核对设置。");
                }
                if(helper.ExitCode!=0)throw new IOException("耳麦处理组件没有正常响应，请重新读取。");
                stderr.Wait(250);
                using(var reader=new BinaryReader(helper.StandardOutput.BaseStream))
                {
                    if(reader.ReadInt32()!=Magic)throw new IOException("耳麦数据格式不匹配。");
                    if(!reader.ReadBoolean())throw new IOException(reader.ReadString());
                    var actual=BoomSettings.Receive(reader);
                    if(next!=null&&!next.Same(actual))throw new IOException("耳麦回读结果与设置不一致。");
                    return actual;
                }
            }
        }
    }
}
