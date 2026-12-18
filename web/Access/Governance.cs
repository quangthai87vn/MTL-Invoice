using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record StaffGrant(Guid CompanyId, string Role);
internal sealed record NewOffer(string Name, string Email, string Role, StaffGrant[]? Grants, bool IssueLink = false);
internal sealed record AccountChange(string Operation, int Version, StaffGrant[]? Grants);

internal static class Governance
{
    static IResult Deny() => Results.StatusCode(403);
    static IResult Conflict() => Results.Conflict("Dữ liệu đã thay đổi. Hãy tải lại và xác nhận.");
    public static object Permissions(Person actor) => new
    {
        companies = actor.IsSystemAdmin, mailboxes = actor.IsSystemAdmin, users = actor.IsSystemAdmin,
        audit = actor.IsSystemAdmin, legacy = actor.IsSystemAdmin, superAccounts = actor.SuperAdmin,
        matrix = new[]
        {
            new { name = "Xem hóa đơn và hàng hóa", rights = new[]{"Có","Có","Được giao","Được giao"} },
            new { name = "Đối soát, tải XML và xuất Excel", rights = new[]{"Có","Có","Được giao","—"} },
            new { name = "Công ty, hộp thư, lịch quét và kho cũ", rights = new[]{"Có","Có","—","—"} },
            new { name = "Nhân viên, Admin khác và nhật ký hệ thống", rights = new[]{"Có","Có","—","—"} },
            new { name = "Quản lý Super Admin khác", rights = new[]{"Có","—","—","—"} }
        }
    };

    // A fixed set of reasons prevents accidental credentials in free text.
    static readonly Dictionary<string,string> Reasons = new()
    {
        ["onboard"]="Tiếp nhận nhân sự", ["rotate"]="Thay đổi nhiệm vụ",
        ["leave"]="Ngừng công tác", ["security"]="Bảo vệ tài khoản",
        ["mailbox"]="Thay kết nối", ["review"]="Rà soát phân quyền"
    };
    public static async Task<bool> Confirm(HttpContext c)
    {
        if (!Reasons.TryGetValue(c.Request.Headers["X-Reason"].ToString(), out var why)) return false;
        c.Items["reason"] = why;
        var code = c.Request.Headers["X-Confirm-Code"].ToString();
        var users = c.RequestServices.GetRequiredService<UserManager<Person>>();
        return c.Actor().TwoFactorEnabled && code.Length == 6 && code.All(char.IsAsciiDigit) &&
            await users.VerifyTwoFactorTokenAsync(c.Actor(), TokenOptions.DefaultAuthenticatorProvider, code);
    }

    public static void Map(RouteGroupBuilder v2)
    {
        var group = v2.MapGroup("/admin").RequireAuthorization();
        group.MapGet("/users", List);
        group.MapPost("/users/{userId:guid}", Manage).RequireRateLimiting("signin");
        group.MapPost("/offers", Invite).RequireRateLimiting("signin");
        group.MapPost("/offers/{id:guid}/link", (Guid id, InviteLink request, HttpContext c, InvoiceDb db) =>
            Organizations.IssueLink(id, null, request, c, db)).RequireRateLimiting("signin");
        group.MapGet("/offers", async (HttpContext c, InvoiceDb db, int? page) =>
        {
            if (!c.Actor().IsSystemAdmin) return Deny();
            return await Organizations.Page(db.Invitations.Where(i => i.Closed == null && i.Expires > DateTimeOffset.UtcNow)
                .OrderByDescending(i => i.Expires).Select(i => new { i.Id, i.Name, i.Email, i.Role, i.DeliveredAt, i.Expires }), page);
        });
        group.MapDelete("/offers/{id:guid}", async (Guid id, HttpContext c, InvoiceDb db) =>
        {
            if (!c.Actor().IsSystemAdmin) return Deny();
            var item = await db.Invitations.SingleOrDefaultAsync(i => i.Id == id && i.Closed == null);
            if (item == null) return Results.NotFound();
            c.Target(id);
            if (await db.Users.AnyAsync(u => u.Email == item.Email && u.SystemRole != Roles.None)) return Deny();
            item.Closed = DateTimeOffset.UtcNow;
            return Results.Ok();
        });
    }

