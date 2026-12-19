using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace MTLInvoice;

// Shared by both Windows applications and the web build. No mail, filesystem discovery or account state.
internal partial record ExcelInvoice(DateOnly Date, string Number, string Series, string Seller, string SellerTax,
    string Buyer, string BuyerTax, decimal? Net, decimal? Vat, decimal? Paid)
{
    public InvoiceLine[] Items { get; init; } = [];
    public bool Calculated => Net.HasValue && Vat.HasValue && (Paid == null || Paid == Net + Vat);
    public decimal? Total => Calculated ? Net + Vat : Paid;

    internal static ExcelInvoice? ReadData(XElement data)
    {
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
    static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    internal static ExcelInvoice[] Sorted(IEnumerable<ExcelInvoice> rows) => rows.OrderBy(row => row.Date)
        .ThenBy(row => row.Number.PadLeft(12, '0'), StringComparer.Ordinal)
        .ThenBy(row => row.Series, StringComparer.Ordinal)
        .ThenBy(row => row.SellerTax, StringComparer.Ordinal).ToArray();

    internal static void Write(string file, ExcelInvoice[] rows, CancellationToken ct, string account = "") =>
        WriteCore(file, rows, ct, account, false);

    internal static void WriteSales(string file, ExcelInvoice[] rows, CancellationToken ct) =>
        WriteCore(file, rows, ct, "", true);

    static void WriteCore(string file, ExcelInvoice[] rows, CancellationToken ct, string account, bool sales)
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
        var formats = sales ? new DecimalStyles(original) : null;
        foreach (var part in original.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (formats != null && part.FullName == DecimalStyles.Part) continue;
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
                    formats?.Apply(sheet, false);
                    sheet.Save(target, SaveOptions.DisableFormatting);
                    break;
                case "xl/worksheets/sheet2.xml":
                    var goods = XDocument.Load(input);
                    SetTitle(goods.Root!, "CHI TIẾT HÀNG HÓA, DỊCH VỤ");
                    PopulateItems(goods.Root!, rows, lastItem, ct, sales);
                    formats?.Apply(goods, true);
                    goods.Save(target, SaveOptions.DisableFormatting);
                    break;
                default:
                    input.CopyTo(target);
                    break;
            }
        }
        formats?.Save(output);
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

    // Extend only the number format of fractional cells. Keep the template's borders,
    // colors, alignment and alternating rows, including the two kinds of totals.
    sealed class DecimalStyles
    {
        internal const string Part = "xl/styles.xml";
        readonly XDocument styles;
        readonly XElement formats, cells;
        readonly Dictionary<string, int> numbers = new();
        readonly Dictionary<(int, int), int> variants = new();
        int next;

        internal DecimalStyles(ZipArchive original)
        {
            using var stream = original.GetEntry(Part)!.Open();
            styles = XDocument.Load(stream);
            formats = styles.Root!.Element(X + "numFmts")!;
            cells = styles.Root!.Element(X + "cellXfs")!;
            next = Math.Max(164, formats.Elements().Max(f => (int)f.Attribute("numFmtId")!) + 1);
        }

        internal void Apply(XDocument sheet, bool items)
        {
            foreach (var row in sheet.Root!.Element(X + "sheetData")!.Elements(X + "row"))
            foreach (var cell in row.Elements(X + "c"))
            {
                char column = cell.Attribute("r")!.Value[0];
                if (column < (items ? 'G' : 'F') || cell.Element(X + "v") is not XElement value ||
                    (string?)cell.Attribute("t") is "s" or "inlineStr") continue;
                decimal number = (decimal)value;
                bool rate = items && column == 'J';
                if (rate) number *= 100m;
                if (number % 1 == 0) continue;
                int places = number.ToString("0.############################", CultureInfo.InvariantCulture).Split('.')[1].Length;
                string code = (rate ? "0." : "#,##0.") + new string('0', places) + (rate ? "%" : "");
                if (!numbers.TryGetValue(code, out int id))
                {
                    numbers[code] = id = next++;
                    formats.Add(new XElement(X + "numFmt", new XAttribute("numFmtId", id), new XAttribute("formatCode", code)));
                }
                var index = (int)cell.Attribute("s")!;
                if (!variants.TryGetValue((index,id), out int variant))
                {
                    var style = new XElement(cells.Elements().ElementAt(index));
                    style.SetAttributeValue("numFmtId", id);
                    style.SetAttributeValue("applyNumberFormat", 1);
                    variants[(index,id)] = variant = cells.Elements().Count();
                    cells.Add(style);
                }
                cell.SetAttributeValue("s", variant);
            }
        }

        internal void Save(ZipArchive output)
        {
            formats.SetAttributeValue("count", formats.Elements().Count());
            cells.SetAttributeValue("count", cells.Elements().Count());
            using var stream = output.CreateEntry(Part).Open();
            styles.Save(stream, SaveOptions.DisableFormatting);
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
