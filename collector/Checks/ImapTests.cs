using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Collector;
using MailKit.Net.Imap;

partial class Program {
    // The certificate pin exists only in Checks and only for this ephemeral loopback service.
    sealed class MailFixture : IDisposable {
        readonly TcpListener socket=new(IPAddress.Loopback,0);
        readonly X509Certificate2 cert;
        internal int Port=>((IPEndPoint)socket.LocalEndpoint).Port;
        internal int Logins,Reads,Opens;
        internal bool Reject,Unsafe,Fail,Drop;
        internal int Validity=700;
        internal List<int> Uids=[];
        internal MailFixture(byte[] data,string dns="localhost"){
            using var key=RSA.Create(2048);
            var req=new CertificateRequest("CN="+dns,key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var san=new SubjectAlternativeNameBuilder();san.AddDnsName(dns);req.CertificateExtensions.Add(san.Build());
            using var temp=req.CreateSelfSigned(DateTimeOffset.Now.AddMinutes(-2),DateTimeOffset.Now.AddDays(1));
            cert=X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
            socket.Start();
            _=Task.Run(async()=>{
                while(true){
                    try{
                        using var conn=await socket.AcceptTcpClientAsync();
                        using var stream=new SslStream(conn.GetStream());
                        await stream.AuthenticateAsServerAsync(cert);
                        await Serve(stream,data);
                    }catch(Exception ex) when(ex is IOException or System.Security.Authentication.AuthenticationException){}
                    catch(Exception){return;}
                }
            });
        }
        public void Dispose(){socket.Stop();cert.Dispose();}
        internal ImapClient Client()=>new(){
            ServerCertificateValidationCallback=(_,leaf,_,errors)=>errors==SslPolicyErrors.RemoteCertificateChainErrors&&
                leaf!=null&&cert.GetRawCertData().SequenceEqual(leaf.GetRawCertData())
        };
        async Task Serve(Stream stream,byte[] bytes){
            var line=new StreamReader(stream,Encoding.ASCII);
            async Task Send(string value)=>await stream.WriteAsync(Encoding.ASCII.GetBytes(value+"\r\n"));
            string Message(int uid){
                if(uid==19)return "From: new@example.test\r\nSubject: Invoice\r\nContent-Type: text/plain\r\nMIME-Version: 1.0\r\n\r\nhttps://lookup.example.test/invoice/view?token=fixture-link\r\n";
                if(uid==20)return "Subject: Settings\r\nContent-Type: application/xml\r\nMIME-Version: 1.0\r\n\r\n<settings/>\r\n";
                if(uid is 21 or 22)
                    return "Subject: "+(uid==21?"Training materials":"Invoice #71234")+"\r\nContent-Type: application/pdf\r\nMIME-Version: 1.0\r\n\r\n%PDF-1.6\r\n";
                bool link=uid==23;
                string body=Convert.ToBase64String(link?"<a href=\"https://www.meinvoice.vn/tra-cuu?sc=fixture-link\">XML</a>"u8.ToArray():bytes);
                return "Date: Sun, 01 Jan 2023 00:00:00 +0700\r\nReceived: from demo; Wed, 13 May 2026 10:00:00 +0700\r\nSubject: Invoice\r\nFrom: demo@example.test\r\nMessage-ID: <repeated@mail.example>\r\nMIME-Version: 1.0\r\nContent-Type: "+(link?"text/html":"application/zip")+"\r\nContent-Transfer-Encoding: base64\r\n\r\n"+body+"\r\n";
            }
            await Send("* OK [CAPABILITY IMAP4rev1] Test");
            while(await line.ReadLineAsync() is string request){
                var tag=request.Split(' ')[0];var cmd=request[(tag.Length+1)..];
                if(cmd.StartsWith("CAPABILITY"))await Send("* CAPABILITY IMAP4rev1");
                else if(cmd.StartsWith("LOGIN ")){
                    Logins++;
                    if(Reject){await Send(tag+" NO denied");continue;}
                }else if(cmd.StartsWith("LIST"))await Send("* LIST () \"/\" \"INBOX\"\r\n* LIST () \"/\" \"Other\"");
                else if(cmd.StartsWith("EXAMINE")){
                    Opens++;
                    await Send($"* FLAGS (\\Seen \\Deleted)\r\n* 24 EXISTS\r\n* 0 RECENT\r\n* OK [UIDVALIDITY {Validity}] test");
                    await Send(tag+" OK [READ-ONLY] done");continue;
                }else if(cmd.StartsWith("UID SEARCH")){
                    if(!cmd.Contains("DELETED")||cmd.Contains("SEEN"))Unsafe=true;
                    await Send("* SEARCH "+string.Join(" ",Enumerable.Range(1,24)));
                }else if(cmd.StartsWith("UID FETCH")&&cmd.Contains("RFC822.SIZE")){
                    for(int i=1;i<=24;i++){
                        var date=i==1?"12-May-2026 16:59:59 +0000":"12-May-2026 17:00:00 +0000";
                        var stamp=i==2?"":" INTERNALDATE \""+date+"\"";
                        await Send($"* {i} FETCH (UID {i} RFC822.SIZE {(i==5?60000000:Message(i).Length)} FLAGS ({(i==4?"\\Deleted":i%2==1?"\\Seen":"")}){stamp})");
                    }
                }else if(cmd.StartsWith("UID FETCH")&&cmd.Contains("BODY.PEEK[]")){
                    int uid=int.Parse(cmd.Split(' ')[2]);
                    Reads++;Uids.Add(uid);
                    if(uid==10&&Drop){Drop=false;return;}
                    if(uid==8&&Fail){await Send(tag+" NO retry");continue;}
                    var msg=Message(uid);
                    await Send($"* {uid} FETCH (UID {uid} BODY[] {{{msg.Length}}}\r\n{msg})");
                }else if(cmd=="LOGOUT"){await Send("* BYE done\r\n"+tag+" OK bye");return;}
                else if(!cmd.StartsWith("NAMESPACE")){Unsafe=true;await Send(tag+" BAD unsupported");continue;}
                await Send(tag+" OK test");
            }
        }
    }

