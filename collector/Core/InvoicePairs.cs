using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using MTLInvoice;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Collector;

internal record PdfReceipt(string Digest,Delivery From,DateTime Saved);
internal record PdfAttempt(Delivery From,string State,DateTime At,int Parser=0);
internal record FileState(bool Xml,bool Pdf,bool GetXml,bool GetPdf,string Label,string Reason,bool Review=false){
    internal bool Pair=>Xml&&Pdf;
    internal int Count=>(GetXml?1:0)+(GetPdf?1:0);
}
internal static class InvoicePdf {
    internal const int Parser=2;
    internal const int Max=16*1024*1024;
    internal static List<byte[]> Parts(byte[] data){
        List<byte[]> list=[];
        if(data.Length>Invoice.PackageLimit)throw new InvalidDataException();
        if(!data.AsSpan().StartsWith("PK"u8)){
            if(data.AsSpan().StartsWith("%PDF-"u8)&&data.Length<=Max)list.Add(data);
            return list;
        }
        using var zip=new ZipArchive(new MemoryStream(data,false));
        long remaining=Invoice.PackageLimit;
        if(zip.Entries.Count>200)throw new InvalidDataException();
        foreach(var e in zip.Entries){
            if((remaining-=e.Length)<0)throw new InvalidDataException();
            if(!e.Name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))continue;
            if(e.Length>Max)throw new InvalidDataException();
            using var input=e.Open();
            using var output=new LimitedBuffer((int)e.Length);
            input.CopyTo(output);
            if(output.Length!=e.Length)throw new InvalidDataException();
            list.Add(output.ToArray());
        }
        return list;
    }

    // Parse text locally. Neither the file name nor the order of MIME/ZIP parts proves a match.
    internal static string? Text(byte[] pdf){
        if(pdf.Length>Max)return null;
        try{
            ViettelApiFiles.ValidatePdf(pdf);
            using var doc=PdfDocument.Open(pdf);
            if(doc.NumberOfPages is <1 or >80)return null;
            var page=doc.GetPage(1);
            if(page.Letters.Count>60000)return null;
            string first=ContentOrderTextExtractor.GetText(page);
            if(first.Length>120000)return null;
            // Several providers draw values first and then the static template in a separate layer.
            // Keep a second reading in physical row order, never mix fields across readings.
            var layout=new System.Text.StringBuilder();
            var letters=page.Letters.Where(c=>!string.IsNullOrWhiteSpace(c.Value))
                .OrderByDescending(c=>c.StartBaseLine.Y).ToArray();
            for(int start=0;start<letters.Length;){
                int end=start+1;
                while(end<letters.Length&&letters[start].StartBaseLine.Y-letters[end].StartBaseLine.Y<2.8)end++;
                double last=double.NegativeInfinity;
                foreach(var c in letters[start..end].OrderBy(c=>c.StartBaseLine.X)){
                    if(c.StartBaseLine.X-last>1.5)layout.Append(' ');
                    layout.Append(c.Value);
                    last=c.EndBaseLine.X;
                }
                start=end;
            }
            static string Clean(string raw){
                string clean=Regex.Replace(Mail.Plain(raw),@"\s+"," ");
                return Regex.Replace(clean,@"\b\d(?: \d){9}(?: *- *\d \d \d)?\b",m=>m.Value.Replace(" ",""));
            }
            return Clean(first)+"\f"+Clean(layout.ToString());
        }catch(Exception e) when(e is not OutOfMemoryException){return null;}
    }
    internal static bool Matches(string? text,string key,DateOnly day){
        if(string.IsNullOrEmpty(text))return false;
        try{return text.Split('\f').Any(t=>MatchFields(t,key,day));}
        catch(RegexMatchTimeoutException){return false;}
    }
    static bool MatchFields(string text,string key,DateOnly day){
        var k=JsonSerializer.Deserialize<string[]>(key)!;
        if(k.Length!=5||k.Any(string.IsNullOrWhiteSpace)||!k[4].All(char.IsAsciiDigit))return false;
        const string sep=@"\s*\)?\s*[:#.]?\s*(?:\([^()]{1,38}\)\s*[:#.]?\s*)?";
        string[] Find(string label,string pattern)=>Regex.Matches(text,@"\b(?:"+label+@")\b"+sep+"("+pattern+@")\b",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(300)).Select(m=>m.Groups[1].Value).Distinct().ToArray();
        // The software provider may print its own MST in a footer. Never treat it as the buyer.
        var footer=Regex.Match(text,@"\b(?:tu phan mem|phat hanh boi phan mem|boi phan mem|don vi cung cap (?:giai phap|dich vu|phan mem)|don vi phat trien|cung cap boi|giai phap hoa don dien tu|phan mem hoa don dien tu)\b");
        if(footer.Success&&footer.Index>text.Length/4)text=text[..footer.Index];
        // VNPT may draw the provider and branch header above the invoice itself.
        // Only narrow the MST scan when explicit seller and buyer sections occur in order.
        var whole=text;
        var seller=Regex.Matches(text,@"\bdon vi ban hang\s*(?:\([^)]{1,32}\))?\s*:");
        if(seller.Count==1&&Regex.IsMatch(text[seller[0].Index..],@"\bnguoi mua hang\b"))
            text=text[seller[0].Index..];
        var taxes=Find(@"ma so thue|mst(?:/[^:()]{1,36})?|tax code|tax id",@"\d{10}(?:-\d{3})?");
        if(taxes.Length is <1 or >2)return false;
        bool buyerFirst=Regex.IsMatch(text[..text.IndexOf(taxes[0],StringComparison.Ordinal)],@"\b(?:nguoi mua hang|buyer|purchaser)\b.{0,165}$");
        if(taxes[0]!=k[1]||taxes.Length==2&&taxes[1]!=k[0]){
            if(!buyerFirst||taxes.Length!=2||taxes[0]!=k[0]||taxes[1]!=k[1])return false;
        }
        text=whole;
        // Parenthesized translations can overlap a duplicate label on the form.
        text=Regex.Replace(text,@"\bky hieu\s*\(\([^0-9]{1,32}?\)\s*:\s*(?=\d[a-z])","ky hieu: ");
        var serials=Find(@"ky hieu(?: hoa don)?|serial(?: no)?|series",@"[a-z0-9/-]{4,22}");
        var forms=Find(@"mau so(?: hoa don)?|form(?: no)?",@"\d+(?:/\d+)?");
        var numbers=Find(@"so hoa don|(?<!mau )so(?=\s*(?:[:#]|\((?:invoice )?(?:no|number)\b))|invoice no|(?<!\()no(?=[.:])|invoice number",@"\d{1,8}(?![/.-]\d)");
        string form=k[2].ToLowerInvariant(),series=k[3].ToLowerInvariant();
        if(serials.Length!=1||serials[0]!=form+series&&!(serials[0]==series&&forms.Length==1)
           ||forms.Any(x=>x.Split('/')[0]!=form)||numbers.Length==0||numbers.Any(x=>x.TrimStart('0')!=k[4].TrimStart('0')))return false;
        var date=Regex.Match(text,@"\bngay\s*(?:\(date\))?\s*(\d{1,2})\s*(?:[/.-]|thang\s*(?:\(month\))?)\s*(\d{1,2})\s*(?:[/.-]|nam\s*(?:\(year\))?)\s*(\d{4})\b");
        return !date.Success||int.Parse(date.Groups[1].Value)==day.Day&&int.Parse(date.Groups[2].Value)==day.Month&&int.Parse(date.Groups[3].Value)==day.Year;
    }
}