    static async Task<IResult> List(HttpContext c, InvoiceDb db, string? q, string? tab, int? page, int? pageSize)
    {
        var actor = c.Actor();
        if (!actor.IsSystemAdmin) return Deny();
        var term = q?.Trim().ToUpperInvariant() ?? "";
        if (term.Length > 254 || !BookQuery.ValidSize(pageSize)) return Results.BadRequest();
        var now = DateTimeOffset.UtcNow;
        string? searchRole = term switch
        {
            "KẾ TOÁN" or "ACCOUNTANT" => Roles.Accountant, "CHỈ XEM" or "VIEWER" => Roles.Viewer,
            "ADMIN" or "ADMIN CÔNG TY" => Roles.Admin, _ => null
        };
        var all = db.Users.AsNoTracking().Where(x => term == "" || x.NormalizedEmail!.Contains(term) ||
            x.FullName.ToUpper().Contains(term) || x.SystemRole.ToUpper().Contains(term.Replace(" ", "")) ||
            term == "NHÂN VIÊN" && x.SystemRole == Roles.None ||
            searchRole != null && x.SystemRole == Roles.None && db.Members.Any(m => m.UserId == x.Id &&
                m.RevokedAt == null && m.Role == searchRole));
        var managers = all.Where(x => x.SystemRole != Roles.None);
        var employees = all.Where(x => x.SystemRole == Roles.None);
        var locked = all.Where(x => x.Disabled || x.LockoutEnd > now);
        var counts = new[]{await all.CountAsync(), await managers.CountAsync(), await employees.CountAsync(), await locked.CountAsync()};
        var filtered = tab switch { "managers" => managers, "staff" => employees, "locked" => locked, _ => all };
        var total = await filtered.CountAsync();
        var size = pageSize ?? 20;
        var index = Math.Clamp(page ?? 1, 1, Math.Max(1,(total+size-1)/size));
        var items = await filtered.OrderBy(x => x.SystemRole == Roles.Super ? 0 : x.SystemRole == Roles.Admin ? 1 : 2).ThenBy(x => x.NormalizedEmail)
            .Skip((index-1)*size).Take(size).Select(u => new
            {
                u.Id, u.Email, u.FullName, u.SystemRole, superAdmin = u.SystemRole == Roles.Super,
                u.Disabled, temporary = u.LockoutEnd > now, u.TwoFactorEnabled, u.AdminVersion,
                u.CreatedByUserId, u.CreatedAt, u.UpdatedAt,
                createdBy = db.Users.Where(a => a.Id == u.CreatedByUserId).Select(a => a.FullName).FirstOrDefault(),
                grants = db.Members.Where(m => m.UserId == u.Id && m.RevokedAt == null)
                    .OrderBy(m => m.CompanyId).Select(m => new { m.CompanyId, m.Role }).ToArray()
            }).ToListAsync();
        return Results.Ok(new { counts, total, page = index, pageSize = size, items });
    }

