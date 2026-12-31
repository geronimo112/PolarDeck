using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using NT1Desk;

internal static class UpdateInstallTests
{
    static void Reject(Action action,string reason)
    {
        bool rejected=false;
        try{action();}
        catch(InvalidDataException){rejected=true;}
        catch(System.Security.Cryptography.CryptographicException){rejected=true;}
        Tests.Check(rejected,reason);
    }
    static MemoryStream Archive(params string[] names)
    {
        var content=new MemoryStream();
        using(var zip=new ZipArchive(content,ZipArchiveMode.Create,true))
        {
            foreach(string name in names)
            using(var writer=new StreamWriter(zip.CreateEntry(name).Open()))writer.Write("new "+name);
        }
        content.Position=0;
        return content;
    }
    static void CheckUpdates(string root)
    {
        string home=Path.Combine(root,"应用 程序","PolarDeck");
        string uninstall="\""+Path.Combine(home,"Uninstall.exe")+"\"";
        string version=ReleaseInfo.FileVersion;
        Tests.Check(UpdateInstaller.RegisteredHome(home,home,uninstall,version)&&
            UpdateInstaller.RegisteredHome(home,home.ToUpperInvariant(),uninstall,version),"registered custom location");
        Tests.Check(!UpdateInstaller.RegisteredHome(home,root,uninstall,version)&&
            !UpdateInstaller.RegisteredHome(home,home,uninstall+" /S",version)&&
            !UpdateInstaller.RegisteredHome(home,home,uninstall,"0.0.0.0")&&
            !UpdateInstaller.RegisteredHome(home,home,null,version)&&
            !UpdateInstaller.RegisteredHome(null,null,null,version),"reject inconsistent installed update location");
        string path=Path.Combine(root,"preferences.txt");
        var prefs=new Preferences(path);
        long now=DateTime.UtcNow.Ticks;
        Tests.Check(prefs.UpdateMode==1&&Desk.CheckDue(prefs,now),"new user gets notices only");
        foreach(int mode in new[]{0,1,2})
        {
            prefs.UpdateMode=mode;prefs.LastReleaseCheck=now;prefs.KnownRelease="2.0.0";prefs.Save();
            var saved=new Preferences(path);saved.Load();
            Tests.Check(saved.KnownRelease=="2.0.0"&&saved.UpdateMode==mode&&saved.LastReleaseCheck==now&&!Desk.CheckDue(saved,now)&&
                Desk.CheckDue(saved,now+TimeSpan.TicksPerDay)==(mode!=0),"persisted update mode and daily limit");
        }
        Tests.Check(Desk.CheckDue(prefs,now-1),"future clock does not disable updates");
        var release=SoftwareReleaseTests.Example("99.1.2");
        Tests.Check(release.Installable&&!SoftwareReleaseTests.Example(ReleaseInfo.Version).Installable&&
            !SoftwareReleaseTests.Example("0.0.1").Installable&&!SoftwareRelease.Parse("99.1.2").Installable,
            "no unlisted, equal or older install");
        string hash=new string('b',64),line=hash+"  "+release.PackageName+"\n";
        Func<string,byte[]> bytes=Encoding.ASCII.GetBytes;
        Tests.Check(SignedUpdate.ParseHash(release,bytes(line))==hash,"select exact edition and version");
        foreach(var body in new[]{line+line,line.Replace("99.1.2","1.2.3"),line.Replace("  "," "),line.Replace(hash,hash.Substring(1)),
            line.Replace(release.PackageName,"../"+release.PackageName),line.Replace("PolarDeck","Other")})
            Reject(()=>SignedUpdate.ParseHash(release,bytes(body)),"malformed hash line");
        Reject(()=>SignedUpdate.ExpectedHash(release,bytes(line),new byte[SignedUpdate.SignatureSize]),"invalid signature");
        Reject(()=>SignedUpdate.ExpectedHash(release,bytes(line),new byte[30]),"truncated signature");
        Tests.Check(SignedUpdate.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com/file?a=1")),"GitHub asset CDN");
        foreach(string address in new[]{"http://release-assets.githubusercontent.com/file","https://github.com/file",
            "https://objects.githubusercontent.com.evil.invalid/file","https://objects.githubusercontent.com:8443/file",
            "https://objects.githubusercontent.com/file#frag","https://user@objects.githubusercontent.com/file"})
            Tests.Check(!SignedUpdate.AllowedRedirect(new Uri(address)),"reject asset host or authority");
        byte[] data=Enumerable.Range(0,160000).Select(i=>(byte)i).ToArray();
        int last=0;
        Tests.Check(SignedUpdate.ReadLimited(new MemoryStream(data),data.Length,data.Length,CancellationToken.None,
            n=>{Tests.Check(n>last&&n<=100,"progress increases");last=n;}).SequenceEqual(data)&&last==100,"full download");
        Reject(()=>SignedUpdate.ReadLimited(new MemoryStream(data),-1,100,CancellationToken.None,null),"chunked size bound");
        Reject(()=>SignedUpdate.ReadLimited(new MemoryStream(data),data.Length+1,data.Length+1,CancellationToken.None,null),"truncated body");
        Reject(()=>SignedUpdate.ReadLimited(new MemoryStream(data),data.Length,10,CancellationToken.None,null),"oversized content length");
        bool cancelled=false;
        using(var stop=new CancellationTokenSource())
        {
            try{SignedUpdate.ReadLimited(new MemoryStream(data),data.Length,data.Length,stop.Token,n=>stop.Cancel());}
            catch(OperationCanceledException){cancelled=true;}
        }
        Tests.Check(cancelled,"stop during transfer");
        Tests.Check(UpdateInstaller.StageName(".PolarDeck-Update-"+Guid.NewGuid().ToString("N"))&&
            !UpdateInstaller.StageName(".PolarDeck-Update-x")&&!UpdateInstaller.StageName("Data"),"only private staging names");
        Tests.Check(UpdateInstaller.Run(new[]{UpdateInstaller.Flag,"99.1.2","1","restart"})==2,"no in-place worker or supplied target");
        Tests.Check(UpdateInstaller.Matches(typeof(Program).Assembly.Location,ReleaseInfo.Version,"PolarDeck · "+ReleaseInfo.Edition)&&
            !UpdateInstaller.Matches(typeof(Program).Assembly.Location,"4.2.0",null),"match exact executable identity");
    }
    static void CheckPortable(string root)
    {
        var files=PortableUpdate.Files;
        string stage=Path.Combine(root,"stage");
        Directory.CreateDirectory(stage);
        foreach(var names in new[]{new[]{"../PolarDeck.exe",files[0],files[1]},new[]{files[0],files[1],files[1]},
            new[]{files[0],files[1]},files.Concat(new[]{"Data/extra"}).ToArray()})
        using(var stream=Archive(names))
        {
            Reject(()=>PortableUpdate.Extract(stream,stage),"reject unknown, missing, duplicate or escaping zip entries");
            Tests.Check(!Directory.EnumerateFileSystemEntries(stage).Any(),"reject before creating files");
        }
        string data=Path.Combine(root,"Data");
        Directory.CreateDirectory(data);
        string keep=Path.Combine(data,"keep.txt");
        File.WriteAllText(keep,"user");
        foreach(string file in files)File.WriteAllText(Path.Combine(root,file),"old "+file);
        using(var stream=Archive(files))PortableUpdate.Extract(stream,stage);
        using(var locked=File.Open(Path.Combine(root,files[2]),FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            bool failed=false;
            try{PortableUpdate.Commit(root,stage);}catch(IOException){failed=true;}catch(UnauthorizedAccessException){failed=true;}
            Tests.Check(failed&&files.All(file=>File.ReadAllText(Path.Combine(root,file))=="old "+file),"restore files on late lock");
        }
        Tests.Check(File.ReadAllText(keep)=="user","rollback preserves Data");
        string second=Path.Combine(root,"retry");
        Directory.CreateDirectory(second);
        using(var stream=Archive(files))PortableUpdate.Extract(stream,second);
        PortableUpdate.Commit(root,second);
        Tests.Check(files.All(file=>File.ReadAllText(Path.Combine(root,file))=="new "+file)&&
            File.ReadAllText(keep)=="user"&&!Directory.EnumerateFileSystemEntries(second).Any(),"retry commits only allowed files");
    }
    internal static void Run()
    {
        string root=Path.Combine(Path.GetTempPath(),"PolarDeck-Upgrade-Test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{CheckUpdates(root);CheckPortable(root);}
        finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS signed upgrade checks, policy storage, bounded downloads, cancellation, allowlisted ZIP, rollback and retry");
    }
}
