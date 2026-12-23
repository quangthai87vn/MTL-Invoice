using Collector;
using Microsoft.Playwright;

partial class Program
{
    static async Task CheckFlatFilters(string root,string html)
    {
        using var db=new Store(root);
        await using var v=await Viettel.Simulate(html);
        await v.Page.EvaluateAsync("""
            ()=>{
              document.querySelector('header').innerHTML='Trang chủ <button><i>●</i>Công ty mô phỏng</button>';
              for(const div of document.querySelectorAll('main > div'))if(div.querySelector('label'))div.replaceWith(...div.childNodes);
              for(const picker of document.querySelectorAll('ng-select')){
                let list=document.createElement('div');list.setAttribute('role','listbox');
                list.innerHTML='<input role=combobox><span>'+picker.innerText+'</span>';picker.replaceWith(list);
              }
              document.querySelector('table').nextElementSibling.outerHTML='<jhi-item-count>Bản ghi 1 - 1 trong số 1</jhi-item-count>';
            }
            """);
        var s=Viet with{Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        var w=new Workflow(db,v);
        var listed=await w.Collect(s,new(ListOnly:true),null,default);
        Check(db.Rows(listed.Id).Single().Key==Sale(1).Key&&await v.Page.EvaluateAsync<bool>("sent===0&&other===0"),"flat list");
        // Change the footer first, then paint the new rows. A repeated number in
        // another series must survive both passes. The first page resets on search.
        await v.Page.EvaluateAsync("""
            ()=>{
              const nav=document.querySelector('.pagination');
              nav.innerHTML='<li><a aria-label="First" href="#">««</a></li><li><a aria-label="Next" href="#">»</a></li>';
              const [first,next]=nav.querySelectorAll('a');
              document.querySelector('thead tr').insertAdjacentHTML('beforeend','<th>Tên người mua</th><th>Tổng trước thuế</th><th>Tiền thuế</th><th>Tổng tiền</th><th>Loại tiền</th><th>Mã CQT</th>');
              let pos=0;
              const paint=i=>{
                pos=i;
                let end=Math.min(i+10,54);
                document.querySelector('jhi-item-count').textContent='Bản ghi '+(i+1)+' - '+end+' trong số 54';
                first.parentElement.className=i===0?'disabled':'';
                next.parentElement.className=end===54?'disabled':'';
                setTimeout(()=>{
                  let body=document.querySelector('tbody');body.innerHTML='';
                  for(let n=i;n<end;n++){
                    const id=n>=50?'C26TBB'+(54-n):'C26TAA'+(50-n);
                    const state=n===1?'Bị thay thế':n===2?'Hóa đơn thay thế':'Đã phát hành';
                    body.insertAdjacentHTML('beforeend','<tr><td></td><td>1/001</td><td><span>#'+id+'</span><span>12/05/2026 08:30:00</span></td><td><i title="Đã gửi"></i></td><td>'+state+'</td><td>Họ tên: Khách lẻ Công ty:</td><td>16.911.818,04</td><td>1.691.181,8</td><td>18.602.999,84</td><td>VND</td><td>✓</td></tr>');
                  }
                },i>0?70:0);
              };
              first.onclick=()=>{paint(0);return false};
              next.onclick=()=>{paint(pos+10);return false};
              document.querySelector('main button').onclick=()=>paint(0);
              paint(0);
            }
            """);
        var pages=await w.Collect(s,new(ListOnly:true),null,default);
        var rows=db.Rows(pages.Id);
        var proof=db.AuditRun(pages);
        Check(proof.Raw==54&&proof.Pages.Count==12&&proof.Pages[5].Raw==4&&proof.Inventory&&proof.Missing==0&&proof.Items.All(x=>x.Result=="Chỉ kiểm kê"),"54 issued pages");
        Check(rows[40].Number=="10"&&rows[49].Number=="1"&&rows[50].Series=="C26TBB"&&rows[53].Number=="1"&&rows[53].Web is
            {Index:54,Page:6,RawId:"#C26TBB1",RawForm:"1/001",Clock:"08:30:00",Buyer:"Khách lẻ",Sent:"Đã gửi",Code:""}&&
            rows[53].Listed==new Money("VND",16911818.04m,1691181.8m,18602999.84m,-1),"source values page six");
        Check(rows.Count==54&&rows.Select(r=>r.Series).Distinct().Count()==2&&rows.Count(r=>r.Status!="Đã phát hành")==2&&
            db.Bundles(pages.Id).Count==0&&await v.Page.EvaluateAsync<bool>("sent===0&&other===0"),"issued six pages");
        Console.WriteLine("PASS 54 web rows, six pages, decimal amounts, separate CQT evidence, delayed update, two series, replacement states, no XML or ZIP");
        await v.Page.EvaluateAsync("""
            ()=>{
                const go=document.querySelector('main button'),nav=document.querySelector('.pagination');
                let offset=0;
                function render(i){
                    offset=i;const end=Math.min(i+10,56);
                    document.querySelector('jhi-item-count').textContent='Bản ghi '+(i+1)+' - '+end+' trong số 56';
                    const [first,next]=nav.querySelectorAll('a');
                    first.parentElement.className=i?'':'disabled';next.parentElement.className=end===56?'disabled':'';
                    first.onclick=()=>{render(0);return false};next.onclick=()=>{render(offset+10);return false};
                    let body=document.querySelector('tbody');body.innerHTML='';
                    for(let n=i;n<end;n++){
                        const id=n>=52?'C26TBB'+(56-n):'C26TAA'+(52-n);
                        body.insertAdjacentHTML('beforeend','<tr><td></td><td>1/001</td><td>#'+id+' 12/05/2026 08:30:00</td><td aria-label="Đã gửi"></td><td>Đã phát hành</td><td></td><td>100</td><td>8</td><td>108</td><td>VND</td><td></td></tr>');
                    }
                }
                go.onclick=()=>render(0);render(0);
            }
            """);
        var more=db.AuditRun(await w.Collect(s,new(ListOnly:true),null,default));
        Check(more is {Raw:56,Items.Count:56}&&more.Pages[5].Raw==6&&more.Items.All(i=>i.Facts.History==1)&&
            more.Items.Select(i=>i.Row.Key).Except(rows.Select(r=>r.Key)).Count()==2,"56 six pages");
        Console.WriteLine("PASS 56 rows across 6 pages, 2 additional keys, snapshot per key");
        await v.Page.EvaluateAsync("document.querySelector('header').textContent='Tên doanh nghiệp khác'");
        await Block(()=>v.Guard(s),"issued header mismatch");
        await v.Page.EvaluateAsync("document.querySelector('header').textContent='Công ty mô phỏng';document.querySelector('[role=listbox] span').setAttribute('role','option')");
        await Block(()=>v.Guard(s),"unselected supplier");
        Console.WriteLine("PASS flat supplier, exact active company, publication day, no downloads");
    }
    static async Task Issued(string root,bool onlySeller=false)
    {
        const string html="""
        <!DOCTYPE html><meta charset=utf-8>
        <header><span>Công ty mô phỏng</span></header>
        <main><div>DANH SÁCH HÓA ĐƠN ĐÃ PHÁT HÀNH</div>
        <div><label>Nhà cung cấp</label><ng-select><span class=ng-value-label>Công ty mô phỏng (MST: 0000000001-001)</span></ng-select></div>
        <div><label>Số hóa đơn</label><input placeholder="mẫu hoặc số"></div>
        <div><label>Tìm kiếm theo *</label><select><option>Ngày tạo</option><option>Ngày phát hành</option></select></div>
        <div><label>Mẫu hóa đơn</label><ng-select>--Lựa chọn--</ng-select></div>
        <div><label>Từ ngày *</label><input readonly placeholder="dd/MM/yyyy" value="12/05/2026"></div>
        <div><label>Đến ngày *</label><input placeholder="dd/MM/yyyy" value="13/05/2026"></div>
        <div><label>Trạng thái gửi CQT</label><ng-select><span class=ng-value-label>Tất cả</span></ng-select></div>
        <div><label>TT gửi báo cáo 04SS</label><select><option>--Lựa chọn--</option></select></div>
        <button onclick="queries++">Tìm kiếm</button>
        <table id=invoice-list>
          <thead><tr><th>Hành động</th><th>Mẫu hóa đơn</th><th>Số hóa đơn</th><th>Gửi CQT</th><th>Trạng thái</th></tr></thead>
          <tbody><tr><td><button onclick="document.querySelector('section').hidden=false"><i class="fa fa-info"></i></button>
          <button id=subMenu onclick="other++"><i class="fa fa-info"></i></button></td><td>1/001</td>
          <td><div>#C26TAA2</div><div>12/05/2026<br>14:50:15</div></td><td>✓</td><td>Đã phát hành</td></tr></tbody>
        </table>
        <div>Bản ghi 1 - 1 trong số 1</div>
        <ul class=pagination><li class=disabled><a>««</a><a>«</a><a>»</a><a>»»</a></li></ul>
        </main>
        <section role=dialog hidden><div class=modal-content>
        <h2>Xem chi tiết hóa đơn</h2>
        Ngày (date) 12 tháng (month) 05 năm (year) 2026 Ký hiệu (Serial): 1C26TAA Số (No.): 00000002
        Đơn vị bán hàng (Seller): Công ty mô phỏng Mã số thuế (Tax code): <span id=seller>0000000001-001</span>
        <button onclick="sendXml()">Tải xml</button><button onclick="other++">Tải về ZIP</button>
        <button onclick="other++">Tải về bản thể hiện</button>
        <button onclick="document.querySelector('section').hidden=true">Đóng</button></div></section>
        <script>
        let sent=0,other=0,queries=0;
        async function sendXml(){
          sent++;
          const a=document.createElement('a');a.download='sale.xml';a.href='data:application/xml;base64,'+await make();a.click();
        }
        </script>
        """;
        await CheckSellerLayouts(root+"-seller",html);
        if(onlySeller)return;
        await CheckIssuedModal(root+"-modal",html);
        await CheckStatuses(root+"-evidence",html);
        await CheckFlatFilters(root+"-flat",html);
        using var db=new Store(root);
        var s=Viet with{Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        await using(var v=await Viettel.Simulate(html)){
            await v.Page.ExposeFunctionAsync("make",()=>Convert.ToBase64String(Original(1)));
            // Local intercepts only. A pre-login denial is distinct from a refusal during collection.
            await v.Page.RouteAsync("**/mock-status/*",r=>r.FulfillAsync(new(){Status=int.Parse(r.Request.Url.Split('/').Last()),Body="mock"}));
            await v.Page.EvaluateAsync("async()=>{await fetch('/mock-status/403')}");
            var w=new Workflow(db,v);
            await Block(()=>v.Guard(s with{Tax="0000000001"}),"issued supplier tax");
            var list=await w.Collect(s,new(ListOnly:true),null,default);
            var row=db.Rows(list.Id).Single();
            Check(row.Key==Sale(1).Key&&row.Date==s.From&&list.Note.Contains("ngày phát hành")&&
                await v.Page.EvaluateAsync<bool>("sent===0&&queries===2&&other===0"),"issued compact list");
            var done=await w.Collect(s,new(),null,default);
            Check(db.Check(done).Single().Ready&&Packages.Verify(Folder(db,done))==1&&
                await v.Page.EvaluateAsync<bool>("sent===1&&other===0"),"issued download");
            var page=await v.ReadPage(s,"viettel",1,"",default);
            await v.Page.EvaluateAsync("document.querySelector('select').selectedIndex=0");
            await Block(()=>v.Download(s,page,[row],default),"issued date basis changed");
            await v.Page.EvaluateAsync("document.querySelector('select').selectedIndex=1;document.querySelector('td button').title='Điều chỉnh'");
            await Block(()=>v.Download(s,page,[row],default),"issued unrelated icon");
            await v.Page.EvaluateAsync("document.querySelector('td button').title='';document.querySelector('#seller').textContent='0000000001-002'");
            await Block(()=>v.Download(s,page,[row],default),"issued detail seller");
            Check(await v.Page.EvaluateAsync<bool>("sent===1&&other===0"),"issued no stray action");
            v.Bind(db,done);
            await v.Page.EvaluateAsync("async()=>{await fetch('/mock-status/403')}");
            await Block(()=>v.Guard(s),"issued active 403");
        }
        await using var paused=await Viettel.Simulate(html);
        await paused.Page.RouteAsync("**/mock-limit",r=>r.FulfillAsync(new(){Status=429,Body="mock"}));
        await paused.Page.EvaluateAsync("async()=>{await fetch('/mock-limit')}");
        await Block(()=>paused.Guard(s),"issued active 429");
        Console.WriteLine("PASS Viettel compact issue date, identity, single XML, wrong seller, unsafe menu");
    }
}
