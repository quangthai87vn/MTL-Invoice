using Collector;
using System.Text;
using System.IO.Compression;
using MTLInvoice;

partial class Program {
    sealed class PortalFixture(Func<Uri,HttpResponseMessage> reply):HttpMessageHandler {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            Calls++;
            return Task.FromResult(reply(request.RequestUri!));
        }
    }
    static async Task CheckIncoming(){
        var tmp=Path.Combine(Path.GetTempPath(),"collector-incoming-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        static void Check(bool ok,string label){
            if(!ok)throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        string a="0000000002-001",b="0000000002";
        var x=Xml(R(1),buyer:a);
        var y=Xml(R(2),buyer:b);
        var zip=Zip(("a.xml",x),("b.xml",y),("unknown.xml",Xml(R(3))),("DTD.xml","<!DOCTYPE test><test/>"u8.ToArray()));
        string Letter(string id,string body,string mime)=>"From - Wed May 13 12:00:00 2026\r\n"+
            "From: test@local.example\r\nReceived: from mail; Wed, 13 May 2026 12:00:00 +0700\r\nDate: Sun, 01 Mar 2026 12:00:00 +0700\r\n"+
            "Message-ID: <"+id+"@test.example>\r\nSubject: invoice\r\nMIME-Version: 1.0\r\nContent-Type: "+mime+"\r\nContent-Transfer-Encoding: base64\r\n\r\n"+body+"\r\n\r\n";
        string Attach(string id,byte[] data,string type)=>Letter(id,Convert.ToBase64String(data),"application/"+type);
        string Link(string id,string key)=>Letter(id,Convert.ToBase64String(Encoding.UTF8.GetBytes("<a href=\"https://www.meinvoice.vn/tra-cuu?sc="+key+"\">XML</a>")),"text/html");
        var thunder=Path.Combine(tmp,"mock");
        foreach(var n in new[]{"one","two"}){
            var p=Path.Combine(thunder,"Profiles",n);
            Directory.CreateDirectory(Path.Combine(p,"Mail"));
            File.WriteAllText(Path.Combine(p,"prefs.js"),"""
                user_pref("mail.server.server1.type", "pop3");
                user_pref("mail.server.server1.userName", "mail@example.test");
                user_pref("mail.server.server1.directory-rel", "[ProfD]Mail");
                """);
            File.WriteAllText(Path.Combine(p,"Mail","INBOX"),n=="one"?
                Attach("mix",zip,"zip")+Attach("pdf","%PDF-1"u8.ToArray(),"pdf").Replace("Subject: invoice","Subject: Invoice #1875")+Link("link","secretFixture")+Link("fail","failureMock"):
                Attach("direct",x,"xml"));
        }
        var boxes=MailSource.Find(thunder).OrderBy(z=>z.Profile).ToArray();
        Check(boxes.Length==2&&boxes[0].Id!=boxes[1].Id,"two profiles same email distinct");
        var plan=new MailPlan(a,tmp,new(2026,5,1),boxes);
        await PairTests(plan with{Parent=Path.Combine(tmp,"pdf-tests")},Check);
        var original=File.ReadAllBytes(boxes[0].Path);
        int calls=0;
        Task<byte[]> Fetch(Portal site,CancellationToken token){
            if(site.Url.Query.Contains("failureMock"))throw new IOException();
            calls++;return Task.FromResult(zip);
        }
        Task<MailRun> Scan(MailPlan p)=>MailCollector.ScanAsync(p,thunder,_=>{},default,Fetch);
        try{await Scan(plan with{Boxes=[]});throw new Exception("empty");}catch(Stop){}
        var first=await Scan(plan with{Boxes=[boxes[0]]});
        Check(first.Read==4&&first.Added==1&&first.Other==1&&calls==0&&first.DeferredCount==2&&first.Issues.Any(i=>i.Reason.Contains("PDF"))&&first.Issues.Any(i=>i.Reason.Contains("MST")),"selected INBOX only, date received, PDF only, DTD, missing and foreign buyer, links off");
        var emptyRef=IncomingLedger.Inspect(Xml(R(7),buyer:a,extra:"<TTHDLQuan/>"),a);
        var realRef=IncomingLedger.Inspect(Xml(R(7),buyer:a,extra:"<TTHDLQuan><SHDCLQuan>123</SHDCLQuan></TTHDLQuan>"),a);
        Check(emptyRef.Reason==""&&emptyRef.Nature=="Gốc"&&realRef.Reason!=""&&realRef.Nature=="Có tham chiếu","empty reference is not a related invoice, real references retained");
        var noiseRoot=Path.Combine(tmp,"isolated");
        var sampleDir=Directory.CreateDirectory(Path.Combine(noiseRoot,"Profiles","sample","Mail")).FullName;
        File.Copy(Path.Combine(thunder,"Profiles","one","prefs.js"),Path.Combine(sampleDir,"..","prefs.js"));
        var sampleFile=Path.Combine(sampleDir,"INBOX");
        string Text(string id,string subject,string body)=>Letter(id,Convert.ToBase64String(Encoding.UTF8.GetBytes(body)),"text/plain; charset=utf-8")
            .Replace("Subject: invoice","Subject: "+subject);
        string Pdf(string id,string subject,string name)=>Attach(id,"%PDF-1.6"u8.ToArray(),"pdf; name=\""+name+"\"").Replace("Subject: invoice","Subject: "+subject);
        string mixed=Letter("mixed","","multipart/mixed; boundary=TEST").Split("Content-Transfer-Encoding:")[0]+
            "\r\n--TEST\r\nContent-Type: application/xml\r\n\r\n<settings/>\r\n--TEST\r\nContent-Type: text/plain\r\n\r\nhttps://www.meinvoice.vn/tra-cuu?sc=SameLookup\r\n--TEST--\r\n\r\n";
        var ignore=new[]{
            Pdf("ordinary","Meeting minutes","minutes.pdf"),Pdf("notice","Thong bao","Ket_qua_kiem_tra_Hoa_don_dien_tu_0123456789.pdf"),
            Pdf("price","Bao gia phan mem hoa don dien tu","bao_gia_2026.pdf"),
            Pdf("reminder","Payment reminder invoice 123","invoice_123.pdf"),
            Text("keyword","Hoa don dien tu","xin gui thong tin"),Text("promo","Hoi thao hoa don so 123","https://www.meinvoice.vn/tra-cuu?sc=PromoCode"),
            Text("spoof","Invoice","https://www.meinvoice.vn.example.com/tra-cuu?sc=FakeOnly"),
            Text("home","Invoice","https://www.meinvoice.vn/tra-cuu"),
            Attach("config","<settings/>"u8.ToArray(),"xml"),
            Attach("data",Zip(("config.xml","<data/>"u8.ToArray()),("manual.pdf","abc"u8.ToArray())),"zip"),
            Attach("other","raw"u8.ToArray(),"zip").Replace("Subject: invoice","Subject: Project")
        };
        var keep=new[]{
            Attach("real",x,"xml").Replace("Subject: invoice","Subject: Thong bao sai sot"),
            Attach("othercopy",Zip(("x.xml",x),("manifest.xml","<config/>"u8.ToArray())),"zip").Replace("Subject: invoice","Subject: Files"),
            Pdf("bill","Chung tu","1C26TAA_00001235.pdf"),Text("detailed","Chung tu","Hóa đơn điện tử số 0001234, ký hiệu C26TAA"),
            Attach("bad","<HDon><DLHDon>"u8.ToArray(),"xml"),
            Link("neutral","SameLookup").Replace("Subject: invoice","Subject: Files"),mixed
        };
        File.WriteAllText(sampleFile,string.Concat(ignore.Concat(keep)));
        var cleanBox=MailSource.Find(noiseRoot).Single();
        var isolated=plan with{Parent=Path.Combine(tmp,"test-only"),Boxes=[cleanBox]};
        const string legacy="Không có XML hoặc liên kết được hỗ trợ. Kiểm tra thư gốc.";
        using(var db=new IncomingLedger(isolated)){
            var oldRun=new MailRun();
            db.Begin(oldRun);
            string msg=Mail.Hash(Encoding.UTF8.GetBytes("ordinary@test.example"));
            foreach(var src in new[]{cleanBox,boxes[0]})
                db.Flag(oldRun,new(src.Id,src.Label,msg,plan.Start,"Email",ConnectionId:src.Id),legacy);
            db.Finish(oldRun,"Cần kiểm tra");
        }
        int online=0;
        Task<MailRun> TryFilter(bool follow)=>MailCollector.ScanAsync(isolated with{Links=follow},noiseRoot,_=>{},default,
            (_,_)=>{online++;return Task.FromResult(x);});
        var filtered=await TryFilter(false);
        Check(filtered.Read==ignore.Length+keep.Length&&filtered.Ignored==ignore.Length&&filtered.Added==1&&filtered.Duplicates==1&&
            filtered.ReviewCount==3&&filtered.DeferredCount==1&&filtered.Links==2&&online==0,"strict evidence, neutral XML and links, unrelated files, corrupt invoice, no implicit network");
        using(var db=new IncomingLedger(isolated)){
            var rows=db.Rows();
            Check(rows.Count(r=>r.Approved)==1&&rows.Single(r=>r.WaitingLink).Origins.Length==2&&rows.Count(r=>r.NeedsReview)==4&&
                rows.Single(r=>r.Reason==legacy).Origins[0].Box==boxes[0].Id&&db.History.Last().Issues.Count==2,"rescan only clears matching noise, original history and other mailbox unchanged");
        }
        var repeat=await TryFilter(true);
        using(var db=new IncomingLedger(isolated))
            Check(repeat.Added==0&&online==1&&!db.Rows().Any(r=>r.WaitingLink)&&db.Rows().Count(r=>r.Approved)==1,"opt-in reuses a duplicate portal, replaces pending and preserves XML");
        var offline=await TryFilter(false);
        Check(offline.DeferredCount==0&&offline.Added==0&&online==1,"saved XML does not become pending again when links disabled");
        var contacts=isolated with{Parent=Path.Combine(tmp,"directory"),Links=true};
        var alternate=Xml(R(5) with{Tax="0000000007"},buyer:a);
        const string siteName="lookup.example.test",user="test@local.example";
        string fresh="https://"+siteName+"/invoice/view?token=privateToken";
        string InvoiceLink(string id,string link)=>Text(id,"Invoice",link);
        string documents=Attach("c1",x,"xml")+Attach("c2",alternate,"xml")+
            Attach("c3",x,"xml").Replace(user,"Other@LOCAL.example")+
            Attach("c4",y,"xml").Replace(user,"foreign@local.example");
        string queries=InvoiceLink("n1",fresh)+
            InvoiceLink("n2",fresh.Replace("privateToken","privateToken2")).Replace(user,"new@local.example")+
            InvoiceLink("n3",fresh.Replace(siteName,"sub."+siteName))+
            InvoiceLink("n4",fresh.Replace(siteName,"127.0.0.1"))+
            InvoiceLink("n5",fresh.Replace("https","http"))+
            Text("n6","Hoi thao hoa don",fresh)+Text("n7","Meeting",fresh)+
            InvoiceLink("n8",fresh.Replace(siteName,"10.0.0.1"))+
            InvoiceLink("n9",fresh.Replace(siteName,"invalid@"+siteName))+
            InvoiceLink("n10",fresh.Replace(siteName,siteName+":8443"));
        File.WriteAllText(sampleFile,documents+queries);
        int requests=0;
        Task<MailRun> Learn(MailPlan p)=>MailCollector.ScanAsync(p,noiseRoot,_=>{},default,(portal,_)=>{
            requests++;return Task.FromResult(x);
        });
        var learned=await Learn(contacts);
        var key=new PortalPermission(user,siteName);
        using(var db=new IncomingLedger(contacts)){
            var d=db.DirectoryView();
            Check(learned.Other==1&&d.Suppliers.Length==3&&d.Suppliers.Count(c=>c.Sender==user)==2&&
                d.Suppliers.Count(c=>c.Tax==Tax)==2&&!db.SeenSender("foreign@local.example")&&
                d.Suppliers.All(c=>c.Invoices==1),"learn exact sender/seller pairs for matching buyer only");
            Check(d.Sites.Length==3&&d.Sites.All(c=>c.Pending==1&&!c.Permitted)&&requests==0&&learned.Ignored==7,
                "unknown HTTPS host isolated, no silent access, promotions and unsafe targets excluded");
            db.SetPermission(key,true);
            try{db.SetPermission(new(user,"not-discovered.example"),true);throw new Exception("unseen host");}catch(Stop){}
        }
        var paused=await Learn(contacts with{Links=false});
        Check(paused.DeferredCount==1&&requests==0,"per-mailbox link opt-out remains effective");
        await Learn(contacts);
        await Learn(contacts);
        using(var db=new IncomingLedger(contacts)){
            var d=db.DirectoryView();
            Check(requests==1&&d.Suppliers.Length==3&&d.Sites.Single(p=>p.Permitted) is {Pending:0,Invoices:1}&&
                d.Sites.Count(p=>p.Pending==1)==2&&db.Rows().Single(r=>r.Data?.Number=="00000001").Origins.Length==3,
                "permission bound to email and exact hostname, restart and rescan idempotent");
            Check(db.Rows().Count(r=>r.Data!=null&&r.Matches(new(),user))==2&&db.Rows().Any(r=>r.Approved&&r.Matches(new(),siteName)),
                "query receipt by email and portal");
            db.SetPermission(key,false);
        }
        File.WriteAllText(sampleFile,documents+queries+InvoiceLink("new",fresh.Replace("privateToken","privateToken3"))+
            Pdf("weak","Invoice","details.pdf")+Pdf("ordinary2","Meeting minutes","minutes.pdf"));
        var revoked=await Learn(contacts);
        Check(requests==1&&revoked.Issues.Count(i=>i.Reason==NewPortal.NeedPermission)==3&&revoked.Issues.Count(i=>i.Reason.Contains("PDF"))==1,
            "revoked portal blocked, exact cached receipt preserved, weak invoice PDF for review only");
        File.WriteAllText(sampleFile,InvoiceLink("renamed","https://"+siteName+"/get?id=privateToken4").Replace(user,"future@local.example"));
        var future=await Learn(contacts);
        Check(future.Issues.Single().Reason==NewPortal.NeedPermission&&requests==1,"remember verified portal across scans, new sender still requires permission");
        File.WriteAllText(sampleFile,documents+queries);
        var partner=contacts with{Tax=b};
        await Learn(partner);
        using(var db=new IncomingLedger(partner))
            Check(!db.Permitted(user,siteName)&&requests==1&&db.DirectoryView().Suppliers.Single().Sender=="foreign@local.example",
                "same inbox, independent company directory");
        var savedIndex=File.ReadAllText(Path.Combine(contacts.Root,"incoming-v1.json"));
        Check(!savedIndex.Contains("privateToken")&&!savedIndex.Contains("/invoice/view")&&!savedIndex.Contains("minutes.pdf"),
            "no body, private query or URL in directory");
        Check(!NewPortal.Public(System.Net.IPAddress.Loopback)&&!NewPortal.Public(System.Net.IPAddress.Parse("169.254.169.254"))&&
            !NewPortal.Public(System.Net.IPAddress.Parse("192.168.1.1"))&&NewPortal.Public(System.Net.IPAddress.Parse("8.8.8.8")),
            "public address guard");
        var handler=new PortalFixture(u=>new(){Content=u.AbsolutePath=="/download.xml"?new ByteArrayContent(x):
            new StringContent("<a href='/download.xml'>Tải XML</a>",Encoding.UTF8,"text/html")});
        using(var client=new HttpClient(handler))
            Check((await NewPortal.Read(new(fresh),client,default)).SequenceEqual(x)&&handler.Calls==2,
                "extract one same-origin XML from a new portal");
        var blocked=new PortalFixture(u=>new(){Content=new StringContent("<a href='https://outside.example.test/a.xml'>XML</a>",Encoding.UTF8,"text/html")});
        using(var client=new HttpClient(blocked)){
            try{await NewPortal.Read(new(fresh),client,default);throw new Exception("cross-domain link");}
            catch(InvalidDataException){Check(blocked.Calls==1,"cross-domain download blocked");}
        }
        var ambiguous=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(x).Replace("</NMua>","<MST>"+a+"</MST></NMua>"));
        Check(IncomingLedger.Inspect(ambiguous,a).Key==""&&IncomingLedger.Inspect(x,Tax).Reason==IncomingLedger.Different,
            "ambiguous buyer blocked and seller never used as buyer");
        foreach(var (code,nature) in new[]{(2,"Thay thế"),(3,"Điều chỉnh")}){
            var parsed=IncomingLedger.Inspect(Xml(R(6),buyer:a,extra:$"<TTHDLQuan><TCHDon>{code}</TCHDon></TTHDLQuan>"),a);
            Check(parsed.Nature==nature&&parsed.Reason!="","review "+nature);
        }
        var next=await Scan(plan with{Links=true});
        Check(next.Added==0&&next.Duplicates==3&&calls==1,"mixed ZIP, direct XML and link, deduplication");
        var again=await Scan(plan with{Links=true});
        Check(calls==1&&again.Added==0&&original.SequenceEqual(File.ReadAllBytes(boxes[0].Path)),"cache rechecked, mailbox unchanged");
        Check((await Scan(plan with{Tax=b,Links=true})).Added==1&&calls==2,"exact branch separation with shared inbox");
        using(var db=new IncomingLedger(plan)){
            var row=db.Rows().Single(r=>r.Approved);
            Check(row.Origins.Select(o=>o.Box).Distinct().Count()==2&&db.Verified(row.File!).SequenceEqual(x)&&row.Data!.Number=="00000001","original bytes, two sources, leading zeros");
            Check(db.History.Count==3&&db.Rows(db.History[0]).Count>0,"restart and reopen history");
        }
        Check(!File.ReadAllText(Path.Combine(plan.Root,"incoming-v1.json")).Contains("secretFixture"),"no URL or token in index");
        File.WriteAllBytes(Path.Combine(plan.Root,"rogue.xml"),y);
        foreach(var id in new[]{"",boxes[0].Id,boxes[1].Id}){
            var excel=PurchaseReports.Export(plan,id);
            using(var archive=ZipFile.OpenRead(excel)){
                using var reader=new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
                string xml=reader.ReadToEnd();
                Check(archive.GetEntry("xl/worksheets/sheet2.xml")!=null&&xml.Contains(">00000001<")&&!xml.Contains(">00000002<"),"two sheets approved only "+id[..Math.Min(id.Length,4)]);
            }
            using(var locked=File.Open(excel,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                try{PurchaseReports.Export(plan,id);throw new Exception("locked");}catch(IOException){}
            }
            File.AppendAllText(excel,"edited");
            try{PurchaseReports.Export(plan,id);throw new Exception("edited");}catch(Stop){}
        }
        var old=Directory.CreateDirectory(Path.Combine(tmp,"old")).FullName;
        File.WriteAllBytes(Path.Combine(old,"copy.xml"),x);File.WriteAllBytes(Path.Combine(old,"foreign.xml"),y);
        File.WriteAllBytes(Path.Combine(old,"other.xml"),Xml(R(1),net:99,buyer:a));
        File.WriteAllBytes(Path.Combine(old,"new.xml"),Xml(R(4),buyer:a));
        File.WriteAllText(Path.Combine(old,".mtl-inbox-old.json"),"[\""+Mail.Hash(x)+"\"]");
        var preview=OldArchive.Preview(plan,old,default);
        Check(preview is {Duplicate:1,Other:1,Conflict:1,Valid:1},"legacy preview");
        OldArchive.Import(plan,preview,new(){["old"]=boxes[0]},default);
        Check(OldArchive.Import(plan,preview,new(),default).Added==0,"repeated import");
        using(var db=new IncomingLedger(plan)){
            Check(db.Rows().Count(r=>r.Approved)==1&&db.Rows().Count(r=>r.File!=null&&!r.Approved)==2,"both conflicting versions excluded");
            File.WriteAllBytes(db.Location(db.Rows().Single(r=>r.Approved).File!),y);
            Check(!db.Rows().Any(r=>r.Approved),"tampered XML excluded");
        }
        using var cancel=new CancellationTokenSource();
        var stopped=await MailCollector.ScanAsync(plan,thunder,_=>cancel.Cancel(),cancel.Token,Fetch);
        Check(stopped.State=="Đã hủy","safe cancellation");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var concurrent=plan with{Tax="0000000077",Links=true,Auto=true};
        var running=MailCollector.ScanAsync(concurrent,thunder,_=>{},default,async (_,token)=>{
            started.TrySetResult();await resume.Task.WaitAsync(token);return x;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try{await Scan(plan);throw new Exception("overlap accepted");}
        catch(Stop){Console.WriteLine("PASS scheduled and manual work cannot overlap");}
        finally{resume.TrySetResult();}
        await running;
        var recovery=plan with{Parent=Path.Combine(tmp,"resume")};
        using(var db=new IncomingLedger(recovery)){
            var r=new MailRun();db.Begin(r);db.Receive(r,x,new Delivery("source","demo","id",plan.Start,"Email"));
            var item=db.Rows().Single().File!;
            File.Move(db.Location(item),db.Location(item)+".pending");
        }
        using(var db=new IncomingLedger(recovery)){
            Check(db.History.Single().State=="Gián đoạn"&&db.Rows().Single().Approved,"resume committed XML rename after interruption");
        }
        var missing=await Scan(plan with{Boxes=[boxes[0] with{Path=Path.Combine(tmp,"gone","INBOX")}]});
        Check(missing.Read==0&&missing.Issues.Count==1,"missing mailbox never substituted");
    }
}
