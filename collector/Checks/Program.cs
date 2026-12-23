global using Store=Collector.Store;
using Collector;
using Microsoft.Playwright;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

partial class Program
{
    const string Tax="0000000001-001";
    static readonly Scope S=new("Công ty mô phỏng",Tax,new(2026,5,1),new(2026,5,31));
    static Row R(int i,int section=0)=>new(Tax,"1",section==0?"C26TAA":"C26MBB",i.ToString("00000000"),new(2026,5,12),"Đã phát hành","",section==0?"normal":"cash");
    static byte[] Xml(Row r,string currency="VND",int net=100,string extra="",string buyer="",int vat=8)=>Encoding.UTF8.GetBytes($"""
    <?xml version="1.0" encoding="utf-8"?>
    <Envelope xmlns="urn:mock"><HDon><DLHDon><TTChung><KHMSHDon>{r.Form}</KHMSHDon><KHHDon>{r.Series}</KHHDon><SHDon>{r.Number}</SHDon><NLap>{r.Date:yyyy-MM-dd}</NLap>{(currency==""?"":"<DVTTe>"+currency+"</DVTTe>")}{extra}</TTChung>
    <NDHDon><NBan><MST>{r.Tax}</MST></NBan><NMua><MST>{buyer}</MST></NMua><DSHHDVu><HHDVu><ThTien>{net}</ThTien></HHDVu></DSHHDVu>
    <TToan><TgTCThue>{net}</TgTCThue><TgTThue>{vat}</TgTThue><TgTTTBSo>{net+vat}</TgTTTBSo></TToan></NDHDon>
    </DLHDon><Signature>NOT-SIGNED-TEST-FIXTURE</Signature></HDon></Envelope>
    """);
    static byte[] Zip(params (string name,byte[] content)[] entries){
        using var m=new MemoryStream();
        using(var z=new ZipArchive(m,ZipArchiveMode.Create,true))
            foreach(var e in entries){using var f=z.CreateEntry(e.name).Open();f.Write(e.content);}
        return m.ToArray();
    }
    static string Make(JsonElement arg){
        var entries=new List<(string,byte[])>{("receipt.pdf","%PDF-dummy"u8.ToArray())};
        foreach(var it in arg.GetProperty("ids").EnumerateArray()){
            var r=R(it.GetInt32(),arg.GetProperty("section").GetInt32());
            entries.Add(("XML/"+r.Number+".xml",Xml(r)));
        }
        return Convert.ToBase64String(Zip(entries.ToArray()));
    }
    static void Check(bool ok,string why){if(!ok)throw new Exception("FAIL "+why);}
    static void Reject(Action a,string label){
        try{a();}catch(Exception ex) when(ex is Stop or InvalidDataException or IOException){return;}
        throw new Exception("FAIL "+label);
    }
    static async Task Block(Func<Task> act,string label){
        try{await act();}catch(Stop){Console.WriteLine("PASS "+label);return;}
        throw new Exception("FAIL "+label);
    }
    static async Task Main(string[] args){
        if(args is ["verify-update",var installer,var version]){await VerifyUpdatePackage(installer,version);return;}
        if(args is ["updates"]){await CheckUpdates();return;}
        if(args is ["imap"]){await CheckImap();return;}
        if(args is ["incoming"]){await CheckIncoming();return;}
        if(args is ["sales",var destination]){SalesChecks(destination);return;}
        if(args is ["sales-readonly",var storePath,var which]){
            using var read=Store.ReadOnly(storePath);
            var a0=read.AuditRun(read.Get(which));
            var sale=new SalesSource(a0,a0.Items,[]).Inspect(read).Choose();
            Console.WriteLine($"Only preview: rows={sale.SourceCount} eligible={sale.Count} excluded={sale.Excluded.Length} lines={sale.Lines} currency={sale.Currency} totalsMatch={sale.Net+sale.Vat==sale.Paid}");
            return;
        }
        if(args is ["audit-readonly",var path,var runId]){
            using var store=Store.ReadOnly(path);
            var audit=store.AuditRun(store.Get(runId));
            Console.WriteLine($"{audit.Run.Scope} · {audit.Summary} · {audit.Good} good, {audit.Review} review, {audit.Missing} missing, {audit.Packed} packed, {audit.Received} received, {audit.Repeated} repeats, {audit.Tries} batches, verified={audit.ZipVerified}");
            Console.WriteLine($"verified={audit.Verified}, related={audit.Related}, MCCQT={audit.Items.Count(i=>i.Facts.XmlCode!="")}, status columns={string.Join("/",Enumerable.Range(0,4).Select(j=>audit.Items.Count(i=>!i.Facts.All[j].Missing)))}");
            foreach(var item in audit.Items.Where(i=>!i.Packed||i.Position>=50))Console.WriteLine($"{item.Position} {item.Code} {item.Entry.Issue} {item.Result} {item.Zip} {item.Entry.Related}");
            return;
        }
        if(args is ["board",var dest]){CheckBoard(Path.Combine(Path.GetTempPath(),"audit-"+Guid.NewGuid().ToString("N")),dest);return;}
        if(args is ["viettel-api",var probeRoot]){await ProbeChecks(probeRoot);return;}
        if(args is ["mst",var mstStore]){await Issued(mstStore,true);return;}
        if(args is ["issued",var issuedStore]){await Issued(issuedStore);return;}
        if(args is ["c5",var output]){await C5(output);return;}
        if(args is ["inspect"]){await Live.Run();return;}
        if(args.Length==2&&args[0]=="verify"){Console.WriteLine("verified "+Packages.Verify(args[1]));return;}
        var folder=Path.Combine(Path.GetTempPath(),"MTL-collector-test-"+Guid.NewGuid().ToString("N"));
        Console.WriteLine("Test folder "+folder);
        Safety(folder+"-safety");
        using var db=new Store(folder);
        var seed=db.Start(S);
        for(int i=1;i<=200;i++){var r=R(i); db.Receive(seed,Xml(r),new Dictionary<string,Row>{{r.Key,r}});}
        var html=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"misa.html"));
        await using var browser=await Misa.Launch(html);
        await browser.Page.ExposeFunctionAsync("make",(JsonElement req)=>Make(req));
        await Block(()=>browser.Guard(S with{Tax="0000000001"}),"wrong branch");
        var flow=new Workflow(db,browser,x=>Console.WriteLine(x));
        var plan=await flow.Collect(S,new(ListOnly:true),null,default);
        Check(db.Rows(plan.Id).Count==237&&await browser.Page.EvaluateAsync<int>("requests.length")==0,"list without downloads");
        Console.WriteLine("PASS list 237, no download");
        var a=await flow.Collect(S,new(),null,default);
        var aa=db.Check(a);
        var misaAudit=db.AuditRun(db.Get(a.Id));
        var misaPlan=new SalesSource(misaAudit,misaAudit.Items,[]).Inspect(db).Choose();
        Check(misaPlan is {Count:234,SourceCount:237,Lines:234} &&
            Value(Header(misaPlan.Save(db,Path.Combine(folder,"misa.xlsx"))),"C4")==234,"MISA web Excel");
        Console.WriteLine("PASS MISA Web to sales workbook, 200 existing plus 34 new of 237");
        Check(aa.Count(x=>x.Ready)==234 && aa.Count(x=>x.Status=="Đã có")==200 && aa.Count(x=>x.Status=="Thiếu")==3,"234/237");
        Check(await browser.Page.EvaluateAsync<bool>("requests.map(r=>r.ids.length).join(',')==='5,32,3,3'&&bad===0"),"wrong batch or old notice");
        Check(Packages.Verify(db.Full(db.Bundles(a.Id).Single().Folder))==234,"partial");
        Console.WriteLine("PASS 200 cached, 37 selected, 3 missing, retry limit, PDF first, bell, old notification ignored, partial ZIP");
        await browser.Page.EvaluateAsync("()=>{fail=false;requests=[]}");
        var b=await flow.Collect(S,new(),a.Id,default);
        Check(await browser.Page.EvaluateAsync<bool>("requests.length===1&&requests[0].section===1&&requests[0].ids.join(',')==='1,2,3'&&bad===0"),"retry exactly 3");
        var final=db.Full(db.Bundles(b.Id).Single().Folder);
        Check(Packages.Verify(final)==237&&Directory.GetFiles(final,"*.zip").Length==2,"full package");
        Check(Packages.Verify(Packages.Create(db,b.Id,true))==3,"new only");
        var repeat=await flow.Collect(S,new(),null,default);
        Check(db.Check(repeat).All(e=>e.Status=="Đã có")&&db.Check(repeat).Select(x=>x.Hash).ToHashSet().SetEquals(db.Check(b).Select(x=>x.Hash))
            &&await browser.Page.EvaluateAsync<int>("requests.length")==1,"no redownload");
        Console.WriteLine("PASS exactly 3 retried, 237 ready in 2 ZIPs, incremental 3, repeat identical hashes");
        var subset=await flow.Collect(S with{Series="1C26MBB",From=new(2026,5,12),To=new(2026,5,12)},new(),null,default);
        Check(db.Rows(subset.Id).Count==32&&db.Check(subset).All(x=>x.Ready && x.Row.Symbol=="1C26MBB"),"inclusive single day, symbol");
        await browser.Page.EvaluateAsync("()=>{document.body.insertAdjacentHTML('afterbegin','<div role=alert>Không có quyền</div>')}");
        await Block(()=>browser.Guard(S,true),"permission denied");
        await browser.Page.EvaluateAsync("document.querySelector('[role=alert]').remove()");
        Console.WriteLine("PASS inclusive day, series, permissions");
        if(args.Length==2&&args[0]=="sample"){
            Directory.CreateDirectory(args[1]);
            foreach(var f in Directory.GetFiles(final))File.Copy(f,Path.Combine(args[1],Path.GetFileName(f)));
        }
        var test=new[]{R(1)};var sheet=await First(browser);
        await browser.Page.EvaluateAsync("mode='fake'");
        var fake=await browser.Download(S,sheet,test,default);
        Reject(()=>Reader.Parse(fake.Bytes),"HTML renamed");
        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();
            try{await flow.Collect(S,new(),null,cancel.Token);throw new Exception("cancel failed");}catch(OperationCanceledException){}
            Check(db.History()[0].State=="Gián đoạn","canceled");
        }
        Console.WriteLine("PASS mislabeled HTML, cancel and checkpoint");
        await browser.Page.EvaluateAsync("mode='network'");
        try{await browser.Download(S,sheet,test,default);throw new Exception("expected timeout");}catch(Transient){Console.WriteLine("PASS network timeout");}
        await browser.Page.EvaluateAsync("mode='switch'");
        await Block(()=>browser.Download(S,sheet,test,default),"company switch");
        await browser.Page.EvaluateAsync("()=>{document.querySelector('header').innerText='Công ty thử MST 0000000001-001';mode='expired'}");
        await Block(()=>browser.Download(S,sheet,test,default),"session expired");
        await browser.Page.EvaluateAsync("()=>{document.querySelector('input[type=password]').remove();mode='';switchTo(0)}");
        await browser.Guard(S,true);
        await browser.Page.EvaluateAsync("repeat=true");
        await Block(()=>flow.Collect(S,new(ListOnly:true),null,default),"page repeat");
        var altered=Directory.GetFiles(final,"*.zip")[0];
        File.AppendAllText(altered,"x");Reject(()=>Packages.Verify(final),"modified ZIP");
        Console.WriteLine("PASS integrity. ALL CHECKS PASSED");
    }
    static async Task<Sheet> First(Misa browser)
    {
        await browser.Filter(S,"normal",true,default);return await browser.ReadPage(S,"normal",1,"",default);
    }
    static void Safety(string parent){
        var x=Xml(R(1));
        Reject(()=>ScopeReject(),"invalid branch");
        static void ScopeReject()=>(S with {Tax="0000000001-1"}).Validate();
        Reject(()=>Reader.Parse(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(x).Replace("</HDon>","<DLHDon/></HDon>"))),"multiple invoice blocks");
        Check(Reader.Parse(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(x).Replace("<TgTTTBSo>108","<TgTTTBSo>107"))).Reason!="","totals");
        Check(Reader.Parse(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(x).Replace("<ThTien>100","<ThTien>98"))).Reason!="","line totals");
        Reject(()=>Reader.Parse("<!DOCTYPE x [<!ENTITY x SYSTEM 'file:///invalid'>]><x>&x;</x>"u8.ToArray()),"DTD");
        Reject(()=>Reader.Parse(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<x>",70))+string.Concat(Enumerable.Repeat("</x>",70)))),"depth");
        Reject(()=>Reader.Parse(Xml(R(1),buyer:Tax)),"self");
        Reject(()=>Files.Unpack(Zip(("../a.xml",x))),"traversal");
        Reject(()=>Files.Unpack(Zip(("a.xml",x),("A.XML",x))),"duplicate");
        Reject(()=>Files.Unpack(Zip(("a.xml",Zip(("x.xml",x))))),"nested");
        Reject(()=>Files.Unpack(Zip(("a.xml",new byte[Files.XmlMax+1]))),"bomb");
        Reject(()=>Files.Unpack("PKbad"u8.ToArray()),"malformed");
        Reject(()=>Files.Unpack(Zip(Enumerable.Range(1,201).Select(i=>($"{i}.xml",x)).ToArray()),true),"count");
        Check(Reader.Parse(x).Reason==""&&Reader.Parse(Xml(R(1),"???")).Reason!="" && Reader.Parse(Xml(R(1),"")).Reason!="","retail, currency");
        Check(Reader.Parse(Xml(R(2),"USD",-10,vat:-1)).Amounts.Paid==-11,"negative");
        foreach(var t in new[]{"2","3"})Check(Reader.Parse(Xml(R(1),extra:$"<TTHDLQuan><TCHDon>{t}</TCHDon><SHDCLQuan>99</SHDCLQuan></TTHDLQuan>")).Reason!="","related");
        Check(Packages.Cell(" =cmd").StartsWith("\"'"),"CSV injection");
        string path,id;
        using(var db=new Store(parent)){
            Reject(()=>new Store(parent).Dispose(),"double open");
            var run=db.Start(S);id=run.Id;
            var free=Files.FreeSpace;
            try{
                Files.FreeSpace=_=>0;
                Reject(()=>db.Receive(run,x,null),"full disk");
                Check(db.Check(run).Single().Status=="Thiếu"&&!db.Receipts(id).Any(),"no false receipt");
            }finally{Files.FreeSpace=free;}
            Console.WriteLine("PASS simulated low disk and safe retry");
            db.Receive(run,x,null);db.Receive(run,x,null);
            Check(db.Receipts(id).Count==2&&db.Check(run).Count==1,"duplicate");
            db.Receive(run,Xml(R(1),net:200),null);Check(db.Check(run).Single().Status=="Xung đột","conflict");
            db.Receive(run,Xml(R(2),""),null);db.Receive(run,Xml(R(3) with{Tax="0000000002"}),null);
            db.Receive(run,Xml(R(4) with{Date=new(2025,1,1)}),null);db.Receive(run,"<html>test</html>"u8.ToArray(),null);
            var report=Packages.Create(db,id);
            Check(!Directory.GetFiles(report,"*.zip").Any()&&db.Receipts(id).Count(t=>t.Key=="")==3,"quarantine, no empty ZIP");
            db.Receive(run,Xml(R(5)),null);path=db.Full(db.Check(run).Single(e=>e.Ready).Path);
            File.WriteAllText(path,"wrong");Check(db.Check(run).Any(e=>e.Status=="Thiếu"),"tamper");
            db.Receive(run,Xml(R(5)),null);File.Delete(path);
            var bytes=Xml(R(6));Files.Atomic(db.Full(Path.Combine("MISA",Tax,"2026","05","XML",Files.Sha(bytes)+".xml")),bytes);
        }
        using(var db=new Store(parent)){
            var run=db.Get(id);
            Check(db.NeedsRecovery>=2 && run.State=="Gián đoạn"&&db.Check(run).Any(x=>x.Status=="Thiếu"),"restart");
            db.Receive(run,Xml(R(5)),null);db.Receive(run,Xml(R(6)),null);
            Check(db.Check(run).Count(e=>e.Ready)==2,"recover missing and orphan");
            var zip=Packages.Create(db,run.Id);
            Check(Packages.Verify(zip)==2 && File.ReadAllText(Path.Combine(zip,"manifest.json")).Contains("C4-1"),"only verified subset");
            var selected=new Dictionary<string,Row>{{R(5).Key,R(5)}};
            db.Receive(run,Xml(R(8)),selected);
            Check(!db.Rows(id).Any(r=>r.Key==R(8).Key),"unselected XML");
            Console.WriteLine("PASS changed amounts held and out-of-batch XML isolated");
        }
        Console.WriteLine("PASS DTD, ZIP, retail, negative, currency, references, conflicts, tamper, locking, restart, missing and orphan");
    }
}
