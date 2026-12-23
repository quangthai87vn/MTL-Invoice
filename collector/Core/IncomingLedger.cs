using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MTLInvoice;

namespace Collector;

internal record MailSource(string Account,string Profile,string Path,string Protocol) {
    public ImapSettings? Server {get;init;}
    public DateTime? From {get;init;}
    public bool? Scheduled {get;init;}
    public bool? Follow {get;init;}
    public bool Enabled {get;init;}=true;
    public string? Joined {get;init;}
    public string? Cipher {get;init;}
    public string Revision {get;init;}="";
    [JsonIgnore] public string MailboxId=>Joined??Id;
    [JsonIgnore] public string Method=>Server==null?"Thunderbird":"IMAP";
    [JsonIgnore] public string Id => Server!=null?Server.Identity(Account):Mail.Hash(Encoding.UTF8.GetBytes((Profile+"|"+Path).ToUpperInvariant()));
    [JsonIgnore] public string Label => Server!=null?Account+" · IMAP / "+Server.Folder:Account+" · "+System.IO.Path.GetFileName(Profile)+" · "+System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path));
    public static MailSource[] Find(string? root=null) => Inbox.Find(root,true).Where(b=>Local.Safe(b.Path))
        .Select(b=>new MailSource(b.Account,System.IO.Path.GetFullPath(b.Profile),System.IO.Path.GetFullPath(b.Path),b.Protocol.ToUpperInvariant())).ToArray();
}
internal record MailPlan(string Tax,string Parent,DateTime Start,MailSource[] Boxes,bool Auto=false,bool Links=false) {
    public string Root=>Path.Combine(Parent,"Mua-vao-"+Tax);
    public void Validate(IEnumerable<MailSource>? known=null){
        if(!Scope.ValidTax(Tax)||!Local.Safe(Root)||!Path.IsPathFullyQualified(Parent))throw new Stop("Chọn thư mục cục bộ và kiểm tra MST.");
        if(Boxes.Select(b=>b.Id).Distinct().Count()!=Boxes.Length)throw new Stop("Kết nối đã tồn tại.");
        foreach(var b in Boxes){
            b.Server?.Validate(b.Account);
            if(b.MailboxId.Length!=64||!b.MailboxId.All(char.IsAsciiHexDigit))throw new Stop("Kiểm tra mã hộp thư.");
        }
        var banned=new[]{"MTL-Collector-Store","Ban-xuat","Thunderbird","ImapMail","Mail","ApiTests"};
        var parts=Path.GetFullPath(Parent).Split('\\');
        if(parts.Any(s=>banned.Contains(s,StringComparer.OrdinalIgnoreCase)||Regex.IsMatch(s,@"^(Viettel|Mua-vao)-\d{10}",RegexOptions.IgnoreCase)) ||
            Boxes.Concat(known??[]).Where(b=>b.Server==null).Any(b=>Local.Overlap(b.Profile,Root)||Local.Overlap(Path.GetDirectoryName(b.Path)!,Root)))
            throw new Stop("Kho mua vào phải nằm ngoài kho bán ra và hồ sơ thư.");
    }
}

internal static class Local {
    internal static bool Safe(string path) {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path[1]!=':'||path[2..].Contains(':'))return false;
        if(new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed)return false;
        for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p)){
            try{if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;}
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
        }
        return true;
    }
    internal static bool Overlap(string a,string b){
        static string Full(string s)=>Path.GetFullPath(s).TrimEnd('\\')+"\\";
        return Full(a).StartsWith(Full(b),StringComparison.OrdinalIgnoreCase)||Full(b).StartsWith(Full(a),StringComparison.OrdinalIgnoreCase);
    }
    internal static void Private(string root){
        if(!Safe(root))throw new Stop("Đường dẫn không an toàn hoặc đã chuyển hướng.");
        if(!Directory.Exists(root)){
            using var identity=WindowsIdentity.GetCurrent();
            var security=new DirectorySecurity();
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new FileSystemAccessRule(identity.User!,FileSystemRights.FullControl,
                InheritanceFlags.ObjectInherit|InheritanceFlags.ContainerInherit,PropagationFlags.None,AccessControlType.Allow));
            new DirectoryInfo(root).Create(security);
        }
    }
    internal static void Atomic(string path,byte[] bytes,bool replace=true){
        if(!Safe(path))throw new Stop("Không ghi vào đường dẫn đã chuyển hướng.");
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes);f.Flush(true);}
            File.Move(temp,path,replace);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

