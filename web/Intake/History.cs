using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record MapSource(string Source, Guid CompanyId, string TaxId, string Revision);
internal sealed record Transfer(string Source, string Revision, Guid? CompanyId, bool Confirm);
internal sealed record SourceInfo(string Name, string[] Hashes, string? Problem, string Workbook);
internal sealed record Inventory(Dictionary<string, string> Files, List<SourceInfo> Sources,
    int Physical, int Unsupported, string Revision)
{
    public const string Unknown = "(unassigned)";
    static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    static string Workbook(string root, string name)
    {
        var index = Path.Combine(root, $".mtl-excel-{name}.json");
        var file = Path.Combine(root, $"Hóa đơn - {name}.xlsx");
        if (!File.Exists(file) || !File.Exists(index)) return "Chưa đối chiếu";
        if ((File.GetAttributes(index) & FileAttributes.ReparsePoint) != 0 ||
           (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 || new FileInfo(index).Length > 65536) return "Cần kiểm tra";
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(index));
            return doc.RootElement.TryGetProperty("FileHash", out var hash) &&
                hash.GetString() == Digest(file) ? "Khớp SHA-256" : "Khác SHA-256";
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return "Lỗi chỉ mục Excel"; }
    }

    // Only the operator-mounted copy is accepted. No client-provided file paths.
    public static Inventory? Read(CancellationToken ct)
    {
        const string root = "/history";
        if (!Directory.Exists(root)) return null;
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint,
            RecurseSubdirectories = true,
            MatchCasing = MatchCasing.CaseInsensitive
        };
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var sources = new List<SourceInfo>();
        var manifest = new List<string>();
        int physical = 0, unsupported = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*.xml", options).Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            physical++;
            var relative = Path.GetRelativePath(root, path);
            var digest = Digest(path);
            manifest.Add(relative + "|" + digest);
            if (!Regex.IsMatch(relative, @"\A(?:[0-9]{4}/(?:0[1-9]|1[012])/)?[^/]+\.xml\z", RegexOptions.IgnoreCase) ||
                new FileInfo(path).Length > 16 * 1024 * 1024) { unsupported++; continue; }
            files.TryAdd(digest, path);
        }
        options.RecurseSubdirectories = false;
        var claimed = new HashSet<string>();
        foreach (var path in Directory.EnumerateFiles(root, ".mtl-inbox-*.json", options).Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path)[".mtl-inbox-".Length..^5];
            manifest.Add(name + "|" + Digest(path));
            if (!Regex.IsMatch(name, @"\A(?:[a-z0-9._+-]+@[a-z0-9.-]+|inbox-[0-9A-F]{24})\z") || name.Length > 110 ||
                sources.Any(x => x.Name == name)) { unsupported++; continue; }
            try
            {
                if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new JsonException();
                var hashes = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(path)) ?? throw new JsonException();
                if (hashes.Any(x => x == null || !Regex.IsMatch(x, @"\A[0-9A-F]{64}\z"))) throw new JsonException();
                claimed.UnionWith(hashes);
                sources.Add(new(name, hashes.Distinct().Order().ToArray(), null, Workbook(root, name)));
            }
            catch (JsonException) { sources.Add(new(name, [], "Chỉ mục không hợp lệ.", "Chưa đối chiếu")); }
        }
        sources.Add(new(Unknown, files.Keys.Except(claimed).Order().ToArray(), null, "Không có nguồn"));
        return new(files, sources, physical, unsupported, Mail.Hash(JsonSerializer.SerializeToUtf8Bytes(manifest)));
    }

    public byte[]? Bytes(string digest)
    {
        if (!Files.TryGetValue(digest, out var path)) return null;
        var info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 16 * 1024 * 1024) throw new InvalidDataException();
        var data = File.ReadAllBytes(path);
        if (Mail.Hash(data) != digest) throw new InvalidDataException();
        return data;
    }
}

internal static class History
{
    static string IssueId(string source, string hash) => Ledger.Key("source:" + source + ":" + hash);
    public static void MapHistory(this RouteGroupBuilder admin)
    {
        var history = admin.MapGroup("/history");
        history.MapGet("", async (InvoiceDb db, CancellationToken ct) =>
        {
            var inv = Inventory.Read(ct);
            if (inv == null) return Results.Ok(new { mounted = false });
            var maps = await db.HistoryMaps.AsNoTracking().ToDictionaryAsync(m => m.Source, ct);
            return Results.Ok(new
            {
                mounted = true,
                inv.Revision,
                inv.Physical,
                inv.Unsupported,
                unique = inv.Files.Count,
                sources = inv.Sources.Select(s => new
                {
                    s.Name,
                    count = s.Hashes.Length,
                    s.Problem,
                    s.Workbook,
                    missing = s.Hashes.Count(h => !inv.Files.ContainsKey(h)),
                    mapping = maps.GetValueOrDefault(s.Name)
                })
            });
        });
        history.MapPost("/map", async (InvoiceDb db, MapSource input, HttpContext c, CancellationToken ct) =>
        {
            var inv = Inventory.Read(ct);
            var co = await db.Companies.FindAsync(input.CompanyId);
            if (co == null || inv == null) return Results.NotFound();
            if (inv.Revision != input.Revision) return Results.Conflict("Bản sao đã thay đổi. Xem lại trước khi duyệt.");
            if (co.TaxId != input.TaxId || input.Source == Inventory.Unknown ||
                !inv.Sources.Any(s => s.Name == input.Source && s.Problem == null)) return Results.BadRequest("Kiểm tra nguồn và MST.");
            c.Scope(co.Id);
            if (await db.HistoryMaps.AnyAsync(m => m.Source == input.Source, ct))
                return Results.Conflict("Nguồn đã xác nhận. Không chuyển quyền sở hữu lịch sử.");
            var row = new HistoryMap
            {
                CompanyId = co.Id,
                Source = input.Source,
                TaxId = co.TaxId,
                ApprovedAt = DateTimeOffset.UtcNow,
                ApprovedBy = c.Actor().Id
            };
            db.HistoryMaps.Add(row); c.Target(row.Id);
            return Results.Ok(new { row.Id });
        });
        history.MapGet("/preview", Preview);
        history.MapPost("/import", Import);
    }

