using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

// One Web replica per archive. A partial unique index rejects two open runs for one mailbox.
internal sealed class IntakeWorker(IServiceScopeFactory scopes, ILogger<IntakeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var jobs = new List<Task>();
        var restart = true;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                jobs.RemoveAll(x => x.IsCompleted);
                if (jobs.Count < 3)
                {
                    var ids = await ClaimAsync(restart, 3 - jobs.Count, ct);
                    restart = false;
                    foreach (var id in ids) jobs.Add(RunAsync(id, ct));
                }
                await Task.Delay(1500, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception)
            {
                log.LogWarning("Intake scheduler temporarily unavailable");
                await Task.Delay(5000, ct);
            }
        }
        await Task.WhenAll(jobs);
    }

    async Task<Guid[]> ClaimAsync(bool restart, int available, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InvoiceDb>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync();
        var now = DateTimeOffset.UtcNow;
        if (restart)
            await db.Runs.Where(r => r.FinishedAt == null && r.State == "Running")
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.State, "Queued").SetProperty(r => r.StartedAt, (DateTimeOffset?)null), ct);
        var ready = await db.Mailboxes.Where(m => m.RetiredAt == null && m.Automatic && !m.Paused && m.NextAt <= now &&
            !db.Runs.Any(r => r.MailboxId == m.Id && r.FinishedAt == null)).OrderBy(m => m.NextAt).Take(available).ToListAsync(ct);
        foreach (var box in ready) MailboxApi.Queue(db, box, null);
        await db.SaveChangesAsync(ct);
        var queued = await db.Runs.Where(x => x.State == "Queued").OrderBy(x => x.QueuedAt).Take(available).ToListAsync(ct);
        var picked = new List<Guid>();
        foreach (var run in queued)
        {
            var box = await db.Mailboxes.SingleAsync(x => x.Id == run.MailboxId, ct);
            if (box.Paused || box.RetiredAt != null || (run.RequestedBy == null ? !box.Automatic :
                !await db.Users.AnyAsync(x => x.Id == run.RequestedBy && x.SuperAdmin && !x.Disabled && x.TwoFactorEnabled, ct)))
            {
                run.FinishedAt = now;
                run.State = "Cancelled";
                continue;
            }
            run.State = "Running";
            run.StartedAt = now;
            picked.Add(run.Id);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return picked.ToArray();
    }

    async Task RunAsync(Guid id, CancellationToken ct)
    {
        string? error = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<InvoiceDb>();
            var run = await db.Runs.AsNoTracking().SingleAsync(x => x.Id == id, ct);
            var box = await db.Mailboxes.AsNoTracking().SingleAsync(x => x.Id == run.MailboxId && x.CompanyId == run.CompanyId, ct);
            await scope.ServiceProvider.GetRequiredService<Receiver>().ReceiveAsync(run, box, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            error = e switch
            {
                MailKit.Security.AuthenticationException => "Không đăng nhập được IMAP.",
                MailKit.Security.SslHandshakeException => "Không xác minh được chứng chỉ TLS.",
                InvalidDataException => "Kiểm tra tính toàn vẹn XML.",
                _ => "Gián đoạn đồng bộ. Kiểm tra kết nối và kho dữ liệu."
            };
            log.LogWarning("Intake run {Run} stopped ({Kind})", id, e.GetType().Name);
        }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<InvoiceDb>();
                var run = await db.Runs.SingleAsync(r => r.Id == id, ct);
                if (run.FinishedAt != null) return;
                var box = await db.Mailboxes.SingleAsync(x => x.Id == run.MailboxId, ct);
                var now = DateTimeOffset.UtcNow;
                run.FinishedAt = now;
                run.State = error == null ? "Done" : "Failed";
                run.Error = box.Issue = error;
                box.Failures = error == null ? 0 : Math.Min(box.Failures + 1, 10);
                var delay = error == null ? box.Minutes : Math.Max(box.Minutes, Math.Min(360, 5 * (1 << (box.Failures - 1))));
                box.NextAt = box.Automatic && !box.Paused ? now.AddMinutes(delay) : null;
                db.Events.Add(new AuditEvent
                {
                    CompanyId = box.CompanyId,
                    ActorId = run.RequestedBy,
                    TargetId = id,
                    Action = "Sync " + run.State,
                    Result = error == null ? 200 : 503
                });
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Retrying intake status update for {Run}", id);
                await Task.Delay(5000, ct);
            }
        }
    }
}
