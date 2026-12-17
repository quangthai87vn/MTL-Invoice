using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MTLInvoice;

public sealed record MailboxReport(string Account, int Scanned, WorkbookResult Excel);

public static partial class InvoiceWorkbook
{
    // Use the Thunderbird account, never a sender or an address taken from the XML.
    static string AccountKey(string account)
    {
        var key = account.Trim().ToLowerInvariant();
        if (Regex.IsMatch(key, @"\A[a-z0-9._+-]+@[a-z0-9.-]+\z") && key.Length <= 110) return key;
        return "inbox-" + Mail.Hash(Encoding.UTF8.GetBytes(key))[..24];
    }

    public static string WorkbookName(string account) =>
        account == "" ? FileName : $"Hóa đơn - {AccountKey(account)}.xlsx";

    // Keep receipt history independently of the current scan date and workbook locks.
    // Only content hashes are stored here. A single XML may belong to several inboxes.
    static HashSet<string> Membership(string folder, string account, IEnumerable<string> received)
    {
        var path = Path.Combine(folder, $".mtl-inbox-{AccountKey(account)}.json");
        var known = new HashSet<string>(StringComparer.Ordinal);
        bool exists = File.Exists(path);
        if (exists)
        {
            var saved = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(path)) ?? throw new JsonException();
            foreach (var digest in saved)
            {
                if (digest == null || !Regex.IsMatch(digest, @"\A[0-9A-F]{64}\z")) throw new JsonException();
                known.Add(digest);
            }
        }
        var previous = known.Count;
        known.UnionWith(received);
        if (!exists || previous != known.Count)
            Store.WriteJson(path, known.Order(StringComparer.Ordinal).ToArray());
        return known;
    }

    internal static (WorkbookResult Total, MailboxReport[] Mailboxes) UpdateAll(
        string folder, IReadOnlyDictionary<string, int> scanned, IEnumerable<Outcome> outcomes, CancellationToken ct)
    {
        var received = outcomes.Where(x => x.File != null)
            .SelectMany(x => x.Receipts.Select(r => (r.Account, x.File!.Digest)))
            .ToLookup(x => x.Account, x => x.Digest, StringComparer.OrdinalIgnoreCase);
        var archive = ReadArchive(folder, ct, out var skipped);
        WorkbookResult WriteOne(string account)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                if (account == "") return SaveManaged(folder, "", archive.Values, skipped, ct);
                var known = Membership(folder, account, received[account]);
                var here = archive.Where(x => known.Contains(x.Key)).Select(x => x.Value).ToArray();
                return SaveManaged(folder, account, here, known.Count - here.Length, ct);
            }
            catch (JsonException)
            {
                return new(0, false, "Không đọc được chỉ mục hộp thư. Đã giữ nguyên bảng hiện có.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
            {
                return new(0, false, "Chưa cập nhật được Excel. Đóng tệp, kiểm tra quyền ghi và quét lại.");
            }
        }

        var reports = scanned.Select(pair => new MailboxReport(pair.Key, pair.Value, WriteOne(pair.Key))).ToArray();
        return (WriteOne(""), reports);
    }
}
