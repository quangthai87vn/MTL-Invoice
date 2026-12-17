using MimeKit;
using Microsoft.Playwright;

namespace MTLInvoice;

public sealed record Options(string Output, DateTime From, [property: System.Text.Json.Serialization.JsonPropertyName("MisaEnabled")] bool PortalsEnabled = true, bool Auto = true, string[]? Accounts = null)
{
    // null follows the current Thunderbird profile(s), including accounts added later.
    public Inbox[] SelectInboxes(IEnumerable<Inbox> found) => found
        .Where(i => Accounts == null || Accounts.Contains(i.Account, StringComparer.OrdinalIgnoreCase))
        .DistinctBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
        .OrderBy(i => i.Account, StringComparer.OrdinalIgnoreCase).ToArray();
    public bool MisaOnly { get; init; }
    public static readonly DateTime First = new(2026, 1, 1);
    public static Options Default => new(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Hoa don XML")), First);
}
public record Update(string Message, Outcome? Row = null, int Scanned = 0, int Links = 0, int Processed = 0);
public record Summary(int Scanned, int Unreadable, int Links, int Created, int Saved, int Reviews, WorkbookResult Excel,
    int InboxCount, string[] Missing, MailboxReport[] Mailboxes);

public interface IInboxReader
{
    Task<Scan> ReadAsync(Inbox box, Options options, Store store, Action<Letter, Saved, bool> received,
        Action<Letter, string> review, CancellationToken ct);
}

public sealed class Sync(IInboxReader? reader = null)
{
    readonly Dictionary<string, DateTime> _retryAfter = new();
    public async Task<Summary> RunAsync(IEnumerable<Inbox> available, Options options, bool manual, Action<Update> progress, CancellationToken ct)
    {
        var inboxes = options.SelectInboxes(available);
        if (inboxes.Length == 0) throw new InvalidOperationException("Chưa chọn hộp thư khả dụng.");
        var missing = (options.Accounts ?? []).Except(inboxes.Select(i => i.Account), StringComparer.OrdinalIgnoreCase).ToList();
        var store = new Store(options.Output);
        var displayed = new Dictionary<string, Outcome>();
        var reviews = new List<Outcome>();
        int created = 0;
        void Review(Letter mail, string reason, Portal? portal = null, IEnumerable<Letter>? copies = null)
        {
            var row = new Outcome(mail, portal?.Name ?? mail.Domain, null, reason, Link: portal?.Url);
            if (copies != null) foreach (var copy in copies) row.Receipts.Add(new(copy.Account, row.Source));
            reviews.Add(row);
        }
        void Success(Letter mail, string source, Saved file, bool fresh, IEnumerable<Letter>? copies = null)
        {
            if (!displayed.TryGetValue(file.Digest, out var row))
            {
                ExcelInvoice? data = null;
                try { data = ExcelInvoice.Read(File.ReadAllBytes(Path.Combine(store.Root, file.Relative))); }
                catch (Exception e) when (e is FormatException or OverflowException) { }
                displayed.Add(file.Digest, row = new(mail, source, file, file.Relative, fresh) { Data = data });
                if (fresh) created++;
            }
            row.Receipts.Add(new(mail.Account, source));
            if (copies != null) foreach (var copy in copies) row.Receipts.Add(new(copy.Account, source));
        }
        bool writing = false;
        bool Attachment(Letter mail, MimePart part)
        {
            List<(Invoice Bill, byte[] Bytes)> invoices;
            try { invoices = Invoice.Unpack(Invoice.Decode(part)); }
            catch (Exception e) when (e is InvalidDataException or FormatException or NotSupportedException) { return false; }
            foreach (var item in invoices)
            {
                writing = true;
                var (file, fresh) = store.Save(item.Bill, item.Bytes, mail.Date);
                Success(mail, "Đính kèm", file, fresh);
                writing = false;
            }
            return invoices.Count > 0;
        }
        var pending = new List<Request>();
        var scannedByAccount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int scanned = 0, unreadable = 0, read = 0, current = 0;
        foreach (var box in inboxes)
        {
            ct.ThrowIfCancellationRequested();
            progress(new($"Đang đọc {box.Account}   ·   Hộp thư {++current}/{inboxes.Length}", Scanned: scanned));
            try
            {
                var scan = reader == null
                    ? Mail.Read(box.Path, options.From, null, Attachment, (l, s) => Review(l, s), ct, box.Account)
                    : await reader.ReadAsync(box, options, store, (l, f, fresh) => Success(l, "Đính kèm", f, fresh),
                        (l, s) => Review(l, s), ct);
                scanned += scan.Count;
                scannedByAccount[box.Account] = scannedByAccount.GetValueOrDefault(box.Account) + scan.Count;
                unreadable += scan.Unreadable;
                pending.AddRange(scan.Pending);
                read++;
            }
            catch (Exception e) when (!writing && (e is IOException or UnauthorizedAccessException))
            { missing.Add(box.Account); }
        }
        var requests = pending.OrderByDescending(x => x.Letter.Date).GroupBy(x => x.Key).ToArray();
        int done = 0, count = requests.Length;
        progress(new("Đang đối chiếu các tệp đã lưu…", null, scanned, count));
        await using var browser = new PortalBrowser();
        foreach (var group in requests)
        {
            ct.ThrowIfCancellationRequested();
            var item = group.First();
            var copies = group.Select(request => request.Letter);
            var portal = item.Source;
            var letter = item.Letter;
            var prior = store.Cached(item);
            if (prior.Length != 0)
            {
                foreach (var saved in prior) Success(letter, portal.Name, saved, false, copies);
            }
            else if (!options.PortalsEnabled) Review(letter, "Đang tắt tải qua liên kết.", portal, copies);
            else if (options.MisaOnly && portal.Name != "MISA") Review(letter, "Chỉ bật liên kết MISA.", portal, copies);
            else if (!manual && _retryAfter.GetValueOrDefault(item.Key) > DateTime.UtcNow)
                Review(letter, "Đã hẹn thử lại. Chọn Quét ngay để thử sớm hơn.", portal, copies);
            else
            {
                progress(new($"Đang tải {portal.Name}   {done + 1}/{count}   •   Thư ngày {letter.Date:dd/MM/yyyy}", null, scanned, count, done));
                try
                {
                    var docs = Invoice.Unpack(await browser.GetAsync(portal, ct));
                    if (docs.Count == 0) throw new InvalidDataException();
                    var files = new List<Saved>();
                    foreach (var doc in docs)
                    {
                        var (file, fresh) = store.Save(doc.Bill, doc.Bytes, letter.Date);
                        Success(letter, portal.Name, file, fresh, copies);
                        files.Add(file);
                    }
                    store.Record(item, files.ToArray());
                    _retryAfter.Remove(item.Key);
                }
                catch (Exception e) when (e is PlaywrightException or TimeoutException or InvalidDataException or NotSupportedException)
                {
                    ct.ThrowIfCancellationRequested();
                    _retryAfter[item.Key] = DateTime.UtcNow.AddHours(1);
                    Review(letter, e switch
                    {
                        InvalidDataException => $"{portal.Name} chưa trả về XML hóa đơn hợp lệ.",
                        _ when browser.Step.StartsWith("Mở") => OperatingSystem.IsWindows()
                            ? "Không mở được Microsoft Edge. Kiểm tra cài đặt Edge." : "Không mở được Chromium. Kiểm tra cấu hình Docker.",
                        _ => $"Chưa hoàn tất bước “{browser.Step}”. Kiểm tra mạng hoặc mở tra cứu thủ công."
                    }, portal, copies);
                }
            }
            done++;
        }
        ct.ThrowIfCancellationRequested();
        foreach (var row in displayed.Values.Concat(reviews)) progress(new("", row));
        progress(new("Đang cập nhật Excel riêng cho từng hộp thư…", null, scanned, count, done));
        WorkbookResult excel;
        MailboxReport[] reports;
        try { (excel, reports) = InvoiceWorkbook.UpdateAll(store.Root, scannedByAccount, displayed.Values, ct); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        {
            excel = new(0, false, "Chưa cập nhật được Excel. Đóng tệp, kiểm tra quyền ghi và quét lại.");
            reports = [];
        }
        return new(scanned, unreadable, count, created, displayed.Count, reviews.Count, excel, read, missing.ToArray(), reports);
    }
}
