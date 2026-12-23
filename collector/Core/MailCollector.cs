using MTLInvoice;
using System.Text.Json;

namespace Collector;

internal static class MailCollector {
    // One operation per process, and an exclusive file handle per company across processes.
    static readonly SemaphoreSlim work=new(1,1);
    internal static async Task<MailRun> ScanAsync(MailPlan plan,string? discovery,Action<string> progress,CancellationToken ct,
        Func<Portal,CancellationToken,Task<byte[]>>? fetch=null,MailAccess? access=null,bool automatic=false){
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var active=plan.Boxes.Where(b=>b.Enabled&&(!automatic||(b.Scheduled??plan.Auto))).ToArray();
        if(active.Length==0)throw new Stop("Bật ít nhất một kết nối trong Cấu hình email.");
        if(!await work.WaitAsync(0,ct))throw new Stop("Một lượt quét đang chạy.");
        try{
            var available=active.Any(x=>x.Server==null)?MailSource.Find(discovery):[];
            plan.Validate(available);
            using var db=new IncomingLedger(plan);
            var boxes=active.Where(b=>!automatic||Last(db.History,b) is not {Blocked:true}).ToArray();
            var run=new MailRun{
                Source=string.Join(" + ",boxes.Select(x=>x.Method).Distinct()),
                Period=string.Join(" · ",boxes.Select(b=>$"{b.Label} từ {b.From??plan.Start:dd/MM/yyyy}"))
            };
            if(boxes.Length==0){run.State="Cần đăng nhập lại";return run;}
            db.Begin(run);
            try{
                foreach(var box in boxes){
                    ct.ThrowIfCancellationRequested();
                    var context=new MailBatch(db,plan,box,run,progress,fetch,ct,access?.Allowed);
                    var origin=context.Origin("source",DateTime.MinValue,box.Method);
                    var last=Last(db.History,box);
                    int read=run.Read,added=run.Added;
                    string? error=null;bool blocked=false;
                    db.Resolve(origin);context.Tell();
                    IIncomingMailSource reader=box.Server==null?new ThunderbirdMailSource(available):
                        new ImapMailSource(access??new(plan.Tax));
                    for(int attempt=0;;attempt++){
                        try{context.Check();await reader.Scan(context);break;}
                        catch(Exception e){
                            ct.ThrowIfCancellationRequested();
                            (error,blocked)=MailAccess.Failure(e);
                            if(blocked||attempt>=2||box.Server==null){db.Flag(run,origin,error);break;}
                            await Task.Delay(500<<attempt,ct);error=null;
                        }
                    }
                    var status=error??(context.Incomplete?"Còn thư phải thử lại":run.Read>read?"Đã quét":box.Server==null||!context.InRange?"Không có thư trong kỳ":"Không có thư mới");
                    run.Results.Add(new(box.Id,box.Label,status,run.Read-read,run.Added-added,error!=null||context.Incomplete,blocked,box.Revision,
                        error==null&&!context.Incomplete?DateTime.Now:last?.Success));
                    context.Tell();
                }
                db.Finish(run,run.Results.Any(x=>x.Error)?(run.Results.All(x=>x.Error)?"Cần thử lại":"Hoàn thành một phần"):
                    run.ReviewCount>0?"Cần kiểm tra":run.DeferredCount>0?"Chờ tải liên kết":"Đã quét");
            }catch(OperationCanceledException){db.Finish(run,"Đã hủy");}
            catch{db.Finish(run,"Gián đoạn · Kiểm tra nguồn và ổ đĩa");throw;}
            return run;
        }finally{work.Release();}
    }
    internal static SourceResult? Last(IEnumerable<MailRun> history,MailSource b)=>
        history.SelectMany(r=>r.Results).FirstOrDefault(x=>x.Id==b.Id&&x.Revision==b.Revision);
}

internal record OldFile(string Name,string Hash,string[] Membership);
internal record OldPreview(string Tax,string Folder,List<OldFile> Files,int Valid,int Duplicate,int Other,int Invalid,int Conflict,string[] IndexErrors) {
    public override string ToString()=>$"MST {Tax} · {Valid} phù hợp · {Duplicate} trùng · {Other} khác MST · {Invalid} thiếu MST hoặc lỗi · {Conflict} xung đột."+
        (IndexErrors.Length==0?"":" Không đọc được "+IndexErrors.Length+" chỉ mục hộp thư.");
}