internal record Delivery(string Box,string Account,string Message,DateTime Received,string Source,string LinkHash="",
    string? ConnectionId=null,string Method="Thunderbird",string DateSource="",DateTimeOffset? Utc=null,string Sender="",string Host="",bool Discovered=false);
internal record SourceResult(string Id,string Label,string Status,int Read,int Added,bool Error,bool Blocked,string Revision,DateTime? Success);
internal record ImapStamp(string Connection,string Folder,uint Validity,uint Uid,string Fingerprint,DateTimeOffset? Received,
    string DateSource,string[] Parts,bool Deferred,bool Retry,int FilterVersion=0);
internal record Purchase(string Hash,string Key,DateOnly Date,List<Delivery> Origins) {
    public PdfReceipt? Pdf {get;set;}
    public DateTime? Stored {get;set;}
    public List<PdfAttempt> Attempts {get;init;}=[];
}
internal record PendingMail(Delivery Origin,string Reason){
    // Preserve the stored reason from v1 so old pending links can be classified without rewriting history.
    internal const string LinkOff="Tải liên kết đang tắt. Kiểm tra thư hoặc bật trong Cấu hình email.";
    internal static bool LegacyNoise(string reason)=>reason is
        "Không có XML hoặc liên kết được hỗ trợ. Kiểm tra thư gốc." or
        "Không có XML đọc được. Kiểm tra tệp và đồng bộ thư." or
        "XML lỗi hoặc chưa hỗ trợ. Kiểm tra thư gốc." or
        "XML/ZIP lỗi hoặc quá giới hạn. Kiểm tra thư gốc.";
    internal bool Deferred=>Reason==LinkOff&&Origin.LinkHash!="";
}
internal sealed class MailRun {
    public string Id {get;init;}=Guid.NewGuid().ToString("N");
    public DateTime Time {get;init;}=DateTime.Now;
    public string Source {get;init;}="Thunderbird";
    public string Period {get;init;}="";
    public int Read {get;set;}
    public int Ignored {get;set;}
    public int Links {get;set;}
    public int Added {get;set;}
    public int PdfAdded {get;set;}
    public int Pairs {get;set;}
    public int FileErrors {get;set;}
    public int Duplicates {get;set;}
    public int Other {get;set;}
    public string State {get;set;}="Gián đoạn";
    public HashSet<string> Files {get;init;}=[];
    public List<PendingMail> Issues {get;init;}=[];
    public List<SourceResult> Results {get;init;}=[];
    internal int ReviewCount=>Issues.Count(x=>!x.Deferred);
    internal int DeferredCount=>Issues.Where(x=>x.Deferred).Select(x=>x.Origin.LinkHash).Distinct().Count();
    public string Summary=>$"{Read} thư"+(Ignored>0?$" · {Ignored} bỏ qua":"")+$" · {Links} liên kết"+
        (DeferredCount>0?$" · {DeferredCount} chờ tải":"")+$" · {Added} mới · {Duplicates} trùng · {ReviewCount} cần kiểm tra · {Other} khác MST"+(Files.Count==0?"":$" · {PdfAdded} PDF mới · {Math.Max(0,Pairs-PdfAdded)} PDF có sẵn · {Pairs} đủ cặp · {Files.Count-Pairs} thiếu · {FileErrors} lỗi tệp");
}
internal record IncomingIndex(string Tax,List<Purchase> Invoices,List<PendingMail> Waiting,List<MailRun> History,int Version=1){
    public HashSet<PortalPermission> PortalPermissions {get;init;}=[];
    public Dictionary<string,ImapStamp> Messages {get;init;}=[];
}
internal record PurchaseView(Purchase? File,Delivery[] Origins,ExcelInvoice? Data,string Reason,string Nature,string Currency) {
    internal FileState State {get;init;}=new(false,false,false,false,"Chưa xác định","Cần đối chiếu thư.");
    public bool Approved=>File!=null&&Data!=null&&Reason=="";
    public bool WaitingLink=>File==null&&Reason==PendingMail.LinkOff&&Origins[0].LinkHash!="";
    public bool NeedsReview=>!Approved&&!WaitingLink;
    public DateTime Date=>File?.Date.ToDateTime(TimeOnly.MinValue)??Origins[0].Received;
    public bool Matches(InvoiceFilter filter,string quick){
        var src=Origins[0];
        var evidence=string.Join(" ",Origins.Where(o=>(filter.Account==""||o.Box==filter.Account)&&
            (filter.Source==""||o.Source.Equals(filter.Source,StringComparison.OrdinalIgnoreCase))).Select(o=>o.Sender+" "+o.Host));
        var outcome=new Outcome(new(src.Message,src.Received,Reason,evidence,src.Account),src.Source,
            Data is null?null:new("",File!.Hash,new(Data.Seller,Data.SellerTax,Data.Number,Data.Series,Date)),Reason){Data=Data};
        outcome.Receipts.Clear();
        foreach(var item in Origins)outcome.Receipts.Add(new(item.Box,item.Source));
        return Date.Date>= (filter.From??DateTime.MinValue).Date && Date.Date<=(filter.To??DateTime.MaxValue).Date &&
            (filter with{From=null,To=null}).Matches(outcome,quick);
    }
}
internal sealed partial class IncomingLedger : IDisposable {
    readonly MailPlan plan;
    readonly FileStream gate;
    readonly string index;
    readonly IncomingIndex book;
    readonly Dictionary<string,Purchase> hashes;
    readonly Dictionary<string,int> keys;
    internal IReadOnlyList<MailRun> History=>book.History;
    internal IncomingLedger(MailPlan plan){
        this.plan=plan;
        plan.Validate();
        Local.Private(plan.Root);
        index=Path.Combine(plan.Root,"incoming-v1.json");
        var mutex=Path.Combine(plan.Root,"incoming.lock");
        if(!Local.Safe(index)||!Local.Safe(mutex))throw new Stop("Kiểm tra đường dẫn chỉ mục.");
        gate=File.Open(mutex,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try{
            book=File.Exists(index)?JsonSerializer.Deserialize<IncomingIndex>(File.ReadAllBytes(index))??throw new InvalidDataException():new(plan.Tax,[],[],[]);
            if(book.Version!=1||book.Tax!=plan.Tax)throw new Stop("Chỉ mục không đúng MST hoặc phiên bản.");
            hashes=book.Invoices.ToDictionary(x=>x.Hash);
            keys=book.Invoices.GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>g.Count());
            foreach(var f in book.Invoices){
                Recover(f);
                foreach(var o in f.Origins)Remember(o);
            }
        }catch{gate.Dispose();throw;}
    }
    public void Dispose()=>gate.Dispose();
    void Commit(){
        var backup=index+".before-pdf";
        if(File.Exists(index)&&!File.Exists(backup))Local.Atomic(backup,File.ReadAllBytes(index),false);
        Local.Atomic(index,JsonSerializer.SerializeToUtf8Bytes(book));
    }
    internal IReadOnlyDictionary<string,ImapStamp> Messages=>book.Messages;
    // Earlier IMAP scans sometimes recorded only an attachment hash, not the rejection reason, in Parts.
    internal HashSet<string> LegacyCandidates(string connection)=>book.Waiting
        .Where(x=>(x.Origin.ConnectionId??x.Origin.Box)==connection&&x.Origin.LinkHash==""&&PendingMail.LegacyNoise(x.Reason))
        .Select(x=>x.Origin.Message).ToHashSet();
    internal void Mark(string key,ImapStamp stamp){
        book.Messages[key]=stamp;
        if(book.Messages.Count%32==0)Commit();
    }
    internal void Begin(MailRun run){book.History.Insert(0,run);Commit();}
    internal void Finish(MailRun run,string state){
        var affected=book.Invoices.Where(x=>run.Files.Contains(x.Hash)).Select(f=>Status(f)).ToArray();
        run.Pairs=affected.Count(x=>x.Pair);
        run.FileErrors=affected.Count(x=>x.Review);
        run.State=state;Commit();
    }
    internal void Flag(MailRun run,Delivery src,string reason){
        var issue=new PendingMail(src,reason);
        if(!run.Issues.Contains(issue))run.Issues.Add(issue);
        if(!book.Waiting.Contains(issue))book.Waiting.Add(issue);
    }
    internal void DismissNoise(Delivery src)=>book.Waiting.RemoveAll(x=>x.Origin.LinkHash==""&&PendingMail.LegacyNoise(x.Reason)&&
        (x.Origin.ConnectionId??x.Origin.Box)==(src.ConnectionId??src.Box)&&x.Origin.Message==src.Message);
    internal void Resolve(Delivery src)=>book.Waiting.RemoveAll(x=>(x.Origin.ConnectionId??x.Origin.Box)==(src.ConnectionId??src.Box)&&x.Origin.Message==src.Message);
    internal string Location(Purchase f,bool? review=null){
        if(!Regex.IsMatch(f.Hash,@"\A[A-F0-9]{64}\z"))throw new Stop("Chỉ mục XML không hợp lệ.");
        var name=Path.Combine(plan.Root,(review??keys[f.Key]>1)?"Doi-chieu":f.Date.ToString(@"yyyy\\MM"),f.Hash+".xml");
        if(!Local.Safe(name))throw new Stop("Đường dẫn XML đã thay đổi.");
        return name;
    }
    // The committed index acts as the intent record. A crash before the rename is replayed on open.
    void Recover(Purchase f){
        var dest=Location(f);
        if(File.Exists(dest))return;
        var normal=Location(f,false);
        var pending=normal+".pending";
        var origin=File.Exists(normal)?normal:pending;
        if(File.Exists(origin)&&Local.Safe(origin)&&new FileInfo(origin).Length<=16*1024*1024&&Mail.Hash(File.ReadAllBytes(origin))==f.Hash){
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Move(origin,dest);
        }
    }
    internal byte[] Verified(Purchase f){
        var path=Location(f);
        if(!File.Exists(path)||new FileInfo(path).Length>16*1024*1024)throw new Stop("Thiếu XML hoặc tệp quá lớn. Quét lại nguồn.");
        var bytes=File.ReadAllBytes(path);
        if(Mail.Hash(bytes)!=f.Hash||Inspect(bytes,plan.Tax).Key!=f.Key)throw new Stop("XML đã thay đổi. Kiểm tra bản gốc.");
        return bytes;
    }
    internal record Parsed(string Key,DateOnly Date,ExcelInvoice? Data,string Reason,string Nature,string Currency);
    internal const string Different="Khác MST người mua";
    internal static Parsed Inspect(byte[] bytes,string tax){
        static Parsed Reject(string why)=>new("",default,null,why,"","");
        static XElement? One(XElement? e,string name)=>e?.Elements().SingleOrDefault(x=>x.Name.LocalName==name);
        static string Field(XElement? e,string name)=>One(e,name) is {HasElements:false} x?x.Value.Trim():"";
        try{
            var d=MTLInvoice.Invoice.ReadXml(bytes)?.DescendantsAndSelf().SingleOrDefault(x=>x.Name.LocalName=="DLHDon");
            if(d==null)return Reject("XML lỗi hoặc chưa hỗ trợ. Kiểm tra thư gốc.");
            var body=One(d,"NDHDon");
            var buyer=Field(One(body,"NMua"),"MST");
            if(!Scope.ValidTax(buyer))return Reject("Thiếu hoặc sai MST người mua. Đối chiếu XML.");
            if(buyer!=tax)return Reject(Different);
            var seller=Field(One(body,"NBan"),"MST");
            var amounts=One(body,"TToan");
            foreach(string label in new[]{"TgTCThue","TgTThue","TgTTTBSo"})_=One(amounts,label);
            var h=One(d,"TTChung");
            string form=Field(h,"KHMSHDon"),series=Field(h,"KHHDon"),number=Field(h,"SHDon");
            if(!Scope.ValidTax(seller)||form==""||series==""||number==""||!DateOnly.TryParseExact(Field(h,"NLap").Split('T')[0],
                ["yyyy-MM-dd","dd/MM/yyyy"],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var issued))
                return Reject("Thiếu định danh hoặc ngày lập. Đối chiếu XML.");
            var key=JsonSerializer.Serialize(new[]{tax,seller,form,series,number});
            // Some issuers always serialize <TTHDLQuan/>. An empty container is not a reference.
            static XElement? Reference(XElement? section){
                var item=One(section,"TTHDLQuan");
                return item!=null&&(!string.IsNullOrWhiteSpace(item.Value)||
                    item.DescendantsAndSelf().Attributes().Any(a=>!a.IsNamespaceDeclaration&&!string.IsNullOrWhiteSpace(a.Value)))?item:null;
            }
            var rel=Reference(h)??Reference(body);
            var code=Field(rel,"TCHDon") is {Length:>0} type?type:Field(h,"TCHDon");
            string title=Mail.Plain(Field(h,"THDon"));
            var kind=code switch{
                "2"=>"Thay thế","3"=>"Điều chỉnh",
                _ when title.Contains("thay the")=>"Thay thế",
                _ when title.Contains("dieu chinh")=>"Điều chỉnh",
                _=>rel==null?"Gốc":"Có tham chiếu"
            };
            string currency=Field(h,"DVTTe").ToUpperInvariant();
            ExcelInvoice? data=null;
            try{
                var values=ExcelInvoice.ReadData(d);
                _=values?.Total;
                data=values;
            }catch(Exception e) when(e is FormatException or OverflowException){ /* Identity is still usable for review. */ }
            string reason=kind!="Gốc"?kind+" · Đối chiếu hóa đơn liên quan.":data?.Total==null||!data.Calculated?"Đối chiếu tiền trước thuế, thuế và thanh toán.":
                currency!="VND"?"Kiểm tra đơn vị tiền tệ trước khi xuất.":"";
            return new(key,issued,data,reason,kind,currency);
        }catch(InvalidOperationException){return Reject("XML có nhiều trường định danh. Kiểm tra bản gốc.");}
    }
    internal void Receive(MailRun run,byte[] bytes,params Delivery[] sources){
        var parsed=Inspect(bytes,plan.Tax);
        if(parsed.Reason==Different){run.Other++;return;}
        if(parsed.Key==""){foreach(var src in sources)Flag(run,src,parsed.Reason);return;}
        var digest=Mail.Hash(bytes);
        bool fresh=!hashes.TryGetValue(digest,out var file);
        file??=new(digest,parsed.Key,parsed.Date,[]){Stored=DateTime.Now};
        if(file.Key!=parsed.Key||file.Date!=parsed.Date)throw new Stop("Chỉ mục XML không khớp.");
        var normal=Location(file,false);
        var target=fresh?normal:Location(file);
        bool writing=!File.Exists(target);
        if(!writing){
            if(new FileInfo(target).Length!=bytes.Length||Mail.Hash(File.ReadAllBytes(target))!=digest){
                Flag(run,sources[0],"XML trên đĩa đã thay đổi. Giữ bản gốc để kiểm tra.");return;
            }
        }else{
            Directory.CreateDirectory(Path.GetDirectoryName(normal)!);
            Local.Atomic(normal+".pending",bytes);
        }
        if(fresh){
            book.Invoices.Add(file);hashes.Add(digest,file);keys[file.Key]=keys.GetValueOrDefault(file.Key)+1;
            run.Added++;
        }else run.Duplicates++;
        foreach(var src in sources){
            // Enrich the previous receipt in place. Joining mailboxes must not duplicate a delivery.
            int pos=file.Origins.FindIndex(o=>SameReceipt(o,src)&&o.Sender==src.Sender);
            if(pos<0)pos=file.Origins.FindLastIndex(o=>SameReceipt(o,src)&&o.Sender=="");
            if(pos<0)file.Origins.Add(src);
            else if(src.Sender!="")file.Origins[pos]=src;
            Remember(src);
        }
        bool firstInRun=run.Files.Add(digest);
        string warning=keys[file.Key]>1?"Cùng khóa khác nội dung. Đối chiếu các phiên bản.":parsed.Reason;
        if(firstInRun&&warning!="")run.Issues.Add(new(sources[0],warning));
        if(fresh||writing)Commit();
        if(keys[file.Key]>1)foreach(var same in book.Invoices.Where(x=>x.Key==file.Key))Recover(same);
        else Recover(file);
        Verified(file);
    }
    internal byte[][] Cache(string link,Delivery? exact=null)=>book.Invoices
        .Where(f=>f.Origins.Any(o=>o.LinkHash==link&&(exact==null||o.Sender==exact.Sender&&SameReceipt(o,exact))))
        .Select(Verified).ToArray();
    internal List<PurchaseView> Rows(MailRun? run=null){
        var rows=new List<PurchaseView>();
        var grouping=plan.Boxes.ToDictionary(b=>b.Id,b=>b.MailboxId);
        Delivery ReportSource(Delivery o)=>grouping.TryGetValue(o.ConnectionId??o.Box,out var group)?o with{Box=group}:o;
        foreach(var f in book.Invoices.Where(f=>run==null||run.Files.Contains(f.Hash))){
            // Old Thunderbird receipts may coexist with their enriched copy. Keep history intact.
            var origins=f.Origins.OrderByDescending(o=>o.Sender!="").ThenByDescending(o=>o.ConnectionId!=null)
                .GroupBy(ReceiptKey).SelectMany(g=>g.First().Sender==""?g.Take(1):g.Where(o=>o.Sender!="").DistinctBy(o=>o.Sender))
                .Select(ReportSource).ToArray();
            try{
                var doc=Inspect(Verified(f),plan.Tax);
                rows.Add(new(f,origins,doc.Data,keys[f.Key]>1?"Cùng khóa khác nội dung. Đối chiếu các phiên bản.":doc.Reason,doc.Nature,doc.Currency){State=Status(f,true)});
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or Stop){
                rows.Add(new(f,origins,null,"XML thiếu hoặc đã thay đổi. Kiểm tra bản sao và quét lại.","",""){State=Status(f,false)});
            }
        }
        AddIssues(rows,(run?.Issues??book.Waiting).Select(x=>x with{Origin=ReportSource(x.Origin)}));
        return rows;
    }
    internal static void AddIssues(List<PurchaseView> rows,IEnumerable<PendingMail> issues){
        var known=rows.SelectMany(r=>r.Origins.Select(o=>(r.Reason,ReceiptKey(o)))).ToHashSet();
        foreach(var issue in issues.Where(x=>!x.Deferred&&!known.Contains((x.Reason,ReceiptKey(x.Origin)))))
            rows.Add(new(null,[issue.Origin],null,issue.Reason,"",""));
        foreach(var group in issues.Where(x=>x.Deferred).GroupBy(x=>x.Origin.LinkHash))
            rows.Add(new(null,group.Select(x=>x.Origin).Distinct().ToArray(),null,PendingMail.LinkOff,"",""));
    }
}
