using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MimeKit;
using MTLInvoice;

namespace Collector;

internal static class NewPortal {
    internal const string Label="Cổng mới";
    internal const string NeedPermission="Cổng tra cứu mới. Kiểm tra địa chỉ trong Danh bạ → Cổng tra cứu trước khi cho phép.";
    internal const string Unsupported="Cổng chưa trả XML trực tiếp. Kiểm tra thư gốc hoặc yêu cầu bên bán gửi XML.";
    internal static string Sender(MimeMessage message){
        var list=message.From.Mailboxes.Take(2).ToArray();
        if(list.Length!=1)return "";
        var from=list[0].Address.Trim().ToLowerInvariant();
        return from.Length<=254&&Regex.IsMatch(from,@"\A[a-z0-9.!#$%&'*+/=?^_\x60{|}~-]{1,64}@[a-z0-9.-]+\.[a-z]{2,63}\z")?from:"";
    }
    static bool Valid(Uri u){
        if(!u.IsAbsoluteUri||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!=""||u.OriginalString.Length>4096||
           u.HostNameType!=UriHostNameType.Dns||u.IsLoopback||!u.IdnHost.Contains('.')||u.IdnHost.EndsWith('.'))return false;
        var host=u.IdnHost;
        return !Regex.IsMatch(host,@"(?:^|\.)(?:localhost|internal|local|lan|home|arpa|onion|invalid)$")&&
            !host.Contains("xn--")&&!host.Contains("..")&&Regex.IsMatch(host,@"^[a-z0-9.-]+\.[a-z]{2,63}$");
    }
    static IEnumerable<(string Address,string Label)> Anchors(string html){
        var doc=new HtmlDocument();doc.LoadHtml(html);
        foreach(var a in doc.DocumentNode.Descendants("a").Take(150))
            yield return (WebUtility.HtmlDecode(a.GetAttributeValue("href","")),WebUtility.HtmlDecode(a.InnerText));
    }
    internal static Portal[] Discover(MimeMessage mail,Letter letter,bool known,Func<string,bool> seenHost){
        var links=new List<(string Address,string Label)>();
        if(mail.HtmlBody is {Length:>0 and <=2_000_000} html)links.AddRange(Anchors(html));
        var body=mail.TextBody??"";
        if(body.Length<=2_000_000)
            foreach(Match m in Regex.Matches(body,"""https://[^\s<>"']+""",RegexOptions.IgnoreCase).Take(150))
                links.Add((m.Value.TrimEnd('.',',',')'),""));
        if(links.Count==0)return [];
        var context=Mail.Plain(letter.Subject+" "+Regex.Replace(body[..Math.Min(4096,body.Length)],@"https?://\S+",""));
        bool invoice=Regex.IsMatch(context,@"\b(?:hoa\s*don|hd\s*dt|invoice)\b");
        var result=new List<Portal>();
        foreach(var (href,label) in links){
            if(!Uri.TryCreate(href,UriKind.Absolute,out var u)||!Valid(u)||Portal.Identify(href)!=null)continue;
            if(Regex.IsMatch(u.IdnHost,@"(?:^|\.)(?:meinvoice\.vn|ehoadon\.vn|matbao\.in|ehoadondientu\.com|easyinvoice\.com\.vn|vnpt-invoice\.com\.vn)\."))continue;
            string path=u.AbsolutePath.ToLowerInvariant();
            string hint=Regex.Replace(Mail.Plain(label[..Math.Min(300,label.Length)]),@"\s+"," ");
            if(Regex.IsMatch(path+" "+hint,"unsubscribe|optout|logout|huy dang ky|quang cao|khuyen mai|tracking"))continue;
            bool explicitLink=Regex.IsMatch(hint,@"(?:tra cuu|tai|xem|download|view).{0,30}(?:hoa don|invoice|xml|pdf|hddt)");
            bool route=Regex.IsMatch(u.IdnHost+path,@"hoa[-_]?don|invoice|tra[-_]?cuu|hddt|\.xml$");
            bool specific=u.Query.Length>1||u.Fragment.Length>1||Regex.IsMatch(path,@"\d|\.xml$|/[\w-]{8,}/?$");
            bool familiar=seenHost(u.IdnHost)||known&&Regex.IsMatch(path,"download|document|lookup|view");
            if(!(explicitLink||specific&&invoice&&(route||familiar)))continue;
            if(!result.Any(p=>p.Url.AbsoluteUri==u.AbsoluteUri))result.Add(new(Label,u,[u.IdnHost]));
            if(result.Count==5)break;
        }
        return result.ToArray();
    }

