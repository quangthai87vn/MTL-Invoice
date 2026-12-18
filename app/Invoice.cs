using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MimeKit;

namespace MTLInvoice;

public sealed class LimitedBuffer(int limit) : MemoryStream
{
    private void Check(long count)
    {
        if (Position + count > limit) throw new InvalidDataException("Tệp vượt giới hạn kích thước.");
    }
    public override void Write(byte[] bytes, int offset, int count) { Check(count); base.Write(bytes, offset, count); }
    public override void Write(ReadOnlySpan<byte> bytes) { Check(bytes.Length); base.Write(bytes); }
    public override void WriteByte(byte value) { Check(1); base.WriteByte(value); }
}

public record Invoice(string Seller, string Tax, string Number, string Series, DateTime? Issued)
{
    const int Limit = 16 * 1024 * 1024;
    public const int PackageLimit = 32 * 1024 * 1024;

    internal static XElement? ReadXml(byte[] data)
    {
        if (data.Length > Limit) return null;
        using var input = new MemoryStream(data, false);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Limit
        });
        try { return XElement.Load(reader); }
        catch (XmlException) { return null; }
    }

    public static Invoice? Parse(byte[] data)
    {
        var root = ReadXml(data);
        if (root == null) return null;
        var doc = root.DescendantsAndSelf().FirstOrDefault(e =>
            e.Name.LocalName is "HDon" or "DLHDon" or "Invoice" or "InvoiceData" or "HDonDT");
        if (doc == null) return null;
        XElement? Find(XElement? el, params string[] names) =>
            el?.Descendants().FirstOrDefault(e => names.Contains(e.Name.LocalName, StringComparer.OrdinalIgnoreCase));
        string Read(XElement? el, params string[] names)
        {
            var s = Find(el, names)?.Value.Trim() ?? "";
            return Regex.Replace(s[..Math.Min(s.Length, 256)], @"\s+", " ");
        }
        var info = Find(doc, "TTChung") ?? doc;
        var vendor = Find(doc, "NBan", "Seller", "AccountingSupplierParty") ?? doc;
        var no = Read(info, "SHDon", "InvoiceNumber", "InvoiceNo", "InvNo", "Fkey", "No");
        if (no == "" && doc.Name.LocalName == "Invoice") no = Read(info, "ID");
        var tax = Read(vendor, "MST", "SellerTaxCode", "ComTaxCode", "TaxCode", "CompanyID");
        var name = Read(vendor, "Ten", "SellerName", "ComName", "LegalName", "RegistrationName");
        var series = Read(info, "KHHDon", "InvoiceSerial", "Serial", "SerialNo");
        var date = Read(info, "NLap", "InvoiceDate", "ArisingDate", "IssueDate");
        if (no == "" || (tax == "" && name == "")) return null;
        DateTime? issued = DateTime.TryParse(date, System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),
            System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;
        return new(name == "" ? tax : name, tax, no, series, issued);
    }

    public static byte[] Decode(MimePart part)
    {
        using var buffer = new LimitedBuffer(PackageLimit);
        part.Content!.DecodeTo(buffer);
        return buffer.ToArray();
    }

    public static List<(Invoice Bill, byte[] Bytes)> Unpack(byte[] data) => Unpack(data,null);

    // Web intake retains incomplete XML separately. Existing callers still receive parsed bills only.
    internal static List<(Invoice Bill, byte[] Bytes)> Unpack(byte[] data, Action<byte[]>? incomplete)
    {
        var results = new List<(Invoice, byte[])>();
        if (data.Length > PackageLimit) return results;
        if (!data.AsSpan().StartsWith("PK\x03\x04"u8))
        {
            if (Parse(data) is { } bill) results.Add((bill, data));
            else if (data.Length <= Limit) incomplete?.Invoke(data);
            return results;
        }
        using var archive = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
        if (archive.Entries.Count > 200) throw new InvalidDataException();
        long remaining = PackageLimit;
        foreach (var entry in archive.Entries)
        {
            if (!entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Length > Limit || (remaining -= entry.Length) < 0) throw new InvalidDataException();
            using var raw = entry.Open();
            using var buffer = new LimitedBuffer(Limit);
            raw.CopyTo(buffer);
            var bytes = buffer.ToArray();
            if (Parse(bytes) is { } bill) results.Add((bill, bytes));
            else incomplete?.Invoke(bytes);
        }
        return results;
    }
}

