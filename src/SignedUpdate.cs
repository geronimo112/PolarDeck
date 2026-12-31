using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NT1Desk
{
    // The publishing key lives in the maintainer's Windows user key store.
    // Only the public modulus is shipped. Authenticate the exact manifest
    // bytes before interpreting any file name or archive entry.
    internal sealed class SignedUpdate
    {
        internal const string PublicModulus="vsugPdpp4Gpgq+YEZT2IkioH+zKlLKDHXzkOpspvCe4MNW9Y3MKXfv1v3NdkEIzi67PwHz3RzmsICaqmuVXl8BJLEvEAPK+9KpsUgMt1xqUKdJ6+yETyMh71ZzVmL6rEXk11y5HCB/9+uifAxlJ1/yf65JvC+keS8Sx2Zec4doPElcwM5qR/S7b7R0H3oPaflwpbGGX3PJSIAeNQtqTe3hCnf94hNQCfh++UlT1ulyXcEmOaD9vhdwDxgUn5c+8tsRTBh3mMZq7bSfcbfJOf3B0lpruHm2C4GZc2m7G/1nT+gmuctDIoxZ9wdsBqB2GxMxtlLUCb/DKnAZonJpeZAXuI+lvvYujM8lAtiEhYgb3xwjbJtBXc82QBiA0FBohoAHTELs3A8kuTffueosK79QJ9J/wu/SVBXfoujKX3DywyR8q8ICDydwcs4l29BF4SrQxbyFnWttRHO5Zls6uTrtWETC2RNaZW9gThGm8M4MBKDAIiGjUeClK2Bs/No4Lh";
        internal const int MaxPackage=64*1024*1024;
        internal const int MaxManifest=4096;
        internal const int SignatureSize=384;
        internal readonly SoftwareRelease Release;
        internal readonly byte[] Manifest,Signature,Payload;

        SignedUpdate(SoftwareRelease release,byte[] manifest,byte[] signature,byte[] payload)
        {
            Release=release;Manifest=manifest;Signature=signature;Payload=payload;
        }
        internal static string Hash(Stream stream)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        internal static string ExpectedHash(SoftwareRelease release,byte[] manifest,byte[] signature)
        {
            Require(manifest!=null&&manifest.Length>0&&manifest.Length<=MaxManifest&&
                signature!=null&&signature.Length==SignatureSize);
            using(var rsa=RSA.Create())
            {
                rsa.ImportParameters(new RSAParameters{Modulus=Convert.FromBase64String(PublicModulus),Exponent=new byte[]{1,0,1}});
                Require(rsa.VerifyData(manifest,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
            }
            return ParseHash(release,manifest);
        }
        internal static string ParseHash(SoftwareRelease release,byte[] manifest)
        {
            string contents=new UTF8Encoding(false,true).GetString(manifest);
            string found=null;
            foreach(string line in contents.Replace("\r\n","\n").Split('\n'))
            {
                if(line.Length==0)continue;
                Require(Regex.IsMatch(line,@"\A[a-f0-9]{64}  [A-Za-z0-9._-]{1,128}\z",RegexOptions.CultureInvariant));
                if(line.Substring(66)!=release.PackageName)continue;
                Require(found==null);
                found=line.Substring(0,64);
            }
            Require(found!=null);
            return found;
        }
        internal static void Require(bool valid)
        {
            if(!valid)throw new InvalidDataException("更新文件验证未通过。");
        }
        internal static SignedUpdate Fetch(SoftwareRelease release,CancellationToken token,Action<int> progress)
        {
            return Fetch(release,token,progress,ReadAsset);
        }
        internal static SignedUpdate Fetch(SoftwareRelease release,CancellationToken token,Action<int> progress,
            Func<string,int,CancellationToken,Action<int>,byte[]> read)
        {
            Require(release!=null&&release.Installable);
            token.ThrowIfCancellationRequested();
            byte[] manifest=read(release.Checksums,MaxManifest,token,null);
            byte[] signature=read(release.Signature,SignatureSize,token,null);
            string expected=ExpectedHash(release,manifest,signature);
            byte[] payload=read(release.Download,MaxPackage,token,progress);
            token.ThrowIfCancellationRequested();
            using(var stream=new MemoryStream(payload,false))Require(Hash(stream)==expected);
            return new SignedUpdate(release,manifest,signature,payload);
        }
        internal static bool AllowedRedirect(Uri location)
        {
            return location!=null&&location.IsAbsoluteUri&&location.Scheme=="https"&&location.IsDefaultPort&&
                location.UserInfo.Length==0&&location.Fragment.Length==0&&
                (location.Host=="release-assets.githubusercontent.com"||
                 location.Host=="objects.githubusercontent.com"||location.Host=="github-releases.githubusercontent.com");
        }
        // Initial URLs are fixed by SoftwareRelease. Only follow GitHub's
        // HTTPS binary delivery redirects. No credentials or cookies.
        static byte[] ReadAsset(string address,int limit,CancellationToken token,Action<int> progress)
        {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            Uri url=new Uri(address);
            for(int hop=0;hop<4;hop++)
            {
                token.ThrowIfCancellationRequested();
                var request=(HttpWebRequest)WebRequest.Create(url);
                request.UserAgent=ReleaseInfo.Product+"/"+ReleaseInfo.Version;
                request.AllowAutoRedirect=false;request.Timeout=20000;request.ReadWriteTimeout=25000;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(token.Register(request.Abort))
                try
                {
                    using(var response=(HttpWebResponse)request.GetResponse())
                    {
                        int status=(int)response.StatusCode;
                        if(status==301||status==302||status==303||status==307||status==308)
                        {
                            Uri next;
                            Require(Uri.TryCreate(response.Headers["Location"],UriKind.Absolute,out next)&&AllowedRedirect(next));
                            url=next;continue;
                        }
                        Require(status==200);
                        using(var stream=response.GetResponseStream())return ReadLimited(stream,response.ContentLength,limit,token,progress);
                    }
                }
                catch(WebException error)
                {
                    if(error.Response!=null)error.Response.Close();
                    token.ThrowIfCancellationRequested();throw;
                }
            }
            throw new InvalidDataException();
        }
        internal static byte[] ReadLimited(Stream input,long length,int limit,CancellationToken token,Action<int> progress)
        {
            Require(length>=-1&&length!=0&&length<=limit);
            using(var data=new MemoryStream(length>0?(int)length:0))
            {
                byte[] buffer=new byte[65536];
                int n,last=-1;
                while(true)
                {
                    token.ThrowIfCancellationRequested();
                    n=input.Read(buffer,0,buffer.Length);
                    if(n==0)break;
                    Require(data.Length+n<=limit);
                    data.Write(buffer,0,n);
                    if(progress==null||length<1)continue;
                    int percent=(int)Math.Min(100,data.Length*100/length);
                    if(percent!=last){progress(percent);last=percent;}
                }
                Require(data.Length>0&&(length<0||data.Length==length));
                token.ThrowIfCancellationRequested();
                return data.Length==data.Capacity?data.GetBuffer():data.ToArray();
            }
        }
    }
}
