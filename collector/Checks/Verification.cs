using Collector;
using Microsoft.Playwright;

partial class Program
{
    static async Task CheckSellerLayouts(string root,string html)
    {
        var s=Viet with{Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        using var db=new Store(root);
        await using var v=await Viettel.Simulate(html.Replace("id=invoice-list","id=new-layout"));
        var page=v.Page;
        await page.ExposeFunctionAsync("make",()=>Convert.ToBase64String(Original(1)));
        await page.SetViewportSizeAsync(800,600);
        await page.EvaluateAsync("""
            ()=>{
                document.head.insertAdjacentHTML('beforeend','<style>@media(max-width:1000px){header{display:none}}</style>');
                const grid=document.querySelector('table'), span=document.querySelector('.ng-value-label');
                grid.hidden=true;
                const full=span.innerText;span.innerText='--Lựa chọn--';
                document.body.setAttribute('aria-busy','true');
                setTimeout(()=>document.body.removeAttribute('aria-busy'),70);
                setTimeout(()=>grid.hidden=false,120);
                setTimeout(()=>span.innerText=full,250);
            }
            """);
        var done=await new Workflow(db,v).Collect(s,new(),null,default);
        Check(db.Check(done).Single().Ready&&Packages.Verify(Folder(db,done))==1&&
            await page.EvaluateAsync<bool>("innerWidth>1000&&sent===1&&other===0"),"responsive seller through XML");
        Console.WriteLine("PASS 800x600, late supplier, missing original id, responsive header, one XML, verified ZIP");
        await page.SetViewportSizeAsync(390,780);
        await page.EvaluateAsync("""
            ()=>{
                document.querySelector('style').remove();
                document.querySelector('header').innerHTML='<button aria-label="Công ty mô phỏng">Công ty…</button>';
                const supplier=document.querySelector('ng-select');
                supplier.previousElementSibling.remove();
                supplier.outerHTML='<div role="combobox" aria-label="Nhà cung cấp" class="p-dropdown"><span class="p-dropdown-label" title="Công ty mô phỏng – Mã số thuế: 0000000001-001">Công ty mô...</span></div>';
                document.querySelector('main > div').outerHTML='<h1>Hóa đơn đã phát hành</h1>';
                document.querySelector('table').insertAdjacentHTML('beforebegin','<div class="fixed-header-clone">'+document.querySelector('table').outerHTML+'</div>');
            }
            """);
        await v.Guard(s,true);
        Check(await page.EvaluateAsync<bool>("innerWidth===390"),"no reflow if header readable");
        await page.EvaluateAsync("""
            ()=>{
                document.querySelector('.fixed-header-clone').remove();
                document.querySelector('header').innerText='Công ty mô phỏng';
                document.querySelector('.p-dropdown').outerHTML='<label for="ncc">Nhà cung cấp</label><select id="ncc"><option>Khác (MST: 0000000002)</option><option selected>Công ty mô phỏng (MST: 0000000001-001)</option></select>';
                const t=document.querySelector('table');
                t.outerHTML='<div role="grid"><div role="row">'+Array.from(t.querySelectorAll('th')).reverse().map(h=>'<span role="columnheader">'+h.innerText+'</span>').join('')+'</div></div>';
            }
            """);
        await v.Guard(s,true);
        await page.EvaluateAsync("""
            ()=>{
                document.querySelector('[role=grid]').outerHTML='<p role="status">Không có dữ liệu</p>';
                document.querySelector('select#ncc').setAttribute('aria-label','Nhà cung cấp');
            }
            """);
        await v.Guard(s,true);
        Console.WriteLine("PASS 390px, cropped labels, hidden clone, combobox, native select, reordered ARIA grid, empty day");
        await page.EvaluateAsync("""
            ()=>{
                document.querySelector('[role=status]').outerHTML='<table><tr><th>Mẫu số</th><th>Số HĐ</th><th>Trạng thái</th></tr></table>';
                const grid=document.querySelector('table');
                grid.after(grid.cloneNode(true));
            }
            """);
        await Block(()=>v.Guard(s),"two invoice grids");
        await page.EvaluateAsync("document.querySelector('table').remove();document.querySelector('#ncc').selectedIndex=0");
        await Block(()=>v.Guard(s),"unselected seller");
        await page.EvaluateAsync("document.querySelector('#ncc').selectedIndex=1");
        await Block(()=>v.Guard(s with{Tax="0000000001"}),"do not strip branch suffix");
        await Block(()=>v.Guard(s with{Company="Tên viết tắt"}),"profile alias");
        await page.EvaluateAsync("document.querySelector('header').innerText='Công ty mô phỏng MST: 0000000002'");
        await Block(()=>v.Guard(s),"conflicting header tax");
        await page.EvaluateAsync("""
            ()=>{
                document.querySelector('header').innerText='Công ty mô phỏng';
                document.querySelector('#ncc').selectedOptions[0].text='Công ty mô phỏng';
                document.querySelector('table').insertAdjacentHTML('beforeend','<tr><td>Công ty mô phỏng (MST: 0000000001-001)</td></tr>');
            }
            """);
        await Block(()=>v.Guard(s),"only buyer MST");
        Check(v.Company=="","no stale company");
        await page.EvaluateAsync("document.querySelector('header').innerText='Công ty mô phỏng MST: 0000000001-001'");
        await v.Guard(s,true);
        await page.EvaluateAsync("document.querySelector('#ncc').selectedOptions[0].title='Công ty mô phỏng (MST: 0000000002)'");
        await Block(()=>v.Guard(s),"tooltip conflicts with account");
        await page.EvaluateAsync("""
            ()=>{
                const selected=document.querySelector('#ncc').selectedOptions[0];
                selected.title='';
                selected.text='Công ty mô phỏng (MST: 0000000001-001)';
                const old=document.querySelector('#ncc').cloneNode(true);
                old.setAttribute('aria-hidden','true');
                document.querySelector('main').prepend(old);
            }
            """);
        await v.Guard(s,true);
        Console.WriteLine("PASS matching header MST, tooltip conflict and hidden responsive select");
        await page.EvaluateAsync("document.body.setAttribute('aria-busy','true')");
        using var cancel=new CancellationTokenSource(80);
        try{await v.WaitForSeller(s,true,cancel.Token);throw new Exception("seller wait ignored cancellation");}
        catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
        await Block(()=>v.Guard(s,true),"permanent loading timeout");
        Check(await page.EvaluateAsync<bool>("sent===1&&other===0"),"negative cases must not download");
        Console.WriteLine("PASS conflicting and unselected sellers, buyer-only MST, wrong branch/name, ambiguity, timeout and cancellation");
    }
}
