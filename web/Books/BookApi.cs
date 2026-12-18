using System.Data;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record EditReview(int Version, string Status, string? Note, DateOnly? Due = null, Guid? HandlerId = null);
internal sealed record InboxOption(Guid Id, string Address, string Kind);

internal static partial class BookApi
{
    const string Prefix = "/companies/{companyId:guid}";
    public static void MapBooks(this WebApplication app, RouteGroupBuilder v2)
    {
        var books = v2.MapGroup(Prefix).RequireAuthorization();
        v2.MapPost("/admin/company-reports", Bundle).RequireAuthorization("Intake").RequireRateLimiting("signin");
        books.MapGet("/overview", Overview);
        books.MapGet("/invoices", List);
        books.MapGet("/invoices/{id:guid}", Detail);
        books.MapGet("/invoices/{id:guid}/xml", Xml);
        books.MapPatch("/invoices/{id:guid}/review", ReviewInvoice);
        books.MapGet("/review-tasks", Tasks);
        books.MapGet("/review-tasks/{id:guid}", TaskDetail);
        books.MapPatch("/review-tasks/{id:guid}", ReviewMail);
        books.MapPost("/review-tasks/{id:guid}/retry", RetryMail);
        books.MapPost("/review-tasks/{id:guid}/confirm-vnd", ConfirmVnd);
        books.MapGet("/exports/{id:guid}/file", Download);
        // Generate the file outside the global administration lock. Recheck access on download.
        app.MapPost("/api/v2" + Prefix + "/exports", Export).RequireAuthorization().RequireRateLimiting("signin");
    }

    static bool CanEdit(CompanyInfo co) => Roles.CanEdit(co.Role);
    static Task<CompanyInfo?> Access(InvoiceDb db, HttpContext http, Guid companyId) =>
        Organizations.Visible(db, http.Actor()).SingleOrDefaultAsync(x => x.Id == companyId);
    static IResult Deny() => Results.StatusCode(403);
    static IResult Conflict() => Results.Conflict("Dữ liệu đã thay đổi. Đóng và tải lại trước khi tiếp tục.");
    static IQueryable<LedgerInvoice> Eligible(InvoiceDb db, Guid co) => db.Invoices.Where(i => i.CompanyId == co && !i.Suspect);
    static async Task<bool> OwnSource(InvoiceDb db, Guid co, Guid? id, CancellationToken ct) =>
        id == null || await db.Mailboxes.AnyAsync(x => x.CompanyId == co && x.Id == id, ct) ||
        await db.HistoryMaps.AnyAsync(x => x.CompanyId == co && x.Id == id, ct);
    static int Clamp(int total, int? n, int size) => Math.Clamp(n ?? 1, 1, Math.Max(1, (int)Math.Ceiling(total / (double)size)));

