using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal static class Security
{
    public const string Scheme = "Invoice.Identity";
    public static readonly bool RequireHttps = Environment.GetEnvironmentVariable("MTL_SECURE_COOKIE") != "false";
    public static void AddAccess(this IServiceCollection services)
    {
        services.AddDbContext<InvoiceDb>(o => o.UseNpgsql(InvoiceDb.Connection()));
        services.AddIdentityCore<Person>(o =>
        {
            o.User.RequireUniqueEmail = true;
            o.Password.RequiredLength = 12;
            o.Password.RequiredUniqueChars = 5;
            o.Lockout.MaxFailedAccessAttempts = 5;
            o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
        }).AddEntityFrameworkStores<InvoiceDb>().AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromMinutes(30));
        var secure = RequireHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "mtl.p6.csrf";
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = secure;
            o.Cookie.HttpOnly = true;
            o.HeaderName = "X-CSRF";
        });
        services.AddAuthentication(Scheme).AddCookie(Scheme, o =>
        {
            o.Cookie.Name = "mtl.p6.session";
            o.Cookie.SecurePolicy = secure;
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = false;
            o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var http = ctx.HttpContext;
                var db = http.RequestServices.GetRequiredService<InvoiceDb>();
                if (!Guid.TryParse(ctx.Principal?.FindFirstValue("sid"), out var sid) ||
                    await Current(db, sid) is not Person user)
                {
                    ctx.RejectPrincipal();
                    return;
                }
                http.Items[typeof(Person)] = user;
                ctx.ReplacePrincipal(Principal(user, sid));
            };
        });
        services.AddAuthorization(o =>
        {
            o.AddPolicy("Legacy", p => p.RequireRole(Roles.Super, Roles.Admin));
            o.AddPolicy("Intake", p => p.RequireRole(Roles.Super, Roles.Admin));
        });
    }

    public static ClaimsPrincipal Principal(Person user, Guid sid)
    {
        var identity = new ClaimsIdentity(Scheme);
        identity.AddClaim(new(ClaimTypes.NameIdentifier, user.Id.ToString()));
        identity.AddClaim(new("sid", sid.ToString()));
        if (user.IsSystemAdmin) identity.AddClaim(new(ClaimTypes.Role, user.SystemRole));
        return new(identity);
    }

    internal static async Task<Person?> Current(InvoiceDb db, Guid sid)
    {
        var now = DateTimeOffset.UtcNow;
        var user = await db.Users.SingleOrDefaultAsync(u => !u.Disabled && u.EmailConfirmed &&
            db.Sessions.Any(s => s.Id == sid && s.UserId == u.Id && s.Expires > now));
        if (user != null && !user.TwoFactorEnabled && await db.NeedsMfaAsync(user)) return null;
        return user;
    }
    public static Person Actor(this HttpContext c) => (Person)c.Items[typeof(Person)]!;
    public static void Target(this HttpContext c, Guid id) => c.Items["target"] = id;
    public static void Scope(this HttpContext c, Guid id) => c.Items["scope"] = id;
    public static AuditEvent Log(HttpContext c, int result) => new()
    {
        ActorId = (c.Items[typeof(Person)] as Person)?.Id,
        CompanyId = c.Items["scope"] as Guid?,
        TargetId = c.Items["target"] as Guid?,
        Action = c.Request.Method + " " + (c.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText +
            (c.Items["operation"] is string op ? " " + op : ""),
        Before = c.Items["before"] as string,
        After = result < 400 ? c.Items["after"] as string : null,
        Reason = c.Items["reason"] as string,
        Result = result
    };

    // Authorization precedes binding. Write endpoints re-read the session once
    // the transaction lock is held, so concurrent role changes cannot reuse old grants.
    public static async ValueTask<object?> Transaction(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var c = invocation.HttpContext;
        if (HttpMethods.IsGet(c.Request.Method)) return await next(invocation);
        var db = c.RequestServices.GetRequiredService<InvoiceDb>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockAccessAsync();
        db.ChangeTracker.Clear();
        if (c.User.Identity?.IsAuthenticated == true)
        {
            var user = await Current(db, Guid.Parse(c.User.FindFirstValue("sid")!));
            if (user == null) return Results.Unauthorized();
            c.Items[typeof(Person)] = user;
            c.User = Principal(user, Guid.Parse(c.User.FindFirst("sid")!.Value));
            if (c.GetEndpoint()?.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
                .Any(a => a.Policy is "Intake" or "Legacy") == true && !user.IsSystemAdmin)
                return Results.StatusCode(403);
        }
        var response = await next(invocation);
        var code = (response as IStatusCodeHttpResult)?.StatusCode ?? 200;
        db.Events.Add(Log(c, code));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        c.Items["audited"] = true;
        return response;
    }

    public static async Task Validate(HttpContext c, RequestDelegate next)
    {
        if (!HttpMethods.IsGet(c.Request.Method) && !HttpMethods.IsHead(c.Request.Method))
        {
            var antiforgery = c.RequestServices.GetRequiredService<IAntiforgery>();
            if (!c.Request.HasJsonContentType() || !await antiforgery.IsRequestValidAsync(c))
            {
                c.Response.StatusCode = 403;
                return;
            }
        }
        await next(c);
    }

    public static async Task AuditOther(HttpContext c, RequestDelegate next)
    {
        await next(c);
        if (c.GetEndpoint() is not RouteEndpoint || !c.Request.Path.StartsWithSegments("/api") ||
           c.User.Identity?.IsAuthenticated != true) return;
        bool v2 = c.Request.Path.StartsWithSegments("/api/v2");
        bool poll = c.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() is "/api/state" or "/api/search";
        if (c.Items.ContainsKey("audited") || (v2 && (HttpMethods.IsGet(c.Request.Method) && c.Response.StatusCode < 400 &&
            !c.Items.ContainsKey("target")))) return;
        if (poll && c.Response.StatusCode < 400) return;
        var db = c.RequestServices.GetRequiredService<InvoiceDb>();
        db.Events.Add(Log(c, c.Response.StatusCode));
        await db.SaveChangesAsync();
    }
}
