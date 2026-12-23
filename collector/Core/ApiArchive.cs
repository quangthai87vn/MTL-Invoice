using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

public sealed record ApiCompany(string Name,string Tax,string User,string Folder,bool OriginalNames=false)
{
    public string Parent=>Path.Combine(new DirectoryInfo(Folder).FullName,"Viettel-"+Tax);
    public string Exports=>Path.Combine(Parent,"Ban-xuat");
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

public record ApiSettings(int InvoiceType=0,int Adjustment=1)
{
    public const string MatchedState="Đã đối soát hóa đơn có số";
    public static bool HasGaps(string? state)=>state is PartialState or MatchedState;
    public const string PartialState="Chưa đủ kỳ";
}
public sealed partial class Store
{
    internal void CheckApiCompany(ApiCompany company){
        if(!Root.Equals(company.Root,StringComparison.OrdinalIgnoreCase) ||
            History().Any(r=>r.Scope.Tax!=company.Tax||r.Scope.Mode!="Api"||r.Scope.Provider!="VIETTEL") ||
            Query("SELECT 1 FROM docs WHERE tax<>$0 LIMIT 1",r=>1,company.Tax).Count>0)
            throw new Stop("Kho không khớp công ty API. Hãy chọn thư mục riêng.");
        Exec("""
        CREATE TABLE IF NOT EXISTS api_runs(run TEXT PRIMARY KEY,invoice_type INTEGER,adjustment INTEGER);
        CREATE TABLE IF NOT EXISTS api_exclusions(run TEXT PRIMARY KEY,periods TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS api_files(run TEXT,k TEXT,signature TEXT,xml TEXT DEFAULT '',pdf TEXT DEFAULT '',PRIMARY KEY(run,k));
        CREATE TABLE IF NOT EXISTS api_export(run TEXT PRIMARY KEY,original INTEGER);
        CREATE TABLE IF NOT EXISTS api_filenames(k TEXT,hash TEXT,name TEXT,PRIMARY KEY(k,hash));
        CREATE TABLE IF NOT EXISTS api_copies(path TEXT COLLATE NOCASE PRIMARY KEY,k TEXT,hash TEXT);
        CREATE INDEX IF NOT EXISTS api_signature ON api_files(signature);
        """);
    }
    public Dictionary<string,(int Xml,int Pdf,int Complete)> ApiHistoryCounts()=>Query("""
        SELECT run,SUM(xml<>''),SUM(pdf<>''),SUM(xml<>'' AND pdf<>'') FROM api_files GROUP BY run
        """,r=>(Run:r.GetString(0),Xml:r.GetInt32(1),Pdf:r.GetInt32(2),Complete:r.GetInt32(3)))
        .ToDictionary(x=>x.Run,x=>(x.Xml,x.Pdf,x.Complete));

    // A suggestion for the date picker only. Never infer a remote result from local history.
    public DateOnly? LastApiDay(string tax,ApiSettings filters,DateOnly from,DateOnly to){
        if(!Scope.ValidTax(tax)||from>to)return null;
        var since=from==to?new DateOnly(to.Year,to.Month,1):from;
        string Iso(DateOnly date)=>date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var day=Query("""
            SELECT json_extract(d.bill,'$.Identity.Date') AS day
            FROM api_files f JOIN api_runs a ON a.run=f.run
            JOIN docs d ON d.k=f.k AND d.hash=f.xml
            WHERE d.tax=$0 AND a.invoice_type=$1 AND a.adjustment=$2 AND f.xml<>''
              AND day BETWEEN $3 AND $4 AND ($5=0 OR day<>$4)
            ORDER BY day DESC LIMIT 1
            """,r=>r.GetString(0),tax,filters.InvoiceType,filters.Adjustment,Iso(since),Iso(to),from==to?1:0).FirstOrDefault();
        return DateOnly.TryParseExact(day,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out var found)?found:null;
    }

    public ApiSettings ApiFilter(string id)=>Query("SELECT invoice_type,adjustment FROM api_runs WHERE run=$0",
        r=>new ApiSettings(r.GetInt32(0),r.GetInt32(1)),id).SingleOrDefault()??new();

