using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

public sealed record ApiCompany(string Name,string Tax,string User,string Folder)
{
    public string Parent=>Path.Combine(new DirectoryInfo(Folder).FullName,"Viettel-"+Tax);
    public string Root=>Path.Combine(Parent,Store.DirectoryName);
    public override string ToString()=>Name+"  ·  "+Tax;
    public void Validate(){
        new Scope(Name,Tax,default,default,Provider:"VIETTEL",Mode:"Api").Validate();
        if(string.IsNullOrWhiteSpace(User)||User.Length>256||User.Any(char.IsControl)||Name.Any(char.IsControl))
            throw new Stop("Nhập lại tên công ty và tài khoản S-Invoice.");
        if(!Directory.Exists(Folder)||!Path.IsPathFullyQualified(Folder)||Folder.StartsWith(@"\\")||
            new DirectoryInfo(Folder).Name.Equals(Store.DirectoryName,StringComparison.OrdinalIgnoreCase))
            throw new Stop("Hãy chọn thư mục cha có sẵn trên ổ cục bộ, bên ngoài kho Collector.");
        Store.SelectedParent(Parent);
    }
    internal const string Marker=".viettel-api";
    public void Prepare(){
        Validate();
        var marker=Path.Combine(Root,Marker);
        if(File.Exists(Path.Combine(Root,".collector-v1"))&&!File.Exists(marker))
            throw new Stop("Đã có kho Web hoặc tệp tại vị trí này. Chọn thư mục khác cho API.");
        Store.Prepare(Parent);
        if(!File.Exists(marker))Files.Atomic(marker,Encoding.UTF8.GetBytes(Tax));
        if(File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint)||Encoding.UTF8.GetString(Files.Read(marker,64))!=Tax)
            throw new Stop("MST trên thư mục API không khớp với hồ sơ.");
    }
    public Store Open(){
        Prepare();
        var db=new Store(Parent,this);
        try{db.CheckApiCompany(this);return db;}
        catch{db.Dispose();throw;}
    }
}

public record ApiSettings(int InvoiceType=0,int Adjustment=1);
public sealed partial class Store
{
    internal void CheckApiCompany(ApiCompany company){
        if(!Root.Equals(company.Root,StringComparison.OrdinalIgnoreCase) ||
            History().Any(r=>r.Scope.Tax!=company.Tax||r.Scope.Mode!="Api"||r.Scope.Provider!="VIETTEL") ||
            Query("SELECT 1 FROM docs WHERE tax<>$0 LIMIT 1",r=>1,company.Tax).Count>0)
            throw new Stop("Kho không khớp công ty API. Hãy chọn thư mục riêng.");
        Exec("""
        CREATE TABLE IF NOT EXISTS api_runs(run TEXT PRIMARY KEY,invoice_type INTEGER,adjustment INTEGER);
        CREATE TABLE IF NOT EXISTS api_files(run TEXT,k TEXT,signature TEXT,xml TEXT DEFAULT '',pdf TEXT DEFAULT '',PRIMARY KEY(run,k));
        CREATE INDEX IF NOT EXISTS api_signature ON api_files(signature);
        """);
    }
    public ApiSettings ApiFilter(string id)=>Query("SELECT invoice_type,adjustment FROM api_runs WHERE run=$0",
        r=>new ApiSettings(r.GetInt32(0),r.GetInt32(1)),id).SingleOrDefault()??new();

