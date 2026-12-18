using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record BookQuery
{
    public int? Page { get; init; }
    public int? PageSize { get; init; }
    public string? Sort { get; init; }
    public string? Status { get; init; }
    public string? Q { get; init; }
    public string? Number { get; init; }
    public string? Series { get; init; }
    public string? Seller { get; init; }
    public string? SellerTaxId { get; init; }
    public string? Buyer { get; init; }
    public string? Source { get; init; }
    public Guid? MailboxId { get; init; }
    public string? Product { get; init; }
    public string? Tax { get; init; }
    public string? Currency { get; init; }
    public decimal? Min { get; init; }
    public decimal? Max { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? DateBasis { get; init; }
    public bool? MissingBuyerTax { get; init; }

    public static bool ValidSize(int? size) => size is null or 10 or 20 or 25 or 50 or 100;
    public static bool ValidStatus(string? status) => status is "Pending" or "Checked" or "Supplement";
    public bool Valid() => ValidSize(PageSize) && Page is not <= 0 && (Sort is null or "newest" or "oldest" or "highest" or "lowest") &&
        (DateBasis is null or "issued" or "received") && (Status is null or "All" || ValidStatus(Status)) &&
        !(Min > Max || From > To) && From?.Year is not (1 or 9999) && To?.Year is not (1 or 9999) &&
        new[] { Q, Number, Series, Seller, SellerTaxId, Buyer, Source, Product, Tax, Currency }.All(x => x == null || x.Length <= 160 && !x.Any(char.IsControl));

    public string Stamp(Guid owner, long revision) => Ledger.Key($"{owner:N}:{revision}:" +
        JsonSerializer.Serialize(this with { Page = null, PageSize = null, Sort = null }));

    public string Criteria() => string.Join(",", new Dictionary<string, object?>
    {
        ["q"] = Q,
        ["invoice"] = Number,
        ["series"] = Series,
        ["seller"] = Seller,
        ["taxId"] = SellerTaxId,
        ["buyer"] = Buyer,
        ["source"] = Source,
        ["mailbox"] = MailboxId,
        ["item"] = Product,
        ["tax"] = Tax,
        ["currency"] = Currency,
        ["min"] = Min,
        ["max"] = Max,
        ["missing"] = MissingBuyerTax
    }.Where(p => p.Value != null).Select(p => p.Key)) + $" {Status ?? "All"} {DateBasis ?? "issued"} {From:yyyyMMdd}-{To:yyyyMMdd}";

    static string Plain(string? s) => Mail.Plain(s?.Trim() ?? "");
    static DateTimeOffset Midnight(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();

    public IQueryable<LedgerInvoice> Filter(InvoiceDb db, Guid owner)
    {
        var bills = db.Invoices.AsNoTracking().Where(i => i.CompanyId == owner && !i.Suspect);
        if (MissingBuyerTax == true) bills = bills.Where(i => i.BuyerTaxId == "");
        if (Min != null) bills = bills.Where(i => i.Gross >= Min);
        if (Max != null) bills = bills.Where(i => i.Gross <= Max);
        if (Currency != null) bills = bills.Where(i => i.Currency == Currency);
        if (SellerTaxId != null) bills = bills.Where(i => i.SellerTaxId == SellerTaxId);
        if (Number != null) bills = bills.Where(i => i.Number.ToLower().Contains(Plain(Number)));
        if (Series != null) bills = bills.Where(i => (i.Template + i.Series).ToLower().Contains(Plain(Series)));
        if (Seller != null) bills = bills.Where(i => EF.Property<string>(i, "VendorKey").Contains(Plain(Seller)));
        if (Buyer != null) bills = bills.Where(i => EF.Property<string>(i, "BuyerKey").Contains(Plain(Buyer)));
        if (DateBasis != "received")
        {
            if (From != null) bills = bills.Where(i => i.IssueDate >= From);
            if (To != null) bills = bills.Where(i => i.IssueDate <= To);
        }
        // Combine all delivery constraints on a single receipt.
        if (MailboxId != null || Source != null || DateBasis == "received" && (From != null || To != null))
        {
            var receipts = db.Receipts.Where(x => x.CompanyId == owner);
            if (MailboxId != null) receipts = receipts.Where(x => x.MailboxId == MailboxId || x.MapId == MailboxId);
            if (Source != null) receipts = receipts.Where(x => x.Source == Source);
            if (DateBasis == "received")
            {
                if (From is DateOnly start) { var from = Midnight(start); receipts = receipts.Where(x => x.ReceivedAt >= from); }
                if (To is DateOnly end) { var to = Midnight(end.AddDays(1)); receipts = receipts.Where(x => x.ReceivedAt < to); }
            }
            bills = bills.Where(i => receipts.Any(r => r.DocumentId == i.DocumentId));
        }
        var lines = db.InvoiceItems.Where(x => x.CompanyId == owner);
        if (Product != null || Tax != null)
        {
            var matches = lines;
            if (Product != null) matches = matches.Where(x => EF.Property<string>(x, "ItemKey").Contains(Plain(Product)));
            if (Tax != null) matches = matches.Where(x => x.VatRate == Tax);
            bills = bills.Where(i => matches.Any(l => l.InvoiceId == i.Id));
        }
        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Plain(Q);
            bills = bills.Where(i => EF.Property<string>(i, "VendorKey").Contains(term) || EF.Property<string>(i, "BuyerKey").Contains(term) ||
                EF.Property<string>(i, "CodeKey").Contains(term) || lines.Any(l => l.InvoiceId == i.Id && EF.Property<string>(l, "ItemKey").Contains(term)));
        }
        return bills;
    }

    public IQueryable<LedgerInvoice> SelectStatus(IQueryable<LedgerInvoice> query) =>
        ValidStatus(Status) ? query.Where(i => i.ReviewStatus == Status) : query;

    public IOrderedQueryable<LedgerInvoice> Order(IQueryable<LedgerInvoice> query) =>
        (Sort switch
        {
            "oldest" => query.OrderBy(i => i.IssueDate).ThenBy(i => i.Number),
            "highest" => query.OrderByDescending(i => i.Gross).ThenByDescending(i => i.IssueDate),
            "lowest" => query.OrderBy(i => i.Gross).ThenByDescending(i => i.IssueDate),
            _ => query.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.Number)
        }).ThenByDescending(i => i.Id);
}

internal sealed record Amounts(string Currency, int Count, decimal? Net, decimal? Vat, decimal Gross, int Warnings);
internal sealed record BookTotals(int Total, int Lines, Amounts[] Amounts)
{
    public static async Task<BookTotals> Read(InvoiceDb db, Guid owner, IQueryable<LedgerInvoice> bills, CancellationToken ct)
    {
        var totals = await bills.GroupBy(i => i.Currency).OrderBy(g => g.Key).Select(g => new Amounts(g.Key, g.Count(),
            g.All(x => x.Net != null) ? g.Sum(x => x.Net) : null, g.All(x => x.Vat != null) ? g.Sum(x => x.Vat) : null,
            g.Sum(x => x.Gross), g.Count(x => x.ArithmeticWarning))).ToArrayAsync(ct);
        var lines = await db.InvoiceItems.CountAsync(x => x.CompanyId == owner && bills.Any(i => i.Id == x.InvoiceId), ct);
        return new(totals.Sum(x => x.Count), lines, totals);
    }
}
