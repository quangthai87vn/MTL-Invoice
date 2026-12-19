using Collector;
using Microsoft.Playwright;

partial class Program
{
    static async Task CheckIssuedModal(string root,string html)
    {
        var s=Viet with{Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        using var db=new Store(root);
        await using var v=await Viettel.Simulate(html);
        await v.Page.ExposeFunctionAsync("make",()=>Convert.ToBase64String(Original(1)));
        await v.Page.EvaluateAsync("""
            ()=>{
                const main=document.querySelector('main'), modal=document.querySelector('section');
                document.querySelector('td button').onclick=()=>{
                    main.setAttribute('aria-hidden','true');
                    modal.hidden=false;
                };
                modal.querySelector('button:last-child').onclick=()=>{
                    modal.hidden=true;
                    setTimeout(()=>main.removeAttribute('aria-hidden'),85);
                };
                document.querySelector('#seller').insertAdjacentHTML('afterend',
                    '<p>Người mua (Buyer): Khách thử Mã số thuế (Tax code): 0000000002</p>');
            }
            """);
        var flow=new Workflow(db,v);
        var done=await flow.Collect(s,new(),null,default);
        Check(db.Check(done).Single().Ready&&Packages.Verify(Folder(db,done))==1&&
            await v.Page.EvaluateAsync<bool>("sent===1&&other===0"),"issued modal hides background");
        Console.WriteLine("PASS issued modal, aria-hidden background, distinct buyer, delayed list restore, one XML");
        var row=db.Rows(done.Id).Single();
        var page=await v.ReadPage(s,"viettel",1,"",default);
        await v.Page.EvaluateAsync("""
            ()=>{
                const dialog=document.querySelector('section');
                window.originalDialog=dialog.innerHTML;
                window.originalMain=document.querySelector('main').innerHTML;
                window.reset=()=>{
                    dialog.hidden=true;
                    dialog.innerHTML=originalDialog;
                    const main=document.querySelector('main');
                    main.removeAttribute('aria-hidden');
                    main.innerHTML=originalMain;
                    document.querySelector('td button').onclick=()=>{
                        main.setAttribute('aria-hidden','true');
                        dialog.hidden=false;
                    };
                };
            }
            """);
        foreach(var (problem,mutation) in new[]{
            ("wrong seller, buyer matches","d.innerHTML=d.innerHTML.replace('0000000001-001','0000000002').replace('0000000002</p>','0000000001-001</p>')"),
            ("wrong seller name","d.innerHTML=d.innerHTML.replace('Công ty mô phỏng','Công ty khác')"),
            ("seller missing","d.querySelector('#seller').remove()"),
            ("different number","d.innerHTML=d.innerHTML.replace('00000002','00000003')"),
            ("different series","d.innerHTML=d.innerHTML.replace('1C26TAA','1C26TAB')"),
            ("different form","d.innerHTML=d.innerHTML.replace('1C26TAA','2C26TAA')"),
            ("ambiguous XML action","d.append(d.querySelector('button').cloneNode(true))"),
            ("session expired in dialog","d.insertAdjacentHTML('afterbegin','<input type=password>')"),
            ("supplier changed under dialog","document.querySelector('td button').addEventListener('click',()=>{document.querySelector('.ng-value-label').textContent='Công ty mô phỏng (MST: 0000000001-002)'})")
        }){
            await v.Page.EvaluateAsync("()=>{reset();const d=document.querySelector('section');"+mutation+"}");
            await Block(()=>v.Download(s,page,[row],default),"modal "+problem);
            Check(await v.Page.EvaluateAsync<bool>("sent===1&&other===0"),"no click for "+problem);
        }
        await v.Page.EvaluateAsync("""
            ()=>{
                reset();
                const close=document.querySelector('section button:last-child');
                close.onclick=()=>{
                    document.querySelector('main').removeAttribute('aria-hidden');
                    document.querySelector('section').hidden=true;
                    document.querySelector('header').textContent='Công ty khác';
                };
            }
            """);
        await Block(()=>flow.Collect(s,new(Refresh:true),null,default),"changed active company after file arrival");
        Check(db.Receipts(db.History().First().Id).Count==0&&await v.Page.EvaluateAsync<bool>("sent===2&&other===0"),"no commit on session change");
        await CheckStoreRoute(root+"-switch",html,s);
    }

    static async Task CheckStoreRoute(string root,string html,Scope s){
        // Six pages with duplicate numbers across symbols and 6 rows on the last page.
        await using var browser=await Viettel.Simulate(html);
        static byte[] Fixture(string key)=>Xml(R(int.Parse(key[6..])) with{Series=key[..6]});
        await browser.Page.ExposeFunctionAsync("make",(string key)=>Convert.ToBase64String(Fixture(key)));
        await browser.Page.EvaluateAsync("""
            ()=>{
                const main=document.querySelector('main'), dialog=document.querySelector('section');
                const nav=document.querySelector('.pagination');
                nav.innerHTML='<li><a href="#" aria-label="First">««</a></li><li><a href="#" aria-label="Next">»</a></li>';
                const [first,next]=nav.querySelectorAll('a');
                let offset=0;
                const show=(series,num)=>{
                    const hide=num%2===1;
                    if(hide)main.hidden=true;
                    else main.setAttribute('aria-hidden','true');
                    const close=()=>{
                        dialog.hidden=true;
                        main.hidden=false;
                        main.removeAttribute('aria-hidden');
                    };
                    dialog.innerHTML='<div class="modal-content"><h2>Xem chi tiết hóa đơn</h2><button title="Đóng">×</button>'+
                      '<a href="#">Tải xml</a><a href="#" onclick="other++">Tải về ZIP</a>'+
                      '<button onclick="other++">Tải về bản thể hiện</button><div class="sheet"></div><button>Đóng</button></div>';
                    dialog.hidden=false;
                    const sheet=dialog.querySelector('.sheet');
                    const detail='<table><tr><td>Ký hiệu (Serial):</td><td>1'+series+'</td></tr><tr><td>Số (No.):</td><td>'+num+'</td></tr></table>'+
                      '<p>Ngày (date) 12 tháng (month) 05 năm (year) 2026</p>'+
                      '<b>Đơn vị bán hàng (Seller):</b> CÔNG TY MÔ PHỎNG<br>Mã số thuế (Tax code): <span>0000000001-001</span>'+
                      '<p>Người mua (Buyer): Khách thử Mã số thuế (Tax code): 0000000002</p>';
                    setTimeout(()=>{
                        if(num%4===0){
                            const f=document.createElement('iframe');f.srcdoc=detail;sheet.append(f);
                        }else sheet.innerHTML=detail;
                    },35);
                    dialog.querySelector('button:last-child').onclick=close;
                    dialog.querySelector('a').onclick=async e=>{
                        e.preventDefault();sent++;
                        const a=document.createElement('a');
                        a.download='test.xml';
                        a.href='data:application/xml;base64,'+await make(series+num);
                        a.click();
                        if(num%3===0)close();
                    };
                };
                function render(i){
                    offset=i;const end=Math.min(i+10,56);
                    document.querySelector('table').nextElementSibling.textContent='Bản ghi '+(i+1)+' - '+end+' trong số 56';
                    first.parentElement.className=i?'':'disabled';next.parentElement.className=end===56?'disabled':'';
                    const body=document.querySelector('tbody');body.innerHTML='';
                    for(let j=i;j<end;j++){
                        const series=j>=52?'C26TBB':'C26TAA',n=j>=52?56-j:52-j;
                        const tr=body.insertRow();
                        tr.innerHTML='<td><button title="Xem chi tiết hóa đơn">Xem chi tiết</button></td><td>1/001</td>'+
                           '<td>#'+series+n+' 12/05/2026 08:30:00</td><td>Đã gửi</td><td>Đã phát hành</td>';
                        tr.querySelector('button').onclick=()=>show(series,n);
                    }
                }
                first.onclick=()=>{render(0);return false};next.onclick=()=>{render(offset+10);return false};
                document.querySelector('main button').onclick=()=>render(0);render(0);
            }
            """);
        var parent=Path.Combine(root,"Kho đích mới");
        using var old=new Store(Path.Combine(root,"old"));
        var oldRun=await new Workflow(old,browser).Collect(s,new(ListOnly:true),null,default);
        var expected=old.Rows(oldRun.Id).ToDictionary(r=>r.Key);
        foreach(var item in expected.Values.Where(r=>r.Number!="51"))old.Receive(oldRun,Fixture(item.Series+item.Number),expected);
        var previous=old.Check(oldRun).Where(e=>e.Ready).ToList();
        Check(previous.Count==55,"old inventory");
        string id;
        using(var fresh=new Store(parent)){
            var run=await new Workflow(fresh,browser).Collect(s,new(),null,default);
            id=run.Id;
            var folder=Path.GetFullPath(Path.Combine(parent,Store.DirectoryName,"VIETTEL",s.Tax,"2026","05","XML"));
            var entries=fresh.Check(run);
            Check(entries.Count==56&&entries.All(e=>e.Status=="Đã tải"&&expected.ContainsKey(e.Row.Key)),"fresh downloads");
            Check(entries.All(e=>fresh.Full(e.Path).Equals(Path.Combine(folder,e.Hash+".xml"),StringComparison.OrdinalIgnoreCase)),
                $"new store XML folder: expect {folder}, found {Path.GetDirectoryName(fresh.Full(entries.First().Path))}");
            Check(entries.All(e=>fresh.Intact(e.Path,e.Hash)&&e.Hash==Files.Sha(Fixture(e.Row.Series+e.Row.Number))),"new store SHA vs source");
            Check(Directory.GetFiles(folder,"*.xml").Length==56&&Packages.Verify(Folder(fresh,run))==56&&
                fresh.AuditRun(run).Pages.Count==18,"all pages, files and ZIP");
        }
        using var reopened=new Store(Store.SelectedParent(Path.Combine(parent,Store.DirectoryName)));
        var again=await new Workflow(reopened,browser).Collect(s,new(),id,default);
        Check(reopened.Check(again).Count(e=>e.Status=="Đã có")==56&&Packages.Verify(Folder(reopened,again))==56&&
            await browser.Page.EvaluateAsync<bool>("sent===56&&other===0"),"reopen without repeated downloads");
        Check(old.History().Count==1&&old.Receipts(oldRun.Id).Count==55&&previous.All(e=>old.Intact(e.Path,e.Hash))&&
            Directory.GetFiles(old.Root,"*.xml",SearchOption.AllDirectories).Length==55,"no writes to previous store");
        Console.WriteLine("PASS same session, 55 prior intact, new store 56/56 across 6 pages, hidden list, frame, automatic close, ZIP, reopen 0 extra downloads");
    }
}
