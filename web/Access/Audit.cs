using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record AuditFilter(Guid? ScopeId, string? Actor, string? Target, string? Action, string? Source,
    string? Result, DateOnly? From, DateOnly? To, int? Page, int? PageSize, Guid? ActorId, Guid? TargetId);

internal static partial class Organizations
{
    static Task<IResult> Events(InvoiceDb db, Guid? companyId, AuditFilter f)
    {
        if (f.From > f.To || f.From?.Year is 1 or 9999 || f.To?.Year is 1 or 9999 ||
            f.Source is not (null or "staff" or "system" or "anonymous") ||
            f.Result is not (null or "success" or "denied" or "error") ||
            new[] { f.Actor, f.Target, f.Action }.Any(x => x != null && (x.Length > 256 || x.Any(char.IsControl))))
            return Task.FromResult<IResult>(Results.BadRequest("Kiểm tra bộ lọc và khoảng ngày."));
        var query = db.Events.AsQueryable();
        if (f.ActorId != null) query = query.Where(x => x.ActorId == f.ActorId);
        if (f.TargetId != null) query = query.Where(x => x.TargetId == f.TargetId);
        if (companyId != null) query = query.Where(e => e.CompanyId == companyId);
        static DateTimeOffset Midnight(DateOnly date) =>
            new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        if (f.From != null)
        {
            var start = Midnight(f.From.Value);
            query = query.Where(e => e.At >= start);
        }
        if (f.To != null)
        {
            var end = Midnight(f.To.Value.AddDays(1));
            query = query.Where(e => e.At < end);
        }
        if (f.Result == "success") query = query.Where(e => e.Result < 400);
        if (f.Result == "denied") query = query.Where(e => e.Result >= 400 && e.Result < 500);
        if (f.Result == "error") query = query.Where(e => e.Result >= 500);
        if (f.Action != null) query = query.Where(e => e.Action.ToLower().Contains(f.Action.Trim().ToLower()));
        var rows = from e in query
                   join u in db.Users on e.ActorId equals u.Id into people
                   from person in people.DefaultIfEmpty()
                   join co in db.Companies on e.CompanyId equals co.Id into scope
                   from company in scope.DefaultIfEmpty()
                   join t in db.Users on e.TargetId equals t.Id into targets
                   from target in targets.DefaultIfEmpty()
                   select new
                   {
                       e.Id, e.At, e.CompanyId, e.Action, e.Result, e.TargetId, e.ActorId, e.Before, e.After, e.Reason,
                       source = e.Action.StartsWith("--") || e.Action.StartsWith("Sync ") && e.ActorId == null
                           ? "system" : e.ActorId == null ? "anonymous" : "staff",
                       actor = person == null ? (e.Action.StartsWith("--") ? "CLI" : e.Action.StartsWith("Sync ") ? "Tự động" : "Chưa đăng nhập") : person.FullName,
                       company = company == null ? null : company.ShortName,
                       target = target == null ? null : target.FullName
                   };
        if (f.Actor != null) rows = rows.Where(e => e.actor.ToLower().Contains(f.Actor.Trim().ToLower()));
        if (f.Source != null) rows = rows.Where(e => e.source == f.Source);
        if (f.Target != null)
        {
            var key = f.Target.Trim().ToLowerInvariant();
            rows = rows.Where(e => e.target != null && e.target.ToLower().Contains(key) ||
                e.TargetId != null && e.TargetId.Value.ToString().Contains(key));
        }
        return Page(rows.OrderByDescending(e => e.Id), f.Page, f.PageSize);
    }
}
