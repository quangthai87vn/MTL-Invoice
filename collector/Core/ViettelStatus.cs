using Microsoft.Playwright;
using System.Text.RegularExpressions;

namespace Collector;

public sealed record StatusRead(Dictionary<string,WebReading> Rows,int Pages,int Extra,int Absent,string At);
public sealed partial class Viettel
{
    string activeSent="";
    const string Tooltips="[role=tooltip],.tooltip.show,.ng-tooltip,ngb-tooltip-window,.p-tooltip,.mat-tooltip";
    async Task<string> HoverLabel(Item item,int col,CancellationToken ct){
        await using var cell=await Find("statusTarget",arg:new{item.key,col});
        if(cell==null)return "";
        bool candidate=await cell.EvaluateAsync<bool>("e=>!!e.matches('svg,img,i,span,[role=img],[data-toggle],[ngbtooltip],[aria-describedby]')||!!e.querySelector('svg,i,span,img')");
        if(!candidate)return "";
        await Page.Mouse.MoveAsync(0,0);
        var before=await Page.EvaluateHandleAsync("s=>Array.from(document.querySelectorAll(s)).filter(t=>t.getClientRects().length)",Tooltips);
        try{
            await cell.HoverAsync(new(){Timeout=1800});
            for(int k=0;k<6;k++){
                await Task.Delay(testing?24:105,ct);
                var tip=await cell.EvaluateAsync<string>("""
                    (e,{s,old})=>{
                      if(!e.isConnected||!e.matches(':hover'))return '';
                      const td=e.closest('td,[role=gridcell]');
                      const ids=[td,...td.querySelectorAll('[aria-describedby]')].flatMap(n=>(n.getAttribute('aria-describedby')||'').split(/\s+/)).filter(Boolean);
                      const tips=Array.from(document.querySelectorAll(s)).filter(t=>!old.includes(t)&&t.getClientRects().length&&getComputedStyle(t).visibility!=='hidden');
                      const linked=tips.filter(t=>ids.includes(t.id));
                      const a=e.getBoundingClientRect();
                      const close=tips.filter(t=>{
                        const b=t.getBoundingClientRect();
                        return a.left<b.right+32&&a.right>b.left-32&&a.top<b.bottom+32&&a.bottom>b.top-32;
                      });
                      const one=ids.length?linked:close;
                      return one.length===1?one[0].innerText.trim():'';
                    }
                    """,new{s=Tooltips,old=before});
                if(tip!="")return tip;
            }
        }finally{await before.DisposeAsync();if(!Page.IsClosed)await Page.Mouse.MoveAsync(0,0);}
        return "";
    }
    static FieldFact[] Fields(WebReading x)=>[x.Sent,x.Code,x.Declared,x.Converted];
    async Task<WebReading> ObserveRow(Scope s,Row row,Item item,string at,bool detail,CancellationToken ct){
        var values=Fields(TaxFacts.FromRow(row,at));
        bool Needed(int j)=>values[j].Missing&&values[j].Reason!="AMBIGUOUS";
        for(int j=0;j<4;j++){
            ct.ThrowIfCancellationRequested();
            if(!Needed(j))continue;
            var tip=await HoverLabel(item,j,ct);
            if(tip!="")values[j]=TaxFacts.Read(j,tip,"Tooltip Viettel",at);
        }
        if(detail&&Enumerable.Range(0,4).Any(Needed)&&!await Read<bool>("dialog")&&await Click("readDetail",arg:item.key,optional:true)){
            var id=IssuedIdentity(s,row);
            await WaitIssued(id,false,ct);
            try{
                var data=await Read<string[]>("detailFacts",true);
                for(int j=0;j<4;j++)if(Needed(j)&&data[j]!="")
                    values[j]=TaxFacts.Read(j,data[j],"Chi tiết Viettel",at);
            }finally{
                await ReturnToList(s,id,CancellationToken.None);
            }
        }
        return new(values[0],values[1],values[2],values[3]);
    }
    // Capture before deciding whether an XML download is necessary. Do not add
    // transient tooltip text to the immutable page signature or to a ZIP manifest.
    internal async Task CapturePage(Store store,Run run,Sheet page,CancellationToken ct){
        if(!ByPublication||page.Rows.Count==0)return;
        var s=run.Scope;
        var parsed=await Parse(s,ct:ct);
        if(parsed.Signature!=page.Fingerprint)throw new Stop("Trang thay đổi trước khi đọc nhãn.");
        var at=DateTimeOffset.UtcNow.ToString("O");
        var readings=new Dictionary<string,WebReading>();
        foreach(var row in page.Rows){
            var raw=parsed.Map[row.Key].item;
            readings.Add(row.Key,await ObserveRow(s,row,raw,at,false,ct));
        }
        if((await Parse(s,ct:ct)).Signature!=page.Fingerprint)throw new Stop("Trang thay đổi khi đọc nhãn.");
        store.RecordWebPage(run.Id,readings,at);
    }
    async Task<string[]> TaxOptions(){
        await using var field=await Find("taxPicker");
        if(field==null)return [];
        bool native=await field.EvaluateAsync<bool>("e=>e.tagName==='SELECT'");
        if(!native){
            if(!await field.EvaluateAsync<bool>("e=>e.matches('ng-select,.ng-select')&&!!e.querySelector('.ng-select-container')"))return [];
            await using var toggle=await field.QuerySelectorAsync(".ng-select-container");
            await toggle!.ClickAsync();await Task.Delay(testing?20:280);
        }
        try{return await Read<string[]>("taxChoices");}
        finally{if(!native)await Page.Keyboard.PressAsync("Escape");}
    }
    async Task SetTax(string label){
        await using var field=await Find("taxPicker")??throw new Stop("Không tìm thấy bộ lọc gửi CQT.");
        if(await field.EvaluateAsync<bool>("e=>e.tagName==='SELECT'")){
            await using var choice=await Find("taxChoice",arg:label)??throw new Stop("Không xác định được trạng thái gửi.");
            await field.SelectOptionAsync(choice);
        }else{
            await using var toggle=await field.QuerySelectorAsync(".ng-select-container")??throw new Stop("Bộ lọc gửi CQT đã thay đổi.");
            await toggle.ClickAsync();await Task.Delay(testing?20:280);
            if(!await Click("taxChoice",arg:label,optional:true)){
                await Page.Keyboard.PressAsync("Escape");throw new Stop("Không tìm thấy đúng lựa chọn CQT.");
            }
        }
        if((await Filters()).GetValueOrDefault("sentLabel")!=label)throw new Stop("Viettel chưa giữ bộ lọc gửi.");
        activeSent=label=="Tất cả"?"":label;
    }

