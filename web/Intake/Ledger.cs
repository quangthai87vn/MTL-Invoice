using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record ParsedBill(string State, string Reason, string BuyerTax, string Template, string Series,
    string Currency, string BusinessKey, ExcelInvoice? Bill, bool Mismatch)
{
    public const string ConfirmedVnd = "mtl-2.1-confirmed-vnd";
    public string? AmountWords { get; init; }
    public const string MissingCurrency = "XML thiếu đơn vị tiền tệ (DVTTe). Kiểm tra bản gốc và yêu cầu bên bán bổ sung.";
    // Intake never infers a currency. Only the review flow and replay of an
    // explicitly confirmed digest may use the narrow VND exception.
    public static ParsedBill Read(byte[] bytes, string expected, bool confirmedVnd = false)
    {
        var tax = "";
        ParsedBill Hold(string reason, bool isolate = false) => new(isolate ? "Quarantine" : "Review", reason, tax, "", "", "", "", null, false);
        try
        {
            var root = Invoice.ReadXml(bytes);
            if (root == null) return Hold("XML không đọc được hoặc không an toàn.");
            var blocks = root.DescendantsAndSelf().Where(n => n.Name.LocalName == "DLHDon").Take(2).ToArray();
            if (blocks.Length != 1) return Hold("Không xác định được một hóa đơn và MST bên mua.", true);
            XElement? One(XElement? n, string key) => n?.Elements().Where(x => x.Name.LocalName == key).SingleOrDefault();
            string Text(XElement? n, string key) => One(n, key)?.Value.Trim() ?? "";
            var head = One(blocks[0], "TTChung");
            var body = One(blocks[0], "NDHDon");
            tax = Text(One(body, "NMua"), "MST");
            if (tax.Length > 32) tax = "";
            if (tax == "") return Hold("Thiếu MST bên mua.", true);
            if (tax != expected) return Hold("MST bên mua không khớp công ty đã duyệt.", true);
            var bill = ExcelInvoice.Read(bytes);
            var template = Text(head, "KHMSHDon");
            var series = Text(head, "KHHDon");
            var currency = Text(head, "DVTTe").ToUpperInvariant();
            string? amountWords = null;
            if (confirmedVnd)
            {
                var totals = One(body, "TToan");
                amountWords = Text(totals, "TgTTTBChu").Normalize();
                var words = amountWords.ToLowerInvariant();
                if (words.Length > 512 || blocks[0].Descendants().Any(e => e.Name.LocalName is "DVTTe" or "TGia") ||
                    !Regex.IsMatch(series, @"\A[CK][0-9]{2}M[A-Z0-9]{2}\z") ||
                    !Regex.IsMatch(words, @"\A(?:(?:âm|không|một|mốt|hai|ba|bốn|tư|năm|lăm|sáu|bảy|tám|chín|mười|mươi|trăm|ngàn|nghìn|triệu|tỷ|tỉ|lẻ|linh)[\s,]+){1,100}đồng\.?\z") ||
                    bill?.Net == null || bill.Vat == null || bill.Paid == null || bill.Paid != bill.Net + bill.Vat ||
                    bill.Items.Any(x => x.Amount == null) || bill.Items.Sum(x => x.Amount) != bill.Net)
                    return Hold(MissingCurrency);
                currency = "VND";
            }
            else if (currency.Length == 0) return Hold(MissingCurrency);
            else if (!Regex.IsMatch(currency, @"\A[A-Z]{3}\z"))
                return Hold("Mã tiền tệ DVTTe không hợp lệ. Yêu cầu bên bán cung cấp lại XML.");
            if (bill == null || bill.BuyerTax != expected || bill.SellerTax == "" || template == "" || series == "" ||
               bill.Total == null ||
               bill.Items.Length == 0 || bill.Number.Length > 128 || bill.SellerTax.Length > 32 || series.Length > 64 || template.Length > 32)
                return Hold("Thiếu hoặc sai ngày lập, mã hóa đơn, tiền tệ, số tiền hoặc dòng hàng.");
            var key = Mail.Hash(JsonSerializer.SerializeToUtf8Bytes(new[] { bill.SellerTax, template, series.ToUpperInvariant(), bill.Number }));
            var mismatch = bill.Paid != null && bill.Net != null && bill.Vat != null && bill.Paid != bill.Net + bill.Vat;
            return new("Accepted", "", tax, template, series, currency, key, bill, mismatch) { AmountWords = amountWords };
        }
        catch (InvalidOperationException) { return Hold("Nhiều trường xác định hóa đơn hoặc người mua.", true); }
        catch (Exception e) when (e is OverflowException or FormatException or System.Xml.XmlException or ArgumentException)
        {
            return Hold("Trường dữ liệu XML không hợp lệ.");
        }
    }
}

internal sealed class Ledger(InvoiceDb db, Vault vault)
{
    public static string Key(string value) => Mail.Hash(Encoding.UTF8.GetBytes(value));

    // The migration job and live IMAP can ingest the same document at once.
    public Task LockAsync(Guid company, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({company.ToString()}, 715))", ct);

    static string Relative(Guid? company, string digest) =>
        Path.Combine("intake", company?.ToString("N") ?? "unassigned", digest[..2], digest + ".xml");

