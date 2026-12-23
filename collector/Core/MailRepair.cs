using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MimeKit;
using MTLInvoice;

namespace Collector;

// Repair uses receipt identity, never the scan cursor. No new invoice can enter the ledger here.
internal static class MailRepair {
    internal static async Task<MailRun> Run(MailPlan plan,HashSet<string> hashes,MailAccess access,
        Action<string> progress,CancellationToken ct,string? discovery=null,bool localOnly=false,
        Func<Portal,CancellationToken,Task<byte[]>>? getPdf=null){
        if(access.Tax!=plan.Tax)throw new Stop("Sai hồ sơ hộp thư.");
        using var db=new IncomingLedger(plan);
        var files=hashes.Select(db.ByHash).OfType<Purchase>().Where(f=>db.Status(f).Count>0).ToArray();
        var run=new MailRun{Source=localOnly?"Kiểm kê":"Tải bù",Period=$"{files.Length} hóa đơn"};
        if(files.Length==0){run.State="Không có tệp cần tải";return run;}
        db.Begin(run);
        await using var browser=new PortalBrowser();
        try{
            foreach(var file in files){
                ct.ThrowIfCancellationRequested();
                db.RecoverPdf(file,run);
            }
            foreach(var b in plan.Boxes.Where(x=>x.Enabled)){
                ct.ThrowIfCancellationRequested();
                var origins=files.SelectMany(f=>f.Origins.Where(o=>(o.ConnectionId??o.Box)==b.Id)
                    .Select(o=>(File:f,Origin:o))).Where(x=>!db.Status(x.File).Pair).ToLookup(x=>x.Origin.Message);
                if(origins.Count==0||localOnly&&b.Server!=null)continue;
                var batch=new MailBatch(db,plan,b,run,progress,null,ct,access.Allowed);
                var found=new HashSet<string>();
                var links=new List<(Request Request,Delivery Origin,Purchase[] Targets)>();
                void Read(string key,Letter letter,MimeMessage mail){
                    batch.Check();
                    var sender=NewPortal.Sender(mail);
                    var targets=origins[key].Where(x=>x.Origin.Sender==""||x.Origin.Sender==sender)
                        .Where(x=>b.Server!=null||x.Origin.Received==letter.Date).ToArray();
                    if(targets.Length==0)return;
                    found.Add(key);run.Read++;
                    var parts=new List<byte[]>();
                    List<byte[]> xml=[];
                    long left=64*1024*1024;
                    foreach(var p in mail.BodyParts.OfType<MimePart>().Take(200)){
                        if(p.Content==null||Path.GetExtension(p.FileName??"").ToLowerInvariant() is not (".pdf" or ".zip" or ".xml")&&
                            p.ContentType.MimeType is not ("application/pdf" or "application/zip" or "application/x-zip-compressed" or "application/xml" or "text/xml"))continue;
                        var bytes=Invoice.Decode(p);
                        if((left-=bytes.Length)<0)throw new InvalidDataException();
                        parts.AddRange(InvoicePdf.Parts(bytes));
                        if(!bytes.AsSpan().StartsWith("%PDF-"u8))xml.AddRange(Invoice.Unpack(bytes).Select(x=>x.Bytes));
                    }
                    var portals=InvoiceMail.IsPromotion(letter)?Array.Empty<Portal>():Portal.Extract(mail).ToArray();
                    if(portals.Length==0&&!InvoiceMail.IsPromotion(letter))
                        portals=NewPortal.Discover(mail,letter,db.SeenSender(sender),db.SeenHost);
                    foreach(var (file,o) in targets){
                        if(db.Status(file).Pair)continue;
                        run.Files.Add(file.Hash);
                        if(db.Status(file).GetXml&&xml.FirstOrDefault(x=>Mail.Hash(x)==file.Hash) is {} original)
                            db.Receive(run,original,o);
                        if(db.Status(file).Xml)db.Pair(run,[file],parts,o,portals.Length==0?(o.LinkHash==""?IncomingLedger.Only:IncomingLedger.Lost):"");
                        if(db.Status(file).Pair)continue;
                        foreach(var p in portals){
                            var req=new Request(letter,p){Sender=sender};
                            if(o.LinkHash!=""&&req.Key!=o.LinkHash)continue;
                            var via=o with{Sender=sender,LinkHash=req.Key,Host=p.Url.IdnHost,Source=p.Name,Discovered=p.Name==NewPortal.Label};
                            if(!localOnly)links.Add((req,via,[file]));
                            else if(file.Attempts.LastOrDefault()?.State!=IncomingLedger.Unclear)
                                db.Attempt(file,via,!batch.Follow?IncomingLedger.Blocked:
                                    via.Discovered&&!db.Permitted(sender,via.Host)?NewPortal.NeedPermission:IncomingLedger.Available);
                        }
                    }
                    batch.Tell();
                }
                try{
                    if(b.Server==null){
                        if(!MailSource.Find(discovery).Any(a=>a.Id==b.Id&&a.Account==b.Account)||!Local.Safe(b.Path))throw new IOException();
                        var dates=origins.SelectMany(g=>g).Select(x=>x.Origin.Received.Date).ToArray();
                        Mail.ReadMessages(b.Path,dates.Min(),dates.Max(),ct,b.Account,(l,m,_)=>{
                            if(!origins.Contains(l.Id))return;
                            try{Read(l.Id,l,m);}
                            catch(Exception ex) when(ex is InvalidDataException or FormatException or NotSupportedException){
                                foreach(var item in origins[l.Id])db.Attempt(item.File,item.Origin,IncomingLedger.Unclear);
                            }
                        },true);
                    }else{
                        using var client=access.Factory?.Invoke()??new ImapClient();
                        try{
                            var (folder,_)=await access.Open(client,b,MailSecrets.Get(plan.Tax,b),false,ct);
                            var validity=folder.UidValidity;
                            foreach(var group in origins){
                                batch.Check();
                                if(!db.Messages.TryGetValue(group.Key,out var stamp)||stamp.Connection!=b.Id||
                                    stamp.Folder!=b.Server.Folder||stamp.Fingerprint==""||stamp.Received==null)continue;
                                var date=stamp.Received.Value.UtcDateTime.Date;
                                var ids=stamp.Validity==validity?new[]{new UniqueId(stamp.Uid)}:
                                    (await folder.SearchAsync(SearchQuery.NotDeleted.And(SearchQuery.DeliveredAfter(date.AddDays(-1)))
                                        .And(SearchQuery.DeliveredBefore(date.AddDays(2))),ct)).Take(250).ToArray();
                                if(ids.Length==0)continue;
                                var headers=await folder.FetchAsync(ids,MessageSummaryItems.UniqueId|MessageSummaryItems.Size|
                                    MessageSummaryItems.InternalDate|MessageSummaryItems.Flags,ct);
                                foreach(var h in headers.Where(h=>ids.Contains(h.UniqueId)&&h.Size is >0 and <=48*1024*1024
                                    &&h.InternalDate==stamp.Received&&h.Flags?.HasFlag(MessageFlags.Deleted)!=true)){
                                    if(folder.UidValidity!=validity)throw new IOException();
                                    using var stream=await folder.GetStreamAsync(h.UniqueId,0,(int)h.Size!.Value,ct);
                                    if(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,ct))!=stamp.Fingerprint||
                                        folder.UidValidity!=validity)continue;
                                    stream.Position=0;
                                    using var mail=await MimeMessage.LoadAsync(stream,ct);
                                    Mail.Visit(mail,DateTime.MinValue,null,b.Account,(l,m,_)=>Read(group.Key,l,m),[],out _,true,h.InternalDate);
                                    break;
                                }
                            }
                        }finally{await MailAccess.Close(client);}
                    }
                    foreach(var g in links.GroupBy(x=>(x.Request.Key,x.Origin.Sender))){
                        batch.Check();
                        var (req,o,_)=g.First();
                        var target=g.SelectMany(x=>x.Targets).DistinctBy(f=>f.Hash).Where(f=>!db.Status(f).Pair).ToArray();
                        if(target.Length==0)continue;
                        if(!batch.Follow||o.Discovered&&!db.Permitted(o.Sender,o.Host)){
                            foreach(var f in target)db.Attempt(f,o,!batch.Follow?IncomingLedger.Blocked:NewPortal.NeedPermission);
                            continue;
                        }
                        run.Links++;
                        progress($"{b.Method} · {o.Source} · Liên kết {run.Links} · {run.PdfAdded} PDF mới");
                        if(target.Any(x=>db.Status(x).GetXml)){
                            byte[] bytes;
                            try{bytes=o.Discovered?await NewPortal.Download(req.Source,ct):await browser.GetAsync(req.Source,ct);}
                            catch(Exception ex) when(ex is not Stop&&!ct.IsCancellationRequested){
                                foreach(var file in target)db.Attempt(file,o,IncomingLedger.Retry);
                                continue;
                            }
                            batch.Check();
                            foreach(var xml in Invoice.Unpack(bytes))
                                if(target.Any(f=>db.Status(f).GetXml&&Mail.Hash(xml.Bytes)==f.Hash))db.Receive(run,xml.Bytes,o);
                            db.Pair(run,target.Where(x=>db.Status(x).Xml),InvoicePdf.Parts(bytes),o,"");
                        }
                        await batch.PdfLink(req.Source,o,browser,target.Where(x=>db.Status(x).GetPdf).ToArray(),getPdf);
                        batch.Tell();
                    }
                    foreach(var group in origins.Where(g=>!found.Contains(g.Key)))
                        foreach(var x in group)db.Attempt(x.File,x.Origin,IncomingLedger.Lost);
                }catch(Exception e) when(e is not OperationCanceledException&&!ct.IsCancellationRequested){
                    foreach(var x in origins.SelectMany(g=>g))db.Attempt(x.File,x.Origin,IncomingLedger.Retry);
                    run.Results.Add(new(b.Id,b.Label,MailAccess.Failure(e).Reason,run.Read,0,true,false,b.Revision,null));
                }
            }
            run.Files.UnionWith(files.Select(x=>x.Hash));
            db.Finish(run,localOnly?"Đã kiểm kê":"Đã kiểm tra tệp cần tải bù");
        }catch(OperationCanceledException){db.Finish(run,"Đã hủy");}
        catch{db.Finish(run,"Gián đoạn");throw;}
        return run;
    }
}
