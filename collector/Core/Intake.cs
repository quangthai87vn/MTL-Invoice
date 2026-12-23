using System.IO.Compression;
using System.Text.Json;
using System.Xml;

namespace Collector;

public static class Publisher
{
    public static Uri Validate(string address)
    {
        if(!Uri.TryCreate(address,UriKind.Absolute,out var uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
           !(uri.Host=="sinvoice.viettel.vn" || uri.Host.EndsWith(".sinvoice.viettel.vn",StringComparison.Ordinal) ||
             uri.Host=="vinvoice.viettel.vn") || uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="" ||
           !System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath,@"^/(?:[a-zA-Z0-9_-]{1,28}/?){0,4}$",System.Text.RegularExpressions.RegexOptions.NonBacktracking) ||
           System.Text.RegularExpressions.Regex.IsMatch(address,"tra-?cuu|lookup|search-invoice|verify|token|password",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new Stop("Nhập cổng doanh nghiệp HTTPS S-Invoice đã xác nhận, không kèm liên kết tra cứu, truy vấn hay mã phiên.");
        return uri;
    }
}
public sealed partial class Store
{
    // Runs and wanted already keep JSON. No DDL or rewriting old profiles/documents.
    Dictionary<string,Row?> Seen(Scope s)
    {
        var seen=new Dictionary<string,Row?>();
        var scope=History().Where(r=>r.Scope.Tax==s.Tax && r.Scope.Provider==s.Provider).Select(x=>x.Id).ToHashSet();
        foreach(var row in Query("""
            SELECT a.run,a.hash,w.rowdata FROM receipts a LEFT JOIN wanted w ON w.run=a.run AND w.k=a.k
            JOIN docs d ON d.hash=a.hash AND d.k=a.k AND d.tax=$0 WHERE a.k<>'' ORDER BY a.rowid
            """,r=>(id:r.GetString(0),hash:r.GetString(1),data:r.IsDBNull(2)?null:r.GetString(2)),s.Tax))
        {
            if(!scope.Contains(row.id))continue;
            var src=row.data==null?null:JsonSerializer.Deserialize<Row>(row.data);
            if(!seen.ContainsKey(row.hash) || src?.Source is "normal" or "cash" or "viettel" ||
               (src?.Source=="statement" && (src.Hold!="" || seen[row.hash]?.Source=="statement")))seen[row.hash]=src;
        }
        return seen;
    }
    public List<string> Origins(string tax,string hash)=>Query("""
        SELECT DISTINCT r.scope FROM receipts a JOIN runs r ON a.run=r.id
        JOIN docs d ON d.tax=$0 AND d.hash=a.hash AND d.k=a.k WHERE a.hash=$1 AND a.k<>''
        """,r=>JsonSerializer.Deserialize<Scope>(r.GetString(0))!,tax,hash)
        .Where(s=>s.Tax==tax).Select(s=>s.Provider+" · "+s.Channel).Distinct().ToList();

    public static string Compare(Money? source,Money actual)
    {
        if(source==null)return "";
        var why=new List<string>();
        if(source.Currency=="" && (source.Net!=null||source.Vat!=null||source.Paid!=null))why.Add("thiếu tiền tệ để so");
        else if(source.Currency!=""&&source.Currency!=actual.Currency)why.Add("loại tiền");
        else{
            if(source.Net.HasValue&&source.Net!=actual.Net)why.Add("trước thuế");
            if(source.Vat.HasValue&&source.Vat!=actual.Vat)why.Add("thuế GTGT");
            if(source.Paid.HasValue&&source.Paid!=actual.Paid)why.Add("thanh toán");
        }
        if(source.Lines>=0&&source.Lines!=actual.Lines)why.Add("số dòng");
        return why.Count==0?"":"Bảng kê khác XML · "+string.Join(", ",why);
    }
    public Preview Inspect(Entry e)
    {
        if(e.Path==""||!Intact(e.Path,e.Hash))throw new Stop("Không có bản gốc toàn vẹn.");
        var b=Reader.Parse(Files.Read(Full(e.Path),Files.XmlMax),out var detail);
        if(b.Identity.Key!=e.Row.Key)throw new Stop("Khóa không khớp.");
        return detail;
    }
    public List<Entry> PreviewRows(Run run)
    {
        return Check(run);
    }
    public List<Entry> Conflicts(Run run,Entry e)=>Docs(run.Scope.Tax).Where(d=>d.Key==e.Row.Key&&d.Bill!=null)
        .Select(d=>new Entry(d.Bill!.Identity,"Xung đột",string.Join(", ",Origins(run.Scope.Tax,d.Hash)),d.Hash,d.Rel,d.Bill.Amounts,d.Bill.Related){Type=d.Bill.Kind}).ToList();

    static string? Attachment(byte[] b,string ext)
    {
        if(Files.Pdf(b))return "PDF đính kèm";
        if(ext is ".p7s" or ".p7m" or ".sig" or ".cer")return "Chữ ký rời";
        if(Files.Zip(b))throw new Stop("ZIP lồng không được phép.");
        if(ext!="" && ext!=".xml" && ext!=".dat")return "Tệp phụ";
        try{
            using var rdr=XmlReader.Create(new MemoryStream(b,false),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Files.XmlMax});
            string first=""; bool invoice=false;int count=0;
            while(rdr.Read()){
                if(rdr.Depth>64||++count>350000)throw new Stop("XML vượt giới hạn.");
                if(rdr.NodeType!=XmlNodeType.Element)continue;
                if(first=="")first=rdr.LocalName;
                if(rdr.LocalName=="DLHDon")invoice=true;
            }
            if(invoice)return null;
            if(first is "Signature" or "Signatures" or "DSCKS")return "Chữ ký rời";
            if(first.StartsWith("TBao")||first is "TDiep" or "ThongBao" or "Notification")return "Thông báo";
            if(first is "HDon" or "Invoice")return null;
            return "Tài liệu khác";
        }catch(XmlException){return null;}
    }
    static List<(byte[] Data,string Ext)> Parts(byte[] data)
    {
        if(data.Length>Files.SourceMax)throw new Stop("Gói vượt 128 MiB.");
        using var z=new ZipArchive(new MemoryStream(data,false),ZipArchiveMode.Read);
        if(z.Entries.Count is 0 or >500)throw new Stop("Số mục ZIP không hợp lệ.");
        var result=new List<(byte[],string)>();long remaining=Files.SourceMax;
        foreach(var e in z.Entries)
        {
            var name=e.FullName.Normalize().Replace('\\','/');
            var p=name.TrimEnd('/').Split('/');
            if(p.Length>5||p.Any(v=>v.Length==0||v.EndsWith('.')||v.EndsWith(' ')||v.Contains(':')||v.Any(char.IsControl))
                || (e.ExternalAttributes>>16&0xf000)==0xa000)throw new Stop("Từ chối đường dẫn ZIP.");
            if(name.EndsWith('/')&&e.Length==0)continue;
            if(e.Length>Files.XmlMax||e.Length>remaining)throw new Stop("Vượt giới hạn giải nén hoặc mục đơn.");
            using var raw=e.Open();
            byte[] item=new byte[(int)e.Length];
            raw.ReadExactly(item);
            if(raw.ReadByte()!=-1 || (remaining-=item.Length)<0)throw new Stop("Sai kích thước giải nén.");
            if(Files.Zip(item))throw new Stop("Không mở ZIP lồng.");
            // No extraction by file name, even two entries with identical full paths are independent.
            result.Add((item,Path.GetExtension(name).ToLowerInvariant()));
        }
        if(result.Count==0)throw new Stop("Gói không có tệp.");
        return result;
    }
    void Ingest(Run run,byte[] data,IReadOnlyDictionary<string,Row>? selected,int attempt)
    {
        bool packed=Files.Zip(data);List<(byte[] Data,string Ext)> chunks;
        try{chunks=packed?Parts(data):[(data,"")];}
        catch(Exception ex)when(ex is InvalidDataException or Stop or IOException or NotSupportedException or ArgumentException){
            Hold(run,data,ex is Stop?ex.Message:"ZIP hỏng hoặc có định dạng không hỗ trợ.",attempt);return;
        }
        bool archive=false;
        foreach(var (item,ext) in chunks)
        {
            string? extra;
            try{extra=Attachment(item,ext);}catch(Stop ex){extra=ex.Message;}
            if(extra!=null){
                archive=true;
                if(!packed)Hold(run,item,extra,attempt);
                else Log(run.Id,"",Files.Sha(item),extra,attempt);
            }else Accept(run,item,selected,attempt);
        }
        if(packed&&archive){
            if(run.Scope.Mode=="Web")SaveSalesPdfs(run,chunks.Select(c=>c.Data));
            var hash=Files.Sha(data);
            var rel=Path.Combine(run.Scope.Provider,run.Scope.Tax,"Goi-goc",hash+".bin");
            if(!File.Exists(Full(rel)))Files.Atomic(Full(rel),data);
            if(!Intact(rel,hash))throw new Stop("Gói gốc không khớp mã băm.");
            Log(run.Id,"",hash,"Gói gốc có tệp kèm",attempt);
        }
    }
    public static bool IsExtra(Receipt r)=>r.Reason is "PDF đính kèm" or "Tệp phụ" or "Chữ ký rời" or "Thông báo" or "Tài liệu khác" or "Gói gốc có tệp kèm";
    public Run Import(Scope s,IEnumerable<string> paths,Row[]? statement,bool onlyNew,CancellationToken ct)
    {
        var run=Start(s with {Mode="File"});
        try{
            var expected=statement?.ToDictionary(r=>r.Key);
            if(expected!=null){
                if(expected.Count==0 || expected.Values.Any(r=>!r.Valid||!s.Includes(r)))throw new Stop("Bảng kê trống hoặc ngoài kỳ, sai MST, mẫu hoặc ký hiệu.");
                Expect(run.Id,expected.Values);
            }
            var pdfs=new List<byte[]>();
            long budget=Files.SourceMax;
            foreach(var file in paths){
                ct.ThrowIfCancellationRequested();
                try{
                    var bytes=Files.Read(file);
                    if(!Files.Pdf(bytes))Receive(run,bytes,expected);
                    if(Files.Zip(bytes)||Files.Pdf(bytes)){
                        foreach(var part in InvoicePdf.Parts(bytes)){
                            if((budget-=part.Length)<0)throw new Stop("Quá nhiều PDF. Chọn theo từng lô nhỏ hơn.");
                            pdfs.Add(part);
                        }
                    }
                }
                catch(Exception ex) when(ex is InvalidDataException or NotSupportedException){Log(run.Id,"","","Không đọc được tệp đính kèm.");}
                catch(Stop e){Log(run.Id,"","",e.Message);}
            }
            int read=Receipts(run.Id).Where(x=>x.Key!=""&&x.Hash!="").Select(r=>r.Key).Distinct().Count();
            if(expected==null){
                var origins=Seen(s);
                var existing=Docs(s.Tax).Where(d=>d.Bill!=null&&s.Includes(d.Bill.Identity)&&origins.ContainsKey(d.Hash))
                    .Select(d=>origins[d.Hash] is Row known && known.Date==d.Bill!.Identity.Date?known:d.Bill!.Identity);
                Expect(run.Id,existing);
            }
            if(budget>=0)SaveSalesPdfs(run,pdfs,ct);
            var note=expected==null?$"Đã đọc {read} hóa đơn từ tệp • Chưa đối chiếu toàn kỳ":
                $"Đã đọc {read} hóa đơn từ tệp • Đối chiếu {expected.Count} khóa trong danh sách đã chọn";
            State(run.Id,"Tệp trên máy",note,expected!=null);
            Packages.Create(this,run.Id,onlyNew,ct);
            return Get(run.Id);
        }catch(Exception ex){State(run.Id,"Gián đoạn",Workflow.Message(ex));throw;}
    }
}
