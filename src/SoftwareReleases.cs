using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace NT1Desk
{
    // Only release tags select a version. Branches, commit messages, release
    // titles, descriptions and arbitrary URLs from GitHub are never executed.
    internal sealed class SoftwareRelease : IComparable<SoftwareRelease>
    {
        internal const string Repository="geronimo112/PolarDeck";
        internal const string Project="https://github.com/"+Repository;
        internal const string Releases=Project+"/releases";
        internal const string Api="https://api.github.com/repos/"+Repository+"/releases?per_page=30";
        internal const string Feed=Releases+".atom";
        const string TagPrefix=Releases+"/tag/v";
        const string Number=@"(0|[1-9][0-9]{0,8})";
        static readonly Regex Format=new Regex(@"\A"+Number+@"\."+Number+@"\."+Number+
            @"(?:-(beta|rc)\."+Number+@")?\z",RegexOptions.CultureInvariant);
        internal static readonly SoftwareRelease Current=Parse(ReleaseInfo.Version);
        internal readonly string Version;
        readonly System.Version core;
        readonly int stage,sequence;
        internal bool Preview {get{return stage<2;}}
        internal string Page {get{return TagPrefix+Version;}}
        internal string PackageName {get{return "PolarDeck-"+Version+(ReleaseInfo.Portable?"-Portable-x64.zip":"-Setup-x64.exe");}}
        internal string Download {get{return Releases+"/download/v"+Version+"/"+PackageName;}}
        internal string Checksums {get{return Releases+"/download/v"+Version+"/SHA256.txt";}}
        internal string Signature {get{return Checksums+".sig";}}
        internal bool PackageAvailable {get;private set;}
        internal bool HasChecksums {get;private set;}
        internal bool HasSignature {get;private set;}
        internal bool Installable {get{return PackageAvailable&&HasChecksums&&HasSignature&&
            CompareTo(Current)>0&&(Current.Preview||!Preview);}}

        SoftwareRelease(string version,Match m)
        {
            Version=version;
            Func<int,int> value=i=>Int32.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture);
            core=new System.Version(value(1),value(2),value(3));
            stage=m.Groups[4].Value=="beta"?0:m.Groups[4].Value=="rc"?1:2;
            sequence=Preview?value(5):0;
        }
        internal static SoftwareRelease Parse(string version)
        {
            if(String.IsNullOrEmpty(version)||version.Length>48)return null;
            var match=Format.Match(version);
            return match.Success?new SoftwareRelease(version,match):null;
        }
        public int CompareTo(SoftwareRelease other)
        {
            if(other==null)return 1;
            int result=core.CompareTo(other.core);
            if(result==0)result=stage.CompareTo(other.stage);
            if(result==0)result=sequence.CompareTo(other.sequence);
            return result;
        }
        static bool Eligible(SoftwareRelease candidate,SoftwareRelease current,SoftwareRelease best)
        {
            return candidate!=null&&(current.Preview||!candidate.Preview)&&candidate.CompareTo(best)>0;
        }
        static object Field(Map row,string key)
        {object value;return row!=null&&row.TryGetValue(key,out value)?value:null;}

        // /releases/latest deliberately excludes public betas. Sort the
        // published list numerically, so beta.10 follows beta.9, even if an
        // older maintenance release was published more recently.
        internal static SoftwareRelease FromApi(string json,SoftwareRelease current)
        {
            var parser=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=24};
            var rows=parser.DeserializeObject(json) as object[];
            if(rows==null)throw new InvalidDataException();
            SoftwareRelease best=null;
            foreach(var item in rows)
            {
                var row=item as Map;
                string tag=Field(row,"tag_name") as string;
                if(!Object.Equals(Field(row,"draft"),false)||String.IsNullOrEmpty(tag)||tag[0]!='v')continue;
                var candidate=Parse(tag.Substring(1));
                if(!Eligible(candidate,current,best)||!Object.Equals(Field(row,"prerelease"),candidate.Preview)
                   ||!Object.Equals(Field(row,"html_url"),candidate.Page))continue;
                var assets=Field(row,"assets") as object[];
                if(assets!=null)foreach(var file in assets)
                {
                    var asset=file as Map;
                    if(!Object.Equals(Field(asset,"state"),"uploaded"))continue;
                    var name=Field(asset,"name") as string;
                    var url=Field(asset,"browser_download_url") as string;
                    if(name==candidate.PackageName&&url==candidate.Download)candidate.PackageAvailable=true;
                    if(name=="SHA256.txt"&&url==candidate.Checksums)candidate.HasChecksums=true;
                    if(name=="SHA256.txt.sig"&&url==candidate.Signature)candidate.HasSignature=true;
                }
                best=candidate;
            }
            return best;
        }
        internal static SoftwareRelease FromFeed(string xml,SoftwareRelease current)
        {
            var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
                MaxCharactersInDocument=1048576,IgnoreComments=true};
            var doc=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(new StringReader(xml),settings))doc.Load(reader);
            var ns=new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("a","http://www.w3.org/2005/Atom");
            SoftwareRelease best=null;
            foreach(XmlElement link in doc.SelectNodes("/a:feed/a:entry/a:link[@rel='alternate']",ns))
            {
                string href=link.GetAttribute("href");
                if(!href.StartsWith(TagPrefix,StringComparison.Ordinal))continue;
                var candidate=Parse(href.Substring(TagPrefix.Length));
                if(!Eligible(candidate,current,best))continue;
                // The feed doesn't expose asset metadata. Use the project's
                // fixed package names, never a link embedded in the notes.
                candidate.PackageAvailable=candidate.HasChecksums=candidate.HasSignature=true;
                best=candidate;
            }
            return best;
        }

        internal static SoftwareRelease Check(CancellationToken token)
        {
            return Query((url,limit)=>ReleaseSources.Fetch(url,null,limit,token),token);
        }
        internal static SoftwareRelease Query(Func<string,int,byte[]> fetch,CancellationToken token)
        {
            var utf8=new UTF8Encoding(false,true);
            foreach(string url in new[]{Api,Feed})
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    string text=utf8.GetString(fetch(url,1048576)).TrimStart('\uFEFF');
                    token.ThrowIfCancellationRequested();
                    var found=url==Api?FromApi(text,Current):FromFeed(text,Current);
                    if(found!=null)return found;
                }
                catch(WebException error){if(error.Response!=null)error.Response.Close();}
                catch(InvalidDataException){}
                catch(IOException){}
                catch(InvalidOperationException){}
                catch(ArgumentException){}
                catch(XmlException){}
            }
            token.ThrowIfCancellationRequested();
            throw new InvalidDataException("无法从 GitHub 取得可比较的发布版本。");
        }
    }
}
