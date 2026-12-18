using Collector;
using Microsoft.Playwright;
using System.Text.Json;

// Interactive read-only layout check. No screenshots, page text, identifiers or URLs in output.
static class Live
{
    internal static async Task Run(){
        try {
            await using var browser=await Misa.Open();
            Console.WriteLine("READY - type check only after manual authentication. quit ends session.");
            while(await Console.In.ReadLineAsync() is string input){
                if(input.Trim()=="quit")return;
                if(input.Trim()!="check")continue;
                foreach(var p in browser.Page.Context.Pages){
                    if(!Uri.TryCreate(p.Url,UriKind.Absolute,out var u)||u.Scheme!="https"||u.Host!="app3.meinvoice.vn"||!u.AbsolutePath.StartsWith("/v3/")){
                        Console.WriteLine("OUTSIDE_PUBLISHER");continue;
                    }
                    foreach(var f in p.Frames.Where(f=>f.Url.StartsWith(Misa.Address,StringComparison.Ordinal))){
                        var script=new StreamReader(typeof(Misa).Assembly.GetManifestResourceStream("Surface.js")!).ReadToEnd();
                        var guard=await f.EvaluateAsync<string>(script,new{op="guard"});
                        if(guard=="stop"){Console.WriteLine("AUTH_OR_PERMISSION");continue;}
                        var layout=await f.EvaluateAsync<JsonElement>("""
                        ()=>{
                          const visible=e=>e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden';
                          if([...document.querySelectorAll('input[type=password],input[autocomplete=one-time-code]')].some(visible))return {login:true};
                          const nodes=[...document.querySelectorAll('div,span,th,td,label,a,button,header,li,[role],input')].filter(visible);
                          const tags=e=>[e.tagName,...[...e.classList].filter(v=>/^[a-zA-Z_-]{2,46}$/.test(v)).slice(0,4)].join('.');
                          const layout=e=>[e,e.parentElement,e.parentElement?.parentElement].filter(Boolean).map(tags).join(' < ');
                          let map={};
                          const matches={filter:/^(Bộ lọc|Lọc|Lọc hóa đơn)$/i,series:/^Ký hiệu$/i,number:/^Số hóa đơn$/i,day:/^(Ngày HĐ|Ngày lập)$/i,
                            issued:/^(Thời gian phát hành|Trạng thái hóa đơn)$/i,company:/^(?:MST|Mã số thuế)\s*:?[\s\d-]*$/i,
                            seller:/^(?!.*@).{0,100}\b\d{10}(?:-\d{3})?\b.{0,80}$/i,
                            next:/^Trang (sau|tiếp|kế)/i,cash:/^(HĐ|Hóa đơn) từ máy tính tiền$/i,invoice:/^Hóa đơn$/i,from:/^Từ ngày$/i,to:/^Đến ngày$/i,
                            total:/^(Tổng số|Tổng cộng|Tổng\s*:|[0-9.,]+ *[-–] *[0-9.,]+\s*(trên|\/))/i};
                          for(let [key,re] of Object.entries(matches)){
                            map[key]=[...new Set(nodes.filter(e=>e.tagName!=='INPUT'&&!e.closest('tbody,[role=rowgroup] td,[role=gridcell]')&&
                            [e.innerText?.trim(),e.getAttribute('aria-label'),e.title].some(t=>t&&t.length<=180&&re.test(t))).map(layout))].slice(0,3);
                          }
                          for(let [k,rx] of Object.entries({account:/company|org-name|user-info|organization/i,pager:/paging|pager|pagination|next-page/i,table:/grid-header|table-header/i})){
                            map[k]=[...new Set(nodes.filter(e=>rx.test(e.className)).map(tags))].slice(0,10);
                          }
                          map.cells=[...new Set(nodes.filter(e=>e.matches('td,th,[role=gridcell],[role=columnheader]')).map(tags))].slice(0,6);
                          return map;
                        }
                        """);
                        Console.WriteLine("Identity="+(guard==""?"unreadable":guard=="ambiguous"?"ambiguous":"available"));
                        Console.WriteLine(layout);
                        Console.WriteLine("Grid="+await f.EvaluateAsync<bool>(script,new{op="table"}));
                    }
                }
                Console.WriteLine("DONE");
            }
        }catch{Console.WriteLine("Closed or not available");}
    }
}
