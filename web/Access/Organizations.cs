using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record CompanyForm(string Name, string ShortName, string TaxId, string ProposedEmail, int? AdminVersion = null);
internal sealed class CompanyInfo
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required string TaxId { get; init; }
    public required string ProposedEmail { get; init; }
    public required string Status { get; init; }
    public required string Role { get; init; }
    public int AdminVersion { get; init; }
    public Guid? CreatedByUserId { get; init; }
    public string? CreatedBy { get; init; }
    public string? UpdatedBy { get; init; }
}
internal sealed record InviteForm(string Email, string Role, bool IssueLink = false);
internal sealed record InviteLink(DateTimeOffset? PreviousIssuedAt);
internal sealed record InvitePreview(string Token);
internal sealed record AcceptForm(string Token, string Email, string? FullName, string? Password);
internal sealed record Assignment(string Role, int Version);

internal static partial class Organizations
{
    public static void MapOrganizations(this RouteGroupBuilder v2)
    {
        v2.MapPost("/invitations/preview", Preview).RequireRateLimiting("signin");
        v2.MapPost("/invitations/accept", Accept).RequireRateLimiting("signin");
        var companies = v2.MapGroup("/companies").RequireAuthorization();
        companies.MapGet("", async (HttpContext c, InvoiceDb db, string? q, int? page, int? pageSize) =>
        {
            var list = Visible(db, c.Actor());
            var term = q?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(term)) list = list.Where(x => x.Name.ToLower().Contains(term) ||
                x.ShortName.ToLower().Contains(term) || x.TaxId.Contains(term) || x.ProposedEmail.Contains(term));
            return await Page(list.OrderBy(x => x.Name).ThenBy(x => x.Id), page, pageSize);
        });
        companies.MapPost("", async (HttpContext c, InvoiceDb db, CompanyForm form) =>
        {
            var actor = c.Actor();
            if (!actor.IsSystemAdmin)
                return Results.StatusCode(403);
            return await Save(db, c, form, null);
        });
        var group = companies.MapGroup("/{companyId:guid}");
        group.MapGet("", async (Guid companyId, HttpContext c, InvoiceDb db) =>
            await Visible(db, c.Actor()).SingleOrDefaultAsync(x => x.Id == companyId) is CompanyInfo info ?
                Results.Ok(info) : Results.NotFound());
        group.MapPatch("", async (Guid companyId, HttpContext c, InvoiceDb db, CompanyForm form) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            return await Save(db, c, form, await db.Companies.SingleAsync(x => x.Id == companyId));
        });
        group.MapGet("/members", async (Guid companyId, HttpContext c, InvoiceDb db, int? page, int? pageSize, string? q) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            var members = db.Members.Where(m => m.CompanyId == companyId && m.RevokedAt == null && m.User.SystemRole == Roles.None);
            var term = q?.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(term)) members = members.Where(m => m.User.NormalizedEmail!.Contains(term) ||
                m.User.FullName.ToUpper().Contains(term));
            return await Page(members.OrderBy(m => m.User.NormalizedEmail).Select(m => new
            {
                m.UserId,
                m.User.FullName,
                m.User.Email,
                m.Role,
                m.Version,
                m.AssignedAt
            }), page, pageSize);
        });
        group.MapPost("/invitations", Invite).RequireRateLimiting("signin");
        group.MapPost("/invitations/{id:guid}/link", (Guid companyId, Guid id, InviteLink request, HttpContext c, InvoiceDb db) =>
            IssueLink(id, companyId, request, c, db)).RequireRateLimiting("signin");
        group.MapGet("/invitations", async (Guid companyId, HttpContext c, InvoiceDb db, int? page) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            return await Page(db.Invitations.Where(i => i.CompanyId == companyId && i.Closed == null && i.Expires > DateTimeOffset.UtcNow)
                .OrderByDescending(i => i.Expires).Select(i => new { i.Id, i.Email, i.Role, i.DeliveredAt, i.Expires }), page);
        });
        group.MapDelete("/invitations/{id:guid}", async (Guid companyId, Guid id, HttpContext c, InvoiceDb db) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            var invite = await db.Invitations.SingleOrDefaultAsync(i => i.CompanyId == companyId && i.Id == id && i.Closed == null);
            if (invite == null) return Results.NotFound();
            if (await db.Users.AnyAsync(x => x.Email == invite.Email && x.SystemRole != Roles.None) || !Roles.CanAssign(c.Actor(), invite.Role)) return Results.StatusCode(403);
            invite.Closed = DateTimeOffset.UtcNow;
            c.Target(id);
            return Results.Ok();
        });
        group.MapPut("/members/{userId:guid}", (Guid companyId, Guid userId, HttpContext c, InvoiceDb db, Assignment input) =>
            Assign(companyId, userId, c, db, input.Version, input.Role ?? "")).RequireRateLimiting("signin");
        group.MapDelete("/members/{userId:guid}", (Guid companyId, Guid userId, HttpContext c, InvoiceDb db, int version) =>
            Assign(companyId, userId, c, db, version, null)).RequireRateLimiting("signin");
        group.MapGet("/members/{userId:guid}/roles", async (Guid companyId, Guid userId, HttpContext c, InvoiceDb db) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            return await UserRoles(db, c.Actor(), userId, companyId);
        });
        v2.MapGet("/admin/users/{userId:guid}/roles", async (Guid userId, HttpContext c, InvoiceDb db) =>
            c.Actor().IsSystemAdmin ? await UserRoles(db, c.Actor(), userId, null) : Results.StatusCode(403))
            .RequireAuthorization();
        group.MapGet("/audit-events", async (Guid companyId, HttpContext c, InvoiceDb db, [AsParameters] AuditFilter filter) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            if (filter.ScopeId != null && filter.ScopeId != companyId) return Results.NotFound();
            return await Events(db, companyId, filter);
        });
        v2.MapGet("/admin/audit-events", async (HttpContext c, InvoiceDb db, [AsParameters] AuditFilter filter) =>
            c.Actor().IsSystemAdmin ? await Events(db, filter.ScopeId, filter) : Results.StatusCode(403)).RequireAuthorization();
    }

    static async Task<IResult> UserRoles(InvoiceDb db, Person actor, Guid userId, Guid? companyId)
    {
        var links = db.Members.Where(x => x.UserId == userId && x.User.SystemRole == Roles.None && x.RevokedAt == null);
        if (companyId != null && !await links.AnyAsync(x => x.CompanyId == companyId)) return Results.NotFound();
        // Reading invoices elsewhere does not entitle an admin to view that company's staff.
        var entries = await (from m in links
            join co in db.Companies on m.CompanyId equals co.Id
            where actor.IsSystemAdmin || db.Members.Any(a => a.UserId == actor.Id && a.CompanyId == co.Id &&
                a.Role == Roles.Admin && a.RevokedAt == null)
            orderby co.Name, co.Id
            select new { co.Id, co.Name, co.TaxId, m.Role, m.AssignedAt }).ToArrayAsync();
        return Results.Ok(entries);
    }

    public static async Task<IResult> Page<T>(IQueryable<T> query, int? page, int? size = null)
    {
        if (!BookQuery.ValidSize(size)) return Results.BadRequest();
        var pageSize = size ?? 20;
        var total = await query.CountAsync();
        var current = Math.Clamp(page ?? 1, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        var items = await query.Skip((current - 1) * pageSize).Take(pageSize).ToListAsync();
        return Results.Ok(new { page = current, pageSize, total, items });
    }

    public static IQueryable<CompanyInfo> Visible(InvoiceDb db, Person user) =>
        from co in db.Companies
        let role = db.Members.Where(m => m.CompanyId == co.Id && m.UserId == user.Id && m.RevokedAt == null)
            .Select(m => m.Role).FirstOrDefault()
        where user.IsSystemAdmin || role != null
        select new CompanyInfo
        {
            Id = co.Id,
            Name = co.Name,
            ShortName = co.ShortName,
            TaxId = co.TaxId,
            ProposedEmail = co.ProposedEmail,
            Status = co.Status,
            Role = user.IsSystemAdmin ? user.SystemRole : role!,
            AdminVersion = co.AdminVersion,
            CreatedByUserId = user.IsSystemAdmin ? co.CreatedByUserId : null,
            CreatedBy = user.IsSystemAdmin ? db.Users.Where(x => x.Id == co.CreatedByUserId).Select(x => x.FullName).FirstOrDefault() : null,
            UpdatedBy = user.IsSystemAdmin ? db.Users.Where(x => x.Id == co.UpdatedByUserId).Select(x => x.FullName).FirstOrDefault() : null
        };

    static async Task<IResult?> Denied(HttpContext c, InvoiceDb db, Guid id)
    {
        var co = await Visible(db, c.Actor()).SingleOrDefaultAsync(x => x.Id == id);
        if (co == null) return Results.NotFound();
        c.Scope(id);
        return co.Role is Roles.Admin or Roles.Super ? null : Results.StatusCode(403);
    }

    static async Task<IResult> Save(InvoiceDb db, HttpContext c, CompanyForm form, Company? company)
    {
        var name = form.Name?.Trim();
        var shortName = form.ShortName?.Trim();
        var tax = form.TaxId?.Trim() ?? "";
        var email = Accounts.Email(form.ProposedEmail);
        if (name is not { Length: > 0 and <= 160 } || shortName is not { Length: > 0 and <= 60 } ||
           !Regex.IsMatch(tax, @"\A[0-9]{10}(-[0-9]{3})?\z") || email == "")
            return Results.BadRequest("Kiểm tra tên, MST và email dự kiến.");
        if (company != null && company.TaxId != tax)
            return Results.BadRequest("Không thể thay MST của hồ sơ.");
        var id = company?.Id ?? Guid.NewGuid();
        if (await db.Companies.AnyAsync(x => x.Id != id && (x.TaxId == tax || x.ProposedEmail == email)))
            return Results.Conflict("Thông tin không thể sử dụng cho hồ sơ này.");
        if (company != null && form.AdminVersion != company.AdminVersion)
            return Results.Conflict("Hồ sơ đã thay đổi. Tải lại trước khi sửa.");
        if (company == null)
        {
            company = new Company { Id = id, Name = name, ShortName = shortName, TaxId = tax, ProposedEmail = email,
                CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = c.Actor().Id };
            db.Companies.Add(company);
        }
        else
        {
            c.Items["before"] = company.Name + " · " + company.ShortName + " · " + company.ProposedEmail;
            company.AdminVersion++;
            company.Name = name;
            company.ShortName = shortName;
            if (company.ProposedEmail != email && await db.Mailboxes.AnyAsync(m=>m.CompanyId==id && m.RetiredAt==null))
                    company.Status="ChangePending";
            company.ProposedEmail = email;
        }
        company.UpdatedByUserId = c.Actor().Id;
        company.UpdatedAt = DateTimeOffset.UtcNow;
        c.Items["after"] = name + " · " + shortName + " · " + email;
        c.Scope(id);
        return Results.Ok(new { id, company.AdminVersion });
    }

    static async Task<IResult> Assign(Guid companyId, Guid userId, HttpContext c, InvoiceDb db, int version, string? role)
    {
        if (await Denied(c, db, companyId) is IResult denial) return denial;
        var member = await db.Members.Include(m => m.User).SingleOrDefaultAsync(m => m.CompanyId == companyId &&
            m.UserId == userId && m.RevokedAt == null && m.User.SystemRole == Roles.None);
        if (member == null) return Results.NotFound();
        c.Target(userId);
        var actor = c.Actor();
        if (actor.Id == userId || member.Role == Roles.Admin && !actor.IsSystemAdmin ||
            role != null && !Roles.CanAssign(actor, role)) return Results.StatusCode(403);
        if (version != member.Version) return Results.Conflict("Phân công đã thay đổi. Hãy tải lại.");
        c.Items["before"] = member.Role;
        c.Items["after"] = role ?? Roles.None;
        if (!await Governance.Confirm(c)) return Results.StatusCode(403);
        await Governance.Invalidate(db, member.User, actor.Id);
        if (member.Role == Roles.Admin && role != Roles.Admin)
            await db.Invitations.Where(i => i.CompanyId == companyId && i.IssuerId == userId && i.Closed == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Closed, DateTimeOffset.UtcNow));
        if (role == null) member.RevokedAt = DateTimeOffset.UtcNow;
        else
        {
            member.Role = role;
            member.AssignedAt = DateTimeOffset.UtcNow;
            c.Items["operation"] = role;
        }
        member.Version++;
        return Results.Ok();
    }

    internal static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    static async Task<IResult> Invite(Guid companyId, HttpContext c, InvoiceDb db, InviteForm form)
    {
        if (await Denied(c, db, companyId) is IResult denial) return denial;
        var email = Accounts.Email(form.Email);
        var actor = c.Actor();
        if (email == "") return Results.BadRequest("Email chưa hợp lệ.");
        if (email == actor.Email || !Roles.CanAssign(actor, form.Role) ||
            await db.Users.AnyAsync(x => x.Email == email && x.SystemRole != Roles.None)) return Results.StatusCode(403);
        if (!await Governance.Confirm(c)) return Results.StatusCode(403);
        if (await db.Members.AnyAsync(m => m.CompanyId == companyId && m.RevokedAt == null && m.User.Email == email))
            return Results.Conflict("Đã có phân công tại công ty này.");
        var prior = await db.Invitations.SingleOrDefaultAsync(i => i.CompanyId == companyId && i.Email == email && i.Closed == null);
        if (prior != null)
        {
            if (!Roles.CanAssign(actor, prior.Role)) return Results.StatusCode(403);
            prior.Closed = DateTimeOffset.UtcNow;
        }

        var invitation = new Invitation
        {
            CompanyId = companyId,
            Email = email,
            Role = form.Role,
            Digest = Governance.Pending(),
            IssuerId = actor.Id,
            Expires = DateTimeOffset.UtcNow.AddHours(48)
        };
        db.Invitations.Add(invitation);
        c.Target(invitation.Id);
        c.Items["operation"] = form.Role;
        return Governance.Receipt(invitation, form.IssueLink);
    }

    static async Task<Person?> Issuer(Invitation i, InvoiceDb db)
    {
        var issuer = await db.Users.FindAsync(i.IssuerId);
        if (issuer == null || issuer.Disabled || issuer.LockoutEnd > DateTimeOffset.UtcNow || !issuer.TwoFactorEnabled) return null;
        if (i.CompanyId == null)
            return issuer.IsSystemAdmin && i.Role is (Roles.Admin or Roles.None) && i.Name != null ? issuer : null;
        if (!Roles.CanAssign(issuer, i.Role) || !issuer.IsSystemAdmin &&
            !await db.Members.AnyAsync(m => m.UserId == issuer.Id && m.CompanyId == i.CompanyId && m.RevokedAt == null && m.Role == Roles.Admin))
            return null;
        return issuer;
    }

    internal static async Task<IResult> IssueLink(Guid id, Guid? companyId, InviteLink request, HttpContext c, InvoiceDb db)
    {
        if (companyId is Guid scope)
        {
            if (await Denied(c, db, scope) is IResult denial) return denial;
        }
        else if (!c.Actor().IsSystemAdmin) return Results.StatusCode(403);
        if (!await Governance.Confirm(c)) return Results.StatusCode(403);
        var i = await db.Invitations.SingleOrDefaultAsync(x => x.Id == id && (companyId == null || x.CompanyId == companyId)
            && x.Closed == null && x.Expires > DateTimeOffset.UtcNow);
        if (i == null) return Results.NotFound();
        c.Target(id);
        if (i.CompanyId is Guid company) c.Scope(company);
        if (i.DeliveredAt != request.PreviousIssuedAt)
            return Results.Conflict("Liên kết đã thay đổi. Hãy tải lại danh sách trước khi tiếp tục.");
        if (await Issuer(i, db) == null ||
            await db.Users.AnyAsync(u => u.Email == i.Email && (u.Disabled || u.SystemRole != Roles.None || i.CompanyId == null)))
            return Results.StatusCode(403);
        return Governance.Receipt(i, true);
    }

    static async Task<Invitation?> OpenInvitation(string? token, InvoiceDb db)
    {
        if (token is not { Length: 43 }) return null;
        var digest = Digest(token);
        return await db.Invitations.SingleOrDefaultAsync(i => i.Digest == digest && i.DeliveredAt != null &&
            i.Closed == null && i.Expires > DateTimeOffset.UtcNow);
    }

    // Never return the invitee's email, name or grants to the public form.
    static async Task<IResult> Preview(InvitePreview form, HttpContext c, InvoiceDb db)
    {
        var i = await OpenInvitation(form.Token, db);
        var error = Results.BadRequest("Liên kết không hợp lệ, đã hết hạn, đã dùng hoặc đã được thay thế. Hãy xin liên kết mới từ quản trị viên.");
        if (i == null || await Issuer(i, db) == null) return error;
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == i.Email);
        if (user != null && (user.Disabled || user.IsSystemAdmin || i.CompanyId == null)) return error;
        return Results.Ok(new { existing = user != null, needsName = i.CompanyId != null && user == null,
            matches = user != null && (c.Items[typeof(Person)] as Person)?.Id == user.Id });
    }

    static async Task<IResult> Accept(AcceptForm form, HttpContext c, InvoiceDb db, UserManager<Person> users)
    {
        var email = Accounts.Email(form.Email);
        var error = Results.BadRequest("Kiểm tra đúng email được mời và dùng liên kết mới nhất còn hiệu lực.");
        var i = await OpenInvitation(form.Token, db);
        if (i == null || email == "" || i.Email != email) return error;
        var issuer = await Issuer(i, db);
        if (issuer == null) return error;
        if (i.CompanyId == null)
            return await Governance.Accept(i, issuer, form, c, db, users, error);
        var user = await users.FindByEmailAsync(email);
        if (user == null)
        {
            if (c.User.Identity?.IsAuthenticated == true || form.FullName?.Trim() is not { Length: > 0 and <= 100 } ||
               form.Password is not { Length: >= 12 and <= 256 }) return error;
            user = new Person { UserName = email, Email = email, FullName = form.FullName.Trim(), CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = issuer.Id, EmailConfirmed = true };
            if (!(await users.CreateAsync(user, form.Password)).Succeeded) return Accounts.InvalidPassword();
        }
        else if (user.Disabled || user.IsSystemAdmin || (c.Items[typeof(Person)] as Person)?.Id != user.Id) return error;
        var member = await db.Members.FindAsync(i.CompanyId.Value, user.Id);
        if (member == null)
            db.Members.Add(new CompanyMember { CompanyId = i.CompanyId.Value, UserId = user.Id, AssignedAt = DateTimeOffset.UtcNow, Role = i.Role });
        else
        {
            if (member.RevokedAt == null) return error;
            member.Role = i.Role;
            member.RevokedAt = null;
            member.AssignedAt = DateTimeOffset.UtcNow;
            member.Version++;
        }
        c.Scope(i.CompanyId.Value);
        c.Target(user.Id);
        c.Items["operation"] = i.Role;
        i.Closed = DateTimeOffset.UtcNow;
        if (c.User.Identity?.IsAuthenticated == true) await Governance.Invalidate(db, user, issuer.Id);
        return Results.Ok();
    }
}
