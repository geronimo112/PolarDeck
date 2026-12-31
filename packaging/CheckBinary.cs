// Inspect the shipped assembly in a separate process. Do not run Program.Main or open HID/audio.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;

class CheckBinary
{
    const BindingFlags StaticMembers=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static void Require(bool condition,string detail)
    {
        if(!condition)throw new InvalidDataException("Release check failed: "+detail);
    }
    static string StringField(Type type,string name)
    {
        return (string)type.GetField(name,StaticMembers).GetValue(null);
    }
    [STAThread]static int Main(string[] args)
    {
        try
        {
            string program=Path.GetFullPath(args[0]);
            string parent=Path.GetDirectoryName(program);
            bool portable=args[1]=="portable";
            string edition=portable?"绿色版":"安装版";
            var assembly=Assembly.LoadFrom(program);
            var metadata=FileVersionInfo.GetVersionInfo(program);
            var info=assembly.GetType("NT1Desk.ReleaseInfo",true);
            Require(assembly.GetName().Name=="PolarDeck"&&assembly.GetName().ProcessorArchitecture==ProcessorArchitecture.Amd64,"x64 executable");
            Require(metadata.CompanyName=="n0rTh"&&metadata.ProductName=="PolarDeck"&&
                metadata.FileDescription=="PolarDeck · "+edition&&metadata.ProductVersion==args[2],"Windows properties");
            Require((bool)info.GetField("Portable",StaticMembers).GetValue(null)==portable&&
                StringField(info,"Edition")==edition,"compiled edition");
            var resources=assembly.GetManifestResourceNames();
            foreach(var item in new[]{"guide.txt","THIRD-PARTY.txt","Theme.xaml","tables.txt","NT1.png","Duckbill.png","Made68.png","BlackShark.png","ClearBar.png"})
                Require(resources.Contains(item),"resource "+item);
            Require(!resources.Any(s=>s.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)),"no DLL payload");
            using(var reader=new StreamReader(assembly.GetManifestResourceStream("guide.txt")))
            {
                var guide=reader.ReadToEnd();
                Require(guide.Contains(metadata.ProductVersion)&&guide.Contains(StringField(info,"DisplayVersion"))&&
                    guide.Contains(metadata.CompanyName),"embedded release guide");
            }
            var paths=assembly.GetType("NT1Desk.AppPaths",true);
            string root=portable?Path.Combine(parent,"Data"):Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Require(StringField(paths,"DataRoot")==root&&StringField(paths,"Devices")==Path.Combine(root,"DeviceDesk")&&
                StringField(paths,"Microphone")==Path.Combine(root,"NT1Desk"),"real assembly data directories");
            if(portable)
            {
                // The caller passes a disposable, newly extracted, empty portable package.
                Require(!Directory.Exists(root)&&!File.Exists(root),"clean portable zip");
                MethodInfo prepare=paths.GetMethod("Prepare",StaticMembers);
                using(var file=new FileStream(root,FileMode.CreateNew))file.WriteByte(139);
                bool rejected=false;
                try{prepare.Invoke(null,null);}
                catch(TargetInvocationException error){rejected=error.InnerException is IOException&&error.InnerException.Message.Contains("Data");}
                Require(rejected&&File.ReadAllBytes(root).SequenceEqual(new byte[]{139}),"blocked Data not overwritten");
                File.Delete(root);
                prepare.Invoke(null,null);
                prepare.Invoke(null,null);
                foreach(string name in new[]{"DeviceDesk","NT1Desk"})
                {
                    string dir=Path.Combine(root,name);
                    Require(Directory.Exists(dir)&&Directory.GetFileSystemEntries(dir).Length==0,"portable probe "+name);
                    Directory.Delete(dir);
                }
                Directory.Delete(root);
            }
            using(var icon=File.OpenRead(args[3]))
            {
                var decoder=new IconBitmapDecoder(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Require(decoder.Frames.Select(f=>f.PixelWidth).OrderBy(n=>n).SequenceEqual(
                    new[]{16,20,24,32,40,48,64,96,128,256}),"icon sizes");
                Require(decoder.Frames.All(f=>f.PixelWidth==f.PixelHeight),"square icons");
            }
            Console.WriteLine("PASS {0} binary, release resources, actual paths, guide, ten icon sizes",args[1]);
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
