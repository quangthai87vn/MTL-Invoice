using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MTLInvoice;

public record WorkbookResult(int Count, bool Updated, string? Warning = null, int ItemCount = 0);

internal record ExcelInvoice(DateOnly Date, string Number, string Series, string Seller, string SellerTax,
    string Buyer, string BuyerTax, decimal? Net, decimal? Vat, decimal? Paid)
{
    public InvoiceLine[] Items { get; init; } = [];
    public bool Calculated => Net.HasValue && Vat.HasValue && (Paid == null || Paid == Net + Vat);
    public decimal? Total => Calculated ? Net + Vat : Paid;

    // TDiep has its own TTChung. Only the header inside DLHDon describes the invoice.
    public static ExcelInvoice? Read(byte[] bytes)
    {
        var root = Invoice.ReadXml(bytes);
        if (root == null) return null;
        var data = root.DescendantsAndSelf().FirstOrDefault(x => x.Name.LocalName == "DLHDon");
        static XElement? Child(XElement? parent, string key) =>
            parent?.Elements().FirstOrDefault(n => n.Name.LocalName == key);
        static string Text(XElement? parent, string key) => Child(parent, key)?.Value.Trim() ?? "";
        var header = Child(data, "TTChung");
        var body = Child(data, "NDHDon");
        var seller = Child(body, "NBan");
        var buyer = Child(body, "NMua");
        var totals = Child(body, "TToan");
        var number = Text(header, "SHDon");
        var date = Text(header, "NLap");
        if (number == "" || seller == null || !DateOnly.TryParseExact(date.Split('T')[0],
            ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued)) return null;
        decimal? Amount(string key)
        {
            var value = Text(totals, key);
            if (value == "") return null;
            return decimal.Parse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
        var name = Text(buyer, "Ten");
        return new(issued, number, Text(header, "KHMSHDon") + Text(header, "KHHDon"),
            Text(seller, "Ten"), Text(seller, "MST"), name.Length > 0 ? name : Text(buyer, "HVTNMHang"),
            Text(buyer, "MST"), Amount("TgTCThue"), Amount("TgTThue"), Amount("TgTTTBSo"))
        {
            Items = Child(body, "DSHHDVu")?.Elements().Where(e => e.Name.LocalName == "HHDVu")
                .Select(InvoiceLine.Read).ToArray() ?? []
        };
    }
}

public static partial class InvoiceWorkbook
{
    public const string FileName = "Hóa đơn.xlsx";
    static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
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

    internal static ExcelInvoice[] Sorted(IEnumerable<ExcelInvoice> rows) => rows.OrderBy(row => row.Date)
        .ThenBy(row => row.Number.PadLeft(12, '0'), StringComparer.Ordinal)
        .ThenBy(row => row.Series, StringComparer.Ordinal)
        .ThenBy(row => row.SellerTax, StringComparer.Ordinal).ToArray();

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

    internal static void Write(string file, ExcelInvoice[] rows, CancellationToken ct, string account = "")
    {
        using var stream = typeof(InvoiceWorkbook).Assembly.GetManifestResourceStream("MTL.InvoiceTemplate.xlsx")
            ?? throw new InvalidDataException("Không tìm thấy mẫu Excel.");
        using var original = new ZipArchive(stream, ZipArchiveMode.Read);
        using var output = ZipFile.Open(file, ZipArchiveMode.Create);
        var last = Math.Max(500, 6 + rows.Length);
        var lastItem = Math.Max(5, 4 + rows.Sum(row => row.Items.Length));
        void SetTitle(XElement sheet, string title)
        {
            if (account == "") return;
            var cell = sheet.Element(X + "sheetData")!.Element(X + "row")!.Element(X + "c")!;
            cell.SetAttributeValue("t", "inlineStr");
            cell.ReplaceNodes(new XElement(X + "is", new XElement(X + "t", $"{title}    ·    {account}")));
        }
        foreach (var part in original.Entries)
        {
            using var input = part.Open();
            using var target = output.CreateEntry(part.FullName).Open();
            switch (part.FullName)
            {
                case "xl/workbook.xml":
                    var book = XDocument.Load(input);
                    var calc = book.Root!.Element(X + "calcPr")!;
                    calc.SetAttributeValue("calcMode", "autoNoTable");
                    calc.SetAttributeValue("iterate", 1);
                    calc.SetAttributeValue("iterateCount", 100);
                    calc.SetAttributeValue("iterateDelta", "0.001");
                    calc.SetAttributeValue("fullCalcOnLoad", 1);
                    XElement FilterName(int sheetId, string range) => new(X + "definedName",
                        new XAttribute("name", "_xlnm._FilterDatabase"), new XAttribute("localSheetId", sheetId),
                        new XAttribute("hidden", 1), range);
                    calc.AddBeforeSelf(new XElement(X + "definedNames",
                        FilterName(0, $"'Hóa đơn'!$A$6:$J${last}"),
                        FilterName(1, $"'Hàng hóa'!$A$4:$J${lastItem}")));
                    book.Save(target, SaveOptions.DisableFormatting);
                    break;
                case "xl/worksheets/sheet1.xml":
                    var sheet = XDocument.Load(input);
                    SetTitle(sheet.Root!, "HÓA ĐƠN ĐẦU VÀO");
                    Populate(sheet.Root!, rows, last, ct);
                    sheet.Save(target, SaveOptions.DisableFormatting);
                    break;
                case "xl/worksheets/sheet2.xml":
                    var goods = XDocument.Load(input);
                    SetTitle(goods.Root!, "CHI TIẾT HÀNG HÓA, DỊCH VỤ");
                    PopulateItems(goods.Root!, rows, lastItem, ct);
                    goods.Save(target, SaveOptions.DisableFormatting);
                    break;
                default:
                    input.CopyTo(target);
                    break;
            }
        }
    }

    static void Populate(XElement sheet, ExcelInvoice[] rows, int last, CancellationToken ct)
    {
        var views = sheet.Element(X + "sheetViews")!;
        views.Element(X + "sheetView")!.SetAttributeValue("zoomScale", 85);
        sheet.Element(X + "dimension")?.Remove();
        views.AddBeforeSelf(new XElement(X + "dimension", new XAttribute("ref", $"A1:J{rows.Length+6}")));
        sheet.Element(X + "autoFilter")!.SetAttributeValue("ref", $"A6:J{last}");
        var data = sheet.Element(X + "sheetData")!;
        var templateRows = data.Elements(X + "row").Skip(6).ToList();
        templateRows.Remove();
        void Summary(string address, string formula, decimal value)
        {
            var cell = data.Descendants(X + "c").Single(c => (string?)c.Attribute("r") == address);
            cell.SetAttributeValue("t", "n");
            cell.ReplaceNodes(new XElement(X + "f", formula), new XElement(X + "v", value));
        }
        Summary("C4", $"COUNTA(A7:A{last})", rows.Length);
        Summary("F4", $"SUM(H7:H{last})", rows.Sum(r => r.Net ?? 0));
        Summary("H4", $"SUM(I7:I{last})", rows.Sum(r => r.Vat ?? 0));
        Summary("J4", $"SUM(J7:J{last})", rows.Sum(r => r.Total ?? 0));
        for (int i = 0; i < rows.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var bill = rows[i];
            var n = i + 7;
            int lines = Math.Max(Lines(bill.Seller, 32), Lines(bill.Buyer, 28));
            var row = new DataRow(templateRows[i % 2], n, lines);
            row.Text(0, bill.Number);
            row.Text(1, bill.Series);
            row.Number(2, bill.Date.DayNumber - new DateOnly(1899, 12, 30).DayNumber);
            row.Text(3, bill.Seller);
            row.Text(4, bill.SellerTax);
            row.Text(5, bill.Buyer);
            row.Text(6, bill.BuyerTax);
            row.Number(7, bill.Net);
            row.Number(8, bill.Vat);
            if (bill.Calculated)
                row.Formula(9, $"IF(AND(H{n}=\"\",I{n}=\"\"),\"\",SUM(H{n}:I{n}))");
            row.Number(9, bill.Total);
            data.Add(row.Element);
        }
    }

    static int Lines(string value, int width)
    {
        int lines = 1, length = 0;
        foreach (var word in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (length > 0 && length + word.Length > width) { lines++; length = 0; }
            length += word.Length + 1;
        }
        return lines;
    }
}
