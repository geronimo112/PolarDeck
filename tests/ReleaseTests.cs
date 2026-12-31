using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using NT1Desk;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace NT1Desk
{
    internal static partial class Profiles
    {
        internal static void UseTestHome(string folder){Home=folder;}
    }
    // Test both editions against a blank library without enumerating the developer's presets.
    internal sealed class TestStorage : IDisposable
    {
        readonly string temp=Path.GetFullPath(Path.GetTempPath());
        readonly string path;
        public TestStorage()
        {
            path=Path.Combine(temp,"PolarDeck-TestStorage-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            Profiles.UseTestHome(Path.Combine(path,"NT1Desk"));
            DeviceFiles.Scratch(Path.Combine(path,"DeviceDesk"));
        }
        public void Dispose()
        {
            Profiles.UseTestHome(AppPaths.Microphone);DeviceFiles.Scratch(AppPaths.Devices);
            if(Directory.Exists(path)&&Path.GetFullPath(path).StartsWith(temp,StringComparison.OrdinalIgnoreCase)&&
               Path.GetFileName(path).StartsWith("PolarDeck-TestStorage-",StringComparison.Ordinal))Directory.Delete(path,true);
        }
    }
}

internal static class ReleaseTests
{
    static void CheckIndex(Assembly assembly)
    {
        Map doc;
        using(var stream=assembly.GetManifestResourceStream("device-index.json"))
        using(var reader=new StreamReader(stream))doc=(Map)new JavaScriptSerializer().DeserializeObject(reader.ReadToEnd());
        Tests.Check((int)doc["schemaVersion"]==1&&(string)doc["product"]==ReleaseInfo.Product&&
            (string)doc["developer"]==ReleaseInfo.Developer&&(string)doc["release"]==ReleaseInfo.Version,"developer index release metadata");
        var families=(Map)doc["families"];
        var local=(Map)doc["localTest"];
        Tests.Check(!(bool)local["published"]&&!(bool)local["softwareUpdates"]&&!(bool)local["loginStartDefault"]&&
            (bool)local["resumeAfterSuccessfulSend"]==new Preferences().ResumeCooler,"local testing defaults");
        var looks=((object[])((Map)families["MythCool"])["appearances"]).Cast<Map>().ToDictionary(row=>(string)row["key"]);
        Tests.Check(looks.Count==CoolerLook.All.Length,"LCD visual catalog size");
        foreach(var look in CoolerLook.All)
            Tests.Check((int)looks[look.Key]["fans"]==look.Fans&&(string)looks[look.Key]["label"]==look.Label&&
                (string)looks[look.Key]["color"]==(look.White?"white":"black"),"LCD visual catalog "+look.Key);
        Tests.Check(!assembly.GetManifestResourceNames().Any(name=>name.StartsWith("VK-",StringComparison.Ordinal)),
            "model picker uses original vector illustrations only");
        var models=((object[])doc["profiles"]).Cast<Map>().ToDictionary(r=>(string)r["id"]);
        Tests.Check(models.Count==DeviceModel.All.Length&&families.Count==Enum.GetNames(typeof(Peripheral)).Length,
            "developer index matches catalog size");
        foreach(var m in DeviceModel.All)
        {
            Map row=models[m.Id];
            string kind=m.Kind.ToString();
            Tests.Check((string)row["kind"]==kind&&families.ContainsKey(kind)&&(string)row["title"]==m.Title&&
                (string)row["pid"]==m.Pid.ToString("X4")&&(string)row["firmware"]==m.Firmware,"developer index profile "+m.Id);
            Tests.Check((string)row["art"]==m.Art&&assembly.GetManifestResourceNames().Contains(m.Art),"product art "+m.Id);
            if(m.Kind==Peripheral.MythCool)
                Tests.Check((string)row["panel"]==m.Panel.Code&&(int)row["width"]==m.Panel.Width&&
                    (int)row["height"]==m.Panel.Height&&(int)row["vic"]==m.Panel.Vic&&
                    ((string)row["evidence"]=="hardware")==m.Panel.Tested,"LCD panel timing and verification "+m.Id);
            var evidence=(string)row["evidence"];
            Tests.Check(evidence=="simulation"&&!row.ContainsKey("checkedConnection")||
                evidence=="hardware"&&row.ContainsKey("checkedConnection")&&!String.IsNullOrWhiteSpace((string)row["checkedConnection"]),
                "explicit verification evidence "+m.Id);
            if(m.Kind==Peripheral.Atk)
                Tests.Check((int)row["mid"]==m.Mid&&(int)row["buttons"]==(m.BottomButton?6:5)&&(bool)row["dpiLight"]==m.DpiLight,
                    "mouse capabilities "+m.Id);
        }
        string[] expected={"19F7/0054/FF00/0001/29","0416/0110/FF60/0061/65","373B/11D8/FF02/0002/17","1532/0555/FF00/0001/64","345F/9132/FF00/0001/9"};
        foreach(Peripheral kind in Enum.GetValues(typeof(Peripheral)))
        {
            var group=(Map)families[kind.ToString()];
            var usb=(Map)group["usb"];
            var id=kind==Peripheral.Atk?(Map)group["receiver"]:usb;
            var shape=String.Join("/",usb["vid"],id["pid"],usb["page"],usb["usage"],usb["bytes"]);
            Tests.Check(shape==expected[(int)kind],"documented USB identity "+kind);
            foreach(var area in new[]{"source","tests"})
                foreach(var file in ((object[])group[area]).Cast<string>())
                    Tests.Check(File.Exists(file),"documented project file "+file);
        }
        Console.WriteLine("PASS developer index matches all {0} model identities, resources, capabilities and source references",models.Count);
    }
    internal static void CheckRelease()
    {
        var assembly=typeof(Program).Assembly;
        CheckIndex(assembly);
        var info=FileVersionInfo.GetVersionInfo(assembly.Location);
        Tests.Check(info.ProductName=="PolarDeck"&&info.CompanyName=="n0rTh","product and developer");
        Tests.Check(info.ProductVersion==ReleaseInfo.Version&&info.FileVersion==ReleaseInfo.FileVersion&&
            assembly.GetName().Version.ToString()==info.FileVersion,"product, file and assembly versions");
        Tests.Check(info.FileDescription.Contains(ReleaseInfo.Edition),"shell edition");
        Tests.Check(ReleaseInfo.MutexName==@"Local\DeviceDesk.Native.2"&&Program.WindowTitle!=ReleaseInfo.LegacyCaption,"one HID owner");
        var exe=Path.GetDirectoryName(assembly.Location);
        var user=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if PORTABLE
        var expected=Path.Combine(exe,ReleaseInfo.LocalTest?"TestData":"Data");
        Tests.Check(ReleaseInfo.Portable&&ReleaseInfo.Edition==(ReleaseInfo.LocalTest?"本地测试版":"绿色版"),"portable mode");
        if(ReleaseInfo.LocalTest)Tests.Check(ReleaseInfo.DisplayVersion.Contains("本地测试"),"local test channel marked");
#else
        var expected=user;
        Tests.Check(!ReleaseInfo.Portable&&ReleaseInfo.Edition=="安装版","installed mode");
#endif
        Tests.Check(AppPaths.Resolve(false,exe,user)==user&&AppPaths.Resolve(true,exe,user)==Path.Combine(exe,"Data"),"separate data roots");
        Tests.Check(AppPaths.Resolve(true,exe,user,true)==Path.Combine(exe,"TestData")&&
            AppPaths.Resolve(true,exe,user,true)!=AppPaths.Resolve(true,exe,user),"preview stays isolated beside a standard portable copy");
        Tests.Check(AppPaths.DataRoot==expected&&DeviceFiles.Root==Path.Combine(expected,"DeviceDesk")&&
            Profiles.Home==Path.Combine(expected,"NT1Desk"),"no cross-edition settings");
        Tests.Check(BoomModule.Local.StartsWith(DeviceFiles.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"local control component");
        string temp=Path.Combine(Path.GetTempPath(),"PolarDeck storage "+Guid.NewGuid().ToString("N"));
        try
        {
            AppPaths.CheckWritable(temp);
            Tests.Check(Directory.GetFileSystemEntries(temp).Length==0,"writability probe cleans up");
            var file=Path.Combine(temp,"Data");
            File.WriteAllText(file,"preserve");
            bool blocked=false;
            try{AppPaths.CheckWritable(file);}catch(IOException){blocked=true;}
            Tests.Check(blocked&&File.ReadAllText(file)=="preserve","blocked storage never overwritten");
            File.Delete(file);
        }
        finally{if(Directory.Exists(temp))Directory.Delete(temp);}
        Console.WriteLine("PASS PolarDeck release identity, edition, storage isolation and non-destructive access checks");
    }
}
