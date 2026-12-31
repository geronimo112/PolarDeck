using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace NT1Desk
{
    // Bounded HTTP transport shared with the application release check.
    // Firmware queries and their vendor-specific formats stay in this class.
    internal static class ReleaseSources
    {
        static ReleaseSources()
        {
            // .NET Framework's legacy compiler otherwise defaults to TLS 1.0.
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        }
        internal const string HiveApi="https://hive.melgeek.cn/api/device/library/check_firmware_update";
        internal const string AtkDevice="https://api-hub-cloud.atk.pro/firmware/14139/4518/duckbill";
        internal const string AtkReceiver="https://api-hub-cloud.atk.pro/firmware/14139/4568/dongle";
        internal const string Nt1Article="https://help.rode.com/api/v2/help_center/en-us/articles/8575424331535.json";
        internal delegate byte[] Lookup(string uri,string json,int limit);
        internal static byte[] Fetch(string uri,string json,int limit,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(new Uri(uri));
            request.AllowAutoRedirect=false;request.Timeout=11500;request.ReadWriteTimeout=8000;
            request.UserAgent=ReleaseInfo.Product+"/"+ReleaseInfo.Version;request.KeepAlive=false;
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(token.Register(request.Abort))
            {
                if(json!=null)
                {
                    request.Method="POST";request.ContentType="application/json";
                    var data=Encoding.UTF8.GetBytes(json);request.ContentLength=data.Length;
                    using(var stream=request.GetRequestStream())stream.Write(data,0,data.Length);
                }
                using(var result=(HttpWebResponse)request.GetResponse())
                {
                    if(result.StatusCode!=HttpStatusCode.OK&&!(json!=null&&result.StatusCode==HttpStatusCode.Created))
                        throw new InvalidDataException("官方服务返回 HTTP "+(int)result.StatusCode+"。");
                    Check(result.ContentLength<=limit);
                    using(var source=result.GetResponseStream())
                    using(var content=new MemoryStream())
                    {
                        var temp=new byte[16384];int read;
                        while((read=source.Read(temp,0,temp.Length))>0)
                        {
                            token.ThrowIfCancellationRequested();
                            Check(content.Length+read<=limit);
                            content.Write(temp,0,read);
                        }
                        return content.ToArray();
                    }
                }
            }
        }
        static void Check(bool valid)
        {
            if(!valid)throw new InvalidDataException("官方清单不完整，或内容与型号不匹配。");
        }
        static JavaScriptSerializer Parser(){return new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=22};}
        static Dictionary<string,object> ObjectValue(object item)
        {
            var data=item as Dictionary<string,object>;Check(data!=null);return data;
        }
        static object Field(object data,string name)
        {
            object value;Check(ObjectValue(data).TryGetValue(name,out value));return value;
        }
        static string S(object item,string name)
        {
            string value=Field(item,name) as string;Check(value!=null);return value;
        }
        static object Parse(string text){return ObjectValue(Parser().DeserializeObject(text.TrimStart('\uFEFF')));}
        static string ShortText(object source,string key)
        {
            object obj;ObjectValue(source).TryGetValue(key,out obj);string text=obj as string;
            if(String.IsNullOrEmpty(text))return "";
            text=WebUtility.HtmlDecode(Regex.Replace(text.Substring(0,Math.Min(text.Length,2200)),@"<[^>]{0,256}>"," "));
            return new string(text.Where(x=>!Char.IsControl(x)||x=='\n').Take(900).ToArray()).Trim();
        }
        static string Match(string source,string pattern)
        {
            var result=Regex.Match(source,pattern,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(250));
            Check(result.Success);return result.Groups[1].Value;
        }
        internal static bool FileAllowed(string url,string host,string path)
        {
            Uri u;
            return !String.IsNullOrWhiteSpace(url)&&url.Length<=2048&&!url.Any(Char.IsControl)&&
                Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&
                u.Host==host&&u.UserInfo.Length==0&&u.Fragment.Length==0&&
                Regex.IsMatch(Uri.UnescapeDataString(u.AbsolutePath),path,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(120));
        }
        internal static string AtkAddress(DeviceModel model)
        {
            Check(DeviceModel.Mice.Contains(model));
            return "https://api-hub-cloud.atk.pro/firmware/14139/"+model.Pid.ToString(CultureInfo.InvariantCulture)+"/"+model.Firmware;
        }
        internal static string MakeHiveRequest(ReleaseItem row)
        {
            Check(row.Id==ReleaseKind.Made68&&DeviceModel.Keyboards.Contains(row.Model)&&ReleaseItem.Numeric(row.Local)&&ReleaseItem.Numeric(row.Hardware)&&
                row.Build!=null&&Regex.IsMatch(row.Build,@"\A[0-9]{16}\z"));
            var device=new {request_id="firmware-1",name=row.Model.Firmware,fw_ver=row.Local,hw_ver=row.Hardware,release_date=row.Build};
            return Parser().Serialize(new {jsonrpc="2.0",method="call",@params=new {contract_version=1,lang="zh_CN",devices=new[]{device}},id=1});
        }
        static void ReadHive(ReleaseItem row,string json)
        {
            var root=Parse(json);var batch=Field(root,"result");
            Check(Object.Equals(Field(root,"error_code"),0)&&Object.Equals(Field(batch,"contract_version"),1));
            var array=Field(batch,"results") as object[];Check(array!=null&&array.Length==1);
            object device=array[0];Check(S(device,"request_id")=="firmware-1");
            string verdict=S(device,"outcome"),source=S(device,"source");
            if(verdict=="up_to_date"&&(source=="none"||source=="official"))
            {
                row.Status=ReleaseStatus.Current;
                row.Detail="官方服务确认此设备无需更新，未单独返回最新版本号。硬件版本 "+row.Hardware+"。";return;
            }
            if(source=="alpha"||source=="intercept")
            {
                row.Status=ReleaseStatus.Unlisted;row.Detail="该版本使用特殊发布通道，无法与公开的正式固件比较。";return;
            }
            Check(verdict=="update_available"&&source=="official");
            object fw=Field(device,"firmware");
            string url=S(fw,"url");Check(FileAllowed(url,"cdnhivedesktop.melgeek.cn",@"\A/[^\\?#]+$"));
            row.Detail=ShortText(fw,"msg");row.Decide(S(fw,"update_fw_ver").TrimStart('v','V'));
            if(row.Status==ReleaseStatus.New)row.PackageUrl=url;
        }
        static string RodeBody(string json,string id)
        {
            var article=Field(Parse(json),"article");
            Check(Convert.ToString(Field(article,"id"),CultureInfo.InvariantCulture)==id);
            return S(article,"body");
        }
        internal static void CheckRelease(ReleaseItem item,Lookup read)
        {
            item.Reset();
            if(item.Offline)return;
            if(item.Local==null)
            {
                item.Status=ReleaseStatus.Unknown;item.Detail=item.MouseSleeping?"接收器仍然在线。移动鼠标唤醒后，再检查鼠标固件。":"请检查设备连接后重试。";return;
            }
            Func<string,string> get=url=>Encoding.UTF8.GetString(read(url,null,524288));
            switch(item.Id)
            {
                case ReleaseKind.Made68:
                    ReadHive(item,Encoding.UTF8.GetString(read(HiveApi,MakeHiveRequest(item),131072)));break;
                case ReleaseKind.Duckbill:
                case ReleaseKind.Receiver:
                    var root=Parse(get(item.Id==ReleaseKind.Duckbill?AtkAddress(item.Model):AtkReceiver));
                    Check(Object.Equals(Field(root,"statusCode"),200));
                    var data=Field(root,"data");
                    if(data==null||ObjectValue(data).Count==0)
                    {
                        item.Status=ReleaseStatus.Unlisted;item.Detail="该型号当前没有公开固件记录。";return;
                    }
                    var file=S(data,"file");
                    Check(FileAllowed(file,"bpcdn.atkgear.com",@"\A/hub-cloud/file/[a-zA-Z0-9_-]{10,100}\.bin\z"));
                    item.Decide(S(data,"version").TrimStart('v','V'));
                    if(item.Status==ReleaseStatus.New)item.PackageUrl=file;
                    item.Detail=ShortText(data,"content");break;
                case ReleaseKind.Headset:
                    break;
                case ReleaseKind.NT1:
                    string body=RodeBody(get(Nt1Article),"8575424331535");
                    string row=Match(body,@"(NT1\s+5th\s+Gen(?:eration)?</td>[\s\S]{0,850}?)</tr>");
                    string words=WebUtility.HtmlDecode(Regex.Replace(row,@"<[^>]{0,190}>"," "));
                    item.Decide(Match(words,@"Central\s+v?(\d+\.\d+\.\d+)"));
                    item.Detail="当前固件版本来自 NT1 5th 的 USB 版本标识。";break;
                default:throw new InvalidOperationException();
            }
        }
        internal static void Query(ReleaseItem item,CancellationToken token)
        {
            try{CheckRelease(item,(url,json,size)=>Fetch(url,json,size,token));}
            catch(Exception error)
            {
                token.ThrowIfCancellationRequested();item.Reset();item.Status=ReleaseStatus.Unavailable;
                var web=error as WebException;
                var response=web==null?null:web.Response as HttpWebResponse;
                if(response!=null)
                {
                    item.Detail="官方服务返回 HTTP "+(int)response.StatusCode+"，请稍后再试。";
                    response.Dispose();
                }
                else item.Detail=error is WebException?"无法连接官方服务，请检查网络后重试。":"官方清单的格式或型号没有通过检查，请在官方渠道核对。";
            }
        }
    }
}
