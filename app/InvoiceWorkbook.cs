using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MTLInvoice;

public record WorkbookResult(int Count, bool Updated, string? Warning = null, int ItemCount = 0);

internal partial record ExcelInvoice
{
    // TDiep has its own TTChung. Only the header inside DLHDon describes the invoice.
    public static ExcelInvoice? Read(byte[] bytes)
    {
        var root = Invoice.ReadXml(bytes);
        if (root == null) return null;
        var data = root.DescendantsAndSelf().FirstOrDefault(x => x.Name.LocalName == "DLHDon");
        return data == null ? null : ReadData(data);
    }
}

public static partial class InvoiceWorkbook
{
    public const string FileName = "Hóa đơn.xlsx";
    sealed record State(string DataHash, string FileHash, int Rows);

    // Scan the saved archive, including invoices older than the current email filter.
    static IEnumerable<string> Files(string folder)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(folder, "*.xml", options)) yield return file;
        foreach (var year in Directory.EnumerateDirectories(folder, "????", options))
        {
            if (!Regex.IsMatch(Path.GetFileName(year), @"^[0-9]{4}$")) continue;
            foreach (var month in Directory.EnumerateDirectories(year, "??", options))
            {
                if (!Regex.IsMatch(Path.GetFileName(month), @"^(0[1-9]|1[012])$")) continue;
                foreach (var file in Directory.EnumerateFiles(month, "*.xml", options)) yield return file;
            }
        }
    }

    internal static void Export(string path, IEnumerable<Outcome> selection)
    {
        if (!string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Hãy dùng đuôi tệp .xlsx.");
        var rows = Sorted(selection.Where(x => x.Data != null && x.File != null)
            .DistinctBy(x => x.File!.Digest).Select(x => x.Data!));
        if (rows.Length == 0) throw new InvalidDataException("Không có hóa đơn để xuất.");
        if (rows.Length > 1_048_570 || rows.Sum(x => (long)x.Items.Length) > 1_048_571)
            throw new InvalidDataException("Quá số dòng Excel cho phép. Hãy thu hẹp bộ lọc.");
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            Write(temp, rows, default);
            // A filtered copy must never replace the master or another existing file.
            File.Move(temp, path, overwrite: false);
        }
        finally { File.Delete(temp); }
    }

    static Dictionary<string, ExcelInvoice> ReadArchive(string folder, CancellationToken ct, out int skipped)
    {
        var invoices = new Dictionary<string, ExcelInvoice>();
        var hashes = new HashSet<string>();
        skipped = 0;
        foreach (var file in Files(folder))
        {
            ct.ThrowIfCancellationRequested();
            if (new FileInfo(file).Length > Invoice.PackageLimit) { skipped++; continue; }
            var bytes = File.ReadAllBytes(file);
            var digest = Mail.Hash(bytes);
            if (!hashes.Add(digest)) continue;
            try
            {
                if (ExcelInvoice.Read(bytes) is { } row) invoices.Add(digest, row);
                else skipped++;
            }
            catch (Exception e) when (e is FormatException or OverflowException) { skipped++; }
        }
        return invoices;
    }

    public static WorkbookResult Update(string folder, CancellationToken ct = default)
    {
        var archive = ReadArchive(folder, ct, out var skipped);
        return SaveManaged(folder, "", archive.Values, skipped, ct);
    }

    static WorkbookResult SaveManaged(string folder, string account, IEnumerable<ExcelInvoice> invoices, int skipped, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sorted = Sorted(invoices);
        var warnings = new List<string>();
        if (skipped > 0) warnings.Add($"{skipped} XML thiếu ngày lập hoặc không đọc được.");
        var exceptions = sorted.Count(row => !row.Calculated);
        if (exceptions > 0) warnings.Add($"{exceptions} dòng cần kiểm tra số tiền theo XML.");
        var itemCount = sorted.Sum(row => (long)row.Items.Length);
        if (itemCount > 1_048_571) throw new InvalidDataException("Quá giới hạn số dòng hàng hóa của Excel.");
        WorkbookResult Result(bool changed) => new(sorted.Length, changed, warnings.Count > 0 ? string.Join(" ", warnings) : null, (int)itemCount);
        if (sorted.Length == 0 && account == "") return Result(false);
        if (sorted.Length > 1_048_570) throw new InvalidDataException("Quá giới hạn số dòng của Excel.");

        var name = WorkbookName(account);
        var output = Path.Combine(folder, name);
        var index = Path.Combine(folder, account == "" ? ".mtl-excel.json" : $".mtl-excel-{AccountKey(account)}.json");
        // Include the workbook layout so upgrades can refresh existing archives without new mail.
        var dataHash = Mail.Hash(JsonSerializer.SerializeToUtf8Bytes(new { Layout = account == "" ? 2 : 3, Invoices = sorted }));
        State? previous = null;
        if (File.Exists(index))
        {
            try { previous = JsonSerializer.Deserialize<State>(File.ReadAllBytes(index)); }
            catch (JsonException) { }
        }
        var exists = File.Exists(output);
        if (exists && previous?.DataHash == dataHash) return Result(false);
        if (exists && previous == null)
            return new(0, false, $"Đã có {name} không do ứng dụng quản lý. Hãy đổi tên tệp đó rồi quét lại.");
        if (exists && File.Exists(Path.Combine(folder, "~$" + name)))
            throw new IOException("Excel đang mở tệp.");

        string? backup = null;
        if (exists && (previous!.Rows > sorted.Length || Mail.Hash(File.ReadAllBytes(output)) != previous.FileHash))
        {
            var dir = Directory.CreateDirectory(Path.Combine(folder, "Sao lưu Excel"));
            backup = Path.Combine(dir.FullName, $"{Path.GetFileNameWithoutExtension(name)} {DateTime.Now:yyyyMMdd-HHmmss-fff}.xlsx");
            warnings.Add("Đã giữ bản trước trong thư mục Sao lưu Excel.");
        }
        var temp = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            Write(temp, sorted, ct, account);
            var fileHash = Mail.Hash(File.ReadAllBytes(temp));
            ct.ThrowIfCancellationRequested();
            if (exists) File.Replace(temp, output, backup);
            else File.Move(temp, output);
            Store.WriteJson(index, new State(dataHash, fileHash, sorted.Length));
            return Result(true);
        }
        finally { File.Delete(temp); }
    }

}
