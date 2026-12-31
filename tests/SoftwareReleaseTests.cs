using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using NT1Desk;

internal static class SoftwareReleaseTests
{
    static object Entry(string version,bool preview,bool draft=false,string file=null)
    {
        string tag="v"+version;
        var v=SoftwareRelease.Parse(version);
        return new{draft=draft,prerelease=preview,tag_name=tag,
            html_url=SoftwareRelease.Releases+"/tag/"+tag,assets=v==null?new object[0]:new object[]{
             new{name=v.PackageName,browser_download_url=file??v.Download,state="uploaded"},
             new{name="SHA256.txt",browser_download_url=v.Checksums,state="uploaded"},
             new{name="SHA256.txt.sig",browser_download_url=v.Signature,state="uploaded"}}};
    }
    internal static SoftwareRelease Example(string version)
    {
        string payload=new JavaScriptSerializer().Serialize(new[]{Entry(version,version.Contains("-"))});
        return SoftwareRelease.FromApi(payload,SoftwareRelease.Current);
    }
    static string Feed(params string[] links)
    {
        return "<feed xmlns='http://www.w3.org/2005/Atom'>"+
            String.Join("",links.Select(s=>"<entry><link rel='alternate' href='"+s+"'/></entry>"))+"</feed>";
    }
    internal static void Run()
    {
        var stable=SoftwareRelease.Parse("1.0.0");
        var beta=SoftwareRelease.Parse("1.0.0-beta.9");
        var rc=SoftwareRelease.Parse("1.0.0-rc.1");
        var next=SoftwareRelease.Parse("1.0.0-beta.10");
        Tests.Check(SoftwareRelease.Current.Version==ReleaseInfo.Version&&next.CompareTo(beta)>0&&
            rc.CompareTo(next)>0&&stable.CompareTo(rc)>0&&SoftwareRelease.Parse("1.0.1-beta.1").CompareTo(stable)>0,
            "numeric beta, rc, stable, next core ordering");
        foreach(var s in new[]{null,"","1.0","1.0.0.","0.01.0","v1.0.0","=1.0.0","1.0.0-beta1","1.0.0-beta.01",
            "1.0.0-preview.1","1.0.0+build","1.0.0/../bad","1.0.0%20","1.0.0\n","999999999999.1.0","1.0.0-rc.１"})
            Tests.Check(SoftwareRelease.Parse(s)==null,"reject invalid software tag "+s);
        string data=new JavaScriptSerializer().Serialize(new[]{
            Entry("2.0.0-beta.10",true),Entry("1.1.0",false),Entry("2.0.0-beta.9",true),
            Entry("20.0.0",true),Entry("21.0.0",false,true),Entry("22.0.0-beta.1",false),
            Entry("1.0.5",false),Entry("9.5.1/../else",false)});
        var release=SoftwareRelease.FromApi(data,beta);
        Tests.Check(release.Version=="2.0.0-beta.10"&&release.HasChecksums&&release.PackageAvailable&&
            release.Download=="https://github.com/geronimo112/PolarDeck/releases/download/v2.0.0-beta.10/PolarDeck-2.0.0-beta.10-"+
                (ReleaseInfo.Portable?"Portable-x64.zip":"Setup-x64.exe"),"only matching GitHub x64 edition");
        Tests.Check(SoftwareRelease.FromApi(data,stable).Version=="1.1.0","stable user never receives preview");
        var wrong=new JavaScriptSerializer().Serialize(new[]{Entry("2.0.0",false,false,"https://example.invalid/fake.exe")});
        Tests.Check(!SoftwareRelease.FromApi(wrong,beta).PackageAvailable,"foreign or missing package only offers release page");
        Tests.Check(SoftwareRelease.FromApi(data.Replace("github.com/geronimo112/","github.com/other/"),beta)==null,
            "ignore another project's releases");
        var feed=Feed(next.Page,beta.Page,"https://example.invalid/releases/tag/v2.0.0",next.Page+"/other",next.Page+"?next=example");
        Tests.Check(SoftwareRelease.FromFeed(feed,beta).Version==next.Version&&SoftwareRelease.FromFeed(feed,stable)==null,
            "feed scope, order and preview channel");
        bool rejected=false;
        try{SoftwareRelease.FromFeed("<!DOCTYPE a [<!ENTITY x 'invalid'>]>"+feed,beta);}
        catch(System.Xml.XmlException){rejected=true;}
        Tests.Check(rejected,"no XML entities in public feed");
        int count=0;
        var sample=SoftwareRelease.Query(delegate(string url,int limit){
            count++;Tests.Check(url==SoftwareRelease.Api&&limit<=1048576,"public release listing only");
            return Encoding.UTF8.GetBytes(data);
        },CancellationToken.None);
        Tests.Check(count==1&&sample!=null,"working API skips fallback");
        var fallback=SoftwareRelease.Query(delegate(string url,int limit){
            if(url==SoftwareRelease.Api)throw new WebException("Rate limited");
            Tests.Check(url==SoftwareRelease.Feed,"same repository fallback");
            return Encoding.UTF8.GetBytes(Feed(stable.Page));
        },CancellationToken.None);
        Tests.Check(fallback.Page==stable.Page,"GitHub Atom fallback");
        bool failed=false;
        try{SoftwareRelease.Query((url,limit)=>Encoding.UTF8.GetBytes(url==SoftwareRelease.Api?"[]":"<feed/>"),CancellationToken.None);}
        catch(InvalidDataException){failed=true;}
        Tests.Check(failed,"unreadable listing is not reported as up to date");
        using(var cancel=new CancellationTokenSource())
        {
            count=0;
            try{SoftwareRelease.Query((url,limit)=>{count++;cancel.Cancel();return new byte[0];},cancel.Token);}
            catch(OperationCanceledException){count+=10;}
            Tests.Check(count==11,"cancelled checks never start a fallback request");
        }
        Console.WriteLine("PASS GitHub release ordering, channel filtering, edition URLs, API limit fallback and cancellation");
    }
}

