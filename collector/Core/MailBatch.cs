using MimeKit;
using MTLInvoice;

namespace Collector;

internal interface IIncomingMailSource {
    Task Scan(MailBatch batch);
}

// Only this sink can transfer a MIME candidate to the buyer-gated ledger.
internal sealed class MailBatch(IncomingLedger? db,MailPlan plan,MailSource source,MailRun run,Action<string> progress,
    Func<Portal,CancellationToken,Task<byte[]>>? fetch,CancellationToken ct,Func<MailSource,bool>? allowed=null){
    internal MailSource Box=>source;
    internal CancellationToken Token=>ct;
    internal MailRun Run=>run;
    internal readonly DateTime From=(source.From??plan.Start).Date;
    internal readonly bool Follow=source.Follow??plan.Links;
    internal readonly HashSet<string> PreviewFiles=[];
    internal readonly List<string> Parts=[];
    internal bool Retry,Deferred,Incomplete,InRange;
    internal IncomingLedger? Ledger=>db;
    readonly HashSet<string> resolved=[];
    internal void Check(){
        ct.ThrowIfCancellationRequested();
        if(allowed?.Invoke(source)==false)throw new Stop("Kết nối đã thay đổi hoặc bị gỡ. Đã dừng nguồn.");
    }
    internal void Tell()=>progress(source.Account+" · "+source.Method+" · "+run.Summary);
    internal Delivery Origin(string id,DateTime date,string via,string key="",string basis="",DateTimeOffset? utc=null)=>
        new(source.MailboxId,source.Label,id,date,via,key,source.Id,source.Method,basis,utc);
    internal Delivery Origin(Letter letter,string via,string key="")=>Origin(letter.Id,letter.Date,via,key,letter.DateSource,
        new DateTimeOffset(DateTime.SpecifyKind(letter.Date,DateTimeKind.Unspecified),TimeSpan.FromHours(7)).ToUniversalTime());
    internal void Start(Delivery src){if(resolved.Add(src.Message))db?.Resolve(src);}
    internal void Problem(Delivery src,string reason){
        Start(src);Parts.Add(reason);
        if(db!=null)db.Flag(run,src,reason);else run.Issues.Add(new(src,reason));
    }
    void Receive(byte[] bytes,Delivery src){
        Check();
        if(db!=null){
            int other=run.Other;
            db.Receive(run,bytes,src);
            Parts.Add(run.Other!=other?"Khác MST":src.Source+" "+Mail.Hash(bytes));
        }else{
            var doc=IncomingLedger.Inspect(bytes,plan.Tax);
            if(doc.Key!="")PreviewFiles.Add(Mail.Hash(bytes));
            else if(doc.Reason!=IncomingLedger.Different)Problem(src,doc.Reason);
        }
    }
    // A random attachment must not hide a valid lookup link in the same message.
    bool Package(byte[] bytes,Delivery src,bool fromLink=false){
        var rejected=new List<byte[]>();
        var unpacked=MTLInvoice.Invoice.Unpack(bytes,rejected.Add);
        var incomplete=rejected.Where(InvoiceMail.InvoiceShape).ToArray();
        if(unpacked.Count+incomplete.Length==0){
            if(fromLink)Problem(src,"Không có XML hóa đơn đọc được. Kiểm tra tệp và đồng bộ thư.");
            return false;
        }
        Start(src);
        foreach(var data in unpacked.Select(x=>x.Bytes).Concat(incomplete))Receive(data,src);
        return unpacked.Count>0;
    }
    internal void Inspect(Letter letter,MimeMessage mail,List<Request> pending,Delivery? imap=null){
        Check();
        var sender=NewPortal.Sender(mail);
        var origin=(imap??Origin(letter,"Email")) with{Sender=sender};
        bool known=db?.SeenSender(sender)==true;
        bool promo=InvoiceMail.IsPromotion(letter),linkError=false;
        Portal[] links=[];
        if(!promo)try{
            links=Portal.Extract(mail).ToArray();
            if(links.Length==0)links=NewPortal.Discover(mail,letter,known,host=>db?.SeenHost(host)==true);
        }catch(Exception e) when(e is FormatException or ArgumentException or InvalidOperationException){
            linkError=true;
        }
        bool found=false,broken=false;
        if(imap==null)Parts.Clear();
        int before=Parts.Count;
        foreach(var part in mail.BodyParts.OfType<MimePart>()){
            var ext=Path.GetExtension(part.FileName??"").ToLowerInvariant();
            if(ext is not (".xml" or ".zip")&&part.ContentType.MimeType.ToLowerInvariant() is not
                ("application/xml" or "text/xml" or "application/zip" or "application/x-zip-compressed"))continue;
            try{
                if(part.Content==null){broken=true;continue;}
                var bytes=MTLInvoice.Invoice.Decode(part);
                var src=origin with{Source=bytes.AsSpan().StartsWith("PK"u8)?"ZIP":"Đính kèm"};
                if(links.Length>0&&links.All(p=>p.Url.IdnHost==links[0].Url.IdnHost))
                    src=src with{Host=links[0].Url.IdnHost,Discovered=links[0].Name==NewPortal.Label};
                if(Package(bytes,src))found=true;
                else broken=true;
            }catch(Exception e) when(e is InvalidDataException or FormatException or NotSupportedException){
                broken=true;
            }
        }
        if(found)return;
        try{
            if(linkError){Problem(origin,"Không đọc được nội dung thư.");return;}
            if(links.Length>0){
                pending.AddRange(links.Select(p=>new Request(letter,p){Sender=sender}));
                return;
            }
            if(Parts.Count>before)return;
            if(!promo&&InvoiceMail.Reason(mail,letter,broken,known) is {} reason)Problem(origin,reason);
            else{
                // Only retire old heuristic warnings for this message, never an XML or an unread source.
                db?.DismissNoise(origin);
                run.Ignored++;
            }
        }catch(Exception e) when(e is FormatException or ArgumentException or InvalidOperationException){
            Problem(origin,"Không đọc được nội dung thư.");
        }
    }
    internal async Task Link(Request req,Delivery src,PortalBrowser browser){
        Check();
        var portal=req.Source;
        src=src with{Sender=req.Sender,Host=portal.Url.IdnHost,Discovered=portal.Name==NewPortal.Label};
        Start(src);run.Links++;Tell();
        if(db==null)return;
        if(!src.Discovered){
            if(Portal.Identify(portal.Url.AbsoluteUri) is not {} builtin||!builtin.Allows(builtin.Url)){
                Problem(src,"Liên kết không được hỗ trợ. Kiểm tra thư gốc.");return;
            }
            portal=builtin;
        }
        byte[][] cached;
        try{cached=db.Cache(req.Key,src.Discovered?src:null);}catch(Stop){cached=[];}
        if(cached.Length>0){foreach(var bytes in cached)Receive(bytes,src);return;}
        if(src.Discovered&&!db.Permitted(src.Sender,src.Host)){Problem(src,NewPortal.NeedPermission);return;}
        if(!Follow){Deferred=true;Problem(src,PendingMail.LinkOff);return;}
        try{
            var bytes=fetch!=null?await fetch(portal,ct):src.Discovered?
                await NewPortal.Download(portal,ct):await browser.GetAsync(portal,ct);
            Check();
            Package(bytes,src,true);
        }catch(InvalidDataException) when(src.Discovered){
            Problem(src,NewPortal.Unsupported);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested&&ex is not Stop){
            Retry=Incomplete=true;
            Problem(src,"Không lấy được XML. Kiểm tra Edge, kết nối và thời hạn liên kết.");
        }
        ct.ThrowIfCancellationRequested();
    }
}

internal sealed class ThunderbirdMailSource(MailSource[] available) : IIncomingMailSource {
    public async Task Scan(MailBatch batch){
        var b=batch.Box;
        if(!available.Any(x=>x.Id==b.Id&&x.Account==b.Account))
            throw new Stop("Mất INBOX. Đồng bộ Thunderbird và chọn Tìm lại.");
        int before=batch.Run.Read;
        var scan=Mail.ReadMessages(b.Path,batch.From,null,batch.Token,b.Account,
            (letter,mail,links)=>batch.Inspect(letter,mail,links),true,n=>{batch.Run.Read=before+n;if(n%25==0)batch.Tell();});
        if(scan.Unreadable>0)batch.Problem(batch.Origin("source",DateTime.MinValue,"Thunderbird"),
            $"{scan.Unreadable} thư thiếu ngày hoặc không đọc được. Đồng bộ đủ nội dung.");
        await using var browser=new PortalBrowser();
        foreach(var req in scan.Pending)await batch.Link(req,batch.Origin(req.Letter,req.Source.Name,req.Key),browser);
    }
}
