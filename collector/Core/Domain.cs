using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Collector;

public class Stop(string reason) : Exception(reason);
public sealed record Scope(string Company, string Tax, DateOnly From, DateOnly To, string Series = "",
    string Provider="MISA",string Mode="Web",string Form="",string Portal="")
{
    public void Validate()
    {
        if (Provider is not ("MISA" or "VIETTEL") || Mode is not ("Web" or "File") && !(Mode=="Api" && Provider=="VIETTEL"))throw new Stop("Nguồn không hợp lệ.");
        if(Form!=""&&!Regex.IsMatch(Form,@"\A[0-9]{1,3}\z"))throw new Stop("Mẫu số cần từ 1 đến 3 chữ số.");
        if(Provider=="VIETTEL" && Portal!="")Publisher.Validate(Portal);
        if (Company.Trim().Length is < 2 or > 180 || !ValidTax(Tax)) throw new Stop("Cần tên doanh nghiệp và MST 10 số, có thể kèm -xxx.");
        if (From > To) throw new Stop("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        if (Series != "" && !Regex.IsMatch(Series, @"^[A-Z0-9_-]{1,24}$")) throw new Stop("Ký hiệu không hợp lệ.");
    }
    public static bool ValidTax(string tax) => Regex.IsMatch(tax,@"\A[0-9]{10}(-[0-9]{3})?\z");
    public bool Includes(Row r) => r.Tax == Tax && (Form==""||r.Form==Form) && ((r.Date>=From && r.Date<=To) || (Mode=="Api" && r.Source=="api" && r.Date==default)) && (Series=="" || Series==r.Series || Series==r.Form+r.Series);
    public string Label=>Provider=="MISA"?"MISA meInvoice":"Viettel S-Invoice";
    public string Channel=>Mode=="Api"?"API Viettel":Mode=="File"?"Tệp trên máy":"Đăng nhập Web";
    public bool SameSource(Scope other)=>Tax==other.Tax&&Provider==other.Provider&&Mode==other.Mode&&Series==other.Series&&Form==other.Form;
    public bool SamePeriod(Scope other)=>Tax==other.Tax&&Provider==other.Provider&&From==other.From&&To==other.To&&Series==other.Series&&Form==other.Form;
    public override string ToString() => $"{Provider} · {Tax}  ·  {From:dd/MM/yyyy} – {To:dd/MM/yyyy}  ·  {(Series==""?"Tất cả":Series)}";
}
public record Row(string Tax,string Form,string Series,string Number,DateOnly Date,string Status="",string Ref="",string Source="",string Authority="",string Kind="",Money? Listed=null, WebFields? Web=null)
{
    public bool Publication => Source=="viettel" && Web?.Publication==true;
    public bool DateMatches(Row xml)=>Publication || Date==xml.Date;
    public string Key => $"{Tax}|{Form}|{Series}|{Number.TrimStart('0')}";
    public bool Valid => Scope.ValidTax(Tax) && Regex.IsMatch(Form,@"^[0-9]{1,3}$") &&
        Regex.IsMatch(Series,@"^[A-Z0-9_-]{1,24}$") && Regex.IsMatch(Number,@"^[0-9]{1,24}$") && Number.TrimStart('0')!="";
    public string Symbol => Form+Series;
    public string Day => Date==default?"—":Date.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
    public string Hold => Regex.IsMatch(Status+" "+Authority+" "+Kind,"nháp|chờ phát hành|chưa phát hành|phiếu xuất kho|biên lai|điều chỉnh|thay thế|đã hủy|đã huỷ|bị hủy|bị huỷ|từ chối|không cấp mã",RegexOptions.IgnoreCase)
        ? "Trạng thái phát hành cần kiểm tra trước khi nhập." : "";
}
public sealed record WebFields(bool Publication,int Page,int? Index,string RawId,string RawForm,string Clock,
    string Buyer,string BuyerTax,string Sent,string Code,string Conversion,string Declared,string Report,string Agreement,
    string Sort,string Warning="")
{
    // Older API snapshots store only the date in Clock. Keep that field stable.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? IssueTime {get;init;}
}
public record Money(string Currency,decimal? Net,decimal? Vat,decimal? Paid,int Lines);
public record Bill(Row Identity,Money Amounts,string Reason,string Related,string Kind="",Row? Reference=null);
public record Product(string Code,string Name,string Unit,decimal? Quantity,decimal? Price,decimal? Amount,string Tax,string Nature);
public record Preview(string Name,string BuyerTax,List<Product> Items)
{
    public string BuyerPerson {get;init;}="";
    public string BuyerCompany {get;init;}="";
    public string TaxCode {get;init;}="";
    public string TaxReason {get;init;}="NO_MCCQT";
}
public static class Files
{
    public const int MiB=1024*1024, XmlMax=16*MiB, Max=32*MiB, Entries=200, SourceMax=128*MiB;
    public static string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    public static byte[] Read(string path,int max=SourceMax)
    {
        using var f = File.OpenRead(path);
        if(f.Length>max) throw new Stop($"Tệp vượt giới hạn {max/MiB} MiB. Giữ bản gốc ngoài kho.");
        var b=new byte[(int)f.Length]; f.ReadExactly(b); return b;
    }
    internal static Func<string,long> FreeSpace=path=>new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
    public static void Atomic(string path,byte[] bytes)
    {
        if(FreeSpace(path)<bytes.LongLength+8L*MiB)throw new IOException("Insufficient space");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".part";
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){ f.Write(bytes); f.Flush(true); }
        if(Sha(Read(tmp))!=Sha(bytes)) throw new Stop("Tệp tạm không toàn vẹn.");
        File.Move(tmp,path);
    }
    public static bool Zip(byte[] bytes)=>bytes.AsSpan().StartsWith("PK"u8);
    public static bool Pdf(byte[] bytes)=>bytes.AsSpan().StartsWith("%PDF-"u8);
    public static List<byte[]> Unpack(byte[] data,bool flat=false)
    {
        if(data.Length > (flat?Max:SourceMax)) throw new Stop("Tệp nén vượt giới hạn.");
        if(!Zip(data)) {
            if(flat) throw new Stop("Gói nhập không phải ZIP.");
            if(data.Length>XmlMax)throw new Stop("Tệp đơn vượt 16 MiB.");
            return [data];
        }
        using var z=new ZipArchive(new MemoryStream(data,false),ZipArchiveMode.Read);
        if(z.Entries.Count==0 || z.Entries.Count>(flat?Entries:500)) throw new Stop("Số mục ZIP không hợp lệ.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int left=flat?Max:SourceMax;
        var result=new List<byte[]>();
        foreach(var e in z.Entries)
        {
            var name=e.FullName.Replace('\\','/').Normalize();
            var parts=name.TrimEnd('/').Split('/');
            if(!names.Add(name) || parts.Length>(flat?1:5) || parts.Any(p=>p.Length==0 || p.EndsWith('.') || p.EndsWith(' ') || p.Contains(':') || p.Any(char.IsControl))
                || (e.ExternalAttributes>>16 & 0xf000)==0xa000) throw new Stop("ZIP có đường dẫn nguy hiểm hoặc tên trùng.");
            if(name.EndsWith('/') && !flat && e.Length==0)continue;
            if(e.Length>XmlMax || e.Length>left)throw new Stop("Mục ZIP vượt dung lượng cho phép.");
            using var raw=e.Open();
            using var ms=new MemoryStream();
            var buf=new byte[65536];
            for(int n;(n=raw.Read(buf))!=0;)
            {
                if((left-=n)<0 || ms.Length+n>XmlMax || ms.Length+n>e.Length)throw new Stop("Vượt ngưỡng giải nén.");
                ms.Write(buf,0,n);
            }
            if(ms.Length!=e.Length)throw new Stop("ZIP bị cắt ngắn.");
            var bytes=ms.ToArray();
            if(!flat && Pdf(bytes))continue;
            if(Zip(bytes) || !name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))throw new Stop("ZIP lồng hoặc tệp không hỗ trợ trong ZIP.");
            result.Add(bytes);
        }
        if(result.Count==0)throw new Stop("Không có XML trong ZIP.");
        return result;
    }
}
public static class Reader
{
    internal const string RelatedDocument="Hóa đơn liên quan, chờ P8 hỗ trợ";
    static XElement? One(XElement? el,string name)=>el?.Elements().SingleOrDefault(e=>e.Name.LocalName==name);
    static string Val(XElement? el,string name)
    {
        var e=One(el,name);
        if(e==null)return "";
        if(e.HasElements || e.Value.Length>512)throw new Stop("Trường XML sai cấu trúc.");
        return e.Value.Trim();
    }
    static decimal? Num(XElement? el,string name)
    {
        var s=Val(el,name);
        if(!Regex.IsMatch(s,@"^[+-]?[0-9]+(?:\.[0-9]+)?$") || s.Count(char.IsDigit)>28) return null;
        return decimal.TryParse(s,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)?n:null;
    }
    static readonly HashSet<string> codes = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(c=> {try{return new RegionInfo(c.Name).ISOCurrencySymbol;}catch(ArgumentException){return "";}})
        .Append("VND").Where(c=>c.Length==3 && c!="XXX").ToHashSet();
    public static Bill Parse(byte[] bytes)=>Parse(bytes,out _);
    public static Bill Parse(byte[] bytes,out Preview detail)=>Parse(bytes,out detail,out _);
    internal static Bill Parse(byte[] bytes,out Preview detail,out XElement document)
    {
        if(bytes.Length>Files.XmlMax)throw new Stop("XML vượt 16 MiB.");
        if(Files.Pdf(bytes))throw new Stop("Đây là PDF, cần tệp XML.");
        try {
            using var input=new MemoryStream(bytes,false);
            var cfg=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Files.XmlMax};
            using(var check=XmlReader.Create(input,cfg)){
                int count=0;
                while(check.Read()) if(check.Depth>64 || ++count>350000)throw new Stop("XML quá sâu hoặc quá nhiều nút.");
            }
            input.Position=0;
            using var reader=XmlReader.Create(input,cfg);
            var root=XElement.Load(reader);
            var doc=root.DescendantsAndSelf().Single(x=>x.Name.LocalName=="DLHDon");
            document=doc;
            var h=One(doc,"TTChung"); var b=One(doc,"NDHDon"); var t=One(b,"TToan");
            var seller=Val(One(b,"NBan"),"MST"); var buyer=Val(One(b,"NMua"),"MST");
            if(!DateOnly.TryParseExact(Val(h,"NLap").Split('T')[0],["yyyy-MM-dd","dd/MM/yyyy"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var d))
                throw new Stop("Thiếu hoặc sai ngày lập.");
            var row=new Row(seller,Val(h,"KHMSHDon"),Val(h,"KHHDon").ToUpperInvariant(),Val(h,"SHDon"),d);
            if(!row.Valid)throw new Stop("Thiếu hoặc sai MST, mẫu, ký hiệu hoặc số.");
            if(seller==buyer)throw new Stop("Trùng MST bên bán và bên mua.");
            if(row.Form is "6" or "7" || Regex.IsMatch(Val(h,"THDon"),"phiếu xuất kho|biên lai|bản nháp",RegexOptions.IgnoreCase))throw new Stop("Chứng từ ngoài phạm vi hóa đơn bán ra.");
            var items=One(b,"DSHHDVu")?.Elements().Where(e=>e.Name.LocalName=="HHDVu").ToArray()??[];
            var client=One(b,"NMua");
            detail=new Preview(Val(client,"Ten") is {Length:>0} n?n:Val(client,"HVTNMHang"),buyer,
                items.Select(i=>new Product(Val(i,"MHHDVu"),Val(i,"THHDVu"),Val(i,"DVTinh"),Num(i,"SLuong"),Num(i,"DGia"),Num(i,"ThTien"),Val(i,"TSuat"),Val(i,"TChat"))).ToList()){
                BuyerCompany=Val(client,"Ten"),
                BuyerPerson=client?.Elements().Where(x=>x.Name.LocalName=="HVTNMHang"&&!x.HasElements)
                    .Select(x=>x.Value.Trim()).FirstOrDefault()??""
            };
            // Only a sibling on this exact invoice. Never take a lookup code or a code from a signed attachment.
            if(doc.Parent is { } invoice && invoice.Name.LocalName=="HDon"){
                var tags=invoice.Elements().Where(x=>x.Name.LocalName=="MCCQT").ToArray();
                string code=tags.Length==1&&!tags[0].HasElements?tags[0].Value.Trim():"";
                bool ok=TaxFacts.IsCode(code);
                detail=detail with{TaxCode=ok?code:"",TaxReason=ok?"OK":tags.Length>0?"INVALID_MCCQT":"NO_MCCQT"};
            }
            var m=new Money(Val(h,"DVTTe").ToUpperInvariant(),Num(t,"TgTCThue"),Num(t,"TgTThue"),Num(t,"TgTTTBSo"),items.Length);
            var reasons=new List<string>();
            if(!codes.Contains(m.Currency))reasons.Add(m.Currency==""?"Thiếu DVTTe":"Mã tiền tệ cần kiểm tra");
            if(m.Net==null || m.Vat==null || m.Paid==null || m.Net+m.Vat!=m.Paid) reasons.Add("Tổng tiền thiếu hoặc không khớp");
            var lines=items.Where(e=>Val(e,"TChat")!="4").ToArray();
            if(lines.Length==0 || lines.Any(e=>Num(e,"ThTien")==null)) reasons.Add("Thiếu dòng hàng hoặc thành tiền");
            else if(lines.Any(e=>Val(e,"TChat")=="3") || lines.Sum(e=>Num(e,"ThTien")!.Value)!=m.Net)
                reasons.Add("Kiểm tra chiết khấu hoặc chênh lệch tổng dòng");
            if(!Regex.IsMatch(m.Currency,"^[A-Z]{3}$"))m=m with {Currency=""};
            var refEl=One(h,"TTHDLQuan")??One(b,"TTHDLQuan");
            var rel=string.Join(" ",new[]{"TCHDon","KHMSHDCLQuan","KHHDCLQuan","SHDCLQuan","NLHDCLQuan","KHMSHDon","KHHDon","SHDon","NLap"}.Select(k=>Val(refEl,k))
                .Where(v=>Regex.IsMatch(v,@"^[\dA-Za-z/.-]{1,48}$"))).Trim();
            if(refEl!=null || Val(h,"TCHDon") is "2" or "3" || Regex.IsMatch(Val(h,"THDon"),"điều chỉnh|thay thế",RegexOptions.IgnoreCase))
                reasons.Add(RelatedDocument);
            var nature=Val(refEl,"TCHDon") is {Length:>0} type?type:Val(h,"TCHDon");
            var kind=nature switch{"2"=>"Thay thế","3"=>"Điều chỉnh",_=>Val(h,"THDon")};
            if(kind=="")kind=refEl==null?"Hóa đơn":"Liên quan";
            Row? reference=null;
            string RelatedValue(string key,string fallback)=>Val(refEl,key) is {Length:>0} value?value:Val(refEl,fallback);
            if(refEl!=null&&DateOnly.TryParseExact(RelatedValue("NLHDCLQuan","NLap"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var rd)){
                var candidate=new Row(seller,RelatedValue("KHMSHDCLQuan","KHMSHDon"),RelatedValue("KHHDCLQuan","KHHDon").ToUpperInvariant(),RelatedValue("SHDCLQuan","SHDon"),rd);
                if(candidate.Valid&&candidate.Key!=row.Key)reference=candidate;
            }
            return new(row,m,string.Join(" · ",reasons),rel,kind,reference);
        }
        catch(Exception e) when(e is XmlException or InvalidOperationException or OverflowException or ArgumentException)
        {throw new Stop("XML không hợp lệ, có DTD, trường trùng hoặc thiếu DLHDon duy nhất.");}
    }
}