    static async Task<IResult> List(Guid companyId, [AsParameters] BookQuery f, InvoiceDb db, HttpContext c, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!f.Valid()) return Results.BadRequest("Kiểm tra bộ lọc, ngày, khoảng tiền và phân trang.");
        if (!await OwnSource(db, companyId, f.MailboxId, ct)) return Results.NotFound();
        var revision = await db.Companies.Where(x => x.Id == companyId).Select(x => x.Revision).SingleAsync(ct);
        var matching = f.Filter(db, companyId);
        var counts = await matching.GroupBy(i => i.ReviewStatus).Select(g => new { key = g.Key, n = g.Count() }).ToDictionaryAsync(x => x.key, x => x.n, ct);
        counts["All"] = counts.Values.Sum();
        var selected = f.SelectStatus(matching);
        var summary = await BookTotals.Read(db, companyId, selected, ct);
        var size = f.PageSize ?? 20;
        var page = Clamp(summary.Total, f.Page, size);
        var items = await f.Order(selected).Skip((page - 1) * size).Take(size)
            .Select(i => new
            {
                i.Id,
                i.Number,
                series = i.Template + i.Series,
                i.IssueDate,
                i.Seller,
                i.SellerTaxId,
                i.Currency,
                i.Net,
                i.Vat,
                i.Gross,
                i.ArithmeticWarning,
                i.ReviewStatus,
                i.Version
            }).ToListAsync(ct);
        var boxes = await db.Mailboxes.Where(x => x.CompanyId == companyId).OrderByDescending(x => x.ActiveFrom)
            .Select(x => new InboxOption(x.Id, x.Address, x.RetiredAt == null ? "IMAP" : "Đã thay đổi")).ToListAsync(ct);
        boxes.AddRange(await db.HistoryMaps.Where(x => x.CompanyId == companyId).OrderBy(x => x.Source)
            .Select(x => new InboxOption(x.Id, x.Source, "Lịch sử")).ToListAsync(ct));
        var eligible = Eligible(db, companyId);
        var sources = await db.Receipts.Where(x => x.CompanyId == companyId && eligible.Any(i => i.DocumentId == x.DocumentId))
            .Select(x => x.Source).Distinct().OrderBy(x => x).ToArrayAsync(ct);
        var taxes = await db.InvoiceItems.Where(x => x.CompanyId == companyId && eligible.Any(i => i.Id == x.InvoiceId))
            .Select(x => x.VatRate).Distinct().OrderBy(x => x).Take(100).ToArrayAsync(ct);
        var currencies = await Eligible(db, companyId).Select(x => x.Currency).Distinct().OrderBy(x => x).ToArrayAsync(ct);
        return Results.Ok(new
        {
            items,
            summary.Total,
            summary.Amounts,
            summary.Lines,
            page,
            pageSize = size,
            counts,
            boxes,
            sources,
            taxes,
            currencies,
            editable = CanEdit(co),
            stamp = f.Stamp(companyId, revision),
            suspect = await db.Invoices.CountAsync(i => i.CompanyId == companyId && i.Suspect, ct),
            pending = await Queue(db, companyId).CountAsync(x => x.State == "Open", ct),
            quarantine = c.Actor().IsSystemAdmin ? (int?)await db.Quarantine.CountAsync(x => x.CompanyId == companyId && x.ResolvedAt == null, ct) : null
        });
    }

    static async Task<object[]> HistoryOf(InvoiceDb db, Guid owner, Guid? bill, Guid? task, CancellationToken ct) =>
        await (from change in db.Changes
               join person in db.Users on change.ActorId equals person.Id
               where change.CompanyId == owner && change.InvoiceId == bill && change.TaskId == task
               orderby change.Id descending
               select new { change.At, change.Before, change.After, change.Note, change.Due, actor = person.FullName }).ToArrayAsync(ct);

    static async Task<IResult> Detail(Guid companyId, Guid id, InvoiceDb db, HttpContext c, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        var bill = await Eligible(db, companyId).AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        if (bill == null) return Results.NotFound();
        var items = await db.InvoiceItems.AsNoTracking().Where(x => x.CompanyId == companyId && x.InvoiceId == id).OrderBy(x => x.Position)
            .Select(x => new { x.Position, x.LineNo, x.Name, x.Code, x.Quantity, x.Unit, x.Price, x.VatRate, x.Discount, x.Amount }).ToListAsync(ct);
        var receipts = await (from r in db.Receipts
                              join b in db.Mailboxes on r.MailboxId equals b.Id into boxes
                              from box in boxes.DefaultIfEmpty()
                              join h in db.HistoryMaps on r.MapId equals h.Id into maps
                              from map in maps.DefaultIfEmpty()
                              where r.CompanyId == companyId && r.DocumentId == bill.DocumentId
                              orderby r.ReceivedAt, r.Id
                              select new { r.ReceivedAt, r.Source, address = box != null ? box.Address : map.Source }).ToListAsync(ct);
        return Results.Ok(new
        {
            bill.Id,
            bill.Number,
            series = bill.Template + bill.Series,
            bill.Seller,
            bill.SellerTaxId,
            bill.Buyer,
            bill.BuyerTaxId,
            bill.Currency,
            confirmedVnd = await db.Documents.AnyAsync(x => x.Id == bill.DocumentId && x.CompanyId == companyId &&
                x.Parser == ParsedBill.ConfirmedVnd, ct),
            bill.IssueDate,
            bill.Net,
            bill.Vat,
            bill.Gross,
            bill.ArithmeticWarning,
            bill.ReviewStatus,
            bill.Version,
            items,
            receipts,
            editable = CanEdit(co),
            history = CanEdit(co) ? await HistoryOf(db, companyId, id, null, ct) : []
        });
    }

    static async Task<IResult> Xml(Guid companyId, Guid id, InvoiceDb db, HttpContext c, Ledger ledger, CancellationToken ct)
    {
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!CanEdit(co)) return Deny();
        c.Scope(companyId); c.Target(id);
        var digest = await (from b in Eligible(db, companyId)
                            join d in db.Documents on b.DocumentId equals d.Id
                            where b.Id == id && d.CompanyId == companyId && d.State == "Accepted" && d.BuyerTax == co.TaxId
                            select d.Digest).SingleOrDefaultAsync(ct);
        if (digest == null) return Results.NotFound();
        var bytes = await ledger.Original(companyId, digest, ct);
        if (bytes == null) return Results.Conflict("Thiếu XML gốc hoặc mã băm không khớp.");
        return Results.File(bytes, "application/xml", $"HoaDon-{id:N}.xml");
    }

    static bool ValidNote(string? note) => note == null || note.Length <= 2000 && !note.Contains('\0');
    static async Task<IResult> ReviewInvoice(Guid companyId, Guid id, EditReview input, InvoiceDb db, HttpContext c, Ledger ledger, CancellationToken ct)
    {
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!CanEdit(co)) return Deny();
        c.Scope(companyId); c.Target(id);
        if (!BookQuery.ValidStatus(input.Status) || !ValidNote(input.Note)) return Results.BadRequest("Kiểm tra trạng thái và ghi chú.");
        await ledger.LockAsync(companyId, ct);
        var bill = await Eligible(db, companyId).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (bill == null) return Results.NotFound();
        if (input.Version != bill.Version) return Conflict();
        db.Changes.Add(new BookChange
        {
            CompanyId = companyId,
            InvoiceId = id,
            ActorId = c.Actor().Id,
            Before = bill.ReviewStatus,
            After = input.Status,
            Note = input.Note?.Trim() ?? ""
        });
        bill.ReviewStatus = input.Status;
        bill.UpdatedBy = c.Actor().Id;
        bill.Version++;
        await db.TouchBooks(companyId, ct);
        c.Items["operation"] = input.Status;
        return Results.Ok(new { bill.Version });
    }
}
