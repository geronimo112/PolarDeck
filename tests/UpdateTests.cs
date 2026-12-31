using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace NT1Desk
{
    internal static class UpdateTests
    {
        static void Test(bool value,string name){Tests.Check(value,"catalog "+name);}
        static void Reject(Action f,string name)
        {
            try{f();}
            catch(InvalidDataException){Test(true,name);return;}
            catch(FormatException){Test(true,name);return;}
            throw new Exception("Invalid catalog accepted: "+name);
        }
        static byte[] Encode(string data){return Encoding.UTF8.GetBytes(data);}
        static ReleaseItem Item(ReleaseKind id,string local)
        {
            var kind=id==ReleaseKind.Made68?Peripheral.MelGeek:id==ReleaseKind.NT1?Peripheral.Rode:
                id==ReleaseKind.Headset?Peripheral.Razer:Peripheral.Atk;
            return new ReleaseItem(kind,id,id.ToString()){Local=local,Hardware="1.0.1",Build="2026120517591000"};
        }
        static void Servers()
        {
            Test(ReleaseItem.Compare("3.01","3.1.0")==0&&ReleaseItem.Compare("1.11","1.9")>0&&
                ReleaseItem.Compare("2.0","2.0.0.1")<0,"numeric comparisons");
            foreach(string input in new[]{"2","v2.0","2.6x","2..6","4.2\n","1.+2"," 1.2 ",null,"1000000.0","0.0.0.0.1"})
                Test(!ReleaseItem.Numeric(input),"invalid version");
            var made=Item(ReleaseKind.Made68,"1.8.6");string url="",sent="";
            string answer=@"{""error_code"":0,""result"":{""contract_version"":1,""results"":[{""outcome"":""up_to_date"",""source"":""none"",""request_id"":""firmware-1""}]}}";
            ReleaseSources.Lookup read=delegate(string path,string body,int limit){url=path;sent=body;return Encode(answer);};
            ReleaseSources.CheckRelease(made,read);
            Test(url==ReleaseSources.HiveApi&&made.Status==ReleaseStatus.Current&&made.Remote==null&&!FirmwareFile.Available(made),"no invented latest version");
            Test(!sent.Contains("dev_sn")&&!sent.Contains("GL")&&sent.Contains("MADE68ULTRA+")&&sent.Contains("1.0.1")&&
                sent.Contains(made.Build)&&sent.Contains(made.Local)&&sent.Length<320,"minimum identity");
            answer=answer.Replace("firmware-1","other");
            Reject(()=>ReleaseSources.CheckRelease(made,read),"mismatched reply");
            answer=answer.Replace("other","firmware-1").Replace("up_to_date","error");
            Reject(()=>ReleaseSources.CheckRelease(made,read),"error not current");
            var mouse=Item(ReleaseKind.Duckbill,"3.00");var dongle=Item(ReleaseKind.Receiver,"3.02");
            answer=@"{""statusCode"":200,""data"":{""version"":""3.01"",""file"":""https://bpcdn.atkgear.com/hub-cloud/file/abcdef1234567890.bin"",""content"":""notes""}}";
            ReleaseSources.CheckRelease(mouse,read);
            Test(url==ReleaseSources.AtkDevice&&sent==null&&mouse.Status==ReleaseStatus.New,"mouse identity");
            ReleaseSources.CheckRelease(dongle,read);
            Test(url==ReleaseSources.AtkReceiver&&dongle.Status==ReleaseStatus.Older,"no downgrades");
            foreach(string host in new[]{"bpcdn.atkgear.com.example","bpcdn.atkgear.com@server.invalid","bpcdn.atkgear.com:8011","user@bpcdn.atkgear.com","abc.bpcdn.atkgear.com"})
                Test(!ReleaseSources.FileAllowed("https://"+host+"/a","bpcdn.atkgear.com","^/a$"),"foreign host");
            answer=answer.Replace("https:","http:");
            Reject(()=>ReleaseSources.CheckRelease(mouse,read),"no http");
            var nt=Item(ReleaseKind.NT1,"1.1.4");
            answer=@"{""article"":{""id"":8575424331535,""body"":""<tr><td>NT1 5th Gen</td><td>PC</td><td>RØDE Central</td><td>v1.1.4</td></tr><tr><td>v9.9.9</td></tr>""}}";
            ReleaseSources.CheckRelease(nt,read);Test(nt.Status==ReleaseStatus.Current&&nt.Remote=="1.1.4","NT1 own table row");
            var kinds=Enum.GetValues(typeof(ReleaseKind)).Cast<ReleaseKind>().ToArray();
            Test(kinds.Length==5,"firmware only");
            var cards=KnownProducts.Order.Select(k=>new Attached{Kind=k,Remembered=true}).ToArray();
            var items=DeviceInventory.Scan(cards,new object());
            Test(items.All(r=>r.Status==ReleaseStatus.Offline)&&kinds.All(k=>items.Count(r=>r.Id==k)==1),"only device firmware listed");
            var offline=new ReleaseItem(Peripheral.Atk,ReleaseKind.Duckbill,""){Offline=true};
            ReleaseSources.CheckRelease(offline,delegate{throw new Exception("offline lookup");});
            Test(offline.Status==ReleaseStatus.Offline,"no offline lookup");
            var headset=Item(ReleaseKind.Headset,"2.6");ReleaseSources.CheckRelease(headset,read);
            Test(headset.Status==ReleaseStatus.Unlisted&&headset.Remote==null,"manual not current");
            foreach(var row in items)
            {
                row.Offline=false;
                ReleaseSources.CheckRelease(row,delegate{throw new Exception("query without known version");});
                Test(row.Status==ReleaseStatus.Unknown,"missing local version");
            }
        }
        static byte[] Bundle(string file)
        {
            using(var buffer=new MemoryStream())
            {
                using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))
                using(var stream=zip.CreateEntry(file,CompressionLevel.NoCompression).Open())
                {
                    var bytes=new byte[3000];new Random(1365).NextBytes(bytes);
                    stream.Write(bytes,0,bytes.Length);
                }
                return buffer.ToArray();
            }
        }
        static void Files()
        {
            var mouse=Item(ReleaseKind.Duckbill,"3.00");
            string summary=@"{""statusCode"":200,""data"":{""version"":""3.01"",""file"":""https://bpcdn.atkgear.com/hub-cloud/file/abcdef1234567890.bin""}}";
            var buffer=new byte[8192+2300];buffer[2]=buffer[3]=85;
            BitConverter.GetBytes(720).CopyTo(buffer,4);BitConverter.GetBytes(2300).CopyTo(buffer,8);
            buffer[17]=3;buffer[16]=1;
            Encode("ComUsbUpgradeFile").CopyTo(buffer,23);Encode("NRF54H20").CopyTo(buffer,87);
            Encode("vid_373b&pid_11a6&mi_02").CopyTo(buffer,151);
            int downloads=0;
            ReleaseSources.Lookup request=delegate(string uri,string post,int max)
            {if(uri.EndsWith(".bin")){downloads++;return buffer;}return Encode(summary);};
            ReleaseSources.CheckRelease(mouse,request);
            Test(FirmwareFile.Download(mouse,request).SequenceEqual(buffer)&&downloads==1,"real layout accepted after recheck");
            foreach(int p in new[]{3,4,8,16,17,23,87,151,167})
            {buffer[p]++;Reject(()=>FirmwareFile.Validate(mouse,buffer),"altered firmware header "+p);buffer[p]--;}
            var receiver=Item(ReleaseKind.Receiver,"3.00");
            ReleaseSources.CheckRelease(receiver,request);
            Reject(()=>FirmwareFile.Validate(receiver,buffer),"receiver does not accept mouse");
            Encode("vid_373b&pid_11d8&mi_02").CopyTo(buffer,151);FirmwareFile.Validate(receiver,buffer);
            Reject(()=>FirmwareFile.Validate(mouse,buffer),"mouse does not accept receiver");
            foreach(var model in DeviceModel.Mice)
            {
                var candidate=new ReleaseItem(Peripheral.Atk,ReleaseKind.Duckbill,"mouse",model){Local="2.99"};
                ReleaseSources.CheckRelease(candidate,request);
                var sample=(byte[])buffer.Clone();
                Encode("vid_373b&pid_"+model.Pid.ToString("x4")+"&mi_02").CopyTo(sample,151);
                FirmwareFile.Validate(candidate,sample);
                Test(FirmwareFile.FileName(candidate).Contains(model.Id),"specific filename "+model.Id);
                Reject(()=>FirmwareFile.Validate(receiver,sample),"never install mouse image on receiver "+model.Id);
                Reject(()=>FirmwareFile.Validate(candidate,buffer),"never confuse receiver image with "+model.Id);
                foreach(var other in DeviceModel.Mice.Where(m=>m!=model))
                {
                    Encode("vid_373b&pid_"+other.Pid.ToString("x4")+"&mi_02").CopyTo(sample,151);
                    Reject(()=>FirmwareFile.Validate(candidate,sample),"cross-model PID "+model.Id+" vs "+other.Id);
                }
            }
            summary=summary.Replace("3.01","3.02");
            Reject(()=>FirmwareFile.Download(mouse,request),"new version while saving");
            Test(downloads==1,"no followup request for changed version");
            var path=Path.Combine(DeviceFiles.Root,"simulated.bin");
            FirmwareFile.Save(receiver,path,buffer);
            Test(File.ReadAllBytes(path).SequenceEqual(buffer),"atomic save");
            bool rejected=false;try{FirmwareFile.Save(receiver,path,buffer);}catch(IOException){rejected=true;}
            Test(rejected,"no overwriting a file");
            var made=Item(ReleaseKind.Made68,"1.8.3");made.Decide("1.8.5");
            made.PackageUrl="https://cdnhivedesktop.melgeek.cn/Firmware/MADE68ULTRA%2B/made68ultra%2B_v1.8.5.zip";
            FirmwareFile.Validate(made,Bundle("data/board.bin"));
            foreach(string file in new[]{"../board.bin","device/pcs.exe","data/script.js","/data/out.bin","data/file:out.bin"})
                Reject(()=>FirmwareFile.Validate(made,Bundle(file)),"archive paths and extensions");
            made.PackageUrl=made.PackageUrl.Replace("1.8.5","1.8.4");
            Test(!FirmwareFile.Available(made),"package version locked");
            receiver.Offline=true;Test(!FirmwareFile.Available(receiver),"no package on offline rows");
        }
        static void History()
        {
            string path=Path.Combine(DeviceFiles.Root,"known.txt");
            var history=new KnownProducts(path);
            var actual=new List<Attached>{new Attached{Kind=Peripheral.Atk},new Attached{Kind=Peripheral.Rode,Ready=true}};
            history.Observe(actual);
            Test(history.Has(Peripheral.Rode)&&!history.Has(Peripheral.Atk),"unidentified receiver not remembered");
            actual[0].Recognized=true;history.Observe(actual);actual.Clear();
            history=new KnownProducts(path);
            Test(history.Cards(actual,null).Count()==2&&history.Cards(actual,Peripheral.Atk).Single().Remembered,"offline filter");
            actual.Add(new Attached{Kind=Peripheral.Atk,Ready=true});
            Test(history.Cards(actual,Peripheral.Atk).Count()==1&&!history.Cards(actual,Peripheral.Atk).Single().Remembered,"no duplicates");
            history.Forget(Peripheral.Rode);Test(!new KnownProducts(path).Has(Peripheral.Rode),"forget");
        }
        internal static void Run()
        {
            Servers();History();Files();
            Console.WriteLine("PASS firmware-only sources, offline history, strict versions, model and transport checks");
        }
    }
}
