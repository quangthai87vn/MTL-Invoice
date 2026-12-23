using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

internal record CollectorRelease(Version Version,long Size) {
    internal string Tag=>"collector-c5-v"+Version;
    internal string Setup=>$"MTL.Invoice.Collector-{Version}-win-x64-Setup.exe";
    internal Uri Address(string suffix)=>new($"{ReleaseUpdate.Page}/download/{Tag}/{Setup}{suffix}");
}
internal record VerifiedSetup(CollectorRelease Release,string Path,string Hash);

internal sealed class ReleaseUpdate {
    internal const string Page="https://github.com/quangthai87vn/MTL-Invoice/releases";
    internal const string Feed="https://api.github.com/repos/quangthai87vn/MTL-Invoice/releases?per_page=50";
    internal const string InstallKey=@"Software\MTL Technology\Invoice Collector";
    internal const string AppLock=@"Local\MTL-Collector-C84D469B-InUse";
    internal static readonly Version Current=Version.Parse(typeof(ReleaseUpdate).Assembly.GetName().Version!.ToString(3));
    const long MaxSize=384*1024*1024;
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(40)
    };
    readonly HttpClient http;
    readonly byte[] publicKey;
    readonly string cache;
    internal ReleaseUpdate(string directory):this(directory,Client,PublisherKey()){}
    internal ReleaseUpdate(string directory,HttpClient client,byte[] key){
        cache=directory; http=client; publicKey=key;
    }
    internal static byte[] PublisherKey(){
        using var reader=new StreamReader(typeof(ReleaseUpdate).Assembly.GetManifestResourceStream("Collector.UpdateKey")!);
        return Convert.FromBase64String(reader.ReadToEnd());
    }
    internal static bool Installed(string? folder)=> !string.IsNullOrWhiteSpace(folder)&&
        string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
            Path.TrimEndingDirectorySeparator(folder),StringComparison.OrdinalIgnoreCase);
    internal static CollectorRelease? Select(JsonElement releases,Version current){
        if(releases.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
        CollectorRelease? best=null;
        foreach(var r in releases.EnumerateArray()){
            if(!r.TryGetProperty("draft",out var draft)||draft.ValueKind!=JsonValueKind.False||
               !r.TryGetProperty("prerelease",out var preview)||preview.ValueKind!=JsonValueKind.False||
               !r.TryGetProperty("tag_name",out var tag)||tag.ValueKind!=JsonValueKind.String)continue;
            var match=Regex.Match(tag.GetString()!,@"\Acollector-c5-v(\d{1,5}\.\d{1,5}\.\d{1,5})\z");
            if(!match.Success||!Version.TryParse(match.Groups[1].Value,out var version)||
                version<=current||best!=null&&version<=best.Version)continue;
            var item=new CollectorRelease(version,0);
            if(item.Tag!=tag.GetString())continue;
            long length=0;
            if(r.TryGetProperty("assets",out var assets)&&assets.ValueKind==JsonValueKind.Array){
                var files=assets.EnumerateArray().Where(a=>a.GetProperty("state").GetString()=="uploaded"&&
                    a.GetProperty("name").GetString()==item.Setup).ToArray();
                if(files.Length==1)length=files[0].GetProperty("size").GetInt64();
            }
            best=item with{Size=length};
        }
        return best;
    }
    internal async Task<CollectorRelease?> Latest(Version current,CancellationToken ct){
        using var doc=JsonDocument.Parse(await Bytes(new Uri(Feed),4*1024*1024,ct));
        return Select(doc.RootElement,current);
    }

    // Build the request from the fixed project and normalized version. Never follow URLs from release notes.
    async Task<HttpResponseMessage> Get(Uri source,CancellationToken ct){
        Uri next=source;
        for(int i=0;i<4;i++){
            using var request=new HttpRequestMessage(HttpMethod.Get,next);
            request.Headers.UserAgent.ParseAdd("MTL-Invoice-Collector/"+Current);
            var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode==HttpStatusCode.OK)return response;
            using(response){
                if(response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.MovedPermanently or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                    throw new HttpRequestException("GitHub",null,response.StatusCode);
                if(source.Host!="github.com"||response.Headers.Location is not {IsAbsoluteUri:true} redirect||
                    redirect.Scheme!="https"||!redirect.IsDefaultPort||redirect.UserInfo!=""||
                    redirect.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"
                        or "github-releases.githubusercontent.com"))throw new InvalidDataException();
                next=redirect;
            }
        }
        throw new InvalidDataException();
    }
    async Task<byte[]> Bytes(Uri url,int limit,CancellationToken ct){
        using var r=await Get(url,ct);
        if(r.Content.Headers.ContentLength>limit)throw new InvalidDataException();
        using var data=new MemoryStream();
        await Copy(r.Content,data,limit,ct);
        return data.ToArray();
    }
    static async Task Copy(HttpContent content,Stream output,long max,CancellationToken ct){
        await using var input=await content.ReadAsStreamAsync(ct);
        var buffer=new byte[81920];
        int n;
        while((n=await input.ReadAsync(buffer,ct))>0){
            if((max-=n)<0)throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0,n),ct);
        }
    }
    // The detached signature authenticates the original .sha256 line, including the versioned filename.
    internal static string Verify(CollectorRelease release,byte[] line,byte[] signature,byte[] key){
        using var signer=ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(key,out int read);
        if(read!=key.Length||signature.Length!=64||
            !signer.VerifyData(line,signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new InvalidDataException();
        var text=Encoding.ASCII.GetString(line);
        if(text.Length<64||text[64..]!="  "+release.Setup+"\n"||!text[..64].All(char.IsAsciiHexDigit))
            throw new InvalidDataException();
        return text[..64];
    }
    static FileStream OpenVerified(VerifiedSetup setup){
        if(!Local.Safe(setup.Path))throw new InvalidDataException();
        var file=new FileStream(setup.Path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            if(file.Length!=setup.Release.Size||!Convert.ToHexString(SHA256.HashData(file))
                .Equals(setup.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            return file;
        }catch{file.Dispose();throw;}
    }
    internal async Task<VerifiedSetup> Stage(CollectorRelease release,CancellationToken ct){
        if(release.Size is <=0 or >MaxSize)throw new InvalidDataException();
        var line=await Bytes(release.Address(".sha256"),512,ct);
        var sig=await Bytes(release.Address(".sig"),64,ct);
        var hash=Verify(release,line,sig,publicKey);
        Local.Private(cache);
        string path=Path.Combine(cache,release.Setup);
        if(!Local.Safe(path))throw new InvalidDataException();
        var setup=new VerifiedSetup(release,path,hash);
        if(File.Exists(path)){
            try{using var existing=OpenVerified(setup);return setup;}catch(InvalidDataException){}
        }
        var part=path+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using var r=await Get(release.Address(""),ct);
            if(r.Content.Headers.ContentLength is long n&&n!=release.Size)throw new InvalidDataException();
            await using(var file=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                await Copy(r.Content,file,release.Size,ct);
            using(OpenVerified(setup with{Path=part})){}
            ct.ThrowIfCancellationRequested();
            File.Move(part,path,true);
            return setup;
        }finally{if(File.Exists(part))File.Delete(part);}
    }
    internal static void Install(VerifiedSetup setup,string folder){
        if(!Installed(folder)||setup.Release.Version<=Current)throw new InvalidOperationException();
        // Keep a read lock from the last digest check through CreateProcess.
        using var held=OpenVerified(setup);
        var info=new ProcessStartInfo(setup.Path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(setup.Path)!};
        foreach(var arg in new[]{"/SP-","/SILENT","/SUPPRESSMSGBOXES","/NORESTART","/NOCLOSEAPPLICATIONS",
            "/NORESTARTAPPLICATIONS","/MTLUPDATE=1","/DIR="+Path.TrimEndingDirectorySeparator(folder)})
            info.ArgumentList.Add(arg);
        using var installer=Process.Start(info)??throw new IOException();
    }
}
