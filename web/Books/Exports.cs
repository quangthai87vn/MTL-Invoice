using System.Data;
using System.IO.Compression;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record ExportInput(string Scope, BookQuery? Filter, Guid? MailboxId, string Stamp);

internal static partial class BookApi
{
    const string Sheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    static readonly SemaphoreSlim Writers = new(2);

    static async Task<IResult> Export(Guid companyId, ExportInput input, InvoiceDb db, HttpContext c, Ledger ledger, CancellationToken ct)
    {
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!CanEdit(co)) return Deny();
        c.Scope(companyId);
        var actor = c.Actor();
        Task<int?> GrantVersion() => db.Members
            .Where(m => m.CompanyId == companyId && m.UserId == actor.Id && m.RevokedAt == null &&
                (m.Role == Roles.Admin || m.Role == Roles.Accountant))
            .Select(m => (int?)m.Version).SingleOrDefaultAsync(ct);
        var grant = actor.IsSystemAdmin ? -1 : await GrantVersion();
        if (grant == null) return Deny();
        var f = input.Scope switch
        {
            "filtered" when input.Filter != null && input.MailboxId == null => input.Filter,
            "company" when input.Filter == null && input.MailboxId == null => new BookQuery(),
            "mailbox" when input.MailboxId.HasValue && input.Filter == null => new BookQuery { MailboxId = input.MailboxId },
            _ => null
        };
        if (f == null || !f.Valid() || string.IsNullOrEmpty(input.Stamp)) return Results.BadRequest("Kiểm tra phạm vi và xem lại số liệu.");
        if (!await OwnSource(db, companyId, f.MailboxId, ct)) return Results.NotFound();
        if (!await Writers.WaitAsync(0, ct)) return Results.Conflict("Đang tạo các tệp khác. Hãy thử lại sau.");
        try
        {
            // All page-independent projections use one snapshot. A later sync cannot enter this file.
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var revision = await db.Companies.Where(x => x.Id == companyId).Select(x => x.Revision).SingleAsync(ct);
            if (input.Stamp != f.Stamp(companyId, revision)) return Conflict();
            var bills = f.SelectStatus(f.Filter(db, companyId));
            var totals = await BookTotals.Read(db, companyId, bills, ct);
            if (totals.Total == 0) return Results.BadRequest("Không có hóa đơn để xuất.");
            if (totals.Total > 1048570 || totals.Lines > 1048571) return Results.BadRequest("Quá số dòng Excel. Hãy thu hẹp bộ lọc.");
            var selection = await (from b in bills
                                   join d in db.Documents on b.DocumentId equals d.Id
                                   where d.CompanyId == companyId && d.State == "Accepted" && d.BuyerTax == co.TaxId
                                   orderby b.Id
                                   select new { d.Digest, d.Parser, b.Currency, b.Gross, b.Number, b.IssueDate, b.SellerTaxId, b.Template, b.Series }).ToListAsync(ct);
            if (selection.Count != totals.Total) return Conflict();
            await tx.CommitAsync(ct);
            var groups = new Dictionary<string, List<ExcelInvoice>>();
            foreach (var row in selection)
            {
                var bytes = await ledger.Original(companyId, row.Digest, ct);
                var parsed = bytes == null ? null : ParsedBill.Read(bytes, co.TaxId, row.Parser == ParsedBill.ConfirmedVnd);
                if (parsed?.Bill is not ExcelInvoice bill || parsed.Currency != row.Currency || bill.Total != row.Gross ||
                   bill.Date != row.IssueDate || bill.Number != row.Number || bill.SellerTax != row.SellerTaxId || bill.Series != row.Template + row.Series)
                    return Results.Conflict("XML thiếu, sai mã băm hoặc không khớp sổ. Đã dừng xuất để kiểm tra.");
                if (!groups.TryGetValue(row.Currency, out var list)) groups[row.Currency] = list = [];
                list.Add(bill);
            }
            if (groups.Values.Sum(g => g.Sum(x => x.Items.Length)) != totals.Lines) return Conflict();
            foreach (var t in totals.Amounts)
            {
                var group = groups[t.Currency];
                if (group.Count != t.Count || group.Sum(x => x.Total) != t.Gross ||
                   (t.Net != null && group.Sum(x => x.Net) != t.Net) || (t.Vat != null && group.Sum(x => x.Vat) != t.Vat)) return Conflict();
            }
            var name = $"MTL-{co.TaxId}-{totals.Total}HD";
            var file = groups.Count > 1 ? name + ".zip" : name + "-" + groups.Keys.Single() + ".xlsx";
            var buffer = BuildFile(name, groups, ct);
            var job = new ExportJob
            {
                ActorId = c.Actor().Id,
                CompanyId = companyId,
                Scope = input.Scope,
                MailboxId = f.MailboxId,
                Criteria = f.Criteria(),
                Stamp = input.Stamp,
                Bills = totals.Total,
                Lines = totals.Lines,
                Filename = file,
                Digest = Mail.Hash(buffer)
            };
            c.Target(job.Id);
            c.Items["operation"] = $"{job.Scope} {job.Bills}HD {job.Lines}HH {job.Criteria}";
            // Generate outside the administration lock. Publish under the same lock
            // as revocations so a removed and re-granted membership cannot revive a report.
            var path = ExportFiles.PathOf(job.Id);
            var published = false;
            try
            {
                await File.WriteAllBytesAsync(path, buffer, ct);
                await using var publication = await db.Database.BeginTransactionAsync(ct);
                await db.LockAccessAsync();
                db.ChangeTracker.Clear();
                var current = await Security.Current(db, Guid.Parse(c.User.FindFirst("sid")!.Value));
                if (current == null || current.Id != actor.Id) return Results.Unauthorized();
                if (current.SystemRole != actor.SystemRole || (!current.IsSystemAdmin && await GrantVersion() != grant))
                    return Deny();
                db.Exports.Add(job);
                db.Events.Add(Security.Log(c, 200));
                await db.SaveChangesAsync(ct);
                await publication.CommitAsync(ct);
                published = true;
                c.Items["audited"] = true;
                return Results.Ok(new { job.Id, job.Filename, job.Bills, job.Lines, job.Expires, totals.Amounts });
            }
            finally { if (!published) File.Delete(path); }
        }
        finally { Writers.Release(); }
    }

    static byte[] BuildFile(string name, Dictionary<string, List<ExcelInvoice>> groups, CancellationToken ct)
    {
        var temp = Path.Combine(ExportFiles.Folder, Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using var stream = new MemoryStream();
            using (var zip = groups.Count > 1 ? new ZipArchive(stream, ZipArchiveMode.Create, true) : null)
            {
                foreach (var (currency, rows) in groups.OrderBy(x => x.Key))
                {
                    ct.ThrowIfCancellationRequested();
                    InvoiceWorkbook.Write(temp, InvoiceWorkbook.Sorted(rows), ct);
                    if (zip == null) return File.ReadAllBytes(temp);
                    zip.CreateEntryFromFile(temp, name + "-" + currency + ".xlsx", CompressionLevel.NoCompression);
                    File.Delete(temp);
                }
            }
            return stream.ToArray();
        }
        finally { File.Delete(temp); }
    }

    // Bundle only reports already validated by Export for this user. The v2 transaction
    // serializes the final read with revocation. Do not mix tax IDs or currencies.
    static async Task<IResult> Bundle(Guid[] ids, HttpContext c, InvoiceDb db, CancellationToken ct)
    {
        if (!c.Actor().IsSystemAdmin) return Deny();
        if (ids.Length is < 1 or > 30) return Results.BadRequest();
        var jobs = await db.Exports.AsNoTracking().Where(e => ids.Contains(e.Id) &&
            e.ActorId == c.Actor().Id && e.Scope == "company" && e.Expires > DateTimeOffset.UtcNow).ToArrayAsync(ct);
        if (jobs.Select(j => j.CompanyId).Distinct().Count() != ids.Length) return Results.NotFound();
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            foreach (var job in jobs)
            {
                try
                {
                    var path = ExportFiles.PathOf(job.Id);
                    if (new FileInfo(path).Length + buffer.Length > 64L*1024*1024) return Results.BadRequest();
                    var data = await File.ReadAllBytesAsync(path, ct);
                    if (Mail.Hash(data) != job.Digest) return Conflict();
                    if (job.Filename.EndsWith(".zip"))
                    {
                        using var source = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
                        foreach (var entry in source.Entries)
                        {
                            using var input = entry.Open();
                            using var target = zip.CreateEntry(entry.Name, CompressionLevel.NoCompression).Open();
                            await input.CopyToAsync(target, ct);
                        }
                    }
                    else
                    {
                        using var target = zip.CreateEntry(job.Filename, CompressionLevel.NoCompression).Open();
                        await target.WriteAsync(data, ct);
                    }
                }
                catch (IOException) { return Results.StatusCode(410); }
            }
        }
        c.Items["operation"] = $"{ids.Length} companies";
        return Results.File(buffer.ToArray(), "application/zip", "MTL-Invoice.zip");
    }

    static async Task<IResult> Download(Guid companyId, Guid id, HttpContext c, InvoiceDb db, CancellationToken ct)
    {
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!CanEdit(co)) return Deny();
        c.Scope(companyId); c.Target(id);
        var job = await db.Exports.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id && j.CompanyId == companyId && j.ActorId == c.Actor().Id, ct);
        if (job == null) return Results.NotFound();
        if (job.Expires <= DateTimeOffset.UtcNow) return Results.StatusCode(410);
        byte[] data;
        try { data = await File.ReadAllBytesAsync(ExportFiles.PathOf(job.Id), ct); }
        catch (IOException) { return Results.StatusCode(410); }
        if (Mail.Hash(data) != job.Digest) return Results.Conflict("Mã băm tệp xuất không khớp.");
        return Results.File(data, job.Filename.EndsWith(".zip") ? "application/zip" : Sheet, job.Filename);
    }
}

// The workbooks are short-lived and never part of the Web root, backups or legacy archive.
internal sealed class ExportFiles(ILogger<ExportFiles> log) : BackgroundService
{
    public static readonly string Folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mtl-exports")).FullName;
    public static string PathOf(Guid id) => Path.Combine(Folder, id.ToString("N") + ".report");
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                foreach (var file in new DirectoryInfo(Folder).EnumerateFiles())
                {
                    if (file.LastWriteTimeUtc < DateTime.UtcNow.AddMinutes(-11) && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out _))
                        file.Delete();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogWarning("Export cleanup deferred"); }
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }
}