public record Saved(string Relative, string Digest, Invoice Bill);
internal record Receipt(string Account, string Source);
public record Outcome(Letter MailInfo, string Source, Saved? File, string Note, bool Created = false, Uri? Link = null)
{
    internal ExcelInvoice? Data { get; init; }
    internal HashSet<Receipt> Receipts { get; } = [new(MailInfo.Account, Source)];
    public string Accounts => string.Join(", ", Receipts.Select(x => x.Account).Distinct(StringComparer.OrdinalIgnoreCase));
    public string Sources => string.Join(", ", Receipts.Select(x => x.Source).Distinct());
    public bool ViaLink => Receipts.Any(r => r.Source != "Đính kèm");
    public string Seller => File?.Bill.Seller ?? MailInfo.Subject;
    public string Number => File?.Bill.Number ?? "—";
    public DateTime? Issued => Data?.Date.ToDateTime(TimeOnly.MinValue) ?? File?.Bill.Issued;
    public DateTime SortDate => Issued ?? MailInfo.Date;
    public string Day => SortDate.ToString("dd/MM/yyyy");
    public string Detail => File == null ? Note : string.Join("    ·    ", new[] {
        string.IsNullOrEmpty(File.Bill.Tax) ? "" : "MST " + File.Bill.Tax,
        string.IsNullOrEmpty(File.Bill.Series) ? "" : "Ký hiệu " + (Data?.Series ?? File.Bill.Series),
        Data?.Total is decimal total ? total.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " đ" : ""
    }.Where(x => x.Length > 0));
    public string State => File != null ? "Đã lưu" : "Cần kiểm tra";
    public string Hint => $"Hộp thư nhận  ·  {Accounts}\n{Sources}  ·  {MailInfo.Date:dd/MM/yyyy HH:mm}  ·  {MailInfo.Domain}\n{MailInfo.Subject}\n" +
        (Data == null ? "" : $"{Detail}\nBên mua  ·  {Data.Buyer}  {Data.BuyerTax}  ·  {Data.Items.Length} dòng hàng\n") + Note;
}

public sealed class Store
{
    public string Root { get; }
    readonly string _index;
    readonly Dictionary<string, Saved[]> _byLink;

    public Store(string root)
    {
        Root = Path.GetFullPath(root);
        Directory.CreateDirectory(Root);
        _index = Path.Combine(Root, ".mtl-index.json");
        try
        {
            _byLink = File.Exists(_index) ? JsonSerializer.Deserialize<Dictionary<string, Saved[]>>(File.ReadAllText(_index)) ?? new() : new();
        }
        catch (JsonException) { _byLink = new(); }
    }

    static string Safe(string label) => Regex.Replace(label.Length > 35 ? label[..35] : label, @"[^A-Za-z0-9-]", "");
    public static void WriteJson<T>(string path, T value)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal bool Valid(Saved entry)
    {
        if (entry?.Relative == null || entry.Bill == null || !Regex.IsMatch(entry.Relative, @"^\d{4}[\\/]\d{2}[\\/][a-zA-Z0-9_-]+\.xml$")) return false;
        var path = Path.Combine(Root, entry.Relative);
        return File.Exists(path) && new FileInfo(path).Length <= Invoice.PackageLimit && Mail.Hash(File.ReadAllBytes(path)) == entry.Digest;
    }
    public Saved[] Cached(Request item) => _byLink.TryGetValue(item.Key, out var entries) && entries is { Length: > 0 } && entries.All(Valid) ? entries : [];
    public void Record(Request item, Saved[] entries)
    {
        _byLink[item.Key] = entries;
        WriteJson(_index, _byLink);
    }

    public (Saved File, bool Created) Save(Invoice bill, byte[] bytes, DateTime received)
    {
        var hash = Mail.Hash(bytes);
        var day = bill.Issued ?? received;
        var folder = Path.Combine(day.ToString("yyyy"), day.ToString("MM"));
        Directory.CreateDirectory(Path.Combine(Root, folder));
        var stem = $"{day:yyyyMMdd}_{Safe(bill.Tax)}_{Safe(bill.Series)}_{Safe(bill.Number)}_{hash[..12]}";
        // Only move a complete, original document into place. Never overwrite an existing XML.
        for (var i = 0; i < 100; i++)
        {
            var key = Path.Combine(folder, stem + (i == 0 ? "" : "_" + i) + ".xml");
            var entry = new Saved(key, hash, bill);
            string path = Path.Combine(Root, key);
            if (Valid(entry)) return (entry, false);
            if (File.Exists(path)) continue;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, path);
                return (entry, true);
            }
            finally { File.Delete(temp); }
        }
        throw new IOException("Trùng quá nhiều tên tệp.");
    }
}
