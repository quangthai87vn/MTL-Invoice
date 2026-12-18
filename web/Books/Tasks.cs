using System.Data;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal static partial class BookApi
{
    static IQueryable<ReviewTask> Queue(InvoiceDb db, Guid companyId) =>
        db.ReviewTasks.Where(x => x.CompanyId == companyId && (x.DocumentId == null ||
            db.Documents.Any(d => d.CompanyId == companyId && d.Id == x.DocumentId && d.State == "Review")));

    static async Task<IResult> Tasks(Guid companyId, int? page, int? pageSize, string? status, string? q, InvoiceDb db, HttpContext c, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!BookQuery.ValidSize(pageSize) || status is not (null or "All" or "Open" or "Closed") || q?.Length > 160 || q?.Contains('\0') == true) return Results.BadRequest();
        var tasks = Queue(db, companyId);
        bool edit = CanEdit(co);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            // A viewer's result count must not reveal a sender, assignment or private note.
            tasks = edit ? tasks.Where(t => t.Reason.ToLower().Contains(term) ||
                db.Messages.Any(m => m.CompanyId == companyId && m.Id == t.MessageId && m.Sender.ToLower().Contains(term)) ||
                db.Users.Any(u => u.Id == t.HandlerId && u.FullName.ToLower().Contains(term)) ||
                db.Changes.Any(h => h.CompanyId == companyId && h.TaskId == t.Id && h.Note.ToLower().Contains(term))) :
                tasks.Where(t => t.Reason.ToLower().Contains(term));
        }
        var counts = await tasks.GroupBy(x => x.State).Select(g => new { key = g.Key, n = g.Count() }).ToDictionaryAsync(x => x.key, x => x.n, ct);
        counts["All"] = counts.Values.Sum();
        if (status is "Open" or "Closed") tasks = tasks.Where(x => x.State == status);
        var total = counts.GetValueOrDefault(status ?? "All");
        int size = pageSize ?? 20, current = Clamp(total, page, size);
        var items = await (from t in tasks
                           join m in db.Messages on t.MessageId equals m.Id into msgs
                           from msg in msgs.DefaultIfEmpty()
                           join b in db.Mailboxes on msg.MailboxId equals b.Id into boxes
                           from box in boxes.DefaultIfEmpty()
                           join u in db.Users on t.HandlerId equals u.Id into people
                           from user in people.DefaultIfEmpty()
                           orderby t.CreatedAt descending, t.Id descending
                           select new
                           {
                               t.Id,
                               t.State,
                               t.Reason,
                               t.Version,
                               t.Due,
                               t.CreatedAt,
                               receivedAt = msg.ReceivedAt,
                               sender = edit ? msg.Sender : null,
                               handler = edit ? user.FullName : null,
                               address = edit ? box.Address : null
                           })
            .Skip((current - 1) * size).Take(size).ToArrayAsync(ct);
        return Results.Ok(new { items, counts, total, page = current, pageSize = size, editable = edit });
    }

    static async Task<IResult> TaskDetail(Guid companyId, Guid id, InvoiceDb db, HttpContext c, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        var item = await Queue(db, companyId).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item == null) return Results.NotFound();
        var source = CanEdit(co) ? await (from r in db.Receipts
                                          join h in db.HistoryMaps on r.MapId equals h.Id
                                          where r.CompanyId == companyId && r.DocumentId == item.DocumentId && r.Evidence == item.Evidence
                                          select h.Source).FirstOrDefaultAsync(ct) : null;
        var mail = CanEdit(co) ? await (from m in db.Messages
                                        join b in db.Mailboxes on m.MailboxId equals b.Id
                                        where m.CompanyId == companyId && m.Id == item.MessageId
                                        select new { m.Sender, b.Address, m.ReceivedAt }).SingleOrDefaultAsync(ct) : null;
        var manager = co.Role is Roles.Admin or Roles.Super;
        var choices = manager ? await Handlers(db, companyId).OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new { u.Id, u.FullName }).ToArrayAsync(ct) : null;
        return Results.Ok(new
        {
            item.Id,
            choices,
            handler = CanEdit(co) ? await db.Users.Where(u => u.Id == item.HandlerId)
                .Select(u => new { u.Id, u.FullName }).SingleOrDefaultAsync(ct) : null,
            canRetry = c.Actor().IsSystemAdmin && await RetryBox(db, item, ct) != null,
            item.Reason,
            item.State,
            item.Due,
            item.Version,
            item.CreatedAt,
            mail,
            source,
            editable = CanEdit(co),
            history = CanEdit(co) ? await HistoryOf(db, companyId, null, id, ct) : []
        });
    }

    static IQueryable<Person> Handlers(InvoiceDb db, Guid companyId) =>
        db.Members.Where(m => m.CompanyId == companyId && m.RevokedAt == null && !m.User.Disabled &&
            m.User.SystemRole == Roles.None && (m.Role == Roles.Admin || m.Role == Roles.Accountant)).Select(m => m.User);

    static async Task<Mailbox?> RetryBox(InvoiceDb db, ReviewTask item, CancellationToken ct)
    {
        if (item.State != "Open" || item.MessageId == null) return null;
        var box = await (from msg in db.Messages
                         join m in db.Mailboxes on msg.MailboxId equals m.Id
                         where msg.Id == item.MessageId && msg.CompanyId == item.CompanyId &&
                             m.CompanyId == item.CompanyId && m.RetiredAt == null && !m.Paused && m.Portals != "off"
                         select m).SingleOrDefaultAsync(ct);
        if (box == null || await MailboxApi.Busy(db, box.Id)) return null;
        var ids = await Receiver.RetryQueue(db, box, DateTimeOffset.UtcNow).ToArrayAsync(ct);
        return ids.Any(id => Receiver.LinkKey(id) == item.Evidence) ? box : null;
    }

    static async Task<IResult> RetryMail(Guid companyId, Guid id, int version, HttpContext c, InvoiceDb db,
        Ledger ledger, CancellationToken ct)
    {
        if (!c.Actor().IsSystemAdmin) return Deny();
        c.Scope(companyId); c.Target(id);
        await ledger.LockAsync(companyId, ct);
        var item = await Queue(db, companyId).SingleOrDefaultAsync(t => t.Id == id, ct);
        if (item == null) return Results.NotFound();
        if (item.Version != version) return Conflict();
        var box = await RetryBox(db, item, ct);
        if (box == null) return Results.Conflict("Thư chưa đủ điều kiện thử lại hoặc hộp thư đang quét.");
        var run = MailboxApi.Queue(db, box, c);
        return Results.Ok(new { run.Id });
    }

    static async Task<IResult> ReviewMail(Guid companyId, Guid id, EditReview input, InvoiceDb db, HttpContext c, Ledger ledger, CancellationToken ct)
    {
        var co = await Access(db, c, companyId);
        if (co == null) return Results.NotFound();
        if (!CanEdit(co)) return Deny();
        c.Scope(companyId); c.Target(id);
        if (input.Status is not ("Open" or "Closed") || !ValidNote(input.Note) ||
            (input.Status == "Closed" && string.IsNullOrWhiteSpace(input.Note))) return Results.BadRequest("Cần ghi kết quả trước khi đóng việc.");
        await ledger.LockAsync(companyId, ct);
        var t = await Queue(db, companyId).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (t == null) return Results.NotFound();
        if (t.Version != input.Version) return Conflict();
        var handler = input.HandlerId ?? t.HandlerId ?? c.Actor().Id;
        if (handler != t.HandlerId && handler != c.Actor().Id &&
            (co.Role == Roles.Accountant || !await Handlers(db, companyId).AnyAsync(u => u.Id == handler, ct)))
            return Deny();
        if (t.MessageId != null && t.State != input.Status)
        {
            var jobs = await db.PortalJobs.Where(j => j.CompanyId == companyId && j.MessageId == t.MessageId).ToListAsync(ct);
            foreach (var job in jobs.Where(j => Receiver.LinkKey(j) == t.Evidence && j.ProtectedUrl != "" && j.Attempts < 3))
                job.Finished = input.Status == "Closed";
        }
        db.Changes.Add(new BookChange
        {
            CompanyId = companyId,
            TaskId = id,
            ActorId = c.Actor().Id,
            Before = t.State,
            After = input.Status,
            Note = input.Note?.Trim() ?? "",
            Due = input.Due
        });
        t.State = input.Status; t.HandlerId = handler; t.Due = input.Due; t.Version++;
        c.Items["operation"] = input.Status;
        return Results.Ok(new { t.Version });
    }
}
