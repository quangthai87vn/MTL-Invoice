using MimeKit;
using MTLInvoice;

namespace Collector;

internal interface IIncomingMailSource {
    Task Scan(MailBatch batch);
}

// Only this sink can transfer a MIME candidate to the buyer-gated ledger.
internal sealed class MailBatch(IncomingLedger? db,MailPlan plan,MailSource source,MailRun run,Action<string> progress,
    Func<Portal,CancellationToken,Task<byte[]>>? fetch,CancellationToken ct,Func<MailSource,bool>? allowed=null,
    Func<Portal,CancellationToken,Task<byte[]>>? fetchPdf=null){
    readonly Dictionary<string,List<byte[]>> delayed=[];
    long delayedSize;
    readonly Dictionary<string,List<Purchase>> attached=[];
    readonly List<Purchase> received=[];
    readonly List<byte[]> embedded=[];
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
            if(db.ByHash(Mail.Hash(bytes)) is {} file)received.Add(file);
            Parts.Add(run.Other!=other?"Khác MST":src.Source+" "+Mail.Hash(bytes));
        }else{
            var doc=IncomingLedger.Inspect(bytes,plan.Tax);
            if(doc.Key!="")PreviewFiles.Add(Mail.Hash(bytes));
            else if(doc.Reason!=IncomingLedger.Different)Problem(src,doc.Reason);
        }
    }
    // A random attachment must not hide a valid lookup link in the same message.
    bool Package(byte[] bytes,Delivery src,bool fromLink=false){
        try{embedded.AddRange(InvoicePdf.Parts(bytes));}
        catch(Exception ex) when(ex is InvalidDataException or IOException or NotSupportedException){
            // A broken auxiliary file does not invalidate an independently readable XML.
            embedded.Add([]);
        }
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
        received.Clear();embedded.Clear();
        var remaining=64*1024*1024;
        int count=0;
        if(imap==null)Parts.Clear();
        int before=Parts.Count;
        foreach(var part in mail.BodyParts.OfType<MimePart>()){
            var ext=Path.GetExtension(part.FileName??"").ToLowerInvariant();
            if(ext is not (".xml" or ".zip" or ".pdf")&&part.ContentType.MimeType.ToLowerInvariant() is not
                ("application/pdf" or "application/xml" or "text/xml" or "application/zip" or "application/x-zip-compressed"))continue;
            try{
                if(part.Content==null){broken=true;continue;}
                if(++count>200)throw new InvalidDataException();
                var bytes=MTLInvoice.Invoice.Decode(part);
                if((remaining-=bytes.Length)<0)throw new InvalidDataException();
                if(ext==".pdf"||part.ContentType.MimeType=="application/pdf"){
                    embedded.Add(bytes.Length<=InvoicePdf.Max?bytes:[]);
                    continue;
                }
                var src=origin with{Source=bytes.AsSpan().StartsWith("PK"u8)?"ZIP":"Đính kèm"};
                if(links.Length>0&&links.All(p=>p.Url.IdnHost==links[0].Url.IdnHost))
                    src=src with{Host=links[0].Url.IdnHost,Discovered=links[0].Name==NewPortal.Label};
                if(Package(bytes,src))found=true;
                else broken=true;
            }catch(Exception e) when(e is InvalidDataException or FormatException or NotSupportedException){
                broken=true;
            }
        }
        if(found&&db==null)return;
        if(found&&received.Count>0&&db!=null){
            var direct=origin with{Source="Đính kèm"};
            foreach(var group in received.GroupBy(f=>f.Origins.LastOrDefault(o=>o.Message==origin.Message&&
                (o.ConnectionId??o.Box)==source.Id)??direct))
                db.Pair(run,group,embedded,group.Key,links.Length==0&&!linkError&&!broken?IncomingLedger.Only:"");
            var missing=received.Where(f=>!db.Status(f).Pair).DistinctBy(f=>f.Hash).ToList();
            if(missing.Count==0||links.Length==0)return;
            attached[origin.Message]=missing;
        }
        try{
            if(!found&&!promo&&links.Length==0&&known&&db?.FollowUp(run,embedded,origin with{Source="Đính kèm"})==true){
                Start(origin);return;
            }
            if(linkError){Problem(origin,"Không đọc được nội dung thư.");return;}
            if(links.Length>0){
                long size=embedded.Sum(p=>(long)p.Length);
                if(!found&&db!=null&&size>0&&delayedSize+size<=64*1024*1024&&delayed.TryAdd(origin.Message,[..embedded]))
                    delayedSize+=size;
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
    internal async Task PdfLink(Portal portal,Delivery src,PortalBrowser browser,Purchase[] targets,
        Func<Portal,CancellationToken,Task<byte[]>>? loader=null){
        if(db==null||targets.Length==0)return;
        Check();
        var reason=!Follow?IncomingLedger.Blocked:src.Discovered&&!db.Permitted(src.Sender,src.Host)?NewPortal.NeedPermission:"";
        if(reason==""){
            try{
                byte[] bytes;
                if(loader!=null)bytes=await loader(portal,ct);
                else if(src.Discovered)bytes=await NewPortal.Download(portal,ct,true);
                else try{bytes=await browser.GetAsync(portal,ct,true);}
                catch(TimeoutException) when(portal.Name=="Bkav"){
                    Check();
                    await Task.Delay(1200,ct);
                    await using var retryBrowser=new PortalBrowser();
                    bytes=await retryBrowser.GetAsync(portal,ct,true);
                }
                Check();
                db.Pair(run,targets,InvoicePdf.Parts(bytes),src,IncomingLedger.Retry);
                return;
            }catch(Exception e) when(e is not Stop&&!ct.IsCancellationRequested){
                reason=e switch {
                    InvalidDataException when portal.Name=="VNPT"=>IncomingLedger.DirectXml,
                    TimeoutException or TaskCanceledException=>IncomingLedger.TimedOut,
                    _=>IncomingLedger.Retry
                };
            }
        }
        foreach(var file in targets)db.Attempt(file,src,reason);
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
            portal=builtin with{Companion=portal.Companion};
        }
        received.Clear();embedded.Clear();
        if(delayed.Remove(src.Message,out var saved)){
            embedded.AddRange(saved);delayedSize-=saved.Sum(x=>(long)x.Length);
        }
        if(attached.TryGetValue(src.Message,out var direct))received.AddRange(direct);
        byte[][] cached;
        try{cached=db.Cache(req.Key,src.Discovered?src:null);}catch(Stop){cached=[];}
        if(received.Count==0)foreach(var bytes in cached)Receive(bytes,src);
        if(received.Count>0){
            if(embedded.Count!=0)db.Pair(run,received,embedded,src with{Source="Đính kèm",LinkHash=""},"");
            var targets=received.Where(f=>!db.Status(f).Pair).ToArray();
            if(targets.Length>0&&(fetch==null||fetchPdf!=null))await PdfLink(portal,src,browser,targets,fetchPdf);
            return;
        }
        if(src.Discovered&&!db.Permitted(src.Sender,src.Host)){Problem(src,NewPortal.NeedPermission);return;}
        if(!Follow){Deferred=true;Problem(src,PendingMail.LinkOff);return;}
        try{
            var bytes=fetch!=null?await fetch(portal,ct):src.Discovered?
                await NewPortal.Download(portal,ct):await browser.GetAsync(portal,ct);
            Check();
            Package(bytes,src,true);
            db.Pair(run,received,embedded,src,"");
            var targets=received.Where(f=>!db.Status(f).Pair).ToArray();
            if(targets.Length>0&&(fetch==null||fetchPdf!=null))await PdfLink(portal,src,browser,targets,fetchPdf);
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
