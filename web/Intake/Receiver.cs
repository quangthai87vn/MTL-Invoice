using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace MTLInvoice.Web;

internal sealed class ScanRevokedException : Exception;

// Each scan has its own client and never opens the legacy Vault journal or shared URL cache.
internal sealed class Receiver(InvoiceDb db, Vault vault, Ledger ledger)
{
    public async Task ReceiveAsync(SyncRun run, Mailbox m, CancellationToken ct)
    {
        if (!await IntakeWorker.Authorized(db,run,ct)) throw new ScanRevokedException();
        var owner = await db.Companies.AsNoTracking().SingleAsync(x => x.Id == m.CompanyId, ct);
        using var client = new ImapClient();
        await MailboxApi.Connect(client, m.Host, m.Username, vault.Open(m.CompanyId, m.Id, "imap", m.Secret), ct);
        var folder = client.Inbox;
        long validity = folder.UidValidity;
        var from = m.From.ToDateTime(TimeOnly.MinValue);
        var ids = await folder.SearchAsync(SearchQuery.NotDeleted.And(SearchQuery.DeliveredAfter(from.AddDays(-1))), ct);
        // Track processed UIDs, not just the largest UID. Earlier dates may be requested later.
        var seen = await db.Messages.Where(x => x.MailboxId == m.Id && x.CompanyId == m.CompanyId &&
            x.Folder == "INBOX" && x.Validity == validity).Select(x => x.Uid).ToHashSetAsync(ct);
        var hasOlder = await db.Messages.AnyAsync(x => x.MailboxId == m.Id && x.CompanyId == owner.Id &&
            x.Folder == "INBOX" && x.Validity != validity, ct);
        foreach (var chunk in ids.Where(x => !seen.Contains(x.Id)).OrderBy(x => x.Id).Chunk(100))
        {
            var summaries = await folder.FetchAsync(chunk, MessageSummaryItems.UniqueId | MessageSummaryItems.Size |
                MessageSummaryItems.InternalDate, ct);
            foreach (var summary in summaries)
            {
                if (!await IntakeWorker.Authorized(db,run,ct)) throw new ScanRevokedException();
                var uid = summary.UniqueId;
                if (!chunk.Contains(uid) || !seen.Add(uid.Id)) continue;
                if (folder.UidValidity != validity) throw new IOException();
                var message = new MailMessage
                {
                    CompanyId = m.CompanyId,
                    MailboxId = m.Id,
                    RunId = run.Id,
                    Folder = "INBOX",
                    Validity = validity,
                    Uid = uid.Id,
                    ReceivedAt = summary.InternalDate?.ToUniversalTime()
                };
                var files = new List<(byte[] Bytes, string Source)>();
                var issues = new List<string>();
                var links = new List<Request>();
                if (summary.Size is null or > 48 * 1024 * 1024) issues.Add("Thư vượt giới hạn 48 MiB hoặc thiếu kích thước.");
                else
                {
                    try
                    {
                        using var mail = await folder.GetMessageAsync(uid, ct);
                        var header = mail.Headers["Received"];
                        if (message.ReceivedAt == null && header != null && header.LastIndexOf(';') >= 0 &&
                            MimeKit.Utils.DateUtils.TryParse(header[(header.LastIndexOf(';') + 1)..].Trim(), out var received))
                            message.ReceivedAt = received.ToUniversalTime();
                        // A UIDVALIDITY change may renumber the very same physical messages.
                        // Check the full MIME bytes and server time, never Message-Id alone.
                        using var sha = SHA256.Create();
                        using (var sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write))
                            await mail.WriteToAsync(sink, ct);
                        message.Fingerprint = Ledger.Key($"{message.ReceivedAt:O}:{Convert.ToHexString(sha.Hash!)}");
                        if (message.ReceivedAt is { } at) mail.Date = at;
                        if (mail.Date != DateTimeOffset.MinValue && mail.Date.LocalDateTime.Date < from) continue;
                        var sender = Accounts.Email(mail.From.Mailboxes.FirstOrDefault()?.Address);
                        message.Sender = sender.Contains('\0') ? "" : sender;
                        bool Attach(Letter _, MimePart part)
                        {
                            try
                            {
                                var bytes = Invoice.Decode(part);
                                var source = bytes.AsSpan().StartsWith("PK\x03\x04"u8) ? "ZIP đính kèm" : "XML đính kèm";
                                var items = Unpack(bytes);
                                files.AddRange(items.Select(x => (x, source)));
                                return items.Count > 0;
                            }
                            catch (Exception e) when (e is IOException or InvalidDataException or FormatException or NotSupportedException)
                            { return false; }
                        }
                        // The legacy MIME filter needs a date. Never persist this fallback as the received date.
                        if (mail.Date == DateTimeOffset.MinValue) mail.Date = new DateTimeOffset(from, TimeSpan.Zero);
                        Mail.Inspect(mail, from, null, m.Address, Attach, (_, why) => issues.Add(why), links, out _);
                    }
                    catch (Exception e) when (e is FormatException or ArgumentException or InvalidDataException)
                    { issues.Add("Không đọc được đầy đủ cấu trúc thư."); }
                }
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await ledger.LockAsync(owner.Id, ct);
                bool reindexed = false;
                if (hasOlder && message.Fingerprint != "")
                {
                    var counts = await db.Messages.Where(x => x.CompanyId == owner.Id && x.MailboxId == m.Id &&
                        x.Folder == "INBOX" && x.Fingerprint == message.Fingerprint)
                        .GroupBy(x => x.Validity).Select(g => new { validity = g.Key, count = g.Count() }).ToListAsync(ct);
                    var oldCopies = counts.Where(x => x.validity != validity).Select(x => x.count).DefaultIfEmpty(0).Max();
                    reindexed = oldCopies > counts.Where(x => x.validity == validity).Sum(x => x.count);
                    if (reindexed) { files.Clear(); issues.Clear(); links.Clear(); }
                }
                db.Messages.Add(message);
                var held = false;
                for (int i = 0; i < files.Count; i++)
                {
                    var state = await ledger.AddAsync(owner, files[i].Bytes, Ledger.Key($"mail:{message.Id:N}:{i}"), files[i].Source, message, null, ct);
                    held |= state != "Accepted";
                }
                int n = 0;
                foreach (var why in issues)
                    ledger.Review(owner.Id, message.Id, Ledger.Key($"review:{message.Id:N}:{n++}"), why);
                foreach (var link in links.DistinctBy(x => x.Key))
                {
                    var job = new PortalJob
                    {
                        CompanyId = m.CompanyId,
                        MessageId = message.Id,
                        Provider = link.Source.Name,
                        ProtectedUrl = vault.Seal(m.CompanyId, m.Id, "link", link.Source.Url.AbsoluteUri),
                        Key = link.Key
                    };
                    db.PortalJobs.Add(job);
                    ledger.Review(m.CompanyId, message.Id, LinkKey(job), "Chờ XML từ cổng " + job.Provider + ".");
                }
                message.State = reindexed ? "Reindexed" : held || issues.Count > 0 || links.Count > 0 ? "Attention" : files.Count > 0 ? "Processed" : "Ignored";
                await db.SaveChangesAsync(ct);
                await db.Mailboxes.Where(x => x.Id == m.Id).ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.LastUid, x => x.Validity != validity || x.LastUid == null || x.LastUid < message.Uid ? message.Uid : x.LastUid)
                    .SetProperty(x => x.Validity, validity), ct);
                await db.Runs.Where(x => x.Id == run.Id).ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.Processed, x => x.Processed + 1).SetProperty(x => x.Received, x => x.Received + files.Count), ct);
                await tx.CommitAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
        await client.DisconnectAsync(true, ct);
        await db.Mailboxes.Where(x => x.Id == m.Id && x.Validity != validity).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.Validity, validity).SetProperty(x => x.LastUid, (long?)null), ct);
        if (m.Portals != "off") await ResolveLinks(owner, m, run, ct);
    }

    internal static List<byte[]> Unpack(byte[] data, bool portal = false)
    {
        var files = new List<byte[]>();
        var docs = Invoice.Unpack(data, bytes =>
        {
            // Never treat a PDF, an error page, or a non-XML ZIP entry as a
            // completed portal job. Keep the original attachment review policy.
            if (!portal || Invoice.ReadXml(bytes)?.DescendantsAndSelf().Any(x =>
                x.Name.LocalName is "HDon" or "DLHDon" or "Invoice" or "InvoiceData" or "HDonDT") == true)
                files.Add(bytes);
        });
        files.AddRange(docs.Select(d => d.Bytes));
        return files;
    }

    internal static string LinkKey(PortalJob j) => LinkKey(j.Id);
    internal static string LinkKey(Guid id) => Ledger.Key($"portal:{id:N}");

    internal static IQueryable<Guid> RetryQueue(InvoiceDb db, Mailbox m, DateTimeOffset now) =>
        (from j in db.PortalJobs
         join msg in db.Messages on j.MessageId equals msg.Id
         where msg.MailboxId == m.Id && j.CompanyId == m.CompanyId && msg.CompanyId == m.CompanyId &&
             !j.Finished && j.Attempts < 3 && j.ProtectedUrl != "" && (j.RetryAt == null || j.RetryAt <= now) &&
             (m.Portals == "all" || m.Portals == "misa" && j.Provider == "MISA")
         orderby j.Attempts, msg.Id, j.Id
         select j.Id).Take(20);

    async Task ResolveLinks(Company owner, Mailbox m, SyncRun run, CancellationToken ct)
    {
        var queue = await RetryQueue(db, m, DateTimeOffset.UtcNow).ToListAsync(ct);
        await using var browser = new PortalBrowser();
        foreach (var id in queue)
        {
            var job = await db.PortalJobs.SingleAsync(x => x.Id == id, ct);
            if (job.Finished) continue;
            var msg = await db.Messages.SingleAsync(x => x.Id == job.MessageId && x.MailboxId == m.Id, ct);
            var task = await db.ReviewTasks.SingleAsync(x => x.CompanyId == owner.Id && x.Evidence == LinkKey(job), ct);
            if (task.State == "Closed") continue;
            List<byte[]> files = [];
            try
            {
                var site = Portal.Identify(vault.Open(owner.Id, m.Id, "link", job.ProtectedUrl));
                if (site != null && site.Name == job.Provider) files = Unpack(await browser.GetAsync(site, ct), portal: true);
            }
            catch (Exception e) when (e is Microsoft.Playwright.PlaywrightException or IOException or InvalidDataException
                or TimeoutException or NotSupportedException or InvalidOperationException)
            { ct.ThrowIfCancellationRequested(); }
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await ledger.LockAsync(owner.Id, ct);
            // An accountant may have closed or edited the task during the network request.
            await db.Entry(task).ReloadAsync(ct);
            await db.Entry(job).ReloadAsync(ct);
            if (task.State == "Closed" || job.Finished) continue;
            job.Attempts++;
            task.Version++;
            if (files.Count == 0)
            {
                job.Finished = job.Attempts >= 3;
                job.RetryAt = job.Finished ? null : DateTimeOffset.UtcNow.AddMinutes(job.Attempts * 15);
                var provider = job.Provider == "MISA" ? " từ MISA" : "";
                task.Reason = job.Finished ? $"Chưa lấy được XML{provider} sau 3 lần. Kiểm tra thư gốc." : $"Chưa lấy được XML{provider}. Đã hẹn thử lại.";
            }
            else
            {
                bool clean = true;
                for (int i = 0; i < files.Count; i++)
                    clean &= await ledger.AddAsync(owner, files[i], Ledger.Key($"{id:N}:{i}"), job.Provider, msg, null, ct) == "Accepted";
                task.State = "Closed";
                job.Finished = true;
                job.RetryAt = null;
                job.ProtectedUrl = "";
                if (clean && !await db.ReviewTasks.AnyAsync(t => t.MessageId == msg.Id && t.Id != task.Id && t.State == "Open", ct)
                   && !await (from d in db.Receipts
                              join f in db.Documents on d.DocumentId equals f.Id
                              where d.MessageId == msg.Id && f.State != "Accepted"
                              select d.Id).AnyAsync(ct)) msg.State = "Processed";
                await db.Runs.Where(r => r.Id == run.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Received, x => x.Received + files.Count), ct);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