    internal ApiPeriod[] ApiGaps(string id){
        // Read-only verification of pre-r5.3 stores must not create tables.
        if(Query("SELECT 1 FROM sqlite_master WHERE type='table' AND name='api_exclusions'",r=>1).Count==0)return [];
        var json=Query("SELECT periods FROM api_exclusions WHERE run=$0",r=>r.GetString(0),id).SingleOrDefault();
        return json==null?[]:JsonSerializer.Deserialize<ApiPeriod[]>(json)??throw new Stop("Không đọc được các khoảng chưa xác nhận.");
    }
    internal void BeginApi(Run run,ApiSettings settings,bool refresh,IEnumerable<Row> rows,ApiSample sample){
        if(sample.Incomplete){
            Exec("INSERT INTO api_exclusions VALUES($0,$1)",run.Id,Json(sample.Gaps));
            State(run.Id,ApiSettings.PartialState,sample.Note);
        }
        RecordOptions(run.Id,new Options(Refresh:refresh));
        Exec("INSERT INTO api_runs VALUES($0,$1,$2)",run.Id,settings.InvoiceType,settings.Adjustment);
        Expect(run.Id,rows);
    }
    internal (string Xml,string Pdf) BeginApiFile(Run run,ApiInvoice invoice,ApiSettings settings){
        string signature=Files.Sha(JsonSerializer.SerializeToUtf8Bytes(new{invoice,settings}));
        var current=Query("SELECT signature,xml,pdf FROM api_files WHERE run=$0 AND k=$1",r=>(Sig:r.GetString(0),Xml:r.GetString(1),Pdf:r.GetString(2)),run.Id,invoice.Id.Key).SingleOrDefault();
        if(current.Sig!=null){
            if(current.Sig!=signature)throw new Stop("Phiên bản nguồn đã thay đổi. Hãy tải một lượt mới.");
            return (current.Xml,current.Pdf);
        }
        var cache=Query("SELECT xml,pdf FROM api_files WHERE signature=$0 AND (xml<>'' OR pdf<>'') ORDER BY rowid DESC LIMIT 1",
            r=>(Xml:r.GetString(0),Pdf:r.GetString(1)),signature).FirstOrDefault();
        Exec("INSERT INTO api_files(run,k,signature) VALUES($0,$1,$2) ON CONFLICT(run,k) DO UPDATE SET signature=excluded.signature",run.Id,invoice.Id.Key,signature);
        return (cache.Xml??"",cache.Pdf??"");
    }
    internal static string PdfRelative(string tax,string key,string hash){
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
                if(ApiGaps(run.Id).Any(g=>g.Contains(bill.Identity.Date)))
                    throw new ApiProblem("Ngày lập XML có sẵn thuộc khoảng chưa xác nhận. Không dùng cặp.",skipPair:true);
            }
            return data;
        }catch(Exception ex) when(ex is Stop or IOException or UnauthorizedAccessException or ApiProblem {SkipPair:false}){return null;}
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
            if(ApiGaps(run.Id).Any(g=>g.Contains(bill.Identity.Date)))throw new Stop("Ngày lập XML thuộc khoảng chưa xác nhận.");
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
        if(!Intact(rel,hash))return null;
        try{ViettelApiFiles.ValidatePdf(Files.Read(Full(rel),Files.Max));return Full(rel);}
        catch(Exception e) when(e is ApiProblem or Stop or IOException or UnauthorizedAccessException){return null;}
    }
}

