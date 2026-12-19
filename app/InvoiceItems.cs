using System.Globalization;
using System.Xml.Linq;

namespace MTLInvoice;

internal record InvoiceLine(string Order, string Code, string Name, string Unit, decimal? Quantity,
    decimal? Price, decimal? Amount, string Tax, decimal? Discount)
{
    public static InvoiceLine Read(XElement item)
    {
        string Field(string name) => item.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() ?? "";
        decimal? Numeric(string key) => Parse(Field(key));
        return new(Field("STT"), Field("MHHDVu"), Field("THHDVu"), Field("DVTinh"),
            Numeric("SLuong"), Numeric("DGia"), Numeric("ThTien"), Field("TSuat"), Numeric("STCKhau"));
    }

    static decimal? Parse(string text) => decimal.TryParse(text,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;

    public decimal? Rate => Tax.EndsWith('%') ? Parse(Tax[..^1].Trim().Replace(',', '.')) / 100m : null;

    // Keep the signed amount when the issuer applies a special discount or a different rounding rule.
    public (decimal? Value, string? Formula) Total(int row)
    {
        if (Quantity == null || Price == null || Discount is not (null or 0)) return (Amount, null);
        var product = Quantity.Value * Price.Value;
        string calc = $"G{row}*H{row}";
        if (Amount != null && Amount != product)
        {
            if (Amount != decimal.Round(product, 0, MidpointRounding.AwayFromZero)) return (Amount, null);
            calc = $"ROUND({calc},0)";
        }
        return (Amount ?? product, $"IF(AND(G{row}<>\"\",H{row}<>\"\"),{calc},\"\")");
    }
}

public static partial class InvoiceWorkbook
{
    sealed class DataRow
    {
        public XElement Element { get; }
        readonly XElement[] cells;

        public DataRow(XElement template, int n, int lines)
        {
            Element = new XElement(template);
            Element.SetAttributeValue("r", n);
            Element.SetAttributeValue("ht", lines == 1 ? 22.05 : Math.Min(409, lines * 15 + 4));
            cells = Element.Elements(X + "c").ToArray();
            for (int j = 0; j < cells.Length; j++)
            {
                cells[j].SetAttributeValue("r", $"{(char)('A'+j)}{n}");
                cells[j].SetAttributeValue("t", null);
                cells[j].RemoveNodes();
            }
        }

        public void Text(int column, string value)
        {
            if (value.Length == 0) return;
            // Store identifiers verbatim, including zeros and text resembling a formula.
            cells[column].SetAttributeValue("t", "inlineStr");
            cells[column].Add(new XElement(X + "is", new XElement(X + "t", value)));
        }

        public void Number(int column, decimal? value)
        {
            if (value.HasValue) cells[column].Add(new XElement(X + "v", value.Value));
        }

        public void Formula(int column, string formula) => cells[column].Add(new XElement(X + "f", formula));
        public void UseStyle(int column, XElement source) => cells[column].SetAttributeValue("s", (string?)source.Attribute("s"));
    }

    static void PopulateItems(XElement sheet, ExcelInvoice[] invoices, int last, CancellationToken ct, bool sales)
    {
        var totalRow = last + 1;
        var views = sheet.Element(X + "sheetViews")!;
        views.Element(X + "sheetView")!.SetAttributeValue("zoomScale", 85);
        sheet.Element(X + "dimension")?.Remove();
        views.AddBeforeSelf(new XElement(X + "dimension", new XAttribute("ref", $"A1:J{totalRow}")));
        sheet.Element(X + "autoFilter")!.SetAttributeValue("ref", $"A4:J{last}");
        var merge = sheet.Descendants(X + "mergeCell").Single(x => (string?)x.Attribute("ref") == "A35:F35");
        merge.SetAttributeValue("ref", $"A{totalRow}:F{totalRow}");
        foreach (var rule in sheet.Descendants(X + "dataValidation"))
        {
            var column = rule.Attribute("sqref")!.Value[0];
            rule.SetAttributeValue("sqref", $"{column}5:{column}{last}");
        }

        var data = sheet.Element(X + "sheetData")!;
        var templates = data.Elements(X + "row").Skip(4).ToList();
        templates.Remove();
        // Rows 5–6 supply regular styles and 7–8 retain fractional quantities and rates.
        var fractional = templates.Skip(2).Take(2).Select(r => r.Elements(X + "c").ToArray()).ToArray();
        var footer = templates.Single(row => (int)row.Attribute("r")! == 35);
        int n = 5;
        decimal quantity = 0, amount = 0;
        foreach (var invoice in invoices)
        {
            // Preserve the source order within each invoice, even when an STT is missing.
            foreach (var item in invoice.Items)
            {
                ct.ThrowIfCancellationRequested();
                var alternate = (n - 5) % 2;
                var lines = Math.Max(Lines(item.Name, 43), Math.Max((item.Code.Length + 22) / 23, Lines(item.Unit, 10)));
                var row = new DataRow(templates[alternate], n, lines);
                row.Text(0, invoice.Number);
                row.Text(1, invoice.Series);
                if (int.TryParse(item.Order, NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
                    && sequence.ToString(CultureInfo.InvariantCulture) == item.Order)
                    row.Number(2, sequence);
                else row.Text(2, item.Order);
                row.Text(3, item.Code);
                row.Text(4, item.Name);
                row.Text(5, item.Unit);
                row.Number(6, item.Quantity);
                row.Number(7, item.Price);
                // A sales description may have quantities but no declared amount.
                var (value, formula) = sales && item.Amount == null ? (null, null) : item.Total(n);
                if (formula != null) row.Formula(8, formula);
                row.Number(8, value);
                if (item.Quantity % 1 is not (null or 0)) row.UseStyle(6, fractional[alternate][6]);
                if (item.Price % 0.001m is not (null or 0)) row.UseStyle(7, fractional[alternate][7]);
                if (value % 1 is not (null or 0)) row.UseStyle(8, fractional[alternate][8]);
                if (item.Rate is decimal percent)
                {
                    row.Number(9, percent);
                    if (percent % 0.01m != 0) row.UseStyle(9, fractional[alternate][9]);
                }
                else row.Text(9, item.Tax);
                data.Add(row.Element);
                quantity += item.Quantity ?? 0;
                amount += value ?? 0;
                n++;
            }
        }
        if (n == 5) data.Add(new DataRow(templates[0], 5, 1).Element);

        footer.SetAttributeValue("r", totalRow);
        foreach (var cell in footer.Elements(X + "c"))
        {
            var column = cell.Attribute("r")!.Value[0];
            cell.SetAttributeValue("r", $"{column}{totalRow}");
            if (column is 'G' or 'I')
                cell.ReplaceNodes(new XElement(X + "f", $"SUM({column}5:{column}{last})"),
                    new XElement(X + "v", column == 'G' ? quantity : amount));
        }
        data.Add(footer);
    }
}
