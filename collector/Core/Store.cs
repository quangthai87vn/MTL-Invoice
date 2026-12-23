using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Collector;

public record Run(string Id,Scope Scope,string Started,string State,bool Complete,string Note);
public record Entry(Row Row,string Status,string Reason="",string Hash="",string Path="",Money? Amounts=null,string Related="")
{
    public bool Verified=>Ready || Preview!=null&&XmlDate!=null&&Hash!=""&&Path!=""&&Status!="Thiếu";
    public bool Ready => Status is "Đã tải" or "Đã có";
    [System.Text.Json.Serialization.JsonIgnore] public Preview? Preview {get;init;}
    public Row? Reference {get;init;}
    public DateOnly? XmlDate {get;init;}
    public string Type {get;init;}="";
    public string Buyer {get;init;}="";
    public string BuyerTax {get;init;}="";
    // Derived from the verified XML and same-run cross-reference, never used to relax ZIP eligibility.
    [System.Text.Json.Serialization.JsonIgnore] internal bool ReplacementCandidate {get;init;}
    [System.Text.Json.Serialization.JsonIgnore] public bool ImportOnly {get;init;}
    [System.Text.Json.Serialization.JsonIgnore] public bool Replaced {get;init;}
    public string Issue=>Replaced?"Bị thay thế":Row.Status==""?"Chưa xác định":Row.Status;
    public string TaxReply=>Row.Authority==""?"Chưa xác định":Row.Authority;
    public string XmlNumber {get;init;}="";
    public string Number=>XmlNumber==""?Row.Number:XmlNumber;
    public string Symbol=>Row.Symbol;
    public string Date=>Row.Date==default?"—":Row.Day;
    public string Currency=>Amounts?.Currency??"";
    public string Total=>Amounts?.Paid?.ToString("#,0.######",System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))??"";
    public string Short=>Hash.Length>12?Hash[..12]:Hash;
}
public record Receipt(string Id,string Key,string Hash,string Reason,int Attempt);
public record Bundle(string Folder,string Time,string State,int Count);
public sealed partial class Store : IDisposable
{
    public string Root {get;}
    public int NeedsRecovery {get;private set;}
    readonly FileStream? locked;
    readonly SqliteConnection db;
    public const string DirectoryName="MTL-Collector-Store";
    public static string SelectedParent(string selected)
    {
        if(!Path.IsPathFullyQualified(selected))throw new Stop("Chọn một thư mục kho trên máy.");
        var folder=new DirectoryInfo(selected);
        if(folder.Name.Equals(DirectoryName,StringComparison.OrdinalIgnoreCase))folder=folder.Parent!;
        for(var d=folder;d!=null;d=d.Parent)
            if(File.Exists(Path.Combine(d.FullName,".collector-v1")))
                throw new Stop("Không tạo kho lồng nhau. Hãy chọn MTL-Collector-Store hoặc thư mục cha của kho.");
        return folder.FullName;
    }
    public static string Home=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MTL Invoice Collector");
    public static string Prepare(string parent)
    {
        if(!Path.IsPathFullyQualified(parent) || parent.StartsWith(@"\\") || parent.Contains("..")) throw new Stop("Chọn thư mục riêng trên ổ cục bộ.");
        string root=Path.GetFullPath(Path.Combine(parent,DirectoryName));
        if(new DriveInfo(Path.GetPathRoot(root)!).DriveType!=DriveType.Fixed)throw new Stop("Cần ổ cục bộ hỗ trợ quyền NTFS.");
        for(var d=new DirectoryInfo(root);d!=null;d=d.Parent)
        {
            if(d.Exists && (d.Attributes.HasFlag(FileAttributes.ReparsePoint) || Directory.Exists(Path.Combine(d.FullName,".git")) ||
                File.Exists(Path.Combine(d.FullName,".mtl-index.json")) || File.Exists(Path.Combine(d.FullName,"MTL.Invoice.Collector.exe")) ||
                Regex.IsMatch(d.Name.Normalize(),@"^(data|history|hoa don xml|hóa đơn xml|sao lưu excel|mailboxes|intake|inbox|web-data|onedrive(?: - .*)?)$",RegexOptions.IgnoreCase)))
                throw new Stop("Chọn kho độc lập ngoài mã nguồn, OneDrive, hộp thư, dữ liệu mua vào và lịch sử.");
        }
        var marker=Path.Combine(root,".collector-v1");
        if(Directory.Exists(root) && !File.Exists(marker) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new Stop("Thư mục đã chứa dữ liệu không thuộc Collector.");
        var dir=Directory.CreateDirectory(root);
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        dir.SetAccessControl(acl);
        if(!File.Exists(marker))File.WriteAllText(marker,"MTL Collector 1");
        return root;
    }
    public Store(string parent):this(parent,null){}
    internal Store(string parent,ApiCompany? company)
    {
        if(company==null&&File.Exists(Path.Combine(parent,DirectoryName,ApiCompany.Marker)))
            throw new Stop("Đây là kho API riêng. Hãy mở bằng Công ty · API Viettel.");
        Root=Prepare(parent);
        try{locked=new FileStream(Full(".lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException){throw new Stop("Kho đang được ứng dụng khác sử dụng.");}
        db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Full("collector.sqlite"),Pooling=false}.ToString());
        try{
            db.Open();
            PrepareObservations();
            Exec("""
            PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA busy_timeout=4000;
            CREATE TABLE IF NOT EXISTS runs(id TEXT PRIMARY KEY,scope TEXT,started TEXT,state TEXT,complete INTEGER,note TEXT);
            CREATE TABLE IF NOT EXISTS wanted(run TEXT,k TEXT,rowdata TEXT,PRIMARY KEY(run,k));
            CREATE TABLE IF NOT EXISTS docs(tax TEXT,hash TEXT,k TEXT,rel TEXT,bill TEXT,firstRun TEXT,seen TEXT,PRIMARY KEY(tax,hash));
            CREATE INDEX IF NOT EXISTS by_key ON docs(tax,k);
            CREATE TABLE IF NOT EXISTS receipts(run TEXT,k TEXT,hash TEXT,reason TEXT,attempt INTEGER,stamp TEXT);
            CREATE TABLE IF NOT EXISTS batches(run TEXT,ticket TEXT PRIMARY KEY,selection TEXT,attempt INTEGER,state TEXT);
            CREATE TABLE IF NOT EXISTS bundles(run TEXT,folder TEXT,stamp TEXT,state TEXT,n INTEGER);
            UPDATE runs SET state='Gián đoạn' WHERE state='Đang chạy';
            UPDATE batches SET state='Gián đoạn' WHERE state='Đang chờ';
            """);
            Recover();
        }catch{Dispose();throw;}
    }
    internal static Store ReadOnly(string root)=>new Store(root,true);
    Store(string root,bool readOnly){
        Root=Path.GetFullPath(root);
        db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Full("collector.sqlite"),Pooling=false,Mode=SqliteOpenMode.ReadOnly}.ToString());
        try{db.Open();Exec("PRAGMA query_only=ON");}
        catch{Dispose();throw;}
    }
    public void Dispose(){db.Dispose();locked?.Dispose();}
    public string Full(string rel)
    {
        var path=Path.GetFullPath(Path.Combine(Root,rel));
        if(!path.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new Stop("Ngoài kho Collector.");
        for(var p=path; p!=Root && p!=null; p=Path.GetDirectoryName(p))
            if((Directory.Exists(p)||File.Exists(p)) && File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
                throw new Stop("Không hỗ trợ liên kết tệp trong kho.");
        return path;
    }
    SqliteCommand Cmd(string sql,params object[] args)
    {
        var c=db.CreateCommand(); c.CommandText=sql;
        for(int i=0;i<args.Length;i++)c.Parameters.AddWithValue("$"+i,args[i]);
        return c;
    }
    void Exec(string sql,params object[] args){using var c=Cmd(sql,args);c.ExecuteNonQuery();}
    List<T> Query<T>(string sql,Func<SqliteDataReader,T> map,params object[] args)
    {
        using var c=Cmd(sql,args);using var r=c.ExecuteReader();var list=new List<T>();while(r.Read())list.Add(map(r));return list;
    }
    static string Now=>DateTimeOffset.UtcNow.ToString("O");
    static string Json(object o)=>JsonSerializer.Serialize(o);
    public Run Start(Scope s)
    {
        s.Validate();var run=new Run(Guid.NewGuid().ToString("N"),s,Now,"Đang chạy",false,"Chưa xác minh danh sách.");
        Exec("INSERT INTO runs VALUES($0,$1,$2,$3,0,$4)",run.Id,Json(s),run.Started,run.State,run.Note);return run;
    }
    public List<Run> History()=>Query("SELECT * FROM runs ORDER BY started DESC",
        r=>new Run(r.GetString(0),JsonSerializer.Deserialize<Scope>(r.GetString(1))!,r.GetString(2),r.GetString(3),r.GetBoolean(4),r.GetString(5)));
    public Run Get(string id)=>History().Single(x=>x.Id==id);
    public void State(string id,string state,string note,bool complete=false) {
        Exec("UPDATE runs SET state=$1,note=$2,complete=$3 WHERE id=$0",id,state,note,complete);
        Snapshot(id);
    }
    public void Expect(string id,IEnumerable<Row> rows)
    {
        using var tx=db.BeginTransaction();
        foreach(var row in rows){
            using var c=Cmd("INSERT OR REPLACE INTO wanted VALUES($0,$1,$2)",id,row.Key,Json(row));
            c.Transaction=tx;c.ExecuteNonQuery();
        }
        tx.Commit();
    }
    public List<Row> Rows(string id)=>Query("SELECT rowdata FROM wanted WHERE run=$0 ORDER BY rowid",r=>JsonSerializer.Deserialize<Row>(r.GetString(0))!,id);
    public string Batch(string run,IEnumerable<Row> rows,int attempt)
    {
        string ticket=Guid.NewGuid().ToString("N");
        Exec("INSERT INTO batches VALUES($0,$1,$2,$3,'Đang chờ')",run,ticket,Json(rows.Select(r=>r.Key)),attempt);
        return ticket;
    }
    public void EndBatch(string ticket,string state)=>Exec("UPDATE batches SET state=$1 WHERE ticket=$0",ticket,state);
    public void Log(string id,string key,string hash,string reason,int attempt=0)=>Exec("INSERT INTO receipts VALUES($0,$1,$2,$3,$4,$5)",id,key,hash,reason,attempt,Now);
    public List<Receipt> Receipts(string id)=>Query("SELECT run,k,hash,reason,attempt FROM receipts WHERE run=$0 ORDER BY rowid DESC",
        r=>new Receipt(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetInt32(4)),id);
    public void Publish(string id,string rel,string state,int n)=>Exec("INSERT INTO bundles VALUES($0,$1,$2,$3,$4)",id,rel,Now,state,n);
    public List<Bundle> Bundles(string id)=>Query("SELECT folder,stamp,state,n FROM bundles WHERE run=$0 ORDER BY rowid DESC",
        r=>new Bundle(r.GetString(0),r.GetString(1),r.GetString(2),r.GetInt32(3)),id);
    record Stored(string Hash,string Rel,string Key,Bill? Bill,string First,string Seen);
    List<Stored> Docs(string tax)=>Query("SELECT hash,rel,k,bill,firstRun,seen FROM docs WHERE tax=$0",r=>
        new Stored(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3)==""?null:JsonSerializer.Deserialize<Bill>(r.GetString(3)),r.GetString(4),r.GetString(5)),tax);
    public bool Intact(string rel,string hash)
    {
        try{return Files.Sha(Files.Read(Full(rel)))==hash;}catch(Exception e) when(e is IOException or Stop or UnauthorizedAccessException){return false;}
    }
    // Use exactly the same destination for a direct download and a recovered XML.
    static string XmlPath(Scope scope,Bill bill,string hash)=>
        Path.Combine(scope.Provider,scope.Tax,bill.Identity.Date.Year.ToString("D4",System.Globalization.CultureInfo.InvariantCulture),
            bill.Identity.Date.Month.ToString("D2",System.Globalization.CultureInfo.InvariantCulture),"XML",hash+".xml");
    void Recover()
    {
        var roots=new[]{"MISA","VIETTEL"}.Select(Full).Where(Directory.Exists);
        var opt=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
        var indexed=Query("SELECT rel,hash,k FROM docs",r=>(path:r.GetString(0),digest:r.GetString(1),key:r.GetString(2)));
        NeedsRecovery=indexed.Count(d=>!Intact(d.path,d.digest) || (d.key==""&&d.path.EndsWith(".xml")));
        var known=indexed.Select(d=>d.path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots)
        foreach(var file in Directory.EnumerateFiles(root,"*",opt))
        {
            var rel=Path.GetRelativePath(Root,file);
            if(known.Contains(rel))continue;
            if(file.EndsWith(".part")){ NeedsRecovery++;continue; }
            var tax=rel.Split(Path.DirectorySeparatorChar)[1];
            if(rel.Contains("Goi-goc"))continue;
            if(!Scope.ValidTax(tax) || !Regex.IsMatch(Path.GetFileName(file),@"^[0-9A-F]{64}\.(xml|bin)$"))continue;
            var hash=Path.GetFileNameWithoutExtension(file);
            if(!Intact(rel,hash))continue;
            NeedsRecovery++;
            // Files left between rename and SQLite commit need a fresh match.
            Exec("INSERT OR IGNORE INTO docs VALUES($0,$1,'',$2,'','','')",tax,hash,rel);
        }
    }
    public void Hold(Run run,byte[] bytes,string reason,int attempt=0)=>Save(run,bytes,null,null,reason,attempt);
    void Save(Run run,byte[] bytes,Bill? bill,Row? expected,string reason,int attempt)
    {
        string hash=Files.Sha(bytes), tax=run.Scope.Tax;
        var known=Query("SELECT rel FROM docs WHERE tax=$0 AND hash=$1",r=>r.GetString(0),tax,hash).SingleOrDefault();
        var rel=known??(bill==null?Path.Combine(run.Scope.Provider,tax,"Can-kiem-tra",hash+".bin"):
            XmlPath(run.Scope,bill,hash));
        bool duplicate=known!=null && Intact(rel,hash);
        if(!duplicate)
        {
            if(File.Exists(Full(rel)))File.Move(Full(rel),Full(rel+"."+Guid.NewGuid().ToString("N")+".damaged"));
            Files.Atomic(Full(rel),bytes);
        }
        if(bill!=null && rel.EndsWith(".bin"))
        {
            var target=XmlPath(run.Scope,bill,hash);
            Directory.CreateDirectory(Path.GetDirectoryName(Full(target))!);
            if(!File.Exists(Full(target))) File.Move(Full(rel),Full(target));
            if(!Intact(target,hash))throw new Stop("Bản khôi phục sai mã băm.");
            rel=target;
        }
        Exec("""
        INSERT INTO docs VALUES($0,$1,$2,$3,$4,$5,$6)
        ON CONFLICT(tax,hash) DO UPDATE SET k=excluded.k,rel=excluded.rel,bill=excluded.bill,
        firstRun=CASE WHEN docs.k='' THEN excluded.firstRun ELSE docs.firstRun END,seen=excluded.seen WHERE excluded.k<>''
        """,tax,hash,bill?.Identity.Key??"",rel,bill==null?"":Json(bill),run.Id,expected==null?"":Json(expected));
        Log(run.Id,expected?.Key??"",hash,reason!=""?reason:duplicate?"Trùng SHA-256":"Đã nhận",attempt);
    }
    public void Receive(Run run,byte[] bytes,IReadOnlyDictionary<string,Row>? selected,int attempt=0)
    {
        if(run.Scope.Provider=="VIETTEL" || run.Scope.Mode=="File"){Ingest(run,bytes,selected,attempt);return;}
        List<byte[]> xml;
        try{xml=Files.Unpack(bytes);}
        catch(Exception e) when(e is InvalidDataException or Stop or NotSupportedException or IOException)
        {Hold(run,bytes,e is Stop?e.Message:"ZIP hỏng hoặc không đọc được.",attempt);return;}
        foreach(var data in xml)Accept(run,data,selected,attempt);
        if(Files.Zip(bytes))try{SaveSalesPdfs(run,InvoicePdf.Parts(bytes));}
        catch(InvalidDataException){Log(run.Id,"","","Không thể kiểm kê PDF trong giới hạn gói.",attempt);}
    }
    void Accept(Run run,byte[] data,IReadOnlyDictionary<string,Row>? selected,int attempt)
    {
            Bill bill;
            try{bill=Reader.Parse(data);}
            catch(Stop e){Hold(run,data,e.Message,attempt);return;}
            var row=bill.Identity;
            bool issued=selected!=null && selected.TryGetValue(row.Key,out var listed) && listed.Publication &&
                run.Scope.Provider=="VIETTEL" && run.Scope.Includes(listed);
            if(!issued&&!run.Scope.Includes(row)){Hold(run,data,row.Tax!=run.Scope.Tax?"Sai MST bên bán.":"Ngoài kỳ hoặc ký hiệu.",attempt); return;}
            if(selected!=null){
                if(!selected.TryGetValue(row.Key,out var wanted) || !wanted.DateMatches(row))
                {Hold(run,data,"Không khớp danh sách lô hoặc ngày lập.",attempt);return;}
                row=wanted;
            }else Expect(run.Id,[row]);
            Save(run,data,bill,row,bill.Reason,attempt);
    }
    public List<Entry> Check(Run run,IEnumerable<Row>? input=null, bool auditRefresh=true, CancellationToken ct=default)
    {
        var rows=(input??Rows(run.Id)).ToList();
        var provenance=Seen(run.Scope);
        var index=Docs(run.Scope.Tax).Where(x=>x.Key!="").ToLookup(x=>x.Key);
        // An API row needs an exact file binding for this run. A key in another run
        // cannot satisfy a failed download, refresh, or skipped calendar interval.
        var bound=run.Scope.Mode=="Api"?Query("SELECT k,xml FROM api_files WHERE run=$0 AND xml<>''",
            r=>(Key:r.GetString(0),Hash:r.GetString(1)),run.Id).ToDictionary(x=>x.Key,x=>x.Hash):null;
        var gaps=bound==null?[]:ApiGaps(run.Id);
        var failed=auditRefresh?Receipts(run.Id).Where(x=>x.Reason=="Chưa kiểm tra lại được phiên bản.").Select(x=>x.Key).ToHashSet():[];
        return rows.Select(r=>{
            ct.ThrowIfCancellationRequested();
            var versions=index[r.Key].ToArray();
            if(bound!=null&&(!bound.TryGetValue(r.Key,out var expected)||!versions.Any(v=>v.Hash==expected)))
                return new Entry(r,"Thiếu","Chưa xác minh XML cho lượt API này.");
            if(versions.Length==0 || !versions.Any(v=>provenance.ContainsKey(v.Hash)))return new Entry(r,"Thiếu","Chưa nhận được XML đúng khóa.");
            if(versions.Length>1)return new Entry(r,"Xung đột",$"{versions.Length} bản khác SHA-256, giữ toàn bộ để kiểm tra.");
            var v=versions[0];
            Bill b; Preview preview;
            try{
                var data=Files.Read(Full(v.Rel),Files.XmlMax);
                if(Files.Sha(data)!=v.Hash)return new Entry(r,"Thiếu","Tệp sai SHA-256.",v.Hash,v.Rel);
                b=Reader.Parse(data,out preview);
            }catch(Exception ex)when(ex is IOException or Stop or UnauthorizedAccessException){
                return new Entry(r,ex is Stop?"Cần kiểm tra":"Thiếu",ex is Stop?ex.Message:"Tệp mất hoặc không đọc được.",v.Hash,v.Rel);
            }
            if(gaps.Any(g=>g.Contains(b.Identity.Date)))return new Entry(r,"Thiếu","Ngày lập XML thuộc khoảng chưa xác nhận.");
            if(!r.Valid || !run.Scope.Includes(r) || b.Identity.Key!=r.Key || (r.Publication && run.Scope.Provider!="VIETTEL"))
                return new Entry(r,"Cần kiểm tra","Sai khóa XML hoặc ngoài phạm vi.",v.Hash,v.Rel);
            var changed=provenance[v.Hash] is Row last && last.Source==r.Source &&
                (r.Source is "normal" or "cash" ? (last with {Number=r.Number})!=r :
                 r.Source=="viettel" && (last.Date!=r.Date||last.Status!=r.Status||last.Ref!=r.Ref||last.Authority!=r.Authority||last.Kind!=r.Kind));
            if(!r.DateMatches(b.Identity)||changed)return new Entry(r,"Thiếu","Ngày, trạng thái hoặc tham chiếu đã đổi. Cần tải lại.",v.Hash,v.Rel,b.Amounts,b.Related)
                {XmlDate=b.Identity.Date,XmlNumber=b.Identity.Number,Preview=preview,Buyer=preview.Name,BuyerTax=preview.BuyerTax};
            var why=failed.Contains(r.Key)?"Chưa kiểm tra lại được phiên bản.":r.Hold!=""?r.Hold:b.Reason;
            if(r.Web?.Warning is {Length:>0} warn)why=(why+" "+warn).Trim();
            var delta=Compare(r.Listed,b.Amounts);
            if(delta!="")why=(why+" "+delta).Trim();
            return new Entry(r,why!=""?"Cần kiểm tra":v.First==run.Id?"Đã tải":"Đã có",why,v.Hash,v.Rel,b.Amounts,b.Related){
                ReplacementCandidate=bound!=null&&r.Status=="Hóa đơn thay thế"&&r.Hold!=""&&why==r.Hold&&
                    b.Reference!=null&&b.Reason==Reader.RelatedDocument&&delta==""&&!failed.Contains(r.Key),
                Type=b.Kind,XmlNumber=b.Identity.Number,Reference=b.Reference,XmlDate=b.Identity.Date,Preview=preview,Buyer=preview.Name,BuyerTax=preview.BuyerTax};
        }).ToList();
    }
    public List<string> Versions(Run run,string key)=>Query("SELECT hash FROM docs WHERE tax=$0 AND k=$1 ORDER BY hash",r=>r.GetString(0),run.Scope.Tax,key);
}
