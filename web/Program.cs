using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using MTLInvoice;
using MTLInvoice.Web;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
const string scheme=CookieAuthenticationDefaults.AuthenticationScheme;
if(args.Contains("--check-browser"))
{
    await using var check = new PortalBrowser();
    await check.CheckEdgeAsync(default);
    return;
}
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
var passwordFile = Environment.GetEnvironmentVariable("MTL_PASSWORD_FILE") ?? ".local/web_password";
var password = File.ReadAllText(passwordFile).Trim();
if(password.Length < 16) throw new InvalidOperationException("Mật khẩu quản trị phải có ít nhất 16 ký tự.");
var digest = SHA256.HashData(Encoding.UTF8.GetBytes(password));
var stamp = Convert.ToHexString(digest);
var keys = new DirectoryInfo(Environment.GetEnvironmentVariable("MTL_KEYS") ?? "/keys");
builder.Services.AddDataProtection().PersistKeysToFileSystem(keys).SetApplicationName("MTLInvoice.Web");
builder.Services.AddAuthentication(scheme).AddCookie(o=>{
    o.Cookie.Name="mtl.session";
    o.Cookie.HttpOnly=true;
    o.Cookie.SameSite=SameSiteMode.Strict;
    o.Cookie.SecurePolicy=Environment.GetEnvironmentVariable("MTL_SECURE_COOKIE")=="true" ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan=TimeSpan.FromHours(8);
    o.SlidingExpiration=false;
    o.Events.OnValidatePrincipal = context => {
        if(context.Principal?.FindFirst("stamp")?.Value!=stamp) context.RejectPrincipal();
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToLogin = c => {c.Response.StatusCode=401;return Task.CompletedTask;};
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o=>{
    o.RejectionStatusCode=429;
    o.AddFixedWindowLimiter("signin",l=>{l.PermitLimit=10;l.Window=TimeSpan.FromMinutes(1);l.QueueLimit=0;});
});
builder.WebHost.ConfigureKestrel(o=>o.Limits.MaxRequestBodySize=32768);
builder.Services.AddSingleton<Vault>();
builder.Services.AddSingleton<InvoiceWorker>();
builder.Services.AddHostedService(s=>s.GetRequiredService<InvoiceWorker>());
var app = builder.Build();
app.Use(async (ctx,next)=>{
    var h=ctx.Response.Headers;
    h.CacheControl="no-store";
    h["X-Content-Type-Options"]="nosniff";
    h["Content-Security-Policy"]="default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'";
    h["Referrer-Policy"]="no-referrer";
    if(ctx.Request.Method=="POST" && (ctx.Request.Headers["X-MTL"]!="1" || !ctx.Request.HasJsonContentType()))
    {ctx.Response.StatusCode=403;return;}
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/healthz",()=>Results.Ok("ok"));
app.MapPost("/api/login",async (HttpContext c, Login login)=>{
    if(!CryptographicOperations.FixedTimeEquals(digest,SHA256.HashData(Encoding.UTF8.GetBytes(login.Password??""))))
        return Results.Unauthorized();
    await c.SignInAsync(scheme,new ClaimsPrincipal(new ClaimsIdentity([new Claim("stamp",stamp)],scheme)));
    return Results.Ok();
}).RequireRateLimiting("signin");
var api=app.MapGroup("/api").RequireAuthorization();
api.MapPost("/logout",async (HttpContext c)=>{await c.SignOutAsync();return Results.Ok();});
api.MapGet("/state",(InvoiceWorker w)=>w.Status());
api.MapPost("/scan",(InvoiceWorker w)=> w.RunNow()? Results.Accepted():Results.Conflict("Chưa có hộp thư đang bật hoặc đang đồng bộ."));
static IResult Changed(string? why) => why==null ? Results.Ok() : Results.BadRequest(why);
api.MapPost("/schedule",(InvoiceWorker w,RunOptions o)=>Changed(w.Update(p=>InvoiceWorker.SetSchedule(p,o))));
api.MapPost("/accounts",(InvoiceWorker w,Account a)=>Changed(w.Update(p=>InvoiceWorker.SetAccount(p,a))));
api.MapPost("/switch",(InvoiceWorker w,SwitchAccount a)=>Changed(w.Update(p=>p with {
    Accounts=p.Accounts.Select(x=>x.Address==a.Address? x with { Enabled=a.Enabled }:x).ToArray()
})));
const string xlsx="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
api.MapGet("/excel",(InvoiceWorker w,Vault v,string? account)=>{
    if(!string.IsNullOrEmpty(account)&&!w.Settings.Accounts.Any(a=>a.Address==account)) return Results.NotFound();
    var name=InvoiceWorkbook.WorkbookName(account??"");
    var path=Path.Combine(v.Archive,name);
    return File.Exists(path) ? Results.File(path,xlsx,name) : Results.NotFound();
});
api.MapGet("/xml/{id}",(InvoiceWorker w,Vault v,string id)=>{
    var saved=w.Data.Rows.FirstOrDefault(r=>r.File?.Digest==id)?.File;
    if(saved==null || !new Store(v.Archive).Valid(saved)) return Results.NotFound();
    return Results.File(Path.Combine(v.Archive,saved.Relative),"application/xml",Path.GetFileName(saved.Relative));
});
api.MapPost("/search",(InvoiceWorker w,Query q)=>{
    var data=w.Data.Rows;
    bool Match(Receipt receipt) => q.Filter.Account=="" || receipt.Account.Equals(q.Filter.Account,StringComparison.OrdinalIgnoreCase);
    var source=data.Where(row => row.Receipts.Any(Match)).ToArray();
    var rows=q.Find(data);
    int page=Math.Clamp(q.Page,1,Math.Max(1,(rows.Length+39)/40));
    return Results.Ok(new {
        saved=source.Count(x=>x.File!=null), review=source.Count(x=>x.File==null),
        links=source.Count(x=>x.File!=null && x.Receipts.Any(r=>Match(r)&&r.Source!="Đính kèm")),
        count=rows.Length,page,amount=rows.Sum(x=>x.Data?.Total??0),bills=rows.Count(x=>x.Data!=null),
        items=rows.Skip((page-1)*40).Take(40).Select(r=>new {
            id=r.File?.Digest, r.Day,r.Number,r.Seller,detail=r.Detail,r.Sources,r.Accounts,
            total=r.Data?.Total, r.Hint, series=r.Data?.Series, buyer=r.Data?.Buyer, taxId=r.Data?.SellerTax,
            goods=r.Data?.Items.Select(i=>new {i.Code,i.Name,i.Unit,i.Quantity,i.Price,i.Amount,i.Tax})
        })
    });
});
api.MapPost("/export",(InvoiceWorker w,Query q)=>{
    var rows=q.Find(w.Data.Rows);
    if(!rows.Any(x=>x.Data!=null)) return Results.BadRequest("Chưa có hóa đơn trong kết quả.");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".xlsx");
    try
    {
        InvoiceWorkbook.Export(path,rows);
        return Results.File(File.ReadAllBytes(path),xlsx,$"Hoa-don-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx");
    }
    finally {File.Delete(path);}
});
app.Run();

internal record Login(string Password);
internal record Query(InvoiceFilter Filter, string Quick="", string Tab="", int Page=1)
{
    public Outcome[] Find(Outcome[] data) => data.Where(x=>
        (Tab=="review"?x.File==null:Tab=="saved"?x.File!=null:true) && Filter.Matches(x, Quick))
        .OrderByDescending(x=>x.SortDate).ThenByDescending(x=>x.Number).ToArray();
}
