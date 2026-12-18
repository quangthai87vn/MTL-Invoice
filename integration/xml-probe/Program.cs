using Microsoft.Playwright;
using MTLInvoice;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json;
using System.Xml;

// Probe the shipped web DLL without starting any application service.
var app = typeof(Invoice).Assembly;
var read = app.GetType("MTLInvoice.Web.ParsedBill", true)!.GetMethod("Read")!;
var unpack = app.GetType("MTLInvoice.Web.Receiver", true)!.GetMethod("Unpack", BindingFlags.NonPublic|BindingFlags.Static)!;
object Parse(byte[] b, string tax, bool confirm) => read.Invoke(null,[b,tax,confirm])!;
string State(byte[] b, string tax, bool confirm = false) => (string)Field(Parse(b,tax,confirm),"State")!;
static object? Field(object row,string name) => row.GetType().GetProperty(name)!.GetValue(row);
static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }

if(args is ["--verify",var taxId])
{
    // Trusted operator input only, base64 documents via stdin. No XML, certificate or URL output.
    while(Console.ReadLine() is { } line)
    {
        var bytes=Convert.FromBase64String(line);
        var parsed=Parse(bytes,taxId,false);
        var bill=Field(parsed,"Bill");
        var hash=Convert.ToHexString(SHA256.HashData(bytes));
        Console.WriteLine(JsonSerializer.Serialize(new {
            sha=hash[..16], state=Field(parsed,"State"), preview=State(bytes,taxId,true),
            key=Field(parsed,"BusinessKey"), currency=Field(parsed,"Currency"),
            net=bill==null ? null : Field(bill,"Net"), vat=bill==null ? null : Field(bill,"Vat"),
            gross=bill==null ? null : Field(bill,"Total"), lines=bill==null ? 0 : ((Array)Field(bill,"Items")!).Length,
            signatures=bytes.AsSpan().StartsWith("%PDF"u8) ? [] : CheckSignatures(bytes)
        }));
    }
    return;
}

const string text="<HDon><DLHDon><TTChung><SHDon>001</SHDon><KHMSHDon>1</KHMSHDon><KHHDon>C26MAB</KHHDon><NLap>2026-09-02</NLap></TTChung><NDHDon><NBan><MST>8020011111</MST></NBan><NMua><MST>0012345678</MST></NMua><DSHHDVu><HHDVu><ThTien>100</ThTien></HHDVu></DSHHDVu><TToan><TgTCThue>100</TgTCThue><TgTThue>8</TgTThue><TgTTTBSo>108</TgTTTBSo><TgTTTBChu>Một trăm lẻ tám đồng.</TgTTTBChu></TToan></NDHDon></DLHDon></HDon>";
byte[] Xml(string raw) => Encoding.UTF8.GetBytes(raw);
const string buyer="0012345678";
Check(State(Xml(text),buyer)=="Review" && State(Xml(text),buyer,true)=="Accepted","manual VND only");
Check(State(Xml(text),"1111111111",true)=="Quarantine","wrong buyer");
foreach(var invalid in new[]{text.Replace("đồng.","đô la."),text.Replace("đồng.","USD đồng."),text.Replace("C26M","C26T"),
    text.Replace("108","109"),text.Replace(">100</ThTien",">50</ThTien"),text.Replace("</TTChung>","<TGia>2</TGia></TTChung>"),
    text.Replace("</TTChung>","<DVTTe>USD</DVTTe></TTChung>"),text.Replace("</TTChung>","<DVTTe/></TTChung>")})
    Check(State(Xml(invalid),buyer,true)!="Accepted","unsafe override");