    sealed record Entry(string Hash, string State, string Reason, string? Month = null, string? Currency = null,
        decimal? Net = null, decimal? Vat = null, decimal? Gross = null, int Items = 0, string? BusinessKey = null, bool Difference = false);
    static object[] Totals(IEnumerable<Entry> entries) =>
        entries.Where(x => x.State == "Accepted").GroupBy(x => new { x.Month, x.Currency })
            .OrderBy(x => x.Key.Month).ThenBy(x => x.Key.Currency).Select(g => (object)new
            {
                g.Key.Month,
                g.Key.Currency,
                bills = g.Count(),
                items = g.Sum(x => x.Items),
                net = g.All(x => x.Net != null) ? g.Sum(x => x.Net) : null,
                vat = g.All(x => x.Vat != null) ? g.Sum(x => x.Vat) : null,
                gross = g.Sum(x => x.Gross),
                differences = g.Count(x => x.Difference)
            }).ToArray();

    static async Task<List<Entry>> Actual(InvoiceDb db, Guid company, Guid? map, CancellationToken ct)
    {
        var data = await (from i in db.Invoices.AsNoTracking()
                          join d in db.Documents on i.DocumentId equals d.Id
                          where i.CompanyId == company && (map == null || db.Receipts.Any(x => x.MapId == map && x.DocumentId == d.Id))
                          select new
                          {
                              d.Digest,
                              i.Suspect,
                              i.IssueDate,
                              i.Currency,
                              i.Net,
                              i.Vat,
                              i.Gross,
                              i.ArithmeticWarning,
                              i.BusinessKey,
                              lines = db.InvoiceItems.Count(l => l.InvoiceId == i.Id)
                          }).ToListAsync(ct);
        return data.Select(i => new Entry(i.Digest, i.Suspect ? "Suspect" : "Accepted", "", i.IssueDate.ToString("yyyy-MM"),
            i.Currency, i.Net, i.Vat, i.Gross, i.lines, i.BusinessKey, i.ArithmeticWarning)).ToList();
    }

    static async Task<Dictionary<string, string?>> Stored(HistoryMap map, InvoiceDb db, Ledger ledger, CancellationToken ct)
    {
        var receipts = await (from r in db.Receipts
                              join d in db.Documents on r.DocumentId equals d.Id
                              where r.MapId == map.Id && r.CompanyId == map.CompanyId
                              select d.Digest).Distinct().ToListAsync(ct);
        var result = new Dictionary<string, string?>();
        foreach (var hash in receipts)
        {
            ct.ThrowIfCancellationRequested();
            result[hash] = ledger.Verify(map.CompanyId, hash);
        }
        return result;
    }

