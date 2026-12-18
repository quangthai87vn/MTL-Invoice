using System.Data;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal static partial class BookApi
{
    static async Task<IResult> Overview(Guid companyId, int? page, int? pageSize, string? currency,
        InvoiceDb db, HttpContext c, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!BookQuery.ValidSize(pageSize)) return Results.BadRequest();
        var bills = Eligible(db, companyId);
        var totals = await BookTotals.Read(db, companyId, bills, ct);
        var counts = await bills.GroupBy(x => x.ReviewStatus).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        // A single ranking never compares values denominated in different currencies.
        var unit = totals.Amounts.Any(x => x.Currency == currency) ? currency :
            totals.Amounts.Any(x => x.Currency == "VND") ? "VND" : totals.Amounts.FirstOrDefault()?.Currency;
        var suppliers = await bills.Where(i => i.Currency == unit).GroupBy(i => i.SellerTaxId)
            .Select(g => new { taxId = g.Key, seller = g.Max(i => i.Seller), gross = g.Sum(i => i.Gross), count = g.Count() })
            .OrderByDescending(s => s.gross).ThenBy(s => s.taxId).Take(5).ToArrayAsync(ct);
        var mailIssue = await db.Mailboxes.AnyAsync(m => m.CompanyId == companyId && m.RetiredAt == null &&
            (m.Issue != null || m.Failures > 0), ct);
        var pending = await Queue(db, companyId).CountAsync(t => t.State == "Open", ct);

        var visible = Organizations.Visible(db, c.Actor());
        var total = await visible.CountAsync(ct);
        var size = pageSize ?? 20;
        var current = Clamp(total, page, size);
        var items = await visible.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((current - 1) * size).Take(size)
            .Select(x => new
            {
                x.Id, x.Name, x.TaxId, x.Role,
                bills = db.Invoices.Count(i => i.CompanyId == x.Id && !i.Suspect),
                pending = db.ReviewTasks.Count(t => t.CompanyId == x.Id && t.State == "Open" && (t.DocumentId == null ||
                    db.Documents.Any(d => d.CompanyId == x.Id && d.Id == t.DocumentId && d.State == "Review")))
            }).ToArrayAsync(ct);
        return Results.Ok(new
        {
            totals, counts, pending, mailIssue, unit, suppliers,
            companies = new { items, total, page = current, pageSize = size }
        });
    }
}