internal sealed partial class IncomingLedger {
    internal const string Available="Thư có liên kết. Chọn Tải bù để kiểm tra tại cổng.",
        DirectXml="Chưa nhận được PDF từ liên kết VNPT. Kiểm tra thư gốc hoặc xin nhà cung cấp gửi PDF.",
        TimedOut="Cổng tra cứu phản hồi chậm hoặc chưa có nút tải PDF. Thử lại sau hoặc kiểm tra thư gốc.",
        Only="Nguồn chỉ cung cấp XML",Blocked="Tải liên kết đang tắt",Retry="Chưa lấy được PDF. Kiểm tra mạng, phiên và hạn liên kết.",
        Unclear="Không xác định duy nhất PDF khớp XML. Đối chiếu thư gốc.",Lost="Không tìm thấy đúng thư gốc. Kiểm tra đồng bộ hộp thư.";
    internal Purchase? ByHash(string digest)=>hashes.GetValueOrDefault(digest);
    internal string PdfPath(Purchase f){
        if(f.Pdf==null||!Regex.IsMatch(f.Pdf.Digest,@"\A[A-F0-9]{64}\z"))throw new Stop("Chưa có PDF đã kiểm tra.");
        _=Location(f);
        var path=Path.Combine(plan.Root,"PDF",f.Hash+"-"+f.Pdf.Digest+".pdf");
        if(!Local.Safe(path))throw new Stop("Đường dẫn PDF không an toàn.");
        return path;
    }
    readonly HashSet<(string Hash,string Pdf)> checkedPairs=[];
    internal string VerifiedPath(string hash,bool pdf){
        var f=hashes[hash];
        Verified(f);
        if(!pdf)return Location(f);
        if(keys[f.Key]!=1)throw new Stop(Unclear);
        var path=PdfPath(f);
        if(!File.Exists(path)||new FileInfo(path).Length>InvoicePdf.Max)throw new Stop("PDF không còn trong kho.");
        byte[] data=File.ReadAllBytes(path);
        var pair=(f.Hash,f.Pdf!.Digest);
        if(Mail.Hash(data)!=f.Pdf.Digest||!checkedPairs.Contains(pair)&&!InvoicePdf.Matches(InvoicePdf.Text(data),f.Key,f.Date))
            throw new Stop("PDF bị đổi hoặc không khớp hóa đơn.");
        checkedPairs.Add(pair);
        return path;
    }
    internal bool CanRead(Delivery o,bool pdf){
        var b=plan.Boxes.FirstOrDefault(b=>b.Enabled&&b.Id==(o.ConnectionId??o.Box));
        if(b==null||o.Message=="source"||string.IsNullOrEmpty(o.Message))return false;
        if(b.Server!=null&&(!book.Messages.TryGetValue(o.Message,out var m)||m.Connection!=b.Id||
            m.Folder!=b.Server.Folder||string.IsNullOrEmpty(m.Fingerprint)||m.Received==null))return false;

        if(o.LinkHash!=""&&(!(b.Follow??plan.Links)||o.Discovered&&!Permitted(o.Sender,o.Host)))return false;
        return true;
    }
    internal FileState Status(Purchase f,bool? xml=null){
        if(xml==null)try{Verified(f);xml=true;}catch(Exception){xml=false;}
        bool source=f.Origins.Any(o=>CanRead(o,false));
        if(xml!=true)return new(false,false,source&&!File.Exists(Location(f)),false,"Thiếu XML","Kiểm tra lại bản XML gốc trước khi mở tệp.",true);
        if(keys[f.Key]!=1)return new(true,false,false,false,"Cần kiểm tra",Unclear,true);
        if(f.Pdf!=null){
            try{VerifiedPath(f.Hash,true);return new(true,true,false,false,"Đủ tệp","XML và PDF khớp định danh và mã băm.");}
            catch(Exception){return new(true,false,false,source,"Lỗi PDF","Tệp bị mất hoặc thay đổi. Lấy lại từ nguồn đã xác minh.",true);}
        }
        string reason=f.Attempts.LastOrDefault()?.State??"";
        bool can=f.Origins.Any(o=>CanRead(o,true)&&f.Attempts.LastOrDefault(x=>SameReceipt(x.From,o)) is not
            ({State:Only} or {State:Unclear,Parser:InvoicePdf.Parser}));
        if(reason is Blocked or NewPortal.NeedPermission){
            var o=f.Attempts.Last().From;
            can=plan.Boxes.Any(b=>b.Id==(o.ConnectionId??o.Box)&&b.Enabled&&(b.Follow??plan.Links))&&(!o.Discovered||Permitted(o.Sender,o.Host));
        }
        return new(true,false,false,can,reason switch{
            ""=>"Chưa kiểm tra PDF",Only when !can=>"Chỉ có XML",Unclear=>"Cần kiểm tra",_=>"Thiếu PDF"},
            reason==""?(source?"Kiểm kê và truy lại thư gốc.":"Chưa có nguồn đang bật."):reason,reason is Unclear or Retry or TimedOut or DirectXml or Lost);
    }
    internal void Attempt(Purchase f,Delivery o,string state){
        if(f.Pdf!=null&&Status(f).Pair)return;
        if(f.Attempts.LastOrDefault(x=>SameReceipt(x.From,o)) is {Parser:InvoicePdf.Parser} last&&last.State==state)return;
        f.Attempts.Add(new(o,state,DateTime.Now,InvoicePdf.Parser));
        Commit();
    }
    internal bool FollowUp(MailRun run,List<byte[]> parts,Delivery o){
        if(parts.Count==0||o.Sender=="")return false;
        var pdfs=parts.Select(p=>InvoicePdf.Text(p)).Where(t=>t!=null&&t.Contains(plan.Tax)).ToArray();
        var targets=book.Invoices.Where(f=>f.Origins.Any(a=>a.Sender==o.Sender)&&
            pdfs.Any(t=>InvoicePdf.Matches(t,f.Key,f.Date))).ToArray();
        if(targets.Length==0)return false;
        Pair(run,targets,parts,o,"");
        return targets.All(x=>Status(x).Pair);
    }
    internal void RecoverPdf(Purchase file,MailRun run){
        if(file.Pdf!=null||!Status(file).Xml||keys[file.Key]!=1)return;
        var dir=Path.Combine(plan.Root,"PDF");
        if(!Local.Safe(dir)||!Directory.Exists(dir))return;
        var matches=Directory.EnumerateFiles(dir,file.Hash+"-*.pdf").Take(2).ToArray();
        if(matches.Length!=1||!Local.Safe(matches[0])||file.Origins.Count==0)return;
        var name=Path.GetFileName(matches[0]);
        if(new FileInfo(matches[0]).Length>InvoicePdf.Max)return;
        var bytes=Files.Read(matches[0],InvoicePdf.Max);
        if(name!=file.Hash+"-"+Mail.Hash(bytes)+".pdf"||!InvoicePdf.Matches(InvoicePdf.Text(bytes),file.Key,file.Date))return;
        Pair(run,[file],[bytes],file.Origins[0] with{Source="Kiểm kê PDF trên máy"},"");
    }
    internal void Pair(MailRun run,IEnumerable<Purchase> candidates,IEnumerable<byte[]> parts,Delivery o,string fallback){
        var pending=candidates.DistinctBy(x=>x.Hash).Where(x=>!Status(x).Pair).ToArray();
        if(pending.Length==0)return;
        var pdfs=parts.DistinctBy(Mail.Hash).Select(b=>(Bytes:b,Text:InvoicePdf.Text(b))).ToArray();
        foreach(var f in pending){
            run.Files.Add(f.Hash);
            if(!Status(f).Xml)continue;
            var matches=pdfs.Where(x=>InvoicePdf.Matches(x.Text,f.Key,f.Date)).ToArray();
            if(matches.Length!=1||keys[f.Key]!=1){
                if(fallback!=""||pdfs.Length!=0)Attempt(f,o,pdfs.Length!=0?Unclear:fallback);
                continue;
            }
            Verified(f);
            var bytes=matches[0].Bytes;
            string digest=Mail.Hash(bytes);
            var prior=f.Pdf;
            f.Pdf=new(digest,o,DateTime.Now);
            try{
                var path=PdfPath(f);
                Local.Private(Path.GetDirectoryName(path)!);
                if(File.Exists(path)&&Mail.Hash(Files.Read(path,InvoicePdf.Max))!=digest)
                    File.Move(path,path+"."+Guid.NewGuid().ToString("N")+".invalid");
                if(!File.Exists(path))Local.Atomic(path,bytes,false);
                VerifiedPath(f.Hash,true);
                f.Attempts.Add(new(o,"Đã lưu PDF",DateTime.Now));
                Commit();run.PdfAdded++;
            }catch{f.Pdf=prior;throw;}
        }
    }
}
