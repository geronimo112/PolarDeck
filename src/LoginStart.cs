using System;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NT1Desk
{
    // Registration belongs to this Windows account and executable, never to a
    // portable preferences file. Reading settings must not create a Run entry.
    internal sealed class LoginStart
    {
        const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string Flag="--login";
        static readonly string Name=ReleaseInfo.LocalTest?"PolarDeck.LocalTest":"PolarDeck";
        readonly Func<string> read;
        readonly Action<string> write;
        internal readonly string Command;
        readonly string file;
        internal LoginStart(string exe,Func<string> query,Action<string> change)
        {
            if(String.IsNullOrWhiteSpace(exe)||!Path.IsPathRooted(exe)||exe.IndexOfAny(Path.GetInvalidPathChars())>=0)
                throw new ArgumentException("程序路径无效。");
            file=Path.GetFileName(exe);
            Command="\""+Path.GetFullPath(exe)+"\" "+Flag;read=query;write=change;
        }
        internal static bool IsLogin(string[] args){return args!=null&&args.Length==1&&args[0]==Flag;}
        internal static LoginStart Current()
        {
            return new LoginStart(typeof(Program).Assembly.Location,delegate{
                using(var key=Registry.CurrentUser.OpenSubKey(Key))
                {
                    object value=key==null?null:key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if(value!=null&&!(value is string))throw new IOException("自启项格式异常，未修改。");
                    return (string)value;
                }
            },delegate(string value){
                using(var key=Registry.CurrentUser.CreateSubKey(Key))
                {
                    if(key==null)throw new IOException("无法保存当前用户的自启项。");
                    if(value==null)key.DeleteValue(Name,false);
                    else key.SetValue(Name,value,RegistryValueKind.String);
                }
            });
        }
        bool Owns(string value){return String.Equals(Command,value,StringComparison.OrdinalIgnoreCase);}
        internal bool Enabled(out bool other)
        {
            var current=read();
            other=current!=null&&!Owns(current);
            return Owns(current);
        }
        internal void Set(bool enabled)
        {
            var current=read();
            if(Owns(current)==enabled)return;
            if(enabled)
            {
                if(Command.Length>260)throw new IOException("路径过长，请将程序移到更短的路径。");
                // Allow moving a portable copy, but preserve unrecognized values.
                string suffix="\\"+file+"\" "+Flag;
                if(current!=null&&(!current.StartsWith("\"",StringComparison.Ordinal)||
                    !current.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)||current.IndexOf('"',1)!=current.Length-Flag.Length-2))
                    throw new IOException("同名自启项已被占用，未修改。");
            }
            write(enabled?Command:null);
            if(!String.Equals(read(),enabled?Command:null,StringComparison.OrdinalIgnoreCase))
                throw new IOException("未能确认自启设置，请检查 Windows 启动应用。");
        }
    }

    internal sealed partial class Desk
    {
        LoginStart loginStart;
        internal void ConfigureStartup(){loginStart=LoginStart.Current();}
        FrameworkElement LoginSetting()
        {
            bool other=false,enabled=false,available=loginStart!=null;
            try{if(available)enabled=loginStart.Enabled(out other);}
            catch(Exception){available=false;}
            var tip=U.Paragraph(!available?"无法读取当前用户的自启项。":other?"已设置其他位置的程序。开启后改用本程序。":
                "登录 Windows 时启动。开启托盘常驻后，登录时不弹窗。",12.5,available?"Dim":"Orange");
            ToggleButton toggle=null;
            toggle=U.Switch("开机自启",enabled,delegate(bool value){
                try
                {
                    loginStart.Set(value);
                    enabled=value;
                    tip.Foreground=U.B("Dim");
                    tip.Text=value?"已登记当前程序。可在 Windows「启动应用」中管理。":"登录 Windows 时不自动打开。";
                }
                catch(Exception e)
                {
                    try{enabled=loginStart.Enabled(out other);}catch(Exception){}
                    toggle.IsChecked=enabled;
                    tip.Foreground=U.B("Orange");
                    tip.Text=e is IOException?e.Message:"无法更改自启项，请检查系统权限。";
                }
            });
            toggle.IsEnabled=available;toggle.VerticalAlignment=VerticalAlignment.Center;
            return U.Row(U.Right(U.V(U.Text("开机自启"),U.Above(tip,4)),14),toggle);
        }
        FrameworkElement ResumeSetting()
        {
            var record=CoolerChoices.Read();
            string resumeTip=record!=null&&record.Paused?"已手动停止。再次发送后，启动时会自动恢复。":
                "启动时恢复上次成功发送的画面。停止显示后暂停恢复。";
            const string manualTip="保留上次画面，下次启动时手动发送。";
            var tip=U.Paragraph(prefs.ResumeCooler?resumeTip:manualTip,12.5,"Dim");
            ToggleButton toggle=null;
            toggle=U.Switch("启动时恢复水冷屏",prefs.ResumeCooler,delegate(bool value){
                bool previous=prefs.ResumeCooler;
                prefs.ResumeCooler=value;
                try
                {
                    prefs.Save();
                    if(!value)CancelCoolerRestore();
                    tip.Text=value?resumeTip:manualTip;
                    tip.Foreground=U.B("Dim");
                }
                catch(Exception)
                {
                    prefs.ResumeCooler=previous;toggle.IsChecked=previous;
                    tip.Text="设置未保存，请检查数据目录的写入权限。";tip.Foreground=U.B("Orange");
                }
            });
            toggle.VerticalAlignment=VerticalAlignment.Center;
            return U.Row(U.Right(U.V(U.Text("启动时恢复水冷屏"),U.Above(tip,4)),14),toggle);
        }
    }
}