    sealed class StubOAuth : IMailOAuth {
        public int Calls;
        public Task<Grant> Authorize(ImapSettings s,string? cache,bool login,CancellationToken ct){
            Calls++;ct.ThrowIfCancellationRequested();
            if(!login&&cache!="expired")throw new InvalidOperationException();
            return Task.FromResult(new Grant("access",login?"expired":"refreshed"));
        }
    }
    static async Task CheckImap(){
        static void Check(bool ok,string message){
            if(!ok)throw new Exception(message);
            Console.WriteLine("PASS "+message);
        }
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"mail-"+Guid.NewGuid().ToString("N"))).FullName;
        const string tax="0000000002-001";
        var x=Xml(R(1),buyer:tax);
        var zip=Zip(("x.xml",x),("y.xml",Xml(R(2),buyer:tax)),("other.xml",Xml(R(3),buyer:"0000000002")));
        using var fixture=new MailFixture(zip);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(80));
        var token=limit.Token;
        var access=new MailAccess(tax,Factory:fixture.Client);
        var box=new MailSource("info@example.test","","","IMAP"){Server=new("localhost",fixture.Port,"user","INBOX",MailProvider.Private)};
        const string pwd="private-fixture-42";
        box=box with{Cipher=MailSecrets.Seal(tax,box,pwd)};
        var plan=new MailPlan(tax,root,new(2026,5,13),[box]);
        var reader=new ImapMailSource(access);
        var probe=await reader.Probe(plan,box,pwd,false,false,token);
        Check(probe.Folders.Contains("Other")&&fixture.Reads==0&&!Directory.Exists(plan.Root),"TLS EXAMINE and folders without content or warehouse");
        int fetches=0;
        Task<MailRun> Scan(MailPlan p,bool auto=false)=>MailCollector.ScanAsync(p,null,_=>{},token,(_,_)=>{fetches++;return Task.FromResult(x);},access,auto);
        var sample=await reader.Probe(plan,box,pwd,false,true,token);
        Check(sample.Status.Contains("20 thư")&&sample.Status.Contains("2 XML")&&fixture.Reads<=20&&fetches==0&&!Directory.Exists(plan.Root),"preview 20, ZIP and link without saving");
        fixture.Uids.Clear();fixture.Fail=fixture.Drop=true;
        var first=await Scan(plan);
        Check(first.Added==2&&first.Results.Single().Error&&first.Issues.Any(i=>i.Reason.Contains("48"))&&fetches==0,"partial after network drop, middle UID error and too large");
        Check(!fixture.Uids.Intersect([1,4,5]).Any()&&fixture.Uids.Contains(2)&&fixture.Uids.Contains(3)&&fixture.Uids.Contains(6),"Vietnam boundary, Received, deleted skipped, seen and unseen");
        Check(first.Ignored==2&&first.DeferredCount==1&&first.Issues.Count(x=>x.Reason.Contains("PDF"))==1,
            "IMAP ignores ordinary PDFs and separates deferred links from invoice PDFs");
        fixture.Fail=false;
        fixture.Uids.Clear();
        var second=await Scan(plan);
        Check(second.Added==0&&fixture.Uids.SequenceEqual([8]),"restart retries middle UID only");
        const string legacy="Không có XML hoặc liên kết được hỗ trợ. Kiểm tra thư gốc.";
        using(var db=new IncomingLedger(plan)){
            var r=new MailRun();
            foreach(var uid in new[]{20,21}){
                var old=db.Messages.Single(p=>p.Value.Uid==uid);
                var reason=uid==21?legacy:"XML lỗi hoặc chưa hỗ trợ. Kiểm tra thư gốc.";
                db.Mark(old.Key,old.Value with{Parts=[uid==21?legacy:"Đính kèm hash"],FilterVersion=0});
                db.Flag(r,new(box.Id,box.Label,old.Key,plan.Start,"Email",ConnectionId:box.Id,Method:"IMAP"),reason);
            }
            db.Finish(r,"test");
        }
        fixture.Uids.Clear();
        var rerun=await Scan(plan);
        using(var db=new IncomingLedger(plan))
            Check(rerun.Ignored==2&&fixture.Uids.Order().SequenceEqual([20,21])&&!db.Rows().Any(x=>PendingMail.LegacyNoise(x.Reason)),
                "old XML and PDF warnings reclassified once without refetching saved invoices");
        fixture.Uids.Clear();
        await Scan(plan with{Links=true});
        Check(fetches==1&&fixture.Uids.SequenceEqual([23]),"only deferred link replayed");
        using(var db=new IncomingLedger(plan)){
            var site=db.DirectoryView().Sites.Single(s=>s.Discovered);
            Check(site.Pending==1&&!site.Permitted&&!db.SeenSender(site.Sender),"new IMAP portal pending without auto-trust");
            db.SetPermission(site.Key,true);
        }
        fixture.Uids.Clear();
        await Scan(plan with{Links=true});
        using(var db=new IncomingLedger(plan))
            Check(fetches==2&&fixture.Uids.SequenceEqual([19])&&db.SeenSender("new@example.test")&&
                db.DirectoryView().Sites.Single(s=>s.Discovered).Pending==0,"replay only newly approved IMAP link and learn sender");
        fixture.Uids.Clear();
        await Scan(plan with{Start=plan.Start.AddDays(-1)});
        Check(fixture.Uids.SequenceEqual([1]),"earlier range adds low UID");
        fixture.Validity++;
        Check((await Scan(plan)).Added==0&&fixture.Uids.Contains(24),"UIDVALIDITY rollover deduplication");
        using(var db=new IncomingLedger(plan)){
            Check(db.Messages.Values.Any(s=>s.Parts.Any(p=>p.Contains("UIDVALIDITY")))&&db.Rows().Count(r=>r.Approved)==2,"reconciled MIME and UTC, isolated branch");
        }
        var changed=box with{Server=box.Server! with{Folder="Other"}};
        Check(MailSecrets.Get(tax,changed)==null&&MailSecrets.Get("0000000002",box)==null&&!box.Cipher!.Contains(pwd),"DPAPI company and connection binding");
        MailSecrets.Set(tax,changed,pwd);
        Check((await Scan(plan with{Boxes=[changed]})).Read>0,"folder independent checkpoints");
        MailSecrets.Set(tax,changed,null);
        var partial=await Scan(plan with{Boxes=[changed,box]});
        Check(partial.Results.Count==2&&partial.Results.Count(r=>r.Error)==1,"one failed source does not block another");
        // Reopen in both orders and verify that two delivery paths still mean one mailbox.
        var tb=Path.Combine(root,"mock","Profiles","Local");
        Directory.CreateDirectory(Path.Combine(tb,"Mail"));
        File.WriteAllText(Path.Combine(tb,"prefs.js"),"""
            user_pref("mail.server.server1.type", "pop3");
            user_pref("mail.server.server1.userName", "info@example.test");
            user_pref("mail.server.server1.directory-rel", "[ProfD]Mail");
            """);
        var mbox=Path.Combine(tb,"Mail","INBOX");
        File.WriteAllText(mbox,"From - Wed May 13 12:00:00 2026\r\nDate: Wed, 13 May 2026 18:00:00 +0700\r\nSubject: Invoice\r\nFrom: demo@example.test\r\nMessage-ID: <another@mail.example>\r\nMIME-Version: 1.0\r\nContent-Type: application/xml\r\nContent-Transfer-Encoding: base64\r\n\r\n"+Convert.ToBase64String(x)+"\r\n\r\n");
        var local=MailSource.Find(Path.Combine(root,"mock")).Single() with{Joined=box.Id};
        var mix=plan with{Parent=Path.Combine(root,"mix"),Boxes=[local,box]};
        var mixed=await MailCollector.ScanAsync(mix,Path.Combine(root,"mock"),_=>{},token,access:access);
        int previous=fixture.Reads;
        var reversed=await MailCollector.ScanAsync(mix with{Boxes=[box,local]},Path.Combine(root,"mock"),_=>{},token,access:access);
        using(var db=new IncomingLedger(mix)){
            var rows=db.Rows().Where(r=>r.Approved).ToArray();
            Check(mixed.Added==2&&reversed.Added==0&&fixture.Reads==previous&&rows.Length==2&&
                rows.Single(r=>r.File!.Hash==MTLInvoice.Mail.Hash(x)).Origins.Select(o=>o.Method).Distinct().Count()==2,
                "combined IMAP and offline mbox in both orders, two origins and no MIME refetch");
        }
        using(var archive=System.IO.Compression.ZipFile.OpenRead(PurchaseReports.Export(mix,box.Id))){
            using var stream=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            Check(stream.ReadToEnd().Split(">00000001<").Length==2,"one XML in shared mailbox workbook");
        }
        using(var cancelled=new CancellationTokenSource()){
            var result=await MailCollector.ScanAsync(plan with{Parent=Path.Combine(root,"cancel")},null,
                msg=>{if(msg.Contains("10 thư"))cancelled.Cancel();},cancelled.Token,access:access);
            Check(result.State=="Đã hủy"&&!fixture.Unsafe,"cancel without writes to server");
        }
        var stale=await MailCollector.ScanAsync(plan,null,_=>{},token,access:access with{Allowed=_=>false});
        Check(stale.Results.Single().Blocked&&stale.Read==0,"revoked connection cannot write");
        foreach(var provider in new[]{MailProvider.Google,MailProvider.Microsoft}){
            var oauth=new StubOAuth();
            var cloud=box with{Server=new(ImapSettings.Service(provider),993,box.Account,"INBOX",provider,"test-client"),Cipher=null};
            string? saved=null;
            var handler=new MailAccess(tax,(_,cache)=>saved=cache,oauth);
            var login=await handler.Resolve(cloud,null,true,token);
            Check(saved==null&&login.Secret=="expired","interactive draft isolated "+provider);
            var refresh=await handler.Resolve(cloud,login.Secret,false,token);
            Check(saved=="refreshed"&&refresh.Token=="access","silent OAuth renewal "+provider);
            try{await handler.Resolve(cloud,"revoked",false,token);throw new Exception("revoked");}catch(Stop){}
            try{await handler.Resolve(cloud with{Server=cloud.Server! with{Host="other.test"}},"expired",false,token);throw new Exception("invalid target");}
            catch(Stop){Check(oauth.Calls==3,"revocation and OAuth target restriction "+provider);}
        }
        var plain=new TcpListener(IPAddress.Loopback,0);
        plain.Start();
        try{
            var server=Task.Run(async()=>{
                using var peer=await plain.AcceptTcpClientAsync(token);
                using var wire=peer.GetStream();
                await wire.WriteAsync("* OK [CAPABILITY IMAP4rev1] no tls\r\n"u8.ToArray(),token);
                using var reader=new StreamReader(wire);
                while(await reader.ReadLineAsync(token) is string cmd){
                    if(cmd.Contains("LOGIN")||cmd.Contains("AUTHENTICATE"))return false;
                    await wire.WriteAsync(Encoding.ASCII.GetBytes("* CAPABILITY IMAP4rev1\r\n"+cmd.Split(' ')[0]+" OK\r\n"),token);
                }
                return true;
            });
            using(var plainClient=new ImapClient()){
                try{await plainClient.ConnectAsync("localhost",((IPEndPoint)plain.LocalEndpoint).Port,(box.Server! with{Port=143}).Security,token);
                    throw new Exception("missing TLS accepted");}
                catch(NotSupportedException){}
            }
            Check(await server,"STARTTLS mandatory and no login on plaintext");
        }finally{plain.Stop();}
        fixture.Reject=true;
        var denied=await Scan(plan);int n=fixture.Logins;
        await Scan(plan with{Auto=true},true);
        Check(denied.Results.Single().Blocked&&fixture.Logins==n,"failed login suspends schedule");
        using var bad=new MailFixture(zip,"invalid.test");
        var badBox=box with{Server=box.Server! with{Port=bad.Port}};
        try{await new ImapMailSource(new(tax,Factory:bad.Client)).Probe(plan,badBox,pwd,false,false,token);throw new Exception("bad certificate accepted");}
        catch(MailKit.Security.SslHandshakeException){Check(bad.Logins==0,"wrong TLS name before login");}
        Check(!fixture.Unsafe&&fixture.Opens>0,"EXAMINE, BODY.PEEK only, no flag writes");
        var data=File.ReadAllText(Path.Combine(plan.Root,"incoming-v1.json"));
        Check(!data.Contains(pwd)&&!data.Contains("fixture-link"),"no password or link in ledger");
    }
}
