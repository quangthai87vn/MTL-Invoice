using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MTLInvoice.Web;

internal sealed record Probe(Guid CompanyId, string Address, string Host, string? Username, string Password);
internal sealed record Tested(Guid Actor, Guid Session, int CompanyVersion, Guid? PreviousId, int? PreviousVersion, Guid Company, Guid Id, string Address, string Host, string Username, string Secret);
internal sealed record Schedule(DateOnly From, int Minutes, string Portals, bool Automatic, bool Paused, int? AdminVersion = null);
internal sealed record Approve(Guid Ticket, Guid CompanyId, string TaxId, Guid? PreviousId, Schedule Schedule);

internal static class MailboxApi
{
    const string Failed = "Không mở được INBOX qua IMAP TLS 993. Kiểm tra máy chủ, chứng chỉ và tài khoản.";
    public static async Task Connect(ImapClient client, string host, string username, string password, CancellationToken ct)
    {
        client.Timeout = 30000;
        await client.ConnectAsync(host, 993, SecureSocketOptions.SslOnConnect, ct);
        await client.AuthenticateAsync(username, password, ct);
        await client.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
    }

    static async Task<bool> CanRead(string host, string username, string password, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        using var client = new ImapClient();
        try
        {
            await Connect(client, host, username, password, timeout.Token);
            await client.DisconnectAsync(true, timeout.Token);
            return true;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            // Log only exception types. An IMAP message may contain credentials or server text.
            Console.Error.WriteLine($"IMAP probe failed ({error.GetType().Name}, {error.InnerException?.GetType().Name ?? "none"}).");
            return false;
        }
    }

