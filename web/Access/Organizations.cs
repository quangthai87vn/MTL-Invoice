using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record CompanyForm(string Name, string ShortName, string TaxId, string ProposedEmail);
internal sealed class CompanyInfo
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required string TaxId { get; init; }
    public required string ProposedEmail { get; init; }
    public required string Status { get; init; }
    public required string Role { get; init; }
}
internal sealed record InviteForm(string Email, string Role);
internal sealed record AcceptForm(string Token, string Email, string? FullName, string? Password);
internal sealed record Assignment(string Role, int Version);

internal static partial class Organizations
{
    public static void MapOrganizations(this RouteGroupBuilder v2)
    {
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
            if (!actor.SuperAdmin && !await db.Members.AnyAsync(m => m.UserId == actor.Id && m.RevokedAt == null && m.Role == Roles.Admin))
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
            var members = db.Members.Where(m => m.CompanyId == companyId && m.RevokedAt == null && !m.User.SuperAdmin);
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
        group.MapPost("/invitations", Invite);
        group.MapGet("/invitations", async (Guid companyId, HttpContext c, InvoiceDb db, int? page) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            return await Page(db.Invitations.Where(i => i.CompanyId == companyId && i.Closed == null && i.Expires > DateTimeOffset.UtcNow)
                .OrderByDescending(i => i.Expires).Select(i => new { i.Id, i.Email, i.Role, i.Expires }), page);
        });
        group.MapDelete("/invitations/{id:guid}", async (Guid companyId, Guid id, HttpContext c, InvoiceDb db) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            var invite = await db.Invitations.SingleOrDefaultAsync(i => i.CompanyId == companyId && i.Id == id && i.Closed == null);
            if (invite == null) return Results.NotFound();
            if (!Roles.CanAssign(c.Actor(), invite.Role)) return Results.StatusCode(403);
            invite.Closed = DateTimeOffset.UtcNow;
            c.Target(id);
            return Results.Ok();
        });
        group.MapPut("/members/{userId:guid}", (Guid companyId, Guid userId, HttpContext c, InvoiceDb db, Assignment input) =>
            Assign(companyId, userId, c, db, input.Version, input.Role ?? ""));
        group.MapDelete("/members/{userId:guid}", (Guid companyId, Guid userId, HttpContext c, InvoiceDb db, int version) =>
            Assign(companyId, userId, c, db, version, null));
        group.MapGet("/members/{userId:guid}/roles", async (Guid companyId, Guid userId, HttpContext c, InvoiceDb db) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            return await UserRoles(db, c.Actor(), userId, companyId);
        });
        v2.MapGet("/admin/users/{userId:guid}/roles", async (Guid userId, HttpContext c, InvoiceDb db) =>
            c.Actor().SuperAdmin ? await UserRoles(db, c.Actor(), userId, null) : Results.StatusCode(403))
            .RequireAuthorization();
        group.MapGet("/audit-events", async (Guid companyId, HttpContext c, InvoiceDb db, [AsParameters] AuditFilter filter) =>
        {
            if (await Denied(c, db, companyId) is IResult denial) return denial;
            if (filter.ScopeId != null && filter.ScopeId != companyId) return Results.NotFound();
            return await Events(db, companyId, filter);
        });
        v2.MapGet("/admin/audit-events", async (HttpContext c, InvoiceDb db, [AsParameters] AuditFilter filter) =>
            c.Actor().SuperAdmin ? await Events(db, filter.ScopeId, filter) : Results.StatusCode(403)).RequireAuthorization();
    }

    static async Task<IResult> UserRoles(InvoiceDb db, Person actor, Guid userId, Guid? companyId)
    {
        var links = db.Members.Where(x => x.UserId == userId && !x.User.SuperAdmin && x.RevokedAt == null);
        if (companyId != null && !await links.AnyAsync(x => x.CompanyId == companyId)) return Results.NotFound();
        // Reading invoices elsewhere does not entitle an admin to view that company's staff.
        var entries = await (from m in links
            join co in db.Companies on m.CompanyId equals co.Id
            where actor.SuperAdmin || db.Members.Any(a => a.UserId == actor.Id && a.CompanyId == co.Id &&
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
        where user.SuperAdmin || role != null
        select new CompanyInfo
        {
            Id = co.Id,
            Name = co.Name,
            ShortName = co.ShortName,
            TaxId = co.TaxId,
            ProposedEmail = co.ProposedEmail,
            Status = co.Status,
            Role = user.SuperAdmin ? Roles.Super : role!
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
        if (company == null)
        {
            db.Companies.Add(new Company { Id = id, Name = name, ShortName = shortName, TaxId = tax, ProposedEmail = email });
            if (!c.Actor().SuperAdmin) db.Members.Add(new CompanyMember
            {
                CompanyId = id,
                UserId = c.Actor().Id,
                Role = Roles.Admin,
                AssignedAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            company.Name = name;
            company.ShortName = shortName;
            if (company.ProposedEmail != email && await db.Mailboxes.AnyAsync(m=>m.CompanyId==id && m.RetiredAt==null))
                    company.Status="ChangePending";
                company.ProposedEmail = email;
        }
        c.Scope(id);
        return Results.Ok(new { id });
    }

    static async Task<IResult> Assign(Guid companyId, Guid userId, HttpContext c, InvoiceDb db, int version, string? role)
    {
        if (await Denied(c, db, companyId) is IResult denial) return denial;
        var member = await db.Members.Include(m => m.User).SingleOrDefaultAsync(m => m.CompanyId == companyId &&
            m.UserId == userId && m.RevokedAt == null && !m.User.SuperAdmin);
        if (member == null) return Results.NotFound();
        c.Target(userId);
        var actor = c.Actor();
        if (actor.Id == userId || !Roles.CanAssign(actor, member.Role) ||
            role != null && !Roles.CanAssign(actor, role)) return Results.StatusCode(403);
        if (version != member.Version) return Results.Conflict("Phân công đã thay đổi. Hãy tải lại.");
        if (role is null or Roles.Viewer) await db.ExpireReportsAsync(userId, companyId);
        if (member.Role == Roles.Admin && role != Roles.Admin)
            await db.Invitations.Where(i => i.CompanyId == companyId && i.IssuerId == userId && i.Closed == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Closed, DateTimeOffset.UtcNow));
        if (role == null) member.RevokedAt = DateTimeOffset.UtcNow;
        else
        {
            if (role == Roles.Admin && member.Role != role) await db.RevokeAsync(userId);
            member.Role = role;
            member.AssignedAt = DateTimeOffset.UtcNow;
            c.Items["operation"] = role;
        }
        member.Version++;
        return Results.Ok();
    }

    static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    static async Task<IResult> Invite(Guid companyId, HttpContext c, InvoiceDb db, InviteForm form)
    {
        if (await Denied(c, db, companyId) is IResult denial) return denial;
        var email = Accounts.Email(form.Email);
        var actor = c.Actor();
        if (email == "") return Results.BadRequest("Email chưa hợp lệ.");
        if (email == actor.Email || !Roles.CanAssign(actor, form.Role)) return Results.StatusCode(403);
        if (await db.Members.AnyAsync(m => m.CompanyId == companyId && m.RevokedAt == null && m.User.Email == email))
            return Results.Conflict("Đã có phân công tại công ty này.");
        var prior = await db.Invitations.SingleOrDefaultAsync(i => i.CompanyId == companyId && i.Email == email && i.Closed == null);
        if (prior != null)
        {
            if (!Roles.CanAssign(actor, prior.Role)) return Results.StatusCode(403);
            prior.Closed = DateTimeOffset.UtcNow;
        }
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation
        {
            CompanyId = companyId,
            Email = email,
            Role = form.Role,
            Digest = Digest(token),
            IssuerId = actor.Id,
            Expires = DateTimeOffset.UtcNow.AddHours(48)
        };
        db.Invitations.Add(invitation);
        c.Target(invitation.Id);
        c.Items["operation"] = form.Role;
        return Results.Ok(new { token, invitation.Expires });
    }

    static async Task<IResult> Accept(AcceptForm form, HttpContext c, InvoiceDb db, UserManager<Person> users)
    {
        var email = Accounts.Email(form.Email);
        var error = Results.BadRequest("Lời mời không hợp lệ hoặc đã hết hạn. Nếu đã có tài khoản, hãy đăng nhập đúng email trước.");
        if (form.Token is not { Length: 43 } || email == "") return error;
        var digest = Digest(form.Token);
        var i = await db.Invitations.SingleOrDefaultAsync(x => x.Digest == digest && x.Email == email &&
            x.Closed == null && x.Expires > DateTimeOffset.UtcNow);
        if (i == null) return error;
        var issuer = await db.Users.FindAsync(i.IssuerId);
        if (issuer == null || issuer.Disabled || !Roles.CanAssign(issuer, i.Role) || !issuer.SuperAdmin &&
            !await db.Members.AnyAsync(m => m.UserId == issuer.Id && m.CompanyId == i.CompanyId && m.RevokedAt == null && m.Role == Roles.Admin))
            return error;
        var user = await users.FindByEmailAsync(email);
        if (user == null)
        {
            if (c.User.Identity?.IsAuthenticated == true || form.FullName?.Trim() is not { Length: > 0 and <= 100 } ||
               form.Password is not { Length: >= 12 and <= 256 }) return error;
            user = new Person { UserName = email, Email = email, FullName = form.FullName.Trim(), EmailConfirmed = true };
            if (!(await users.CreateAsync(user, form.Password)).Succeeded) return Accounts.InvalidPassword();
        }
        else if (user.Disabled || user.SuperAdmin || (c.Items[typeof(Person)] as Person)?.Id != user.Id) return error;
        var member = await db.Members.FindAsync(i.CompanyId, user.Id);
        if (member == null)
            db.Members.Add(new CompanyMember { CompanyId = i.CompanyId, UserId = user.Id, AssignedAt = DateTimeOffset.UtcNow, Role = i.Role });
        else
        {
            if (member.RevokedAt == null) return error;
            member.Role = i.Role;
            member.RevokedAt = null;
            member.AssignedAt = DateTimeOffset.UtcNow;
            member.Version++;
        }
        c.Scope(i.CompanyId);
        c.Target(user.Id);
        c.Items["operation"] = i.Role;
        i.Closed = DateTimeOffset.UtcNow;
        if (i.Role == Roles.Admin) await db.RevokeAsync(user.Id);
        return Results.Ok();
    }
}