    // A filter match is evidence only after the result grid is actually repainted.
    async Task SearchStatus(Scope scope,CancellationToken ct,bool requirePaint){
        await WaitForSeller(scope,false,ct);
        await using var table=await Find("issuedTable")??throw new Stop("Chưa xác định được bảng hóa đơn cần đồng bộ.");
        var watcher=await table.EvaluateHandleAsync("""
            table=>{
              const state={paint:false};
              state.observer=new MutationObserver(list=>{
                if(!table.isConnected||list.some(x=>x.target.closest?.('tbody')||x.target.parentElement?.closest('tbody')||x.target===table))state.paint=true;
              });
              state.observer.observe(table,{childList:true,characterData:true,subtree:true});
              return state;
            }
            """);
        try{
            await Click("search");
            await Stable(scope,ct);
            if(requirePaint){
                for(int j=0;j<14&&!await watcher.EvaluateAsync<bool>("v=>v.paint");j++)await Task.Delay(testing?20:160,ct);
                if(!await watcher.EvaluateAsync<bool>("v=>v.paint"))throw new Stop("Chưa xác nhận danh sách đã cập nhật theo bộ lọc gửi CQT.");
            }
            if(await Click("first",optional:true))await Stable(scope,ct);
            await VerifyRange(scope);
        }finally{
            try{await watcher.EvaluateAsync("v=>v.observer.disconnect()");}catch(PlaywrightException){}
            await watcher.DisposeAsync();
        }
    }
    static bool CompatibleAmounts(Money? known,Money? read)=>
        known==null||read==null||
        ((known.Currency==""||read.Currency==""||known.Currency==read.Currency)&&
         (known.Net==null||read.Net==null||known.Net==read.Net)&&
         (known.Vat==null||read.Vat==null||known.Vat==read.Vat)&&
         (known.Paid==null||read.Paid==null||known.Paid==read.Paid));