namespace NT1Desk
{
    internal sealed partial class Desk
    {
        void CheckSoftwareUpdatePanel()
        {
            Func<string,bool> contains=label=>TooltipTests.Elements(overlay).OfType<TextBlock>()
                .Any(t=>t.Text!=null&&t.Text.Contains(label));
            if(ReleaseInfo.LocalTest)
            {
                AssertHub(softwareButton!=null&&AutomationProperties.GetName(softwareButton)=="本地测试说明","local test entry");
                EnableSoftwareUpdates();
                CheckSoftwareUpdate();LayoutAt(904,610);
                AssertHub(updateTimer==null&&softwareStop==null&&contains("本版不检查")&&!contains("正在检查新版本"),
                    "local builds stay off the release channel");
                Dismiss();return;
            }
            AssertHub(softwareStop==null&&TooltipTests.Elements(hubHost).OfType<Button>()
                .Any(b=>AutomationProperties.GetName(b)=="检查 PolarDeck 软件更新"),"manual software check entry");
            var newer=SoftwareReleaseTests.Example("99.1.2");
            CancellationToken stale=CancellationToken.None;
            ShowSoftwareUpdate(delegate(CancellationToken token){
                stale=token;token.WaitHandle.WaitOne(2000);return newer;
            });
            LayoutAt(904,610);
            AssertHub(contains("正在检查新版本"),"background check shows pending state");
            Dismiss();
            ShowSoftwareUpdate(token=>SoftwareRelease.Current);
            PumpUntil(()=>softwareStop==null&&stale.IsCancellationRequested);
            LayoutAt(904,610);
            AssertHub(contains("已是最新版本")&&!contains("99.1.2"),"closed panel cannot update a replacement");
            Dismiss();
            ShowSoftwareUpdate(token=>newer);
            PumpUntil(()=>softwareStop==null);LayoutAt(904,610);
            var download=TooltipTests.Elements(overlay).OfType<Button>().Single(b=>(b.Content as string)=="更新并重启");
            AssertHub(contains("99.1.2")&&BoundsIn(download,overlay).Right<overlay.ActualWidth-16,
                "new release offers one-click upgrade in notify mode");
            Dismiss();
            ShowSoftwareUpdate(delegate{throw new WebException("private error details");});
            PumpUntil(()=>softwareStop==null);LayoutAt(904,610);
            AssertHub(contains("暂时无法检查更新")&&!contains("private error details")&&!contains("已是最新版本"),
                "useful offline state without exception details");
            Dismiss();
            AssertHub(softwareTimeout==null&&softwareStop==null&&!checkingCatalog,"independent of firmware checks");
        }
    }
}