    static async Task<IResult> Preview(string source, Guid? companyId, InvoiceDb db, Ledger ledger, CancellationToken ct)
    {
        var inv = Inventory.Read(ct);
        var part = inv?.Sources.SingleOrDefault(s => s.Name == source);
        if (inv == null || part == null) return Results.NotFound();
        var map = await db.HistoryMaps.SingleOrDefaultAsync(x => x.Source == source, ct);
        var owner = map?.CompanyId ?? companyId;
        var co = owner == null || source == Inventory.Unknown ? null : await db.Companies.FindAsync(owner.Value);
        var confirmed = await db.Documents.Where(d => d.CompanyId == owner && d.State == "Accepted" &&
            d.Parser == ParsedBill.ConfirmedVnd).Select(d => d.Digest).ToHashSetAsync(ct);
        var rows = new List<Entry>();
        foreach (var hash in part.Hashes)
        {
            ct.ThrowIfCancellationRequested();
            var data = inv.Bytes(hash);
            if (data == null) { rows.Add(new(hash, "Missing", "Thiếu tệp hoặc sai SHA-256.")); continue; }
            if (co == null) { rows.Add(new(hash, "Unassigned", "Chưa xác nhận công ty.")); continue; }
            var parsed = ParsedBill.Read(data, co.TaxId, confirmed.Contains(hash));
            var bill = parsed.Bill;
            rows.Add(new(hash, parsed.State, parsed.Reason, bill?.Date.ToString("yyyy-MM"), parsed.Currency,
                bill?.Net, bill?.Vat, bill?.Total, bill?.Items.Length ?? 0, parsed.BusinessKey, parsed.Mismatch));
        }
        List<Entry> all = co == null ? [] : await Actual(db, co.Id, null, ct);
        List<Entry> actual = map == null ? [] : await Actual(db, map.CompanyId, map.Id, ct);
        Dictionary<string, string?> stored = map == null ? [] : await Stored(map, db, ledger, ct);
        var conflicts = all.Concat(rows).Where(x => !string.IsNullOrEmpty(x.BusinessKey)).GroupBy(x => x.BusinessKey)
            .Where(g => g.Select(x => x.Hash).Distinct().Count() > 1).Select(g => g.Key).ToHashSet();
        var projected = rows.Select(x => conflicts.Contains(x.BusinessKey) ? x with { State = "Suspect", Reason = "Trùng khóa nghiệp vụ, khác SHA-256." } : x).ToArray();
        var expected = projected.Where(x => x.State == "Accepted").Select(x => x.Hash).ToHashSet();
        var current = actual.Where(x => x.State == "Accepted").Select(x => x.Hash).ToHashSet();
        return Results.Ok(new
        {
            inv.Revision,
            source,
            part.Problem,
            part.Workbook,
            mapping = map,
            companyId = co?.Id,
            proposed = Totals(projected),
            imported = Totals(actual),
            company = Totals(all),
            storageIssues = stored.Where(x => x.Value != null).Select(x => new { hash = x.Key, reason = x.Value }),
            missing = expected.Except(current),
            extra = current.Except(expected),
            rows = projected.Select(x => new { x.Hash, x.State, x.Reason, x.Difference })
        });
    }

    // Receipts and unresolved records are durable checkpoints. Each call commits at most 25 entries.
    static async Task<IResult> Import(Transfer input, HttpContext c, InvoiceDb db, Ledger ledger, CancellationToken ct)
    {
        var inv = Inventory.Read(ct);
        var part = inv?.Sources.SingleOrDefault(x => x.Name == input.Source);
        if (inv == null || part == null) return Results.NotFound();
        if (!input.Confirm || inv.Revision != input.Revision || part.Problem != null)
            return Results.Conflict("Cần bản sao ổn định và chỉ mục hợp lệ. Chạy lại bước xem trước.");
        var map = await db.HistoryMaps.SingleOrDefaultAsync(m => m.Source == input.Source, ct);
        if (map?.CompanyId != input.CompanyId) return Results.Conflict("Công ty khác với ánh xạ đã duyệt.");
        Company? co = null;
        var complete = new HashSet<string>();
        if (map != null)
        {
            c.Scope(map.CompanyId); c.Target(map.Id);
            co = await db.Companies.SingleAsync(x => x.Id == map.CompanyId, ct);
            await ledger.LockAsync(co.Id, ct);
            var stored = await Stored(map, db, ledger, ct);
            if (stored.Values.Contains("Corrupt"))
                return Results.Conflict("XML trong kho đích sai mã băm hoặc không đọc được. Dừng nhập để kiểm tra bản sao lưu.");
            complete = stored.Where(x => x.Value == null).Select(x => x.Key).ToHashSet();
        }
        var issues = await db.Quarantine.Where(q => q.Source == part.Name && q.ResolvedAt == null && q.DocumentId == null)
            .ToDictionaryAsync(q => q.Evidence, ct);
        int processed = 0, remaining = 0;
        foreach (var hash in part.Hashes)
        {
            ct.ThrowIfCancellationRequested();
            var key = IssueId(part.Name, hash);
            var issue = issues.GetValueOrDefault(key);
            var present = inv.Files.ContainsKey(hash);
            if (complete.Contains(hash) && present && issue == null) continue;
            if (issue != null && (!present || map == null) && issue.CompanyId == map?.CompanyId) continue;
            if (processed == 25) { remaining++; continue; }
            processed++;
            var data = inv.Bytes(hash);
            if (map == null || data == null)
            {
                if (data != null) ledger.Keep(null, hash, data);
                if (issue == null)
                {
                    issue = await db.Quarantine.SingleOrDefaultAsync(q => q.Evidence == key, ct);
                    if (issue == null)
                    {
                        issue = new Quarantine { Digest = hash, Source = part.Name, Evidence = key, CreatedAt = DateTimeOffset.UtcNow };
                        db.Quarantine.Add(issue);
                    }
                }
                issue.ResolvedAt = null;
                issue.CompanyId = map?.CompanyId;
                issue.Reason = data == null ? "Chỉ mục thiếu XML hoặc sai SHA-256." : "Chưa xác định công ty của nguồn cũ.";
                continue;
            }
            if (issue != null) issue.ResolvedAt = DateTimeOffset.UtcNow;
            await ledger.AddAsync(co!, data, Ledger.HistoryEvidence(map.Id, hash), "Chỉ mục cũ", null, map, ct);
        }
        return Results.Ok(new { processed, remaining });
    }
}