    internal static string Pending() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    // The raw secret exists only in this response or in the operator's CLI output.
    static string IssueCode(Invitation invite)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        invite.Digest = Organizations.Digest(token);
        invite.DeliveredAt = DateTimeOffset.UtcNow;
        return token;
    }

    internal static IResult Receipt(Invitation invite, bool issueLink) => issueLink
        ? Results.Ok(new { invite.Id, invite.Expires, invite.Email, token = IssueCode(invite) })
        : Results.Ok(new { invite.Id, invite.Expires });

    static async Task<bool> Valid(InvoiceDb db, StaffGrant[] grants)
    {
        if (grants.Any(x => x == null || x.Role is not (Roles.Accountant or Roles.Viewer))) return false;
        var ids = grants.Select(x => x.CompanyId).Distinct().ToArray();
        return ids.Length == grants.Length && await db.Companies.CountAsync(co => ids.Contains(co.Id)) == ids.Length;
    }

    static async Task<IResult> Invite(NewOffer input, InvoiceDb db, HttpContext c)
    {
        var actor = c.Actor();
        if (!actor.IsSystemAdmin || input.Role is not (Roles.Admin or Roles.None)) return Deny();
        var email = Accounts.Email(input.Email);
        var name = input.Name?.Trim();
        var grants = input.Grants ?? [];
        if (email == "" || name is not {Length: >0 and <=100} || name.Any(char.IsControl) ||
            (input.Role == Roles.Admin ? grants.Length != 0 : grants.Length == 0) || !await Valid(db, grants))
            return Results.BadRequest("Kiểm tra hồ sơ và phân công.");
        if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict("Email đã có tài khoản.");
        if (!await Confirm(c)) return Deny();
        if (await db.Invitations.AnyAsync(x => x.Email == email && x.Closed == null && x.Expires > DateTimeOffset.UtcNow))
            return Results.Conflict("Email này đã được mời. Vào Người dùng → Lời mời để tạo liên kết.");
        var invite = new Invitation { Email = email, Name = name, IssuerId = actor.Id, Role = input.Role,
            Expires = DateTimeOffset.UtcNow.AddHours(48), Grants = JsonSerializer.Serialize(grants), Digest = Pending() };
        db.Invitations.Add(invite);
        c.Target(invite.Id);
        c.Items["after"] = input.Role + " · " + email;
        return Receipt(invite, input.IssueLink);
    }

    public static async Task<IResult> Accept(Invitation i, Person issuer, AcceptForm form, HttpContext c, InvoiceDb db,
        UserManager<Person> users, IResult error)
    {
        if (!issuer.IsSystemAdmin || i.Name == null || i.DeliveredAt == null || i.Role is not (Roles.Admin or Roles.None) ||
            c.User.Identity?.IsAuthenticated == true || form.Password is not {Length: >=12 and <=256} ||
            await db.Users.AnyAsync(u => u.Email == i.Email)) return error;
        var grants = JsonSerializer.Deserialize<StaffGrant[]>(i.Grants!)!;
        if (!await Valid(db, grants) || (i.Role == Roles.Admin && grants.Length != 0)) return error;
        var user = new Person { Email = i.Email, UserName = i.Email, EmailConfirmed = true, SystemRole = i.Role,
            FullName = i.Name, CreatedByUserId = i.IssuerId, CreatedAt = DateTimeOffset.UtcNow };
        if (!(await users.CreateAsync(user, form.Password)).Succeeded) return Accounts.InvalidPassword();
        foreach (var grant in grants)
        {
            db.Events.Add(new AuditEvent { ActorId = issuer.Id, TargetId = user.Id, CompanyId = grant.CompanyId,
                Action = "Assignment", Before = Roles.None, After = grant.Role, Reason = "Lời mời đã nhận", Result = 200 });
            db.Members.Add(new CompanyMember { CompanyId = grant.CompanyId, Role = grant.Role,
                UserId = user.Id, AssignedAt = DateTimeOffset.UtcNow });
        }
        i.Closed = DateTimeOffset.UtcNow;
        c.Target(user.Id);
        c.Items["after"] = user.SystemRole;
        return Results.Ok();
    }

    internal static async Task Invalidate(InvoiceDb db, Person user, Guid? actor)
    {
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedByUserId = actor;
        user.AdminVersion++;
        user.SecurityStamp = Guid.NewGuid().ToString();
        await db.RevokeAsync(user.Id);
        await db.Invitations.Where(i => (i.IssuerId == user.Id || i.Email == user.Email) && i.Closed == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Closed, DateTimeOffset.UtcNow));
    }

    static async Task<IResult> Manage(Guid userId, AccountChange input, HttpContext c, InvoiceDb db)
    {
        var actor = c.Actor();
        if (!actor.IsSystemAdmin) return Deny();
        c.Target(userId);
        var user = await db.Users.FindAsync(userId);
        if (user == null) return Results.NotFound();
        if (!Roles.CanManage(actor,user) || input.Operation is "super" or "promote" && !actor.SuperAdmin) return Deny();
        if (input.Version != user.AdminVersion) return Conflict();
        if (!await Confirm(c)) return Deny();
        if (user.SuperAdmin && !user.Disabled && input.Operation is "disable" or "admin" or "staff" &&
            !await db.Users.AnyAsync(u => u.SystemRole == Roles.Super && !u.Disabled && u.Id != userId &&
                u.EmailConfirmed && u.TwoFactorEnabled && (u.LockoutEnd == null || u.LockoutEnd <= DateTimeOffset.UtcNow)))
            return Results.Conflict("Cần giữ một Super Admin hoạt động có xác thực hai bước.");
        var before = user.SystemRole + (user.Disabled ? " · khóa" : "");
        var grants = input.Grants ?? [];
        if (input.Operation is "staff" or "assign" && (input.Grants == null || !await Valid(db, grants))) return Results.BadRequest();
        switch (input.Operation)
        {
            case "disable": user.Disabled = true; break;
            case "enable": user.Disabled = false; user.LockoutEnd = null; user.AccessFailedCount = 0; break;
            case "revoke": break;
            case "super" when actor.SuperAdmin && !user.Disabled: user.SystemRole = Roles.Super; break;
            case "admin" when !user.Disabled: user.SystemRole = Roles.Admin; break;
            case "staff" when !user.Disabled && user.IsSystemAdmin: user.SystemRole = Roles.None; break;
            case "assign" when !user.Disabled && !user.IsSystemAdmin: break;
            default: return Deny();
        }
        if (input.Operation is "staff" or "assign" or "admin" or "super")
        {
            var links = await db.Members.Where(m => m.UserId == userId).ToListAsync();
            var desired = user.IsSystemAdmin ? new Dictionary<Guid,string>() : grants.ToDictionary(g=>g.CompanyId,g=>g.Role);
            foreach (var link in links)
            {
                var role = desired.GetValueOrDefault(link.CompanyId);
                desired.Remove(link.CompanyId);
                if (link.RevokedAt != null && role == null || role == link.Role && link.RevokedAt == null) continue;
                var prior = link.RevokedAt == null ? link.Role : Roles.None;
                if (role == null) link.RevokedAt = DateTimeOffset.UtcNow;
                else { link.Role = role; link.RevokedAt = null; link.AssignedAt = DateTimeOffset.UtcNow; }
                link.Version++;
                Note(link.CompanyId, prior, role ?? Roles.None);
            }
            foreach (var (company, role) in desired)
            {
                db.Members.Add(new CompanyMember { CompanyId = company, UserId = userId, Role = role, AssignedAt = DateTimeOffset.UtcNow });
                Note(company,Roles.None,role);
            }
            void Note(Guid company, string from, string to) => db.Events.Add(new AuditEvent {
                ActorId = actor.Id, TargetId = userId, CompanyId = company, Action = "Assignment",
                Before = from, After = to, Reason = (string)c.Items["reason"]!, Result = 200 });
        }
        c.Items["operation"] = input.Operation;
        c.Items["before"] = before;
        c.Items["after"] = user.SystemRole + (user.Disabled ? " · khóa" : "");
        await Invalidate(db,user,actor.Id);
        return Results.Ok();
    }

    // The CLI can claim invitations created without issuing a link.
    public static async Task<int> Command(InvoiceDb db, string command, IServiceProvider services)
    {
        var input = command == "--admin-preview" ? "" : Console.ReadLine()?.Trim() ?? "";
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockAccessAsync();
        if (command == "--take-invite")
        {
            if (!Guid.TryParse(input, out var id)) return 2;
            var invite = await db.Invitations.SingleOrDefaultAsync(i => i.Id == id && i.DeliveredAt == null &&
                i.Closed == null && i.Expires > DateTimeOffset.UtcNow);
            if (invite == null) return 3;
            var token = IssueCode(invite);
            db.Events.Add(new AuditEvent { TargetId = invite.Id, Action = command, Result = 200 });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            Console.WriteLine(token);
            return 0;
        }
        var rows = await (from m in db.Members
                          join co in db.Companies on m.CompanyId equals co.Id
                          where m.Role == Roles.Admin && m.RevokedAt == null && m.User.SystemRole == Roles.None
                          orderby m.UserId, co.Id
                          select new {m.UserId, m.User.Email, m.User.Disabled, m.User.AdminVersion, co.Name, co.TaxId, m.Version,
                              NewScope = "Admin - Toàn hệ thống"}).ToListAsync();
        if (command == "--admin-preview")
        {
            Console.WriteLine(JsonSerializer.Serialize(rows));
            return 0;
        }
        var list = input.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if (list.Length < 2 || list[0] != "CONFIRM" || list.Skip(1).Any(x => !Guid.TryParse(x,out _))) return 2;
        var ids = list.Skip(1).Select(Guid.Parse).Distinct().ToList();
        var targets = await db.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
        if (targets.Count != ids.Count || targets.Any(u => u.Disabled || u.SystemRole != Roles.Admin &&
            !rows.Any(r => r.UserId == u.Id))) return 3;
        foreach (var user in targets.Where(u => !u.IsSystemAdmin))
        {
            user.SystemRole = Roles.Admin;
            await Invalidate(db,user,null);
            db.Events.Add(new AuditEvent { Action = command, TargetId = user.Id, Result = 200,
                Before = "Admin công ty", After = "Admin hệ thống", Reason = "Chuyển đổi danh sách đã xác nhận" });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return 0;
    }
}