internal static class OldArchive {
    static byte[] Read(string path){
        if(!Local.Safe(path)||new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException();
        return File.ReadAllBytes(path);
    }
    internal static OldPreview Preview(MailPlan plan,string folder,CancellationToken ct){
        plan.Validate();
        if(!Local.Safe(folder)||Local.Overlap(folder,plan.Root))throw new Stop("Chọn thư mục 1.5 riêng, ngoài kho đích.");
        var seen=new HashSet<string>();
        var keys=new HashSet<string>();
        if(Directory.Exists(plan.Root)){
            using var db=new IncomingLedger(plan);
            foreach(var row in db.Rows())if(row.File is {} f){seen.Add(f.Hash);keys.Add(f.Key);}
        }
        var index=new Dictionary<string,List<string>>();
        var errors=new List<string>();
        foreach(string file in Directory.EnumerateFiles(folder,".mtl-inbox-*.json")){
            ct.ThrowIfCancellationRequested();
            string name=Path.GetFileNameWithoutExtension(file)[".mtl-inbox-".Length..];
            try{
                var ids=JsonSerializer.Deserialize<string[]>(Read(file))??throw new JsonException();
                if(ids.Any(id=>id==null||id.Length!=64||!id.All(char.IsAsciiHexDigit)))throw new JsonException();
                foreach(var id in ids.Distinct()){
                    if(!index.TryGetValue(id,out var accounts))index[id]=accounts=[];
                    accounts.Add(name);
                }
            }catch(Exception e) when(e is JsonException or IOException or InvalidDataException or UnauthorizedAccessException){errors.Add(name);}
        }
        int good=0,dup=0,other=0,bad=0,conflict=0;
        List<OldFile> files=[];
        foreach(string name in Directory.EnumerateFiles(folder,"*.xml",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=false,AttributesToSkip=FileAttributes.ReparsePoint})){
            ct.ThrowIfCancellationRequested();
            byte[] bytes;
            try{bytes=Read(name);}catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){bad++;continue;}
            var parsed=IncomingLedger.Inspect(bytes,plan.Tax);
            if(parsed.Reason==IncomingLedger.Different){other++;continue;}
            if(parsed.Key==""){bad++;continue;}
            var hash=Mail.Hash(bytes);
            if(!seen.Add(hash))dup++;
            else if(!keys.Add(parsed.Key))conflict++;
            else good++;
            files.Add(new(name,hash,index.GetValueOrDefault(hash)?.ToArray()??[]));
        }
        return new(plan.Tax,folder,files,good,dup,other,bad,conflict,errors.ToArray());
    }
    internal static MailRun Import(MailPlan plan,OldPreview preview,Dictionary<string,MailSource> mapping,CancellationToken ct){
        if(preview.Tax!=plan.Tax||Local.Overlap(preview.Folder,plan.Root))throw new Stop("Xem trước lại đúng công ty.");
        using var db=new IncomingLedger(plan);
        var run=new MailRun{Source="MTL Invoice 1.5",Period=preview.ToString(),Other=preview.Other};
        db.Begin(run);
        try{
            foreach(var file in preview.Files){
                ct.ThrowIfCancellationRequested();
                var bytes=Read(file.Name);
                if(Mail.Hash(bytes)!=file.Hash)throw new Stop("Tệp cũ đã đổi. Xem trước lại.");
                var sources=file.Membership.Where(mapping.ContainsKey).Select(x=>mapping[x]).Where(plan.Boxes.Contains)
                    .Distinct().Select(b=>new Delivery(b.MailboxId,b.Label,file.Hash,DateTime.MinValue,run.Source,ConnectionId:b.Id,Method:"Nhập cũ")).ToArray();
                if(sources.Length==0)sources=[new("","Không rõ hộp thư",file.Hash,DateTime.MinValue,run.Source)];
                db.Receive(run,bytes,sources);
            }
            db.Finish(run,"Đã nhập");
        }catch(OperationCanceledException){db.Finish(run,"Đã hủy");}
        catch{db.Finish(run,"Gián đoạn · Xem trước và nhập lại");throw;}
        return run;
    }
}

internal static class PurchaseReports {
    internal static string Export(MailPlan plan,string box="",HashSet<string>? only=null,CancellationToken ct=default){
        using var db=new IncomingLedger(plan);
        var rows=db.Rows().Where(x=>x.Approved&&(box==""||x.Origins.Any(o=>o.Box==box))&&(only==null||only.Contains(x.File!.Hash)))
            .OrderBy(x=>x.Date).ThenBy(x=>x.Data!.Number).ToArray();
        if(only!=null&&rows.Length!=only.Count)throw new Stop("Danh sách đã thay đổi. Tải lại sổ trước khi xuất.");
        var data=rows.Select(x=>x.Data!).ToArray();
        if(data.Length>1048570||data.Sum(x=>(long)x.Items.Length)>1048571)throw new Stop("Quá giới hạn Excel. Chọn kỳ ngắn hơn.");
        var dir=Path.Combine(plan.Root,"Excel");
        Local.Private(dir);
        var label=box==""?"":plan.Boxes.FirstOrDefault(x=>x.MailboxId==box)?.Account??"Hộp thư";
        string name=only!=null?"Theo bộ lọc "+Guid.NewGuid().ToString("N")[..12]:box==""?"Hóa đơn":"Hóa đơn - "+box[..12];
        var dest=Path.Combine(dir,name+".xlsx");
        var hash=dest+".sha256";
        if(!Local.Safe(dest)||!Local.Safe(hash))throw new Stop("Kiểm tra đường dẫn Excel.");
        bool exists=File.Exists(dest);
        string? old=null;
        if(exists){
            if(File.Exists(Path.Combine(dir,"~$"+name+".xlsx")))throw new Stop("Đóng Excel rồi xuất lại.");
            using(var input=File.Open(dest,FileMode.Open,FileAccess.Read,FileShare.None))
                old=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
            if(!File.Exists(hash)||File.ReadAllText(hash)!=old)throw new Stop("Excel đã sửa. Đổi tên tệp cũ hoặc xuất theo bộ lọc.");
        }
        string temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            InvoiceWorkbook.Write(temp,data,ct,label);
            var digest=Mail.Hash(File.ReadAllBytes(temp));
            ct.ThrowIfCancellationRequested();
            if(exists){
                if(Mail.Hash(File.ReadAllBytes(dest))!=old)throw new Stop("Excel đã thay đổi. Giữ nguyên tệp.");
                var backup=Path.Combine(dir,"Sao lưu Excel");Local.Private(backup);
                File.Replace(temp,dest,Path.Combine(backup,name+"-"+Guid.NewGuid().ToString("N")+".xlsx"));
            }else File.Move(temp,dest);
            Local.Atomic(hash,System.Text.Encoding.ASCII.GetBytes(digest));
            return dest;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