    public static void MapIntake(this WebApplication app, RouteGroupBuilder v2)
    {
        // Do not hold the global access lock while waiting for a TLS server.
        var tests = app.MapGroup("/api/v2/admin/mailboxes").RequireAuthorization("Intake").RequireRateLimiting("signin");
        tests.MapPost("/test", async (Probe p, HttpContext c, InvoiceDb db, Vault vault, IMemoryCache cache, CancellationToken ct) =>
        {
            var company = await db.Companies.FindAsync(p.CompanyId);
            if (company == null) return Results.NotFound();
            c.Scope(company.Id);
            var address = Accounts.Email(p.Address);
            var host = p.Host?.Trim().ToLowerInvariant() ?? "";
            var user = string.IsNullOrWhiteSpace(p.Username) ? address : p.Username.Trim();
            if (address == "" || address != company.ProposedEmail || Uri.CheckHostName(host) != UriHostNameType.Dns ||
               !host.Contains('.') || user.Length > 254 || user.Any(char.IsControl) ||
               string.IsNullOrWhiteSpace(p.Password) || p.Password.Length > 1024)
                return Results.BadRequest("Kiểm tra email dự kiến, máy chủ, tài khoản và mật khẩu.");
            var previous = await db.Mailboxes.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company.Id && x.RetiredAt == null, ct);
            if (!await CanRead(host, user, p.Password, ct)) return Results.BadRequest(Failed);
            var ticket = Guid.NewGuid();
            var id = Guid.NewGuid();
            cache.Set(ticket, new Tested(c.Actor().Id, Guid.Parse(c.User.FindFirst("sid")!.Value), company.AdminVersion, previous?.Id, previous?.AdminVersion, p.CompanyId, id, address, host, user,
                vault.Seal(p.CompanyId, id, "imap", p.Password)), TimeSpan.FromMinutes(5));
            return Results.Ok(new { ticket });
        });
        tests.MapPost("/{id:guid}/test", async (Guid id, HttpContext c, InvoiceDb db, Vault vault, CancellationToken ct) =>
        {
            var m = await db.Mailboxes.FindAsync(id);
            if (m == null || m.RetiredAt != null) return Results.NotFound();
            c.Scope(m.CompanyId); c.Target(m.Id);
            return await CanRead(m.Host, m.Username, vault.Open(m.CompanyId, m.Id, "imap", m.Secret), ct)
                ? Results.Ok() : Results.BadRequest(Failed);
        });
        var admin = v2.MapGroup("/admin").RequireAuthorization("Intake");
        admin.MapGet("/mailboxes", async (InvoiceDb db, int? page, int? pageSize, string? q) =>
        {
            var term = q?.Trim().ToLowerInvariant() ?? "";
            var list = from co in db.Companies
                       join m in db.Mailboxes.Where(x => x.RetiredAt == null) on co.Id equals m.CompanyId into boxes
                       from box in boxes.DefaultIfEmpty()
                       where term == "" || co.Name.ToLower().Contains(term) || co.TaxId.Contains(term) ||
                           co.ProposedEmail.Contains(term) || (box != null && box.Address.Contains(term))
                       orderby co.Name, co.Id
                       select new
                       {
                           companyId = co.Id,
                           co.Name,
                           co.TaxId,
                           co.ProposedEmail,
                           co.Status, co.AdminVersion,
                           connectedBy = db.Users.Where(u => box != null && u.Id == box.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
                           lastScan = db.Runs.Where(r => box != null && r.MailboxId == box.Id).Max(r => (DateTimeOffset?)r.FinishedAt),
                           current = box == null ? null : new
                           {
                               box.Id,
                               box.Address, box.AdminVersion,
                               box.Host,
                               box.Username,
                               box.From,
                               box.Minutes,
                               box.Portals,
                               box.Automatic,
                               box.Paused,
                               box.ActiveFrom,
                               box.NextAt,
                               box.Failures,
                               box.Issue,
                               box.Validity,
                               box.LastUid,
                               running = db.Runs.Any(r => r.MailboxId == box.Id && r.FinishedAt == null)
                           }
                       };
            return await Organizations.Page(list, page, pageSize);
        });
        admin.MapPost("/mailboxes", ApproveBox).RequireRateLimiting("signin");
        admin.MapPost("/mailboxes/{id:guid}/schedule", async (Guid id, Schedule input, HttpContext c, InvoiceDb db) =>
        {
            var box = await db.Mailboxes.FindAsync(id);
            if (box == null || box.RetiredAt != null) return Results.NotFound();
            c.Scope(box.CompanyId); c.Target(id);
            if (!Valid(input)) return Results.BadRequest("Kiểm tra ngày, chu kỳ và cổng tra cứu.");
            if (await Busy(db, id)) return Results.Conflict("Hãy chờ lượt quét hoàn tất.");
            if (box.AdminVersion != input.AdminVersion) return Results.Conflict("Lịch đã thay đổi. Tải lại.");
            c.Items["before"] = ScheduleText(box);
            Set(box, input);
            box.UpdatedAt = DateTimeOffset.UtcNow;
            box.UpdatedByUserId = c.Actor().Id;
            box.AdminVersion++;
            c.Items["after"] = ScheduleText(box);
            var owner = await db.Companies.SingleAsync(x => x.Id == box.CompanyId);
            owner.Status = owner.ProposedEmail != box.Address ? "ChangePending" : box.Paused ? "Paused" : "Connected";
            return Results.Ok();
        });
        admin.MapPost("/mailboxes/{id:guid}/scan", async (Guid id, HttpContext c, InvoiceDb db) =>
        {
            var box = await db.Mailboxes.FindAsync(id);
            if (box == null || box.RetiredAt != null) return Results.NotFound();
            c.Scope(box.CompanyId); c.Target(id);
            if (box.Paused || await Busy(db, id)) return Results.Conflict("Hộp thư đang tạm dừng hoặc đã có lượt quét.");
            var job = Queue(db, box, c);
            return Results.Accepted(value: new { job.Id });
        });
        admin.MapGet("/runs", async (InvoiceDb db, Guid? companyId, Guid? mailboxId, int? page, int? pageSize) =>
            await Organizations.Page(from r in db.Runs
                                     join m in db.Mailboxes on r.MailboxId equals m.Id
                                     join co in db.Companies on r.CompanyId equals co.Id
                                     where (companyId == null || co.Id == companyId) && (mailboxId == null || m.Id == mailboxId)
                                     orderby r.QueuedAt descending, r.Id
                                     select new
                                     {
                                         r.Id,
                                         r.CompanyId,
                                         r.MailboxId,
                                         co.ShortName,
                                         m.Address,
                                         r.State,
                                         r.QueuedAt,
                                         r.StartedAt,
                                         r.FinishedAt,
                                         r.Error,
                                         r.Processed,
                                         r.Received,
                                         manual = r.RequestedBy != null
                                     }, page, pageSize));
        admin.MapGet("/quarantine", async (InvoiceDb db, Guid? companyId, int? page, int? pageSize) =>
            await Organizations.Page(from q in db.Quarantine
                                     join co in db.Companies on q.CompanyId equals co.Id into owners
                                     from owner in owners.DefaultIfEmpty()
                                     join doc in db.Documents on q.DocumentId equals doc.Id into files
                                     from file in files.DefaultIfEmpty()
                                     where q.ResolvedAt == null && (companyId == null || q.CompanyId == companyId)
                                     orderby q.CreatedAt descending, q.Id
                                     select new
                                     {
                                         q.Id,
                                         q.CompanyId,
                                         company = owner == null ? null : owner.ShortName,
                                         expected = owner == null ? null : owner.TaxId,
                                         buyer = file == null ? null : file.BuyerTax,
                                         q.Source,
                                         q.Digest,
                                         q.CreatedAt,
                                         q.Reason
                                     }, page, pageSize));
        v2.MapGet("/companies/{companyId:guid}/sync-summary", Summary).RequireAuthorization();
        admin.MapHistory();
    }