    public async Task<StatusRead> ReadStatuses(Audit audit,Action<string>? log,CancellationToken ct){
        Scope s=audit.Run.Scope;
        bool api=s.Mode=="Api";
        if(s.Provider!="VIETTEL"||audit.Items.Count==0||!api&&(s.Mode!="Web"||!audit.Issued))
            throw new Stop("Chọn lượt Viettel theo ngày phát hành trong Lịch sử.");
        if(api){
            if(audit.Items.Any(i=>i.Row.Source!="api"||!i.Row.Valid||i.Row.Tax!=s.Tax))
                throw new Stop("Dữ liệu API không khớp đơn vị đã chọn.");
            var days=audit.Items.Select(i=>i.PublicationDay).OfType<DateOnly>().ToArray();
            if(days.Length==0)throw new Stop("Danh sách API chưa có ngày phát hành để đối chiếu.");
            s=s with{From=days.Min(),To=days.Max(),Mode="Web",Form="",Series=""};
        }
        await WaitForSeller(s,true,ct);
        if(!await Read<bool>("compact")||await Read<bool>("dialog"))throw new Stop("Mở Hóa đơn đã phát hành, đóng các hộp thoại.");
        ByPublication=true;
        var f=await Filters();
        if(f.GetValueOrDefault("basis")!="Ngày phát hành"||f.GetValueOrDefault("kind")!=""||f.GetValueOrDefault("report")!="")
            throw new Stop("Chọn Ngày phát hành, Tất cả trạng thái và xóa bộ lọc phụ trước khi đồng bộ.");
        var original=s with{From=Date(f["from"]),To=Date(f["to"]),Series="",Form=""};
        var start=await Parse(original,ct:ct);
        if(start.Table.start>1&&(!await Has("first")||start.Table.start>5000))throw new Stop("Không thể khôi phục trang hiện tại. Về trang đầu rồi thử lại.");
        if(start.Table.list.Any(i=>i.@checked))throw new Stop("Bỏ chọn các hóa đơn trước khi đồng bộ.");
        var stamp=DateTimeOffset.UtcNow.ToString("O");
        var expected=audit.Items.ToDictionary(i=>i.Row.Key);
        var results=new Dictionary<string,WebReading>();
        var found=new HashSet<string>();
        int pages=0;
        async Task Walk(string? filter=null){
            string last="";int raw=0,total=-1;
            var seen=new HashSet<string>();
            for(int i=1;i<=500;i++){
                ct.ThrowIfCancellationRequested();
                var batch=await ReadPage(s,"viettel",i,last,ct);
                if(i>1&&batch.Total!=total||batch.Start>0&&batch.Start!=raw+1||batch.Raw==0&&batch.Total>0)
                    throw new Stop("Viettel thay đổi danh sách trong lúc đồng bộ.");
                raw+=batch.Raw;total=batch.Total;last=batch.Fingerprint;
                if(raw>total)throw new Stop("Số dòng vượt tổng nguồn.");
                log?.Invoke($"Đọc trạng thái · {filter??"Tất cả"} · Trang {i} · {raw}/{total}");
                var table=await Parse(s,ct:ct);
                if(table.Signature!=last)throw new Stop("Bảng thay đổi khi đọc trạng thái.");
                foreach(var row in batch.Rows){
                    ct.ThrowIfCancellationRequested();
                    if(!seen.Add(row.Key))throw new Stop("Lặp khóa khi kiểm tra Viettel.");
                    if(filter==null)found.Add(row.Key);
                    if(!expected.TryGetValue(row.Key,out var known))continue;
                    if(api){
                        if(known.PublicationDay!=row.Date||known.Row.Web?.RawForm!=row.Web?.RawForm)continue;
                        if(!CompatibleAmounts(known.Row.Listed??known.Entry.Amounts,row.Listed))continue;
                    }else if(known.Row.Date!=row.Date)continue;
                    if(filter==null){
                        var fact=await ObserveRow(s,row,table.Map[row.Key].item,stamp,true,ct);
                        if(api&&row.Web is {} fields)
                            fact=fact with{Portal=new(row.Status,fields.Clock,fields.Report,fields.Agreement,stamp)};
                        results.Add(row.Key,fact);
                    }else if(results.TryGetValue(row.Key,out var old)&&(old.Sent.Missing||old.Sent.Source=="Bộ lọc Viettel")){
                        var hit=TaxFacts.Read(0,filter,"Bộ lọc Viettel",stamp);
                        if(old.Sent.Source=="Bộ lọc Viettel"&&old.Sent.Value!=hit.Value)
                            hit=new(Source:"Bộ lọc Viettel",Tried:stamp,Reason:"AMBIGUOUS");
                        results[row.Key]=old with{Sent=hit};
                    }
                }
                if((await Parse(s,ct:ct)).Signature!=last)throw new Stop("Trang hóa đơn vừa thay đổi.");
                if(filter==null)pages++;
                if(raw==total){
                    if(await Has("next"))throw new Stop("Vẫn còn trang sau số dòng Viettel đã báo.");
                    return;
                }
                if(!await Next())throw new Stop("Thiếu trang khi đồng bộ.");
            }
            throw new Stop("Vượt giới hạn trang của một lượt đồng bộ.");
        }
        async Task ChangePeriod(Scope range){
            if(Date((await Filters())["from"])>range.To)await Set("from",Day(range.From));
            await Set("to",Day(range.To));await Set("from",Day(range.From));
        }
        ct.ThrowIfCancellationRequested();collecting=true;
        try{
            await ChangePeriod(s);
            await SearchStatus(s,ct,original.From!=s.From||original.To!=s.To);
            await Walk();
            if(results.Values.Any(r=>r.Sent.Missing)&&f["sentLabel"]=="Tất cả"){
                var labels=await TaxOptions();
                if(labels.Length<=12&&labels.Count(x=>x=="Tất cả")==1){
                    foreach(string option in labels.Where(x=>x!="Tất cả").Distinct()){
                        if(TaxFacts.Read(0,option,"",stamp).Missing||TaxFacts.Read(0,option,"",stamp).Value=="Không áp dụng")continue;
                        ct.ThrowIfCancellationRequested();
                        await Guard(s);
                        await SetTax(option);await SearchStatus(s,ct,true);await Walk(option);
                    }
                }
            }
            ct.ThrowIfCancellationRequested();
            return new(results,pages,found.Except(expected.Keys).Count(),expected.Count-results.Count,stamp);
        }finally{
            try{
                if(blocked==0&&!Page.IsClosed){
                    await Guard(s);
                    if((await Filters()).GetValueOrDefault("sentLabel")!=f["sentLabel"])await SetTax(f["sentLabel"]);
                    activeSent="";
                    await ChangePeriod(original);
                    await SearchStatus(original,CancellationToken.None,false);
                    int previous=0;
                    for(int n=0;n<500;n++){
                        var now=await Parse(original);
                        if(now.Table.start==start.Table.start){
                            if(now.Signature!=start.Signature)throw new Stop("Nội dung trang gốc đã thay đổi. Cần kiểm tra lại.");
                            break;
                        }
                        if(n==499||now.Table.start<=previous||now.Table.start>start.Table.start||!await Next())throw new Stop("Hãy kiểm tra lại trang gốc Viettel.");
                        previous=now.Table.start;await Stable(original,CancellationToken.None);
                    }
                }
            }finally{activeSent="";collecting=false;}
        }
    }
}