    internal void BeginApi(Run run,ApiSettings settings,bool refresh,IEnumerable<Row> rows){
        RecordOptions(run.Id,new Options(Refresh:refresh));
        Exec("INSERT INTO api_runs VALUES($0,$1,$2)",run.Id,settings.InvoiceType,settings.Adjustment);
        Expect(run.Id,rows);
    }
    internal (string Xml,string Pdf) BeginApiFile(Run run,ApiInvoice invoice,ApiSettings settings){
        string signature=Files.Sha(JsonSerializer.SerializeToUtf8Bytes(new{invoice,settings}));
        var cache=Query("SELECT xml,pdf FROM api_files WHERE signature=$0 AND (xml<>'' OR pdf<>'') ORDER BY rowid DESC LIMIT 1",
            r=>(Xml:r.GetString(0),Pdf:r.GetString(1)),signature).FirstOrDefault();
        Exec("INSERT INTO api_files(run,k,signature) VALUES($0,$1,$2)",run.Id,invoice.Id.Key,signature);
        return (cache.Xml??"",cache.Pdf??"");
    }
    static string PdfRelative(string tax,string key,string hash){
        if(!Regex.IsMatch(hash,@"\A[0-9A-F]{64}\z"))throw new Stop("Sai mã băm PDF.");
        string id=Files.Sha(Encoding.UTF8.GetBytes(key))[..16];
        return Path.Combine("VIETTEL",tax,"PDF",id+"-"+hash+".pdf");
    }
    internal byte[]? CachedApiFile(Run run,Row row,string hash,bool pdf){
        if(hash=="")return null;
        try{
            var rel=pdf?PdfRelative(run.Scope.Tax,row.Key,hash):
                Query("SELECT rel FROM docs WHERE tax=$0 AND k=$1 AND hash=$2",r=>r.GetString(0),run.Scope.Tax,row.Key,hash).SingleOrDefault();
            if(rel==null)return null;
            var data=Files.Read(Full(rel),pdf?Files.Max:Files.XmlMax);
            if(Files.Sha(data)!=hash)return null;
            if(pdf)ViettelApiFiles.ValidatePdf(data);
            else{
                var bill=Reader.Parse(data);
                if(bill.Identity.Key!=row.Key||!run.Scope.Includes(bill.Identity))return null;
            }
            return data;
        }catch(Exception ex) when(ex is Stop or IOException or UnauthorizedAccessException or ApiProblem){return null;}
    }
    internal string SaveApiFile(Run run,Row row,bool pdf,byte[] data){
        string hash=Files.Sha(data),rel;
        if(pdf){
            rel=PdfRelative(run.Scope.Tax,row.Key,hash);
            var target=Full(rel);
            if(!Intact(rel,hash)){
                if(File.Exists(target))File.Move(target,target+"."+Guid.NewGuid().ToString("N")+".damaged");
                Files.Atomic(target,data);
            }
            Exec("UPDATE api_files SET pdf=$2 WHERE run=$0 AND k=$1",run.Id,row.Key,hash);
        }else{
            var bill=Reader.Parse(data);
            if(bill.Identity.Key!=row.Key||!run.Scope.Includes(bill.Identity))throw new Stop("XML khác khóa hoặc ngoài kỳ.");
            row=row with{Date=bill.Identity.Date};
            Exec("UPDATE wanted SET rowdata=$2 WHERE run=$0 AND k=$1",run.Id,row.Key,Json(row));
            Save(run,data,bill,row,bill.Reason,0);
            rel=XmlPath(run.Scope,bill,hash);
            Exec("UPDATE api_files SET xml=$2 WHERE run=$0 AND k=$1",run.Id,row.Key,hash);
        }
        return Full(rel);
    }
    public string? ApiPdf(Run run,string key){
        if(run.Scope.Mode!="Api")return null;
        var hash=Query("SELECT pdf FROM api_files WHERE run=$0 AND k=$1",r=>r.GetString(0),run.Id,key).SingleOrDefault();
        if(string.IsNullOrEmpty(hash))return null;
        string rel=PdfRelative(run.Scope.Tax,key,hash);
        return Intact(rel,hash)?Full(rel):null;
    }
}

internal sealed class ApiArchive(Store db,ApiCompany company,ApiSettings filters,bool refresh)
{
    internal Run? Run {get;private set;}
    internal Store Db=>db;
    internal ApiSettings Filters=>filters;
    internal bool Refresh=>refresh;
    internal Row[] Expected {get;private set;}=[];
    internal void Start(ApiSample sample,DateOnly from,DateOnly to){
        Run=db.Start(new(company.Name,company.Tax,from,to,Provider:"VIETTEL",Mode:"Api"));
        Expected=sample.Items.Select((item,index)=>{
            string kind=(item.Adjustment==""?filters.Adjustment.ToString():item.Adjustment) switch {
                "1"=>"Nhóm gốc","3"=>"Hóa đơn thay thế","5"=>"Điều chỉnh thông tin","7"=>"Xóa bỏ",
                "9"=>"Điều chỉnh tiền","11"=>"Chiết khấu thương mại",_=>"Chưa xác định"};
            return item.Id with {Source="api",Date=default,Status=kind,
                Listed=new(item.Currency,item.Net,item.Vat,item.Total,-1),
                Web=new(false,0,index+1,item.InvoiceNo,item.TemplateCode,"",item.Buyer,item.BuyerTax,"","","","","","","",kind=="Xóa bỏ"?"Hóa đơn xóa bỏ cần kiểm tra.":"")};
        }).ToArray();
        db.BeginApi(Run,filters,refresh,Expected);
    }
    internal void Finish(ApiSample sample,ApiProbeRow[] rows,CancellationToken ct){
        int pairs=rows.Count(r=>r.HasXml&&r.HasPdf);
        string note=$"{sample.Note} · {pairs}/{rows.Length} đủ cặp XML và PDF · Loại {(filters.InvoiceType==0?"tất cả":filters.InvoiceType)} · Nhóm {filters.Adjustment}";
        db.State(Run!.Id,sample.Skipped>0||pairs<rows.Length?"Cần kiểm tra":"Hoàn tất",note,sample.Skipped==0);
        if(rows.Any(r=>r.HasXml))Packages.Create(db,Run.Id,false,ct);
    }
}
