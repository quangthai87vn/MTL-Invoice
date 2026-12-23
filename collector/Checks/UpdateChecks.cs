using System.Net;
using System.Text;
using System.Text.Json;
using Collector;
using System.Security.Cryptography;

partial class Program {
    sealed class UpdateStub(Func<Uri,HttpResponseMessage> fetch):HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            token.ThrowIfCancellationRequested();
            Check(request.Method==HttpMethod.Get&&request.Headers.Authorization==null,"read-only release client");
            return Task.FromResult(fetch(request.RequestUri!));
        }
    }
    static async Task CheckUpdates(){
        static void Pass(bool condition,string name){Check(condition,name);Console.WriteLine("PASS "+name);}
        static async Task Deny(Func<Task> action,string message){
            try{await action();}catch(InvalidDataException){Console.WriteLine("PASS "+message);return;}
            throw new Exception("Expected refusal "+message);
        }
        var temp=Directory.CreateTempSubdirectory("MTL-Update-").FullName;
        try{
            var baseline=new Version(5,6,1);
            byte[] payload=RandomNumberGenerator.GetBytes(4096);
            var release=new CollectorRelease(new(5,10,0),payload.Length);
            using var signing=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            byte[] key=signing.ExportSubjectPublicKeyInfo();
            byte[] line=Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant()+"  "+release.Setup+"\n");
            byte[] signature=signing.SignData(line,HashAlgorithmName.SHA256);
            object Row(string tag,bool preview=false,bool draft=false)=>new {tag_name=tag,draft,prerelease=preview,
                assets=new[]{new {name=release.Setup,state="uploaded",size=payload.Length,browser_download_url="https://example.invalid/foreign.exe"}}};
            var feed=JsonSerializer.SerializeToUtf8Bytes(new[]{Row("collector-c5-v5.6.2"),Row(release.Tag),
                Row("collector-c5-v6.0.0",true),Row("collector-c5-v9.0.0",false,true),Row("v99.1.0"),Row("collector-c5-v6.1.1-beta")});
            var file=payload;
            int downloads=0;
            string? redirect=null;
            static HttpResponseMessage Body(byte[] bytes)=>new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
            using var http=new HttpClient(new UpdateStub(url=>{
                if(url.AbsoluteUri==ReleaseUpdate.Feed)return Body(feed);
                if(url==release.Address(".sha256"))return Body(line);
                if(url==release.Address(".sig"))return Body(signature);
                if(url==release.Address("")){
                    downloads++;
                    if(redirect==null)return Body(file);
                    var response=new HttpResponseMessage(HttpStatusCode.Found);
                    response.Headers.Location=new Uri(redirect);
                    return response;
                }
                if(url.AbsoluteUri=="https://release-assets.githubusercontent.com/signed")return Body(file);
                throw new Exception("Unexpected request");
            }));
            var updater=new ReleaseUpdate(temp,http,key);
            Pass(ReleaseUpdate.Installed(AppContext.BaseDirectory)&&!ReleaseUpdate.Installed(temp)&&!ReleaseUpdate.Installed(null),"setup folder vs portable");
            Pass(await updater.Latest(baseline,default)==release&&await updater.Latest(release.Version,default)==null,
                "newest stable Collector, numeric version comparison, reject downgrade, draft and preview");
            await Deny(async()=>{await new ReleaseUpdate(temp,http,ReleaseUpdate.PublisherKey()).Stage(release,default);},"reject incorrect publisher before download");
            Reject(()=>ReleaseUpdate.Verify(release with{Version=new(6,0,0)},line,signature,key),"version binding");
            signature[0]^=1;
            await Deny(()=>updater.Stage(release,default),"bad detached signature");
            signature[0]^=1;
            Pass(downloads==0,"no unsigned installer fetched");
            redirect="https://release-assets.githubusercontent.com.example.invalid/a";
            await Deny(()=>updater.Stage(release,default),"deny lookalike redirect");
            redirect="http://release-assets.githubusercontent.com/signed";
            await Deny(()=>updater.Stage(release,default),"deny cleartext redirect");
            redirect="https://release-assets.githubusercontent.com/signed";
            file=payload[..12];
            await Deny(()=>updater.Stage(release,default),"reject truncated installer");
            file=RandomNumberGenerator.GetBytes(payload.Length);
            await Deny(()=>updater.Stage(release,default),"reject wrong content of same length");
            Pass(!Directory.EnumerateFiles(temp).Any(),"failed download leaves no executable or partial");
            file=payload;
            var setup=await updater.Stage(release,default);
            int first=downloads;
            Pass(File.ReadAllBytes(setup.Path).SequenceEqual(file)&&await updater.Stage(release,default)==setup&&downloads==first,"verified download and cache reuse");
            File.WriteAllBytes(setup.Path,[1,2]);
            await updater.Stage(release,default);
            Pass(File.ReadAllBytes(setup.Path).SequenceEqual(file)&&downloads==first+1,"replace damaged cache only after verification");
            try{await updater.Stage(release,new CancellationToken(true));throw new Exception("cancellation ignored");}
            catch(OperationCanceledException){Console.WriteLine("PASS cancel update");}
        }finally{Directory.Delete(temp,true);}
    }
    static async Task VerifyUpdatePackage(string setup,string version){
        var release=new CollectorRelease(Version.Parse(version),new FileInfo(setup).Length);
        var hash=ReleaseUpdate.Verify(release,File.ReadAllBytes(setup+".sha256"),File.ReadAllBytes(setup+".sig"),ReleaseUpdate.PublisherKey());
        using var stream=File.OpenRead(setup);
        Check(Path.GetFileName(setup)==release.Setup&&hash.Equals(Convert.ToHexString(SHA256.HashData(stream)),StringComparison.OrdinalIgnoreCase),"signed installer");
        Console.WriteLine("PASS installer matches embedded publisher and declared version");
        var folder=Directory.CreateTempSubdirectory("MTL-Signed-").FullName;
        try{
            using var client=new HttpClient(new UpdateStub(url=>{
                if(url.AbsoluteUri==ReleaseUpdate.Feed){
                    var manifest=new[]{new {tag_name=release.Tag,draft=false,prerelease=false,assets=new[]{
                        new {name=release.Setup,state="uploaded",size=release.Size}}}};
                    return new(HttpStatusCode.OK){Content=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(manifest))};
                }
                var suffix=new[]{"",".sha256",".sig"}.Single(x=>release.Address(x)==url);
                return new(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(setup+suffix))};
            }));
            var service=new ReleaseUpdate(folder,client,ReleaseUpdate.PublisherKey());
            var found=await service.Latest(new Version(5,6,0),default);
            Check(found==release,"release metadata");
            var staged=await service.Stage(found!,default);
            Check(staged.Hash==hash&&File.Exists(staged.Path),"installer staging");
            Console.WriteLine("PASS signed Setup staged from simulated release and verified offline");
        }finally{Directory.Delete(folder,true);}
    }
}
