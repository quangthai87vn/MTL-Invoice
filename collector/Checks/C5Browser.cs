using Collector;
using Microsoft.Playwright;
using System.Text.Json;
partial class Program
{
    static async Task<Viettel> Sim(string mode="")
    {
        var v=await Viettel.Simulate(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"viettel.html")));
        await v.Page.ExposeFunctionAsync("make",(JsonElement args)=>Convert.ToBase64String(Zip(args.EnumerateArray()
            .Select(x=>("a/invoice.xml",Original(x.GetInt32()))).ToArray())));
        await v.Page.EvaluateAsync("m=>{mode=m;show(0)}",mode);return v;
    }
    static async Task BrowserViet(string root)
    {
        await Issued(root+"-issued");
        foreach(string url in new[]{"http://sinvoice.viettel.vn","https://sinvoice.viettel.vn.evil.invalid","https://sinvoice.viettel.vn/?code=test","https://sinvoice.viettel.vn/tra-cuu"})
            Reject(()=>Publisher.Validate(url),"untrusted portal");
        var s=Viet with {Mode="Web"};
        string previous;
        using(var db=new Store(root))
        await using(var browser=await Sim()){
            var w=new Workflow(db,browser);
            await Block(()=>browser.Guard(s with {Tax="0000000001"}),"Viettel wrong branch");
            await Block(()=>browser.Guard(s with {Company="Công ty khác"}),"Viettel wrong company name");
            var list=await w.Collect(s,new(ListOnly:true),null,default);
            Check(db.Rows(list.Id).Count==10&&await browser.Page.EvaluateAsync<bool>("sent.length===0&&requests===0"),"Viettel only list");
            await Block(()=>w.Collect(s,new(),null,default),"offline paused");
            previous=db.History().First().Id;
            Console.WriteLine(db.Get(previous).Note+" · matched="+db.Check(db.Get(previous)).Count(e=>e.Ready));
            Check(db.Waiting(Tax).Single().Request=="VTT-1"&&db.Check(db.Get(previous)).Count(e=>e.Ready)==6&&
                await browser.Page.EvaluateAsync<bool>("requests===1&&old===0&&sent.every(a=>a.length===2)"),"pending and batch size");
        }
        using(var db=new Store(root))
        await using(var browser=await Sim()){
            await browser.Page.EvaluateAsync("()=>{ready=true;requests=1}");
            var w=new Workflow(db,browser);
            var done=await w.Collect(s,new(),previous,default);
            Check(db.Check(done).Count(e=>e.Ready)==10&&db.Waiting(Tax).Length==0 &&
                await browser.Page.EvaluateAsync<bool>("requests===2&&old===0&&sent.flat().join(',')==='7,8,9,10'"),"resume old job, no duplicate requests");
            Check(Packages.Verify(Folder(db,done))==10,"package via browser");
            Console.WriteLine("PASS Viettel list, 2 pages, limit 2, resume pending job, old ID/time ignored, ZIP 10");
        }
        foreach(string mode in new[]{"detail","bulk","archive","disabled","partial","offlineNetwork","range","repeat","switch","login","denied"}){
            using var db=new Store(root+"-"+mode);
            await using var v=await Sim(mode);
            var run=db.Start(s);v.Bind(db,run);
            await v.Filter(s,"viettel",false,default);
            var page=await v.ReadPage(s,"viettel",1,"",default);
            var selected=page.Rows.Take(1).ToArray();
            if(mode=="range"){
                await v.Page.Locator("[aria-label='Từ ngày lập']").FillAsync("02/05/2026");
                await Block(()=>v.Download(s,page,selected,default),"Viettel changed dates");
            }else if(mode=="repeat"){
                await Block(()=>v.ReadPage(s,"viettel",2,page.Fingerprint,default),"Viettel repeated page");
            }else if(mode=="offlineNetwork"){
                try{await v.Download(s,page,selected,default);throw new Exception("not timed out");}
                catch(Transient){Console.WriteLine("PASS Viettel transient network");}
            }else if(mode is "login" or "switch" or "denied")await Block(()=>v.Download(s,page,selected,default),"Viettel "+mode);
            else if(mode=="partial"){
                var done=await new Workflow(db,v).Collect(s,new(),null,default);
                Check(Packages.Verify(Folder(db,done))==10&&await v.Page.EvaluateAsync<bool>("sent.length===10&&sent[0].join(',')==='1'&&sent[1].join(',')==='2'"),"partial");
                Console.WriteLine("PASS Viettel incomplete batches, only missing retried");
            }else{
                var a=await v.Download(s,page,selected,default);
                Check(Files.Sha(Files.Unpack(a.Bytes).Single())==Files.Sha(Original(1)),"bytes from "+mode);
                Console.WriteLine("PASS Viettel "+mode);
            }
        }
    }
}
