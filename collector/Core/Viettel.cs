using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.Playwright;

namespace Collector;

internal record Pending(string Ticket,string Tax,string Origin,DateOnly From,DateOnly To,string Form,string Series,
    string[] Keys,long Started,string Request);
public sealed partial class Store
{
    // Existing C4 batches table supports an opaque selection. Only identifiers and scope are persisted.
    internal void Track(string run,Pending p)=>Exec("""
        INSERT INTO batches VALUES($0,$1,$2,0,'VT_WAIT')
        ON CONFLICT(ticket) DO UPDATE SET selection=excluded.selection WHERE state='VT_WAIT'
        """,run,p.Ticket,Json(p));
    internal Pending[] Waiting(string tax)=>Query("SELECT selection FROM batches WHERE state='VT_WAIT'",
        r=>JsonSerializer.Deserialize<Pending>(r.GetString(0))!).Where(p=>p.Tax==tax).ToArray();
}

public sealed partial class Viettel : IPublisher
{
    const string Mock="http://127.0.0.1:16294/";
    static readonly string Script=new StreamReader(typeof(Viettel).Assembly.GetManifestResourceStream("Viettel.js")!).ReadToEnd();
    readonly bool testing;
    readonly Uri domain;
    IPlaywright pw=null!;
    IBrowser browser=null!;
    IBrowserContext context=null!;
    internal IPage Page {get;private set;}=null!;
    Store db=null!;
    Run run=null!;
    volatile int blocked;
    volatile bool collecting;
    public bool ByPublication {get;private set;}
    volatile Channel<IDownload>? downloads;
    Pending? fulfilled;
    int loading;
    public string Provider=>"VIETTEL";
    public string Company{get;private set;}="";
    public void Bind(Store store,Run job){db=store;run=job;fulfilled=null;collecting=true;}
    public void Finish()=>collecting=false;
    public void Committed(){if(fulfilled!=null)db.EndBatch(fulfilled.Ticket,"VT_RECEIVED");fulfilled=null;}
    Viettel(Uri uri,bool test){domain=uri;testing=test;}
    public static Task<Viettel> Open(string url)=>Launch(Publisher.Validate(url),null);
    internal static Task<Viettel> Simulate(string html)=>Launch(new Uri(Mock),html);
    bool Allowed(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)&&
        u.GetLeftPart(UriPartial.Authority)==domain.GetLeftPart(UriPartial.Authority) &&
        !Regex.IsMatch(u.AbsolutePath+u.Fragment,"tra-?cuu|lookup|nguoimua|buyer-search",RegexOptions.IgnoreCase);
    static async Task<Viettel> Launch(Uri origin,string? html)
    {
        var v=new Viettel(origin,html!=null);
        try{
            v.pw=await Playwright.CreateAsync();
            var chrome=v.pw.Chromium;
            v.browser=await chrome.LaunchAsync(new(){Headless=v.testing,Channel=File.Exists(chrome.ExecutablePath)?"chromium":"msedge",
                Args=["--disable-sync","--no-first-run","--disable-save-password-bubble"]});
            v.context=await v.browser.NewContextAsync(new(){Locale="vi-VN",TimezoneId="Asia/Ho_Chi_Minh",AcceptDownloads=true,
                ViewportSize=v.testing?new ViewportSize{Width=1450,Height=960}:ViewportSize.NoViewport});
            v.context.SetDefaultTimeout(6500);
            if(html!=null)await v.context.RouteAsync("**/*",r=>r.Request.Url==Mock?
                r.FulfillAsync(new(){Body=html,ContentType="text/html; charset=utf-8"}):r.AbortAsync());
            v.context.Page+=(_,tab)=>{
                tab.Download+=(_,d)=>{if(v.Page==tab&&v.Allowed(tab.Url))v.downloads?.Writer.TryWrite(d);};
                tab.Response+=(_,r)=>{
                    if(tab!=v.Page||r.Status is not (403 or 429)||!v.Allowed(r.Url))return;
                    // A denied asset during interactive login does not establish denial of an invoice request.
                    if(r.Status==429||r.Request.ResourceType=="document"||
                        v.collecting&&r.Request.ResourceType is ("xhr" or "fetch"))v.blocked=r.Status;
                };
            };
            v.Page=await v.context.NewPageAsync();
            await v.Page.GotoAsync(origin.AbsoluteUri,new(){Timeout=45000,WaitUntil=WaitUntilState.DOMContentLoaded});
            return v;
        }catch{await v.DisposeAsync();throw;}
    }
    public async ValueTask DisposeAsync()
    {
        try{if(context!=null)await context.CloseAsync();}catch(PlaywrightException){}
        try{if(browser!=null)await browser.CloseAsync();}catch(PlaywrightException){}
        pw?.Dispose();
    }
    void VerifyTab()
    {
        if(blocked==429)throw new Stop("Viettel trả HTTP 429. Dừng thu thập, chờ hoặc liên hệ quản trị viên.");
        if(blocked==403)throw new Stop("Viettel trả HTTP 403. Dừng thu thập và kiểm tra quyền truy cập.");
        if(Page.IsClosed||!Allowed(Page.Url)||context.Pages.Any(p=>p!=Page&&!p.IsClosed&&p.Url.Length!=0&&p.Url!="edge://downloads-hub/"))
            throw new Stop("Giữ một tab tại cổng phát hành S-Invoice đã chọn và đăng nhập lại.");
    }
    Task<T> Read<T>(string op,bool panel=false,object? arg=null){
        VerifyTab();return Page.EvaluateAsync<T>(Script,new{op,arg,panel});
    }
    async Task<IElementHandle?> Find(string op,bool panel=false,object? arg=null){
        VerifyTab();
        var h=await Page.EvaluateHandleAsync(Script,new{op,arg,panel});
        if(h is IElementHandle e)return e;
        await h.DisposeAsync();return null;
    }
    async Task<bool> Has(string op,bool panel=false,object? arg=null){await using var e=await Find(op,panel,arg);return e!=null;}
    async Task<bool> Click(string op,bool panel=false,object? arg=null,bool optional=false){
        await using var el=await Find(op,panel,arg);
        if(el==null){
            if(optional)return false;
            throw new Stop("Không xác định được nút hoặc dòng duy nhất trên S-Invoice ("+op+"). Có thể bổ sung XML từ máy.");
        }
        VerifyTab();await el.ClickAsync();return true;
    }
    public Task Guard(Scope s,bool choose=false)=>WaitForSeller(s,choose,default);
    public async Task WaitForSeller(Scope s,bool initial,CancellationToken ct)
    {
        Company="";
        s.Validate();
        if(s.Provider!=Provider || (!testing && Publisher.Validate(s.Portal)!=domain))throw new Stop("Chọn đúng cổng và mở lại phiên Viettel.");
        static string Name(string value)=>Regex.Replace(value.Normalize().ToUpperInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
        var timer=System.Diagnostics.Stopwatch.StartNew();
        int timeout=testing?(initial?1800:450):(initial?20000:5000);
        string last="",state="";
        bool resized=false;
        while(true){
            ct.ThrowIfCancellationRequested();
            try{state=await Read<string>("guard");}
            catch(PlaywrightException e) when(e.Message.Contains("Execution context was destroyed",StringComparison.OrdinalIgnoreCase)){
                state="pending";
            }
            VerifyTab();
            ct.ThrowIfCancellationRequested();
            if(state.Contains('|')){
                if(!state.StartsWith(s.Tax+"|",StringComparison.Ordinal))throw new Stop("MST Viettel khác hồ sơ. Không tiếp tục tải.");
                var company=state[(s.Tax.Length+1)..];
                if(Name(s.Company)!=Name(company))throw new Stop("Tên đơn vị khác hồ sơ. Nhập tên đầy đủ như trên Viettel và kiểm tra lại MST.");
                // Two consecutive samples when entering a new operation. A busy
                // overlay or navigation invalidates an earlier observation.
                if(!initial||last==state){Company=company;return;}
            }else if(state is "stop" or "openDetail" or "conflict" or "ambiguousGrid")break;
            if(timer.ElapsedMilliseconds>=timeout)break;
            last=state;
            // Small laptop screens can hide the account block or columns.
            // Reflow once, before a job, never during a download or a dialog.
            if(initial&&!resized&&timer.ElapsedMilliseconds>=(testing?180:1800)&&
                state is ("header" or "supplier" or "supplierTax" or "pendingGrid" or "issuedHeading" or "")){
                resized=true;
                if(await Read<bool>("narrow"))await Page.SetViewportSizeAsync(1440,960);
            }
            await Task.Delay(testing?35:300,ct);
        }
        throw new Stop(state switch{
            "stop"=>"Xác thực, quyền hoặc hạn mức chưa rõ. Kiểm tra đăng nhập trong cửa sổ Viettel.",
            "openDetail"=>"Đóng cửa sổ chi tiết đang mở trên Viettel, về Hóa đơn đã phát hành rồi nhấn Tiếp tục.",
            "conflict"=>"Có các MST hoặc tên nhà cung cấp mâu thuẫn trên Viettel. Dừng để kiểm tra đơn vị.",
            "ambiguousGrid"=>"Có nhiều bảng hóa đơn trên Viettel. Chỉ mở một danh sách Hóa đơn đã phát hành.",
            "supplier"=>"Chưa nhận diện được ô Nhà cung cấp. Chọn đúng một đơn vị, đóng danh sách chọn và thử lại.",
            "supplierTax"=>"Không đọc được đủ tên và MST trong giá trị Nhà cung cấp đã chọn. Mở bộ lọc để kiểm tra.",
            "header"=>"Chưa xác nhận được tên ở đầu trang. Kiểm tra đơn vị đăng nhập và Nhà cung cấp đang chọn.",
            "issuedHeading"=>"Chưa nhận diện được tiêu đề Hóa đơn đã phát hành.",
            "pendingGrid"=>"Chưa thấy bảng Hóa đơn đã phát hành đủ cột mẫu, số và trạng thái. Mở danh sách có dữ liệu rồi thử lại.",
            "pending"=>"Trang Viettel vẫn đang tải. Chờ trang ổn định rồi thử lại.",
            _=>"Mở Hóa đơn đã phát hành trong cửa sổ Viettel của Collector, hiện bộ lọc Nhà cung cấp rồi kiểm tra lại MST."
        });
    }
    async Task Stable(Scope s,CancellationToken ct){
        for(int i=0;i<36;i++){
            await Task.Delay(testing?20:350,ct);
            if(!await Read<bool>("busy")){await WaitForSeller(s,false,ct);return;}
        }
        throw new Stop("S-Invoice còn xử lý. Chờ ổn định rồi tiếp tục.");
    }
    public Task<List<string>> Sections(Scope s)=>Sections(s,default);
    public async Task<List<string>> Sections(Scope s,CancellationToken ct)
    {
        await WaitForSeller(s,true,ct);
        if(!await Read<bool>("issued")){
            if(!await Has("issuedLink")){await Click("manage");await Stable(s,ct);}
            await Click("issuedLink");await Stable(s,ct);
        }
        if(!await Read<bool>("issued"))throw new Stop("Mở màn hình Hóa đơn đã phát hành của đơn vị.");
        ByPublication=await Read<bool>("compact");
        return ["viettel"];
    }
    static string Day(DateOnly d)=>d.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture);
    static DateOnly Date(string text)
    {
        if(DateOnly.TryParseExact(text.Split(' ')[0],["d/M/yyyy","dd/MM/yyyy","yyyy-MM-dd"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var d))return d;
        throw new Stop("Ngày lập không rõ trên Viettel.");
    }
    async Task Set(string field,string value,bool modal=false,bool required=true)
    {
        await using var elem=await Find("field",modal,field);
        if(elem==null){
            if(!required)return;
            throw new Stop("Thiếu ô lọc "+field+" trên S-Invoice.");
        }
        if(await elem.EvaluateAsync<bool>("e=>e.tagName==='SELECT'")){
            var matches=await elem.EvaluateAsync<string[]>("(e,v)=>Array.from(e.options).filter(a=>a.text.trim().toLowerCase()===v.toLowerCase()||a.value===v).map(a=>a.value)",value);
            if(matches.Length!=1)throw new Stop("Không xác định đúng lựa chọn "+field+" trên Viettel.");
            await elem.SelectOptionAsync(matches[0]);
        }else{
            string val=await elem.GetAttributeAsync("type")=="date"?Date(value).ToString("yyyy-MM-dd"):value;
            if(await elem.InputValueAsync()==val)return;
            await elem.FillAsync(val);await elem.PressAsync("Tab");
            if(await elem.InputValueAsync()!=val)throw new Stop("Bộ lọc không giữ giá trị đã chọn.");
        }
    }
    async Task<Dictionary<string,string>> Filters(bool panel=false)=>
        (await Read<JsonElement>("criteria",panel)).Deserialize<Dictionary<string,string>>()!;
    async Task VerifyRange(Scope s)
    {
        await Guard(s);
        var f=await Filters();
        if(ByPublication!=f.ContainsKey("basis")||ByPublication&&f["basis"]!="Ngày phát hành")
            throw new Stop("Kiểm tra các bộ lọc Viettel và chọn Ngày phát hành. Không thể xác nhận phạm vi.");
        if(!await Read<bool>("issued")||Date(f["from"])!=s.From||Date(f["to"])!=s.To||
            f["tax"]!=""&&f["tax"]!=s.Tax||f["number"]!=""||f["low"]!=""||f["high"]!=""||
            (activeSent==""?new[]{"form","series","kind"}.Any(k=>f[k]!=""&&f[k]!="Tất cả"):
              f["form"]!=""||f["series"]!=""||f.GetValueOrDefault("report")!=""||f.GetValueOrDefault("sentLabel")!=activeSent))
            throw new Stop("Đơn vị, kỳ hoặc bộ lọc đã thay đổi. Xóa giới hạn số, mẫu, ký hiệu và loại trên danh sách phát hành.");
    }
    public async Task Filter(Scope s,string section,bool switchSection,CancellationToken ct)
    {
        await Guard(s);
        if(await Read<bool>("compact")){
            var f=await Filters();
            if(f["basis"]=="?")throw new Stop("Chưa đọc được bộ lọc Viettel gồm "+f["missing"]+".");
            if(f["basis"]!="Ngày phát hành")await Set("basis","Ngày phát hành");
        }
        await Set("from",Day(s.From));await Set("to",Day(s.To));
        var criteria=await Filters();
        if(criteria.ContainsKey("basis"))await VerifyRange(s);
        foreach(string f in new[]{"form","series","kind"})if(criteria[f]!="" && criteria[f]!="Tất cả")
            await Set(f,"Tất cả");
        await VerifyRange(s);
        await Click("search");await Stable(s,ct);
        if(await Click("first",optional:true))await Stable(s,ct);
        await VerifyRange(s);
    }
    public Task<bool> Next()=>Click("next",optional:true);
    sealed record Item(string[] vals,bool box,bool @checked,string key,string[] evidence);
    static Row Evidence(Row r, string[] a,bool publication,int? index)
    {
        if(a.Length!=17 || a.Any(t=>t.Length>320||t.Contains("://")||t.Contains('@')))
            throw new Stop("Bảng nguồn có dữ liệu không xác định.");
        if(a[0]!="" && (!int.TryParse(a[0],out int stt)||stt<1||index!=null&&index!=stt))
            throw new Stop("STT không khớp vị trí trên trang.");
        string warning="";
        decimal? Amount(string text){
            if(text is "" or "—" or "-")return null;
            if(Regex.IsMatch(text,@"^[+-]?(?:[0-9]+|[0-9]{1,3}(?:\.[0-9]{3})+)(?:,[0-9]+)?$") &&
                text.Count(char.IsDigit)<=28&&decimal.TryParse(text,NumberStyles.Number,CultureInfo.GetCultureInfo("vi-VN"),out var value))return value;
            warning="Số tiền Viettel không rõ định dạng.";return null;
        }
        var amount=new Money(a[13].ToUpperInvariant(),Amount(a[14]),Amount(a[15]),Amount(a[16]),-1);
        if(a.Skip(14).Any(s=>s!="")&&(amount.Net==null||amount.Vat==null||amount.Paid==null))warning="Thiếu giá trị tiền trên Viettel.";
        if(a[13].Length>0&&!Regex.IsMatch(amount.Currency,"^[A-Z]{3}$"))warning="Chưa nhận diện được loại tiền nguồn.";
        var web=new WebFields(publication,0,index??(int.TryParse(a[0],out int n)?n:null),a[1],a[2],a[3],a[4],a[5],
            a[6],a[7],a[8],a[9],a[10],a[11],a[12],warning);
        return r with {Web=web,Listed=a.Skip(13).Any(s=>s!="")?amount:null};
    }
    sealed record Table(Item[] list,int total,int limit,int start=0,bool loading=false,int unknown=0);
    sealed record Parsed(Table Table,Dictionary<string,(Row row,Item item)> Map,string Signature);
    async Task<Parsed> Parse(Scope s,bool modal=false,CancellationToken ct=default)
    {
        if(!modal)await VerifyRange(s);else await Guard(s);
        var t=(await Read<JsonElement>("grid",modal)).Deserialize<Table>();
        for(int i=0;t?.loading==true&&i<12;i++){
            await Stable(s,ct);
            if(!modal)await VerifyRange(s);
            t=(await Read<JsonElement>("grid",modal)).Deserialize<Table>();
        }
        if(t==null||t.loading||t.total<0||t.limit<1||t.list.Length>10000)throw new Stop("Không đọc được tiêu đề cột hoặc tổng số hóa đơn Viettel.");
        if(t.unknown>0)throw new UnknownRows(t.unknown,t.total);
        var rows=new Dictionary<string,(Row,Item)>();
        int offset=0;
        foreach(var item in t.list)
        {
            int? index=t.start>0?t.start+offset:null;offset++;
            var v=item.vals;var status=v[4];
            if(Regex.IsMatch(status+" "+v[6],"nháp|chưa phát hành|chờ phát hành|phiếu xuất kho|biên lai",RegexOptions.IgnoreCase))continue;
            if(v[7]!=""&&v[7]!=s.Tax)throw new Stop("Có MST người bán khác trong bảng.");
            var form=v[0];var symbol=v[1].ToUpperInvariant();
            if(Regex.IsMatch(symbol,@"^\d[CK]\d{2}[A-Z0-9]{3}$")&&(form==""||symbol.StartsWith(form))){form=symbol[..1];symbol=symbol[1..];}
            if(v.Any(x=>x.Length>96||x.Contains("://")||x.Contains('@')))throw new Stop("Cột nhận diện không đúng định dạng.");
            var r=new Row(s.Tax,form,symbol,v[2],Date(v[3]),status,"","viettel",v[5],v[6]);
            r=Evidence(r,item.evidence,!modal&&ByPublication,index);
            if(!r.Valid||r.Date<s.From||r.Date>s.To||!rows.TryAdd(r.Key,(r,item)))throw new Stop("Khóa hoặc kỳ không nhất quán trên S-Invoice.");
        }
        return new(t,rows,Files.Sha(JsonSerializer.SerializeToUtf8Bytes(t.list.Select(i=>i.key))));
    }
    public async Task<Sheet> ReadPage(Scope s,string source,int page,string last,CancellationToken ct)
    {
        for(int i=0;i<24;i++){
            await Stable(s,ct);
            var a=await Parse(s,ct:ct);
            if(a.Signature==last || ByPublication&&page==1&&a.Table.start>1)continue;
            await Task.Delay(testing?20:300,ct);
            var b=await Parse(s,ct:ct);if(b.Signature!=a.Signature||a.Table.total!=b.Table.total||b.Table.start!=a.Table.start)continue;
            int limit=Math.Min(Math.Max(1,b.Table.list.Length),b.Table.limit);
            if(!await Read<bool>("selectionAction")||b.Map.Values.Any(x=>!x.item.box))limit=1;
            return new(source,page,b.Table.total,limit,b.Map.Values.Select(x=>x.row with {Web=x.row.Web! with {Page=page}}).Where(s.Includes).ToList(),b.Table.list.Length,b.Signature){Start=b.Table.start};
        }
        throw new Stop("Viettel lặp trang hoặc đang thay đổi danh sách.");
    }
}