var original=Xml(text.Replace("</TTChung>","<DVTTe>VND</DVTTe></TTChung>"));
Check(State(original,buyer)=="Accepted","original");
var pdf="%PDF-1.7 test"u8.ToArray();
List<byte[]> Files(byte[] b,bool portal=true) => (List<byte[]>)unpack.Invoke(null,[b,portal])!;
Check(Files(pdf).Count==0 && Files(pdf,false).Count==1 && Files("<html/>"u8.ToArray()).Count==0,"portal rejection");
var zip=new MemoryStream();
using(var z=new ZipArchive(zip,ZipArchiveMode.Create,true))
{
    using(var bad=z.CreateEntry("preview.xml").Open())bad.Write(pdf);
    using(var good=z.CreateEntry("invoice.xml").Open())good.Write(original);
}
Check(Files(zip.ToArray()).Single().SequenceEqual(original),"mixed ZIP");
Console.WriteLine("PASS currency safeguards, XML, PDF, HTML, mixed ZIP");
await using var browser=new PortalBrowser();
await browser.CheckEdgeAsync(default);
var chromium=(IBrowser)typeof(PortalBrowser).GetField("_browser",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(browser)!;
var download=typeof(PortalBrowser).GetMethod("Download",BindingFlags.NonPublic|BindingFlags.Instance)!;
var site=Portal.Identify("https://meinvoice.vn/tra-cuu/?sc=MockOnly")!;
foreach(var scenario in new[]{"preview","mixed","zip","pdf-only"})
{
    var ctx=await chromium.NewContextAsync(new(){AcceptDownloads=true,ServiceWorkers=ServiceWorkerPolicy.Block});
    var payload=Convert.ToBase64String(scenario=="zip"?zip.ToArray():original);
    var html="""
      <body><script>
      function send(encoded,name) {
        const a=document.createElement('a');
        a.href=URL.createObjectURL(new Blob([Uint8Array.from(atob(encoded), c=>c.charCodeAt(0))],{type:'application/octet-stream'}));
        a.download=name;document.body.append(a);a.click();
      }
      const mode="MODE";
      if(mode==='preview')send(btoa('%PDF-1.4 mock'),'preview.pdf');
      function choose(){
        if(mode==='mixed'||mode==='pdf-only')send(btoa('%PDF-1.7 mock'),'invoice.xml');
        if(mode!=='pdf-only')setTimeout(()=>send('PAYLOAD','invoice.bin'),150);
      }
      </script>
      <button id="menu" onmouseover="document.querySelector('#xml').hidden=false">Tải hóa đơn</button>
      <button hidden id="xml" onclick="choose()">Tải hóa đơn dạng XML</button></body>
      """.Replace("MODE",scenario).Replace("PAYLOAD",payload);
    await ctx.RouteAsync("**/*",route=>route.FulfillAsync(new(){Status=200,ContentType="text/html; charset=utf-8",Body=html}));
    try
    {
        var result=await ((Task<byte[]>)download.Invoke(browser,[ctx,site])!).WaitAsync(TimeSpan.FromSeconds(36));
        Check(scenario!="pdf-only" && Files(result).Single().SequenceEqual(original),"wrong download: "+scenario);
    }
    catch(InvalidDataException) when (scenario=="pdf-only") {}
    finally {await ctx.CloseAsync();}
    Console.WriteLine("PASS offline Chromium MISA "+scenario);
}

static List<string> CheckSignatures(byte[] bytes)
{
    using var reader=XmlReader.Create(new MemoryStream(bytes),new XmlReaderSettings{
        XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=16*1024*1024});
    var doc=new XmlDocument {PreserveWhitespace=true,XmlResolver=null};
    doc.Load(reader);
    List<string> results=[];
    foreach(XmlElement node in doc.GetElementsByTagName("Signature",SignedXml.XmlDsigNamespaceUrl))
    {
        var role=node.ParentNode!.LocalName;
        try
        {
            var sx=new InvoiceSignedXml(doc) {Resolver=XmlResolver.ThrowingResolver};
            sx.LoadXml(node);
            bool coversInvoice=false;
            foreach(Reference r in sx.SignedInfo!.References)
            {
                if(r.Uri is not {Length:>1} id || id[0]!='#')throw new InvalidDataException();
                var target=sx.GetIdElement(doc,id[1..]) ?? throw new InvalidDataException();
                if(target.LocalName=="DLHDon" && doc.GetElementsByTagName("DLHDon","*").Count==1) coversInvoice=true;
            }
            var certNode=node.GetElementsByTagName("X509Certificate",SignedXml.XmlDsigNamespaceUrl);
            if(!coversInvoice || certNode.Count!=1)throw new InvalidDataException();
            using var cert=X509CertificateLoader.LoadCertificate(Convert.FromBase64String(certNode[0]!.InnerText));
            results.Add(role+(sx.CheckSignature(cert,true)?":ok":":not-verified"));
        }
        catch(Exception e) when(e is CryptographicException or InvalidDataException or FormatException or ArgumentException)
        { results.Add(role+":not-verified"); }
    }
    return results;
}

// Some issuers use numeric-leading GUIDs in an unqualified Id attribute.
// Resolve only same-document, unique literal IDs (never XPath or an external URI).
sealed class InvoiceSignedXml(XmlDocument document) : SignedXml(document)
{
    public override XmlElement? GetIdElement(XmlDocument? doc, string idValue)
    {
        if (doc == null || string.IsNullOrWhiteSpace(idValue)) return null;
        XmlElement? result = null;
        foreach (XmlElement el in doc.GetElementsByTagName("*"))
        {
            foreach (XmlAttribute attr in el.Attributes)
            {
                if (attr.LocalName is not ("Id" or "ID" or "id") || attr.Value != idValue) continue;
                if (result != null || attr.NamespaceURI.Length != 0) throw new InvalidDataException();
                result = el;
            }
        }
        return result;
    }
}