    // All generic downloads use an exact host, public IPv4 and TLS. No cookies, login, script or automatic redirects.
    internal static bool Public(IPAddress ip){
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=ip.GetAddressBytes();
        return b[0] is not (0 or 10 or 127)&&b[0]<224&&
            !(b[0]==100&&b[1] is >=64 and <=127)&&!(b[0]==169&&b[1]==254)&&
            !(b[0]==172&&b[1] is >=16 and <=31)&&!(b[0]==192&&(b[1]==168||b[1]==0&&b[2] is 0 or 2))&&
            !(b[0]==192&&b[1]==88&&b[2]==99)&&!(b[0]==198&&(b[1] is 18 or 19||b[1]==51&&b[2]==100))&&
            !(b[0]==203&&b[1]==0&&b[2]==113)&&!ip.Equals(IPAddress.Parse("168.63.129.16"));
    }
    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext target,CancellationToken token){
        if(target.DnsEndPoint.Port!=443)throw new IOException();
        var addresses=await Dns.GetHostAddressesAsync(target.DnsEndPoint.Host,AddressFamily.InterNetwork,token);
        if(addresses.Length==0||!addresses.All(Public))throw new IOException();
        var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
        try{
            await socket.ConnectAsync(addresses,443,token);
            return new NetworkStream(socket,true);
        }catch{socket.Dispose();throw;}
    }
    internal static async Task<byte[]> Download(Portal site,CancellationToken token,bool pdf=false){
        using var handler=new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,ConnectCallback=Connect,
            ConnectTimeout=TimeSpan.FromSeconds(12),MaxResponseHeadersLength=48};
        using var http=new HttpClient(handler);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        return await Read(site.Url,http,timeout.Token,pdf);
    }
    internal static async Task<byte[]> Read(Uri initial,HttpClient http,CancellationToken token,bool pdf=false){
        if(!Valid(initial))throw new InvalidDataException();
        var current=initial;
        for(int step=0;step<2;step++){
            using var response=await http.GetAsync(current,HttpCompletionOption.ResponseHeadersRead,token);
            if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength>Invoice.PackageLimit)throw new InvalidDataException();
            using var buffer=new LimitedBuffer(Invoice.PackageLimit);
            using var stream=await response.Content.ReadAsStreamAsync(token);
            var block=new byte[65536];
            int n;
            while((n=await stream.ReadAsync(block,token))>0)buffer.Write(block,0,n);
            var data=buffer.ToArray();
            if(pdf?InvoicePdf.Parts(data).Count>0:Invoice.Unpack(data).Count>0)return data;
            if(step!=0||data.Length>2_000_000||response.Content.Headers.ContentType?.MediaType!="text/html")break;
            var next=Anchors(Encoding.UTF8.GetString(data)).Where(a=>Regex.IsMatch(a.Label,pdf?@"\bPDF\b":@"\bXML\b",RegexOptions.IgnoreCase))
                .Select(a=>Uri.TryCreate(initial,a.Address,out var u)?u:null).OfType<Uri>()
                .Where(u=>Valid(u)&&u.IdnHost==initial.IdnHost&&u!=initial).Distinct().Take(2).ToArray();
            if(next.Length!=1)break;
            current=next[0];
        }
        throw new InvalidDataException();
    }
}
