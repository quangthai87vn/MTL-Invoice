using Microsoft.Playwright;
using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace Collector;

public record Sheet(string Source,int Page,int Total,int Limit,List<Row> Rows,int Raw,string Fingerprint){public int Start {get;init;}}
public record Arrival(byte[] Bytes,string[] Failed);
public sealed class Transient : Exception;
public sealed class Misa : IPublisher
{
    public const string Address="https://app3.meinvoice.vn/v3/";
    static readonly string Script=new StreamReader(typeof(Misa).Assembly.GetManifestResourceStream("Surface.js")!).ReadToEnd();
    IPlaywright driver=null!;
    IBrowser browser=null!;
    IBrowserContext context=null!;
    IPage? active;
    IFrame? frame;
    internal IPage Page=>active!;
    readonly bool simulation;
    Misa(bool simulation){this.simulation=simulation;}
    Channel<IDownload>? receiving;
    int inFlight;
    volatile bool restricted;
    public string Company {get;private set;}="";
    public string Provider=>"MISA";
    public static Task<Misa> Open()=>Launch(null);
    public static async Task Smoke(){
        await using var sim=await Launch("<!doctype html><html lang=vi><title>offline</title></html>");
        if(await sim.Page.TitleAsync()!="offline")throw new Stop("Chưa chạy được trình duyệt.");
    }
    internal static async Task<Misa> Launch(string? html)
    {
        var m=new Misa(html!=null);
        try{
            m.driver=await Playwright.CreateAsync();
            var chromium=m.driver.Chromium;
            m.browser=await chromium.LaunchAsync(new(){
                Headless=m.simulation, Channel=File.Exists(chromium.ExecutablePath)?"chromium":"msedge",
                Args=["--disable-save-password-bubble","--disable-sync","--no-first-run"]});
            m.context=await m.browser.NewContextAsync(new(){AcceptDownloads=true,Locale="vi-VN",TimezoneId="Asia/Ho_Chi_Minh",
                ViewportSize=m.simulation?new ViewportSize{Width=1440,Height=950}:ViewportSize.NoViewport});
            m.context.SetDefaultTimeout(6000);
            if(html!=null)await m.context.RouteAsync("**/*",r=>r.Request.Url=="http://127.0.0.1:16293/v3/"?
                r.FulfillAsync(new(){ContentType="text/html; charset=utf-8",Body=html}):r.AbortAsync());
            m.context.Page+=(_,p)=>{
                p.Download+=(_,d)=>{if(m.Allowed(p.Url))Volatile.Read(ref m.receiving)?.Writer.TryWrite(d);};
                p.Response+=(_,resp)=>{if(resp.Status==429 || (resp.Status==403 && resp.Request.IsNavigationRequest && m.Allowed(resp.Url)))m.restricted=true;};
            };
            m.active=await m.context.NewPageAsync();
            await m.active.GotoAsync(m.simulation?"http://127.0.0.1:16293/v3/":Address,new(){WaitUntil=WaitUntilState.DOMContentLoaded,Timeout=45000});
            return m;
        }catch{await m.DisposeAsync();throw;}
    }
    public async ValueTask DisposeAsync()
    {
        try{if(context!=null)await context.CloseAsync();}catch(PlaywrightException){}
        try{if(browser!=null)await browser.CloseAsync();}catch(PlaywrightException){}
        driver?.Dispose();
    }
    bool Allowed(string s)=>Uri.TryCreate(s,UriKind.Absolute,out var u) && (simulation?
        u.GetLeftPart(UriPartial.Authority)=="http://127.0.0.1:16293":
        u.Scheme=="https" && u.IsDefaultPort && u.Host=="app3.meinvoice.vn" &&
        (u.AbsolutePath=="/v3"||u.AbsolutePath.StartsWith("/v3/")) && !u.Fragment.Contains("inbot",StringComparison.OrdinalIgnoreCase));
    static Task<T> Read<T>(IFrame f,string op,string value="")=>f.EvaluateAsync<T>(Script,new{op,value});
    public async Task Guard(Scope s,bool choose=false)
    {
        s.Validate();
        if(restricted)throw new Stop("MISA giới hạn truy cập. Dừng và chờ trước khi mở phiên mới.");
        var pages=context.Pages.Where(p=>!p.IsClosed && Allowed(p.Url)).ToList();
        if(pages.Count==0)throw new Stop("Mở lại phân hệ Phát hành, tự đăng nhập và chọn doanh nghiệp.");
        var visible=new List<IPage>();
        foreach(var p in pages)if(await p.EvaluateAsync<bool>("()=>!document.hidden"))visible.Add(p);
        var current=visible.Count==1?visible[0]:pages.Count==1?pages[0]:null;
        if(current==null || (visible.Count==0 && context.Pages.Count(p=>!p.IsClosed)>1) || (!choose && active!=current))throw new Stop("Tab đã đổi. Giữ một tab Phát hành và xác minh lại.");
        var names=new List<string>();var grids=new List<IFrame>();
        foreach(var f in current.Frames.Where(f=>Allowed(f.Url)))
        {
            var ident=await Read<string>(f,"guard");
            if(ident=="stop")throw new Stop("Phiên hết hạn, cần xác thực hoặc quyền bị giới hạn. Tự đăng nhập lại trước khi tiếp tục.");
            if(ident=="ambiguous")throw new Stop("Nhiều MST đang hiển thị. Chọn đúng doanh nghiệp.");
            if(ident!=""){
                if(!ident.StartsWith(s.Tax+"|",StringComparison.Ordinal))throw new Stop("MST đang hoạt động khác hồ sơ. Đã dừng.");
                names.Add(ident[(ident.IndexOf('|')+1)..]);
            }
            if(await Read<bool>(f,"table"))grids.Add(f);
        }
        if(names.Count==0)throw new Stop("Chưa đọc được tên và MST. Hiển thị thông tin doanh nghiệp cạnh danh sách Hóa đơn rồi kiểm tra lại.");
        if(grids.Count>1)throw new Stop("Nhiều danh sách đang mở. Giữ một danh sách phát hành.");
        active=current; Company=names[0];frame=grids.SingleOrDefault()??current.MainFrame;
    }
    IFrame F=>frame??throw new Stop("Cần xác minh công ty.");
    async Task<IElementHandle?> Find(string op,string value="",IFrame? target=null)
    {
        var f=target??F;
        if(!Allowed(f.Url))throw new Stop("Ngoài phân hệ phát hành.");
        var h=await f.EvaluateHandleAsync(Script,new{op,value});
        if(h is IElementHandle el)return el;
        await h.DisposeAsync();return null;
    }
    async Task<bool> Click(string op,bool required=true,string value="",IFrame? target=null)
    {
        var f=target??F;
        await using var el=await Find(op,value,f);
        if(el==null){
            if(!required)return false;
            throw new Stop("Không xác định duy nhất thao tác "+op+". Kiểm tra bộ lọc, phân trang hoặc tải tệp thủ công.");
        }
        if(!Allowed(f.Url))throw new Stop("Tab đã chuyển khỏi MISA.");
        await el.ClickAsync();return true;
    }
    public async Task<List<string>> Sections(Scope s)
    {
        await Guard(s,true);
        if(!await Read<bool>(F,"table")){
            await Click("menu",false,target:active!.MainFrame);await Task.Delay(350);
            if(!await Read<bool>(F,"table"))await Click("normal",target:active.MainFrame);
            await WaitGrid(s);
        }
        var list=new List<string>{"normal"};
        await using var cash=await Find("cash",target:active!.MainFrame);
        if(cash!=null)list.Add("cash");
        return list;
    }
    async Task WaitGrid(Scope s)
    {
        for(int n=0;n<30;n++){
            await Task.Delay(300);
            await Guard(s);
            if(await Read<bool>(F,"table") && !await Read<bool>(F,"busy"))return;
        }
        throw new Stop("Danh sách hóa đơn chưa hiển thị đủ cột.");
    }
    async Task SetDate(string op,DateOnly date)
    {
        await using var input=await Find(op)??throw new Stop("Không nhận diện ô ngày lập.");
        bool iso=await input.GetAttributeAsync("type")=="date";
        var target=date.ToString(iso?"yyyy-MM-dd":"dd/MM/yyyy",CultureInfo.InvariantCulture);
        await input.FillAsync(target);
        await input.PressAsync("Tab");
        if(await input.InputValueAsync()!=target)throw new Stop("MISA không giữ ngày đã nhập.");
    }
    async Task Range(Scope s)
    {
        var a=await Read<string[]>(F,"range");
        if(a.Length!=2 || Date(a[0])!=s.From || Date(a[1])!=s.To)throw new Stop("Khoảng Ngày HĐ hiển thị không khớp. Đã dừng.");
    }
    static DateOnly Date(string v)=>DateOnly.TryParseExact(v,["dd/MM/yyyy","yyyy-MM-dd"],CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var d)?d:throw new Stop("Ngày lập trên danh sách không rõ.");
    public async Task Filter(Scope s,string section,bool switchSection,CancellationToken ct)
    {
        await Guard(s);
        if(switchSection){
            await Click(section,target:active!.MainFrame);await WaitGrid(s);
        }
        await using var field=await Find("from");
        if(field==null){await Click("filter");await Task.Delay(400,ct);}
        await SetDate("from",s.From);await SetDate("to",s.To);
        var unit=await Read<string>(F,"unitText");
        if(unit!="" && !Regex.IsMatch(unit,@"^Tất cả(?:\s*[×x])?$",RegexOptions.IgnoreCase))
            throw new Stop("Đơn vị lập hóa đơn đang bị lọc. Kiểm tra phạm vi rồi chọn Tất cả đơn vị được phép.");
        if(await Read<bool>(F,"narrow"))throw new Stop("Đang giới hạn theo số hóa đơn. Xóa điều kiện cũ rồi tiếp tục.");
        var series=await Read<string>(F,"seriesText");
        if(!Regex.IsMatch(series,@"^Tất cả(?:\s*[×x])?$",RegexOptions.IgnoreCase))
        {
            await using var input=await Find("series")??throw new Stop("Không đọc được bộ lọc Ký hiệu. Chọn Tất cả rồi tiếp tục.");
            if(await input.EvaluateAsync<bool>("e=>e.tagName==='SELECT'"))await input.SelectOptionAsync(new SelectOptionValue{Label="Tất cả"});
            else {await input.ClickAsync();await Click("any");}
            if(!Regex.IsMatch(await Read<string>(F,"seriesText"),@"^Tất cả(?:\s*[×x])?$",RegexOptions.IgnoreCase))
                throw new Stop("Không xác minh được bộ lọc Tất cả ký hiệu.");
        }
        await Range(s);
        await Click("apply");await WaitGrid(s);
        if(await Click("first",false))await WaitGrid(s);
        await Range(s);
    }
    sealed record Grid(Item[] rows,int total,int limit);
    sealed record Item(string[] vals,bool @checked,string token);
    sealed record Parsed(Grid Grid,Dictionary<string,(Row row,Item item)> Items,string Signature);
    async Task<Parsed> Parse(Scope s,string source)
    {
        await Guard(s);await Range(s);
        if(await Read<bool>(F,"busy"))throw new Stop("Danh sách đang tải.");
        var grid=(await Read<JsonElement>(F,"grid")).Deserialize<Grid>();
        if(grid==null||grid.total<0||grid.limit<1||grid.rows.Length>10000)throw new Stop("Chưa xác minh được cột, giới hạn hoặc tổng số dòng trên MISA.");
        var dict=new Dictionary<string,(Row,Item)>();
        foreach(var item in grid.rows)
        {
            var v=item.vals; var status=v[4];
            if(Regex.IsMatch(status+" "+v[7],"nháp|chưa phát hành|phiếu xuất kho|chờ phát hành|chờ ký",RegexOptions.IgnoreCase))continue;
            if(string.IsNullOrEmpty(v[5]) && !Regex.IsMatch(status,"đã phát hành|đã cấp mã|đã gửi|đã ký|điều chỉnh|thay thế|đã hủy|đã huỷ|đã lập|đã thanh toán|không gửi email|hợp lệ",RegexOptions.IgnoreCase))
                throw new Stop("Không xác định được trạng thái phát hành của dòng.");
            string series=v[1].ToUpperInvariant(),form=v[3];
            if(form=="" && Regex.IsMatch(series,@"^[0-9][CK][0-9]{2}[A-Z0-9]{3}$")){form=series[..1];series=series[1..];}
            else if(form!="" && series.StartsWith(form) && series.Length==7) series=series[form.Length..];
            if(status.Length>100 || status.Contains("://") || status.Contains('@') || !Regex.IsMatch(v[6],@"^[A-Za-z0-9_. /-]{0,100}$"))throw new Stop("Trường trạng thái hoặc mã tham chiếu bất thường.");
            var row=new Row(s.Tax,form,series,v[0],Date(v[2]),status==""?"Đã phát hành":status,v[6],source);
            if(!row.Valid || row.Date<s.From || row.Date>s.To || !dict.TryAdd(row.Key,(row,item)))throw new Stop("Dòng sai kỳ, trùng khóa hoặc thiếu định danh.");
        }
        var sign=Files.Sha(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",grid.rows.Select(x=>x.token))));
        return new(grid,dict,sign);
    }
    public async Task<Sheet> ReadPage(Scope s,string source,int page,string last,CancellationToken ct)
    {
        for(int i=0;i<26;i++){
            ct.ThrowIfCancellationRequested();
            if(await Read<bool>(F,"busy")){await Task.Delay(300,ct);continue;}
            var a=await Parse(s,source);
            if(a.Signature==last){await Task.Delay(300,ct);continue;}
            await Task.Delay(simulation?30:350,ct);var b=await Parse(s,source);
            if(a.Signature!=b.Signature||a.Grid.total!=b.Grid.total)continue;
            return new(source,page,a.Grid.total,Math.Min(a.Grid.limit,100),
                a.Items.Values.Select(x=>x.row).Where(s.Includes).ToList(),a.Grid.rows.Length,a.Signature);
        }
        throw new Stop("Trang lặp hoặc danh sách chưa ổn định.");
    }
    public Task<bool> Next()=>Click("next",false);
    public async Task<Arrival> Download(Scope s,Sheet page,Row[] selection,CancellationToken ct)
    {
        if(Interlocked.Exchange(ref inFlight,1)!=0)throw new Stop("Đã có lô đang tải.");
        try{
            if(selection.Length==0||selection.Length>page.Limit||selection.Select(r=>r.Symbol).Distinct().Count()!=1)
                throw new Stop("Lô vượt phạm vi.");
            var p=await Parse(s,page.Source);
            if(p.Signature!=page.Fingerprint || p.Grid.total!=page.Total || selection.Any(r=>!p.Items.TryGetValue(r.Key,out var match)||match.row!=r))
                throw new Stop("Danh sách đã đổi trước khi chọn.");
            var keys=selection.Select(r=>r.Key).ToHashSet();
            if(p.Grid.rows.Count(x=>x.@checked)!=p.Items.Values.Count(x=>x.item.@checked))throw new Stop("Có dòng ngoài danh sách đang chọn.");
            foreach(var it in p.Items.Values.Where(x=>x.item.@checked))await Click("box",value:it.item.token);
            if(await Read<int>(F,"selection")>0)throw new Stop("Còn đánh dấu ở trang khác. Bỏ chọn rồi tiếp tục.");
            foreach(var r in selection)
            {
                ct.ThrowIfCancellationRequested();
                await Click("box",value:p.Items[r.Key].item.token);
            }
            var final=await Parse(s,page.Source);
            if(final.Signature!=p.Signature||!keys.SetEquals(final.Items.Values.Where(x=>x.item.@checked).Select(x=>x.row.Key))||
                final.Grid.rows.Count(x=>x.@checked)!=keys.Count||await Read<int>(F,"selection")!=keys.Count)
                throw new Stop("Số lượng hoặc khóa được đánh dấu không khớp lô.");
            var channel=Channel.CreateBounded<IDownload>(12);
            var old=await Read<string>(F,"job");
            if(!await Has("download")){await Click("more");await Task.Delay(200,ct);}
            await Guard(s);
            Volatile.Write(ref receiving,channel);
            await Click("download");
            var result=await WaitDownload(s,channel,old,ct);
            await Guard(s);
            var after=await Parse(s,page.Source);
            if(after.Signature!=p.Signature)throw new Stop("Danh sách đổi sau khi tải.");
            foreach(var it in after.Items.Values.Where(x=>x.item.@checked && keys.Contains(x.row.Key)))await Click("box",value:it.item.token);
            return result;
        }finally{Volatile.Write(ref receiving,null);Volatile.Write(ref inFlight,0);}
    }
    async Task<bool> Has(string op){await using var e=await Find(op);return e!=null;}
    async Task<Arrival> WaitDownload(Scope scope,Channel<IDownload> channel,string old,CancellationToken ct)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(simulation?5:100));
        bool bell=false,clicked=false;string job="";string[] errors=[];
        try{
            while(true)
            {
                var token=timeout.Token;
                token.ThrowIfCancellationRequested();
                if(channel.Reader.TryRead(out var dl)){
                    string? path;
                    try{path=await dl.PathAsync().WaitAsync(token);}
                    catch(PlaywrightException){await Guard(scope);throw new Transient();}
                    if(path==null)throw new Transient();
                    var bytes=Files.Read(path);
                    if(Files.Pdf(bytes))continue;
                    return new(bytes,errors);
                }
                await Task.Delay(simulation?30:500,token);
                await Guard(scope);
                if(job=="")job=await Read<string>(F,"job");
                if(job!=""&&job!="?"&&job!=old&&!clicked){
                    if(errors.Length==0 && await Click("failed",false,job))errors=await Read<string[]>(F,"errors");
                    clicked=await Click("notice",false,job);
                    if(!clicked&&!bell)bell=await Click("bell",false);
                }
                if(job=="?" || job!=""&&job==old)throw new Stop("Không nhận diện được mã lô. Chọn đúng thông báo, tải thủ công và nhập tệp để đối chiếu.");
            }
        }catch(OperationCanceledException) when(!ct.IsCancellationRequested){
            if(job!="")throw new Stop("Lô nền chưa xác nhận. Kiểm tra đúng mã tại chuông và nhập tệp thủ công.");
            throw new Transient();
        }
    }
}