internal sealed class ApiArchive(Store db,ApiCompany company,ApiSettings filters,bool refresh,string? retry,string? onlyKey,HashSet<string>? repairKeys=null)
{
    bool Narrow=>onlyKey!=null||repairKeys!=null;
    internal Run? Run {get;private set;}
    internal Store Db=>db;
    internal ApiSettings Filters=>filters;
    internal bool Refresh=>refresh;
    internal bool Retrying=>retry!=null;
    internal bool PreserveGap=>Narrow&&ApiSettings.HasGaps(Run?.State);
    internal bool AllowPartial {get;}=onlyKey==null&&repairKeys==null&&(retry==null||ApiSettings.HasGaps(db.Get(retry).State));
    internal Row[] Expected {get;private set;}=[];
    internal void Start(ApiSample sample,DateOnly from,DateOnly to){
        var previous=retry==null?null:db.Get(retry);
        if(previous!=null&&retry!=null){
            if(previous.Scope.Tax!=company.Tax||previous.Scope.Mode!="Api"||previous.Scope.From!=from||previous.Scope.To!=to||db.ApiFilter(retry)!=filters)
                throw new Stop("Khác hồ sơ, kỳ hoặc bộ lọc của lượt tải.");
            // Recheck the original scope in a fresh run when its list had gaps.
            // Newly discovered keys must not be filtered out by the old wanted set.
            if(!Narrow&&ApiSettings.HasGaps(previous.State))retry=null;
        }
        if(previous!=null&&retry!=null){
            if(ApiSettings.HasGaps(previous.State)&&db.ApiGaps(retry).Length==0)
                throw new Stop("Lượt cũ thiếu thông tin khoảng ngày. Chọn Tra lại cả kỳ để đối chiếu.");
            var wanted=db.Rows(retry).ToDictionary(r=>r.Key);
            int fullCount=sample.Items.Count;
            if((!Narrow||ApiSettings.HasGaps(previous.State))&&fullCount!=wanted.Count)throw new Stop("Số hóa đơn nguồn đã thay đổi. Hãy tải một lượt mới.");
            // A single-file retry cannot certify a previous gap just because
            // the count matches. Verify the entire set before narrowing to one key.
            if(ApiSettings.HasGaps(previous.State)&&sample.Items.Any(i=>!wanted.ContainsKey(i.Id.Key)))
                throw new Stop("Danh sách đã thay đổi. Chọn Tra lại cả kỳ để đối chiếu.");
            sample.Items.RemoveAll(i=>!wanted.ContainsKey(i.Id.Key)||onlyKey!=null&&i.Id.Key!=onlyKey||repairKeys!=null&&!repairKeys.Contains(i.Id.Key));
            if(sample.Items.Count!=(repairKeys?.Count??(onlyKey==null?wanted.Count:1)))
                throw new Stop("Danh sách nguồn đã thay đổi. Chưa tải bù. Hãy tải một lượt mới để đối chiếu.");
            foreach(var i in sample.Items){
                var row=wanted[i.Id.Key];
                if(row.Web?.RawForm!=i.TemplateCode||row.Listed!=new Money(i.Currency,i.Net,i.Vat,i.Total,-1))
                    throw new Stop("Dữ liệu hóa đơn đã thay đổi. Hãy tải một lượt mới.");
            }
            Expected=sample.Items.Select(i=>wanted[i.Id.Key]).ToArray();
            Run=previous;
            return;
        }
        Run=db.Start(new(company.Name,company.Tax,from,to,Provider:"VIETTEL",Mode:"Api"));
        Expected=sample.Items.Select((item,index)=>{
            string kind=(item.Adjustment==""?filters.Adjustment.ToString():item.Adjustment) switch {
                "1"=>"Nhóm gốc","3"=>"Hóa đơn thay thế","5"=>"Điều chỉnh thông tin","7"=>"Xóa bỏ",
                "9"=>"Điều chỉnh tiền","11"=>"Chiết khấu thương mại",_=>"Chưa xác định"};
            return item.Id with {Source="api",Date=default,Status=kind,
                Listed=new(item.Currency,item.Net,item.Vat,item.Total,-1),
                Web=new(false,0,index+1,item.InvoiceNo,item.TemplateCode,item.Issued?.ToString("dd/MM/yyyy",System.Globalization.CultureInfo.InvariantCulture)??"",item.Buyer,item.BuyerTax,"","","","","","","",kind=="Xóa bỏ"?"Hóa đơn xóa bỏ cần kiểm tra.":""){IssueTime=item.IssueTime}};
        }).ToArray();
        db.BeginApi(Run,filters,refresh,Expected,sample);
        db.ExportRule(Run.Id,company.OriginalNames);
    }
    internal void Finish(ApiSample sample,ApiProbeRow[] rows,CancellationToken ct){
        if(retry!=null){
            var all=db.Check(Run!,ct:ct);
            int count=all.Count(e=>e.Verified&&db.ApiPdf(Run!,e.Row.Key)!=null);
            bool complete=sample.Source==all.Count&&all.Count>0&&sample.Skipped==0&&!sample.Incomplete;
            // Never replace the original gap note or certify the run during a one-file repair.
            if(!PreserveGap)db.State(retry,count<all.Count||!complete?"Cần kiểm tra":"Hoàn tất",$"{count}/{all.Count} đủ cặp XML và PDF · Tải bù · "+sample.Note,complete);
            if(all.Any(e=>e.Ready))Packages.Create(db,retry,false,ct);
            return;
        }
        int pairs=rows.Count(r=>r.HasXml&&r.HasPdf);
        if(sample.MatchedNumbered){
            // File identity and date must agree with the independent list before publishing a match.
            var byKey=sample.Items.ToDictionary(i=>i.Id.Key);
            var entries=db.Check(Run!,ct:ct);
            sample.MatchedNumbered=pairs==byKey.Count&&entries.Count==byKey.Count&&entries.All(e=>
                e.Verified&&byKey.TryGetValue(e.Row.Key,out var listed)&&listed.Issued==e.XmlDate&&
                e.Amounts!=null&&e.Amounts.Paid==listed.Total&&e.Amounts.Currency==listed.Currency&&
                Store.Compare(e.Row.Listed,e.Amounts)==""&&db.ApiPdf(Run!,e.Row.Key)!=null);
        }
        string note=$"{sample.Note} · {sample.Source-sample.Skipped}/{sample.Source} dòng hợp lệ · {pairs}/{rows.Length} đủ cặp XML và PDF · Loại {(filters.InvoiceType==0?"tất cả":filters.InvoiceType)} · Nhóm {(filters.Adjustment==0?"tất cả":filters.Adjustment)}";
        bool listed=!sample.Incomplete&&sample.Skipped==0;
        // Keep Complete=false and the monthly exclusions for package and retry safety.
        db.State(Run!.Id,sample.MatchedNumbered?ApiSettings.MatchedState:sample.Incomplete?ApiSettings.PartialState:!listed||pairs<rows.Length?"Cần kiểm tra":"Hoàn tất",note,listed);
        if(rows.Any(r=>r.HasXml))Packages.Create(db,Run.Id,false,ct);
    }
}
