using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

public record Part(string Name,string Sha256,int Count,long Size);
public record Detail(Row Invoice,string Status,string Reason,Money? Amounts,string Hash,string Package,string Related,string[]? Versions,string[]? Origins=null,string Kind="",string XmlNumber="",DateOnly? XmlDate=null);
public record Manifest(string Format,string Run,Scope Scope,bool ListVerified,string Note,bool NewOnly,string Status,
    string Import,string Compatibility,List<Part> Parts,List<Detail> Details,List<Receipt> Exceptions,Counts? Counts=null,List<Comparison>? Comparison=null);
public static class Packages
{
    public const string Wait="Chờ kiểm thử nhập bán ra";
    public static string Cell(object? o)
    {
        string v=Convert.ToString(o,CultureInfo.InvariantCulture)??"";
        v=v.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
        if(o is string && (v.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || Regex.IsMatch(v,"^0[0-9]{1,23}(-[0-9]{3})?$")))v="'"+v;
        return "\""+v.Replace("\"","\"\"")+"\"";
    }
    static void Csv(string path,IEnumerable<Detail> rows,IEnumerable<Receipt> errors)
    {
        using var writer=new StreamWriter(path,false,new UTF8Encoding(true));
        void Write(params object?[] cells)=>writer.WriteLine(string.Join(",",cells.Select(Cell)));
        Write("MST bán","Mẫu","Ký hiệu","Số","Ngày","Trạng thái phát hành","Mã tham chiếu","Kết quả","Lý do","Tiền tệ","Dòng","Trước thuế","Thuế","Thanh toán","Liên quan","SHA-256","Gói","Phản hồi CQT","Loại chứng từ","Nguồn","Tiền tệ bảng kê","Trước thuế bảng kê","Thuế bảng kê","Thanh toán bảng kê","Số XML gốc","Khóa so khớp");
        foreach(var d in rows){
            var r=d.Invoice; var a=d.Amounts;
            Write(r.Tax,r.Form,r.Series,r.Number,r.Day,r.Status==""?"Chưa xác định":r.Status,r.Ref,d.Status,d.Reason,a?.Currency,a?.Lines,a?.Net,a?.Vat,a?.Paid,d.Related,d.Versions==null?d.Hash:string.Join(" ",d.Versions),d.Package,r.Authority==""?"Chưa xác định":r.Authority,d.Kind,string.Join(", ",d.Origins??[]),r.Listed?.Currency,r.Listed?.Net,r.Listed?.Vat,r.Listed?.Paid,d.XmlNumber,r.Key);
        }
        foreach(var e in errors)Write("","","",e.Key,"","","","Lần nhận "+e.Attempt,e.Reason,"","","","","","",e.Hash,"","","","","","","","","","");
    }
    public static string Create(Store db,string id,bool onlyNew=false,CancellationToken ct=default)
    {
        var run=db.Get(id);
        var entries=db.Check(run).OrderBy(x=>x.Row.Date).ThenBy(x=>x.Row.Key,StringComparer.Ordinal).ToList();
        var errors=db.Receipts(id).Where(x=>x.Reason!="Đã nhận" && x.Reason!="Trùng SHA-256").ToList();
        var chosen=entries.Where(x=>x.Ready && (!onlyNew || x.Status=="Đã tải")).ToArray();
        var folder=Path.Combine("Goi-nhap",run.Scope.Tax,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]);
        string temp=db.Full(folder+".part");
        Directory.CreateDirectory(temp);
        var parts=new List<Part>();
        var locations=new Dictionary<string,string>();
        void Emit(List<Entry> subset)
        {
            ct.ThrowIfCancellationRequested();
            if(subset.Count==0)return;
            string name=$"MTL-{run.Scope.Provider}-BANRA_{run.Scope.Tax}_{run.Scope.From:yyyyMMdd}_{run.Scope.To:yyyyMMdd}_part{parts.Count+1:000}.zip";
            using var ms=new MemoryStream();
            using(var zip=new ZipArchive(ms,ZipArchiveMode.Create,true))
            foreach(var e in subset)
            {
                ct.ThrowIfCancellationRequested();
                var bytes=Files.Read(db.Full(e.Path),Files.XmlMax);
                if(Files.Sha(bytes)!=e.Hash)throw new Stop("Tệp đã đổi khi đóng gói.");
                using var stream=zip.CreateEntry(e.Hash+".xml",CompressionLevel.Fastest).Open();
                stream.Write(bytes);
            }
            if(ms.Length>Files.Max)
            {
                if(subset.Count==1)throw new Stop("Một XML vượt ngưỡng gói.");
                Emit(subset[..(subset.Count/2)]);Emit(subset[(subset.Count/2)..]);return;
            }
            var data=ms.ToArray();
            Files.Atomic(Path.Combine(temp,name),data);
            parts.Add(new(name,Files.Sha(data),subset.Count,data.Length));
            foreach(var e in subset)locations.Add(e.Row.Key,name);
        }
        var current=new List<Entry>(); long sum=0;
        foreach(var e in chosen)
        {
            long size=new FileInfo(db.Full(e.Path)).Length;
            if(current.Count==Files.Entries || sum+size>Files.Max){Emit(current);current=[];sum=0;}
            current.Add(e);sum+=size;
        }
        Emit(current);
        var details=entries.Select(e=>new Detail(e.Row,e.Status,e.Reason,e.Amounts,e.Hash,locations.GetValueOrDefault(e.Row.Key,""),
            e.Related,e.Status=="Xung đột"?db.Versions(run,e.Row.Key).ToArray():null,
            e.Hash==""?null:db.Origins(run.Scope.Tax,e.Hash).ToArray(),e.Type,e.XmlNumber,e.XmlDate)).ToList();
        string state=chosen.Length==0?"Chưa đủ dữ liệu · không tạo ZIP":
            !run.Complete || entries.Any(e=>!e.Ready) || errors.Any(e=>e.Key=="" && !Store.IsExtra(e))?"Gói chưa đủ":
            onlyNew?"Đã tạo gói · chỉ XML mới":"Đã tạo gói";
        var m=new Manifest("MTL-C4-1",id,run.Scope with{Portal=""},run.Complete,run.Note,onlyNew,state,chosen.Length>0?"Chờ nhập":"Chưa có gói",Wait,parts,details,errors,db.CountRun(run,entries),Store.Totals(entries));
        File.WriteAllText(Path.Combine(temp,"manifest.json"),JsonSerializer.Serialize(m,new JsonSerializerOptions{WriteIndented=true}));
        Csv(Path.Combine(temp,"doi-chieu.csv"),details,[]);
        Csv(Path.Combine(temp,"can-kiem-tra.csv"),details.Where(e=>e.Reason!=""),errors);
        if(parts.Count>0 && Verify(temp,ct)!=chosen.Length)throw new Stop("Lỗi kiểm tra bảng kê.");
        ct.ThrowIfCancellationRequested();
        Directory.Move(temp,db.Full(folder));
        db.Publish(id,folder,state,chosen.Length);
        return db.Full(folder);
    }
    public static int Verify(string folder,CancellationToken ct=default)
    {
        var m=JsonSerializer.Deserialize<Manifest>(Files.Read(Path.Combine(folder,"manifest.json"),Files.Max))??throw new Stop("Thiếu bảng kê.");
        m.Scope.Validate();
        var included=m.Details.Where(d=>d.Package!="").ToDictionary(x=>x.Invoice.Key);
        var seen=new HashSet<string>();
        if(m.Format!="MTL-C4-1" || m.Parts.Count==0 || included.Count==0 ||
            !Directory.GetFiles(folder,"*.zip").Select(Path.GetFileName).ToHashSet().SetEquals(m.Parts.Select(x=>x.Name)) ||
            m.Parts.Select(p=>p.Name).Distinct().Count()!=m.Parts.Count ||
            m.Details.Select(x=>x.Invoice.Key).Distinct().Count()!=m.Details.Count ||
            m.Details.Any(d=>!d.Invoice.Valid || !m.Scope.Includes(d.Invoice) ||
              (d.Package!="")!=(d.Status=="Đã tải" || (!m.NewOnly && d.Status=="Đã có"))))throw new Stop("Sai cấu trúc gói hoặc danh sách.");
        foreach(var part in m.Parts)
        {
            ct.ThrowIfCancellationRequested();
            if(!Regex.IsMatch(part.Name,@"^MTL-(?:MISA|VIETTEL)-BANRA_[0-9-]+_[0-9]{8}_[0-9]{8}_part[0-9]{3,}\.zip$"))
                throw new Stop("Tên gói không an toàn.");
            if(!part.Name.StartsWith($"MTL-{m.Scope.Provider}-BANRA_{m.Scope.Tax}_{m.Scope.From:yyyyMMdd}_{m.Scope.To:yyyyMMdd}_part",StringComparison.Ordinal))throw new Stop("Gói sai nhà cung cấp hoặc kỳ.");
            string path=Path.Combine(folder,part.Name);
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new Stop("Không hỗ trợ liên kết.");
            var bytes=Files.Read(path,Files.Max);
            if(part.Size!=bytes.Length || Files.Sha(bytes)!=part.Sha256)throw new Stop("Gói bị thay đổi.");
            var xml=Files.Unpack(bytes,true);
            using var z=new ZipArchive(new MemoryStream(bytes,false));
            if(xml.Count!=part.Count)throw new Stop("Số tệp trong gói sai.");
            for(int i=0;i<xml.Count;i++)
            {
                var b=Reader.Parse(xml[i]); var r=b.Identity;string hash=Files.Sha(xml[i]);
                if(!seen.Add(r.Key) || b.Reason!="" || z.Entries[i].FullName!=hash+".xml" ||
                    !included.TryGetValue(r.Key,out var d) || !d.Invoice.DateMatches(r) || d.Invoice.Publication && (m.Scope.Provider!="VIETTEL" || d.XmlDate!=r.Date) || d.XmlDate!=null&&d.XmlDate!=r.Date || !string.IsNullOrEmpty(d.Invoice.Web?.Warning) || !string.IsNullOrEmpty(d.XmlNumber)&&d.XmlNumber!=r.Number || d.Hash!=hash || d.Package!=part.Name ||
                    Store.Compare(d.Invoice.Listed,b.Amounts)!="" || d.Invoice.Hold!="" || d.Reason!="" || d.Amounts!=b.Amounts) throw new Stop("XML sai khóa, sai kỳ, trùng hoặc khác bảng kê.");
            }
        }
        if(!seen.SetEquals(included.Keys))throw new Stop("Thiếu XML so với bảng kê.");
        return seen.Count;
    }
}