    public string? Verify(Guid? company, string digest)
    {
        if (!Regex.IsMatch(digest, @"\A[0-9A-F]{64}\z")) return "Corrupt";
        var path = Path.Combine(vault.Root, Relative(company, digest));
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return "Missing";
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 16 * 1024 * 1024) return "Corrupt";
            using var stream = file.OpenRead();
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)) == digest ? null : "Corrupt";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Corrupt"; }
    }

    public string Keep(Guid? company, string digest, byte[] bytes)
    {
        if (bytes.Length > 16 * 1024 * 1024 || Mail.Hash(bytes) != digest) throw new InvalidDataException();
        var relative = Relative(company, digest);
        var path = Path.Combine(vault.Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                File.Move(tmp, path, false);
            }
            finally { File.Delete(tmp); }
        }
        if (Verify(company, digest) != null)
            throw new InvalidDataException("Stored XML integrity error");
        return relative;
    }

    public async Task<byte[]?> Original(Guid company, string digest, CancellationToken ct)
    {
        if (Verify(company, digest) != null) return null;
        try
        {
            var data = await File.ReadAllBytesAsync(Path.Combine(vault.Root, Relative(company, digest)), ct);
            return Mail.Hash(data) == digest ? data : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string HistoryEvidence(Guid map, string digest) => Key($"history:{map:N}:{digest}");

    public async Task<string> AddAsync(Company owner, byte[] bytes, string evidence, string source,
        MailMessage? message, HistoryMap? map, CancellationToken ct)
    {
        var company = owner.Id;
        var digest = Mail.Hash(bytes);
        var relative = Keep(company, digest, bytes);
        var doc = await db.Documents.SingleOrDefaultAsync(x => x.CompanyId == company && x.Digest == digest, ct);
        ParsedBill? parsed = null;
        if (doc == null)
        {
            parsed = ParsedBill.Read(bytes, owner.TaxId);
            doc = new Document
            {
                CompanyId = company,
                Relative = relative,
                Digest = digest,
                Size = bytes.Length,
                State = parsed.State,
                BuyerTax = parsed.BuyerTax,
                Parser = "mtl-2.1",
                CreatedAt = DateTimeOffset.UtcNow
            };
            db.Documents.Add(doc);
            if (parsed.Bill != null) await SaveBillAsync(doc, parsed, ct);
        }
        if (await db.Receipts.AnyAsync(x => x.CompanyId == company && x.Evidence == evidence, ct))
            return doc.State;
        db.Receipts.Add(new Delivery
        {
            CompanyId = company,
            DocumentId = doc.Id,
            MessageId = message?.Id,
            MailboxId = message?.MailboxId,
            MapId = map?.Id,
            Source = source,
            Evidence = evidence,
            ReceivedAt = message?.ReceivedAt
        });
        if (doc.State != "Accepted")
        {
            parsed ??= ParsedBill.Read(bytes, owner.TaxId);
            if (doc.State == "Quarantine")
                db.Quarantine.Add(new Quarantine
                {
                    CompanyId = company,
                    DocumentId = doc.Id,
                    Source = map?.Source ??
                    await db.Mailboxes.Where(x => x.Id == message!.MailboxId && x.CompanyId == company).Select(x => x.Address).SingleAsync(ct),
                    Digest = digest,
                    Reason = parsed.Reason,
                    Evidence = evidence,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            else
                Review(company, message?.Id, evidence, parsed.Reason, doc.Id);
        }
        // Flush inside the envelope transaction so that duplicate attachments in the next part
        // can see this document. The UID and all parts become visible at the same commit.
        await db.SaveChangesAsync(ct);
        await db.TouchBooks(company, ct);
        return doc.State;
    }

    public void Review(Guid company, Guid? message, string key, string reason, Guid? document = null) =>
        db.ReviewTasks.Add(new ReviewTask
        {
            CompanyId = company,
            MessageId = message,
            DocumentId = document,
            Reason = reason,
            Evidence = key,
            State = "Open"
        });

    internal async Task<LedgerInvoice> SaveBillAsync(Document doc, ParsedBill parsed, CancellationToken ct)
    {
        var b = parsed.Bill!;
        var peers = await db.Invoices.Where(x => x.CompanyId == doc.CompanyId && x.BusinessKey == parsed.BusinessKey).ToListAsync(ct);
        foreach (var other in peers.Where(x => !x.Suspect))
        {
            other.Suspect = true;
            other.Version++;
        }
        var invoice = new LedgerInvoice
        {
            CompanyId = doc.CompanyId,
            DocumentId = doc.Id,
            BusinessKey = parsed.BusinessKey,
            Template = parsed.Template,
            Series = parsed.Series,
            IssueDate = b.Date,
            Number = b.Number,
            Seller = b.Seller,
            SellerTaxId = b.SellerTax,
            Buyer = b.Buyer,
            BuyerTaxId = b.BuyerTax,
            Currency = parsed.Currency,
            Net = b.Net,
            Vat = b.Vat,
            Gross = b.Total!.Value,
            ArithmeticWarning = parsed.Mismatch,
            ReviewStatus = "Pending",
            Version = 1,
            Suspect = peers.Count != 0
        };
        db.Invoices.Add(invoice);
        db.InvoiceItems.AddRange(b.Items.Select((x, i) => new LedgerItem
        {
            CompanyId = doc.CompanyId,
            InvoiceId = invoice.Id,
            Position = i + 1,
            LineNo = x.Order,
            Code = x.Code,
            Name = x.Name,
            Unit = x.Unit,
            Quantity = x.Quantity,
            Price = x.Price,
            Amount = x.Amount,
            VatRate = x.Tax,
            Discount = x.Discount
        }));
        return invoice;
    }
}