    static async Task<IResult> Summary(Guid companyId, InvoiceDb db, HttpContext c)
    {
        var co = await Organizations.Visible(db, c.Actor()).SingleOrDefaultAsync(x => x.Id == companyId);
        if (co == null) return Results.NotFound();
        var bills = db.Invoices.Where(x => x.CompanyId == companyId && !x.Suspect);
        var last = await db.Runs.Where(x => x.CompanyId == companyId).OrderByDescending(x => x.QueuedAt)
            .Select(x => new { x.FinishedAt, x.State }).FirstOrDefaultAsync();
        var totals = await bills.GroupBy(x => x.Currency).Select(g => new
        {
            currency = g.Key,
            count = g.Count(),
            gross = g.Sum(x => x.Gross)
        }).ToListAsync();
        return Results.Ok(new
        {
            co.Status,
            last,
            totals,
            items = await db.InvoiceItems.CountAsync(x => x.CompanyId == companyId &&
            bills.Any(i => i.Id == x.InvoiceId)),
            suspect = await db.Invoices.CountAsync(x => x.CompanyId == companyId && x.Suspect),
            pending = await db.ReviewTasks.CountAsync(x => x.CompanyId == companyId && x.State == "Open")
        });
    }

    static bool Valid(Schedule? s) => s != null && s.From.Year >= 1990 && s.From.Year <= 9998 &&
        s.Minutes is >= 1 and <= 1440 && s.Portals is "off" or "misa" or "all";
    public static Task<bool> Busy(InvoiceDb db, Guid id) => db.Runs.AnyAsync(x => x.MailboxId == id && x.FinishedAt == null);
    static void Set(Mailbox box, Schedule schedule)
    {
        box.Minutes = schedule.Minutes;
        box.From = schedule.From;
        box.Automatic = schedule.Automatic;
        box.Paused = schedule.Paused;
        box.Portals = schedule.Portals;
        box.NextAt = !box.Paused && box.Automatic ? DateTimeOffset.UtcNow : null;
        box.Version++;
    }
    static string ScheduleText(Mailbox m) => $"{m.Address} · {m.Minutes} phút · {m.From:yyyy-MM-dd} · {m.Portals} · {(m.Paused ? "tạm dừng" : m.Automatic ? "tự động" : "thủ công")}";
    public static SyncRun Queue(InvoiceDb db, Mailbox m, HttpContext? caller)
    {
        var run = new SyncRun { CompanyId = m.CompanyId, MailboxId = m.Id, RequestedBy = caller?.Actor().Id, RequestedSession = caller == null ? null : Guid.Parse(caller.User.FindFirst("sid")!.Value), QueuedAt = DateTimeOffset.UtcNow, State = "Queued" };
        db.Runs.Add(run);
        return run;
    }
    static async Task<IResult> ApproveBox(Approve input, HttpContext c, InvoiceDb db, IMemoryCache cache, Vault vault)
    {
        var actor = c.Actor();
        var co = await db.Companies.FindAsync(input.CompanyId);
        if (co == null) return Results.NotFound();
        c.Scope(co.Id);
        if (!cache.TryGetValue(input.Ticket, out Tested? test) || test == null || test.Actor != actor.Id ||
           test.Session != Guid.Parse(c.User.FindFirst("sid")!.Value) || test.CompanyVersion != co.AdminVersion ||
           test.Company != co.Id || test.Address != co.ProposedEmail || input.TaxId != co.TaxId || !Valid(input.Schedule))
            return Results.BadRequest("Kiểm tra lại kết nối và xác nhận MST. Phiếu thử có hiệu lực 5 phút.");
        var prior = await db.Mailboxes.SingleOrDefaultAsync(x => x.CompanyId == co.Id && x.RetiredAt == null);
        if (test.PreviousId != prior?.Id || test.PreviousVersion != prior?.AdminVersion ||
            prior?.Id != input.PreviousId || (prior != null && await Busy(db, prior.Id)) ||
            await db.Mailboxes.AnyAsync(x => x.Address == test.Address && x.CompanyId != co.Id))
            return Results.Conflict("Hộp thư thay đổi, đang quét hoặc thuộc hồ sơ khác. Hãy kiểm tra lại.");
        if (c.RequestServices.GetRequiredService<InvoiceWorker>().Conflicts(test.Address))
            return Results.Conflict("Hãy tắt hộp thư trong kho cũ và chờ quét xong.");
        if (prior != null && !await Governance.Confirm(c)) return Results.StatusCode(403);
        if (prior != null) c.Items["before"] = ScheduleText(prior);
        var box = prior;
        if (prior == null || prior.Address != test.Address || prior.Host != test.Host || prior.Username != test.Username)
        {
            if (prior != null)
            {
                prior.RetiredAt = DateTimeOffset.UtcNow; prior.NextAt = null; prior.Secret = ""; prior.Version++;
                await db.SaveChangesAsync();
            }
            box = new Mailbox
            {
                Id = test.Id,
                CompanyId = co.Id,
                Address = test.Address,
                Host = test.Host,
                Username = test.Username,
                Secret = test.Secret,
                CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = actor.Id,
                ActiveFrom = DateTimeOffset.UtcNow
            };
            db.Mailboxes.Add(box);
        }
        else prior.Secret = vault.Seal(co.Id, prior.Id, "imap", vault.Open(co.Id, test.Id, "imap", test.Secret));
        cache.Remove(input.Ticket);
        Set(box!, input.Schedule);
        box!.UpdatedAt = DateTimeOffset.UtcNow;
        box.UpdatedByUserId = actor.Id;
        box.AdminVersion++;
        co.AdminVersion++;
        co.UpdatedByUserId = actor.Id;
        co.UpdatedAt = DateTimeOffset.UtcNow;
        c.Items["after"] = ScheduleText(box);
        box.Issue = null;
        box.Failures = 0;
        c.Target(box.Id);
        co.Status = box.Paused ? "Paused" : "Connected";
        return Results.Ok(new { box.Id, box.AdminVersion });
    }
}
