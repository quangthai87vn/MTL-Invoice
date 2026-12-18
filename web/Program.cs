using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using MTLInvoice;
using MTLInvoice.Web;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
if (args.Contains("--check-browser"))
{
    await using var check = new PortalBrowser();
    await check.CheckEdgeAsync(default);
    return;
}
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
var keys = new DirectoryInfo(Environment.GetEnvironmentVariable("MTL_KEYS") ?? "/keys");
builder.Services.AddDataProtection().PersistKeysToFileSystem(keys).SetApplicationName("MTLInvoice.Web");
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Services.AddAccess();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("signin", http => RateLimitPartition.GetFixedWindowLimiter(
        (http.Connection.RemoteIpAddress, http.GetEndpoint()),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 32768);
if (args.Length == 1 && args[0] is "--bootstrap" or "--reset-code" or "--migrate" or "--take-invite" or "--admin-preview" or "--admin-convert")
{
    await using var cli = builder.Build();
    Environment.ExitCode = await Accounts.Command(cli.Services, args[0]);
    return;
}
builder.Services.AddSingleton<Vault>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<Ledger>();
builder.Services.AddScoped<Receiver>();
builder.Services.AddHostedService<IntakeWorker>();
builder.Services.AddHostedService<ExportFiles>();
builder.Services.AddSingleton<InvoiceWorker>();
builder.Services.AddHostedService(s => s.GetRequiredService<InvoiceWorker>());
var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<InvoiceDb>().PrepareAsync();
if (System.Net.IPAddress.TryParse(Environment.GetEnvironmentVariable("MTL_TRUSTED_PROXY"), out var proxy))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
    forwarded.KnownProxies.Clear();
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Add(proxy);
    app.UseForwardedHeaders(forwarded);
}
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.CacheControl = "no-store";
    h["X-Content-Type-Options"] = "nosniff";
    h["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'";
    h["Referrer-Policy"] = "no-referrer";
    if (Security.RequireHttps && !ctx.Request.IsHttps && ctx.Request.Path != "/healthz")
    {
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsync("HTTPS is required. Check the trusted proxy.");
        return;
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(Security.AuditOther);
app.UseAuthorization();
app.Use(Security.Validate);
app.MapGet("/healthz", async (InvoiceDb db) => await db.Database.CanConnectAsync() ? Results.Ok("ok") : Results.StatusCode(503));
var v2 = app.MapGroup("/api/v2").AddEndpointFilter(Security.Transaction);
v2.MapAccounts();
v2.MapOrganizations();
app.MapIntake(v2);
app.MapBooks(v2);
var api = app.MapGroup("/api").RequireAuthorization("Legacy");
api.MapGet("/state", (InvoiceWorker w) => w.Status());
var settings = api.MapGroup("").AddEndpointFilter(Security.Transaction);
settings.MapPost("/scan", (InvoiceWorker w, HttpContext c) => w.RunNow(Guid.Parse(c.User.FindFirst("sid")!.Value)) ? Results.Accepted() : Results.Conflict("Chưa có hộp thư đang bật hoặc đang đồng bộ."));
static IResult Changed(string? why) => why == null ? Results.Ok() : Results.BadRequest(why);
settings.MapPost("/schedule", async (InvoiceWorker w, RunOptions o, InvoiceDb db) =>
{
    var enabled = w.Settings.Accounts.Where(a => a.Enabled).Select(a => a.Address).ToArray();
    if (o.Automatic && await db.Mailboxes.AnyAsync(m => m.RetiredAt == null && enabled.Contains(m.Address)))
        return Results.Conflict("Tắt các hộp thư đã chuyển sang sổ công ty trước khi bật lịch.");
    return Changed(w.Update(p => InvoiceWorker.SetSchedule(p, o)));
});
settings.MapPost("/accounts", async (InvoiceWorker w, Account a, InvoiceDb db, HttpContext c) =>
{
    if (!await Governance.Confirm(c)) return Results.StatusCode(403);
    if (a.Enabled && await db.Mailboxes.AnyAsync(m => m.RetiredAt == null && m.Address == (a.Address ?? "").ToLower()))
        return Results.Conflict("Hộp thư này đã có trong sổ công ty.");
    return Changed(w.Update(p => InvoiceWorker.SetAccount(p, a)));
}).RequireRateLimiting("signin");
settings.MapPost("/switch", async (InvoiceWorker w, SwitchAccount a, InvoiceDb db) =>
{
    if (a.Enabled && await db.Mailboxes.AnyAsync(m => m.RetiredAt == null && m.Address == a.Address))
        return Results.Conflict("Hộp thư này đã có trong sổ công ty.");
    return Changed(w.Update(p => p with
    {
        Accounts = p.Accounts.Select(x => x.Address == a.Address ? x with { Enabled = a.Enabled } : x).ToArray()
    }));
});
const string xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
api.MapGet("/excel", (InvoiceWorker w, Vault v, string? account) =>
{
    if (!string.IsNullOrEmpty(account) && !w.Settings.Accounts.Any(a => a.Address == account)) return Results.NotFound();
    var name = InvoiceWorkbook.WorkbookName(account ?? "");
    var path = Path.Combine(v.Archive, name);
    return File.Exists(path) ? Results.File(path, xlsx, name) : Results.NotFound();
});
api.MapGet("/xml/{id}", (InvoiceWorker w, Vault v, string id) =>
{
    var saved = w.Data.Rows.FirstOrDefault(r => r.File?.Digest == id)?.File;
    if (saved == null || !new Store(v.Archive).Valid(saved)) return Results.NotFound();
    return Results.File(Path.Combine(v.Archive, saved.Relative), "application/xml", Path.GetFileName(saved.Relative));
});
api.MapPost("/search", (InvoiceWorker w, Query q) =>
{
    var data = w.Data.Rows;
    bool Match(Receipt receipt) => q.Filter.Account == "" || receipt.Account.Equals(q.Filter.Account, StringComparison.OrdinalIgnoreCase);
    var source = data.Where(row => row.Receipts.Any(Match)).ToArray();
    var rows = q.Find(data);
    int page = Math.Clamp(q.Page, 1, Math.Max(1, (rows.Length + 39) / 40));
    return Results.Ok(new
    {
        saved = source.Count(x => x.File != null),
        review = source.Count(x => x.File == null),
        links = source.Count(x => x.File != null && x.Receipts.Any(r => Match(r) && r.Source != "Đính kèm")),
        count = rows.Length,
        page,
        amount = rows.Sum(x => x.Data?.Total ?? 0),
        bills = rows.Count(x => x.Data != null),
        items = rows.Skip((page - 1) * 40).Take(40).Select(r => new
        {
            id = r.File?.Digest,
            r.Day,
            r.Number,
            r.Seller,
            detail = r.Detail,
            r.Sources,
            r.Accounts,
            total = r.Data?.Total,
            r.Hint,
            series = r.Data?.Series,
            buyer = r.Data?.Buyer,
            taxId = r.Data?.SellerTax,
            goods = r.Data?.Items.Select(i => new { i.Code, i.Name, i.Unit, i.Quantity, i.Price, i.Amount, i.Tax })
        })
    });
});
api.MapPost("/export", async (InvoiceWorker w, Query q, InvoiceDb db, HttpContext c) =>
{
    var rows = q.Find(w.Data.Rows);
    if (!rows.Any(x => x.Data != null)) return Results.BadRequest("Chưa có hóa đơn trong kết quả.");
    var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xlsx");
    try
    {
        InvoiceWorkbook.Export(path, rows);
        db.ChangeTracker.Clear();
        if (await Security.Current(db, Guid.Parse(c.User.FindFirst("sid")!.Value)) is not { IsSystemAdmin: true })
            return Results.Unauthorized();
        return Results.File(File.ReadAllBytes(path), xlsx, $"Hoa-don-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx");
    }
    finally { File.Delete(path); }
});
app.Run();

internal record Query(InvoiceFilter Filter, string Quick = "", string Tab = "", int Page = 1)
{
    public Outcome[] Find(Outcome[] data) => data.Where(x =>
        (Tab == "review" ? x.File == null : Tab == "saved" ? x.File != null : true) && Filter.Matches(x, Quick))
        .OrderByDescending(x => x.SortDate).ThenByDescending(x => x.Number).ToArray();
}
