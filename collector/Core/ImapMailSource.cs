using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MimeKit;
using MTLInvoice;

namespace Collector;

internal record MailProbe(string Secret,string[] Folders,string Status);
internal sealed class ImapMailSource(MailAccess access) : IIncomingMailSource {
    static readonly TimeSpan Vietnam=TimeSpan.FromHours(7);
    const int Max=48*1024*1024;
    static async Task<T> Command<T>(Func<CancellationToken,Task<T>> run,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        return await run(deadline.Token);
    }
    internal async Task<MailProbe> Probe(MailPlan plan,MailSource box,string? secret,bool interactive,bool preview,CancellationToken ct){
        using var client=access.Factory?.Invoke()??new ImapClient();
        try{
            var opened=await access.Open(client,box,secret,interactive,ct);
            var folders=new List<string>{"INBOX",box.Server!.Folder};
            if(!preview){
                foreach(var ns in client.PersonalNamespaces){
                    var list=await Command(t=>client.GetFoldersAsync(ns,false,t),ct);
                    folders.AddRange(list.Where(f=>!f.Attributes.HasFlag(FolderAttributes.NoSelect)).Select(f=>f.FullName));
                }
                return new(opened.Secret,folders.Distinct().ToArray(),"Kết nối thành công · Đã mở thư mục chỉ đọc.");
            }
            var sample=new MailBatch(null,plan,box,new(),_=>{},null,ct);
            await Read(opened.Folder,sample);
            return new(opened.Secret,folders.Distinct().ToArray(),sample.Run.Read==0?"Không có thư trong kỳ":
                $"Xem thử {sample.Run.Read} thư · {sample.PreviewFiles.Count} XML khớp MST · {sample.Run.Links} liên kết chưa mở · {sample.Run.Issues.Count} cần kiểm tra");
        }finally{await MailAccess.Close(client);}
    }
    public async Task Scan(MailBatch batch){
        using var client=access.Factory?.Invoke()??new ImapClient();
        try{
            var opened=await access.Open(client,batch.Box,MailSecrets.Get(access.Tax,batch.Box),false,batch.Token);
            await Read(opened.Folder,batch);
        }finally{await MailAccess.Close(client);}
    }
    static async Task Read(IMailFolder folder,MailBatch batch){
        var ct=batch.Token;
        var db=batch.Ledger;
        var b=batch.Box;
        var validity=folder.UidValidity;
        string prefix=b.Id+"/"+validity+"/";
        var from=batch.From;
        var legacy=db?.LegacyCandidates(b.Id);
        var enrich=db?.EnrichMessages(b.Id);
        var allowed=db?.NewlyAllowed(b.Id);
        var ids=await Command(t=>folder.SearchAsync(SearchQuery.NotDeleted.And(SearchQuery.DeliveredAfter(from.Year>1?from.AddDays(-1):from)),t),ct);
        var latest=new List<IMessageSummary>();
        await using var browser=new PortalBrowser();
        var earlier=db?.Messages.Values.Where(m=>m.Connection==b.Id&&m.Validity!=validity)
            .Select(m=>(m.Fingerprint,m.Received)).ToHashSet();
        foreach(var group in ids.OrderByDescending(u=>u.Id).Chunk(100)){
            ct.ThrowIfCancellationRequested();
            var pending=group.Where(uid=>{
                if(db==null||!db.Messages.TryGetValue(prefix+uid.Id,out var prior)||prior.Retry||prior.Deferred&&batch.Follow||
                    batch.Follow&&allowed!.Contains(prefix+uid.Id)||
                    prior.FilterVersion<2&&enrich!.Contains(prefix+uid.Id)||
                    prior.FilterVersion==0&&legacy!.Contains(prefix+uid.Id))return true;
                if(prior.Received?.ToOffset(Vietnam).Date>=from)batch.InRange=true;
                return false;
            }).ToArray();
            if(pending.Length==0)continue;
            var headers=await Command(t=>folder.FetchAsync(pending,MessageSummaryItems.UniqueId|MessageSummaryItems.InternalDate|
                MessageSummaryItems.Size|MessageSummaryItems.Flags,t),ct);
            var remaining=pending.ToHashSet();
            foreach(var meta in headers){
                if(!remaining.Remove(meta.UniqueId)||meta.Flags?.HasFlag(MessageFlags.Deleted)==true||meta.InternalDate?.ToOffset(Vietnam).Date<from)continue;
                if(db!=null)await Process(meta);
                else latest.Add(meta);
            }
            if(remaining.Count>0)throw new IOException();
            if(db==null)latest=latest.OrderByDescending(x=>x.InternalDate??DateTimeOffset.MaxValue).ThenByDescending(x=>x.UniqueId.Id).Take(20).ToList();
        }
        foreach(var meta in latest)await Process(meta);

        async Task Process(IMessageSummary meta){
            ct.ThrowIfCancellationRequested();
            if(folder.UidValidity!=validity)throw new IOException();
            uint uid=meta.UniqueId.Id;
            var key=prefix+uid;
            string basis="INTERNALDATE",fingerprint="";
            var received=meta.InternalDate?.ToUniversalTime();
            var origin=batch.Origin(key,received?.ToOffset(Vietnam).DateTime??DateTime.MinValue,"Email","",basis,received);
            batch.Retry=batch.Deferred=false;
            batch.Parts.Clear();
            if(meta.Size is null or >Max){
                batch.Problem(origin,"Thư quá lớn (tối đa 48 MiB) hoặc thiếu kích thước.");
            }else{
                try{
                    batch.Check();
                    using var stream=await Command(t=>folder.GetStreamAsync(meta.UniqueId,0,Max+1,t),ct);
                    if(stream.Length>Max||stream.Length!=meta.Size)throw new FormatException();
                    fingerprint=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,ct));
                    stream.Position=0;
                    using var mail=await MimeMessage.LoadAsync(stream,ct);
                    if(received==null){
                        basis="Received";
                        foreach(var h in mail.Headers.Where(h=>h.Id==HeaderId.Received)){
                            int pos=h.Value.LastIndexOf(';');
                            if(pos>=0&&MimeKit.Utils.DateUtils.TryParse(h.Value[(pos+1)..].Trim(),out var date)){
                                received=date.ToUniversalTime();break;
                            }
                        }
                    }
                    if(received?.ToOffset(Vietnam).Date<from)return;
                    origin=origin with{Received=received?.ToOffset(Vietnam).DateTime??DateTime.MinValue,Utc=received,DateSource=basis};
                    if(received==null)batch.Problem(origin,"Thiếu INTERNALDATE và thời điểm Received hợp lệ.");
                    else{
                        // A new validity may assign a new UID to the same physical message.
                        // Re-evaluate the MIME for buyer identity and XML hashes, retain the previous evidence.
                        if(earlier?.Contains((fingerprint,received))==true)
                            batch.Parts.Add("Đã gặp MIME cùng thời điểm nhận trước khi đổi UIDVALIDITY");
                        batch.Start(origin);
                        List<Request> links=[];
                        Mail.Visit(mail,from,null,b.Account,(letter,message,requests)=>batch.Inspect(letter,message,requests,origin),
                            links,out _,true,received);
                        foreach(var req in links.DistinctBy(x=>x.Key))
                            await batch.Link(req,origin with{Source=req.Source.Name,LinkHash=req.Key},browser);
                    }
                }catch(Exception ex) when(ex is MessageNotFoundException or FormatException or ImapCommandException){
                    batch.Retry=batch.Incomplete=true;
                    batch.Problem(origin,"Không đọc được nội dung thư. Thử lại nguồn này.");
                }
            }
            ct.ThrowIfCancellationRequested();
            if(folder.UidValidity!=validity)throw new IOException();
            batch.InRange=true;
            batch.Run.Read++;
            db?.Mark(key,new(b.Id,b.Server!.Folder,validity,uid,fingerprint,received,basis,batch.Parts.ToArray(),batch.Deferred,batch.Retry,FilterVersion:2));
            if(batch.Run.Read%10==0)batch.Tell();
        }
    }
}
