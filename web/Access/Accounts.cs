using System.Net.Mail;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed record SignIn(string Email, string Password, string? Code);
internal sealed record NewPassword(string Password, string? Email, string? Token, string? Current);
internal sealed record AccountChange(string Operation);

internal static class Accounts
{
    public static string Email(string? input)
    {
        var value = input?.Trim().ToLowerInvariant() ?? "";
        return value.Length <= 254 && MailAddress.TryCreate(value, out var mail) &&
            mail.Address == value && mail.Host.Contains('.') ? value : "";
    }

    public static IResult InvalidPassword() => Results.BadRequest("Dùng ít nhất 12 ký tự gồm chữ hoa, chữ thường, số và ký tự đặc biệt. Kiểm tra lại thông tin.");
    public static void MapAccounts(this RouteGroupBuilder group)
    {
        group.MapGet("/auth/csrf", (HttpContext c, IAntiforgery f) => Results.Ok(new { token = f.GetAndStoreTokens(c).RequestToken }));
        group.MapPost("/auth/login", Login).RequireRateLimiting("signin");
        group.MapPost("/auth/reset", Reset).RequireRateLimiting("signin");
        group.MapPost("/auth/password", Change).RequireAuthorization();
        group.MapPost("/auth/logout", async (HttpContext c, InvoiceDb db) =>
        {
            var sid = Guid.Parse(c.User.FindFirst("sid")!.Value);
            await db.Sessions.Where(s => s.Id == sid).ExecuteDeleteAsync();
            await c.SignOutAsync();
            return Results.Ok();
        }).RequireAuthorization();
        group.MapGet("/me", async (HttpContext c, InvoiceDb db) =>
        {
            var actor = c.Actor();
            var companies = await Organizations.Visible(db, actor).OrderBy(x => x.ShortName).ThenBy(x => x.Id).ToArrayAsync();
            return Results.Ok(new { actor.Id, actor.Email, actor.FullName, actor.SuperAdmin, companies });
        }).RequireAuthorization();
        group.MapGet("/admin/users", async (HttpContext c, InvoiceDb db, string? q, int? page, int? pageSize) =>
        {
            if (!c.Actor().SuperAdmin) return Results.StatusCode(403);
            var users = db.Users.AsNoTracking();
            var term = q?.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(term)) users = users.Where(u => u.NormalizedEmail!.Contains(term) || u.FullName.ToUpper().Contains(term));
            return await Organizations.Page(users.OrderBy(u => u.NormalizedEmail).Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.SuperAdmin,
                u.Disabled,
                temporary = u.LockoutEnd > DateTimeOffset.UtcNow,
                u.TwoFactorEnabled
            }), page, pageSize);
        }).RequireAuthorization();
        group.MapPost("/admin/users/{userId:guid}", Manage).RequireAuthorization();
    }

    static async Task<IResult> Login(SignIn form, HttpContext c, UserManager<Person> users, InvoiceDb db)
    {
        if (c.User.Identity?.IsAuthenticated == true) return Results.Conflict("Hãy đăng xuất trước.");
        if (form.Password is not { Length: > 0 and <= 256 }) return Results.Unauthorized();
        var user = await users.FindByEmailAsync(Email(form.Email));
        if (user == null || user.Disabled || !user.EmailConfirmed || await users.IsLockedOutAsync(user))
        {
            users.PasswordHasher.HashPassword(null!, form.Password);
            return Results.Unauthorized();
        }
        c.Target(user.Id);
        async Task<IResult> Fail()
        {
            await users.AccessFailedAsync(user);
            return Results.Unauthorized();
        }
        if (!await users.CheckPasswordAsync(user, form.Password)) return await Fail();
        if (user.TwoFactorEnabled || await db.NeedsMfaAsync(user))
        {
            if (string.IsNullOrWhiteSpace(form.Code))
            {
                c.Items["operation"] = "mfa";
                string? setup = null;
                if (!user.TwoFactorEnabled)
                {
                    if (await users.GetAuthenticatorKeyAsync(user) == null)
                        await users.ResetAuthenticatorKeyAsync(user);
                    setup = await users.GetAuthenticatorKeyAsync(user);
                }
                return Results.Ok(new { mfa = true, setup });
            }
            if (!await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, form.Code.Trim()))
                return await Fail();
            if (!user.TwoFactorEnabled && !(await users.SetTwoFactorEnabledAsync(user, true)).Succeeded)
                return Results.Conflict();
        }
        await users.ResetAccessFailedCountAsync(user);
        await db.Sessions.Where(s => s.Expires <= DateTimeOffset.UtcNow).ExecuteDeleteAsync();
        var session = new WebSession { UserId = user.Id, Expires = DateTimeOffset.UtcNow.AddHours(8) };
        db.Sessions.Add(session);
        c.Items[typeof(Person)] = user;
        await c.SignInAsync(Security.Scheme, Security.Principal(user, session.Id));
        return Results.Ok(new { mfa = false });
    }

    static async Task<IResult> Change(NewPassword input, HttpContext c, InvoiceDb db, UserManager<Person> users)
    {
        var actor = c.Actor();
        if (input.Password is not { Length: >= 12 and <= 256 } || string.IsNullOrEmpty(input.Current) ||
           !(await users.ChangePasswordAsync(actor, input.Current, input.Password)).Succeeded) return InvalidPassword();
        await db.RevokeAsync(actor.Id);
        await c.SignOutAsync();
        return Results.Ok();
    }

    static async Task<IResult> Reset(NewPassword input, HttpContext c, InvoiceDb db, UserManager<Person> users)
    {
        var user = await users.FindByEmailAsync(Email(input.Email));
        if (user == null || user.Disabled || input.Password is not { Length: >= 12 and <= 256 } ||
           string.IsNullOrEmpty(input.Token) || !(await users.ResetPasswordAsync(user, input.Token, input.Password)).Succeeded)
            return Results.BadRequest("Kiểm tra mã khôi phục, email và mật khẩu mới.");
        c.Target(user.Id);
        await db.RevokeAsync(user.Id);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        return Results.Ok();
    }

    static async Task<IResult> Manage(Guid userId, AccountChange form, HttpContext c, InvoiceDb db, UserManager<Person> users)
    {
        if (!c.Actor().SuperAdmin) return Results.StatusCode(403);
        var user = await db.Users.FindAsync(userId);
        if (user == null) return Results.NotFound();
        c.Target(userId);
        if (user.SuperAdmin && !user.Disabled && form.Operation is "disable" or "demote" &&
           !await db.Users.AnyAsync(u => u.SuperAdmin && !u.Disabled && u.Id != userId && u.TwoFactorEnabled &&
              (u.LockoutEnd == null || u.LockoutEnd <= DateTimeOffset.UtcNow)))
            return Results.Conflict("Cần giữ ít nhất một Super Admin hoạt động có xác thực hai bước.");
        switch (form.Operation)
        {
            case "enable": user.Disabled = false; break;
            case "disable": user.Disabled = true; break;
            case "revoke": break;
            case "promote" when !user.Disabled: user.SuperAdmin = true; break;
            case "demote": user.SuperAdmin = false; break;
            default: return Results.BadRequest();
        }
        c.Items["operation"] = form.Operation;
        if (form.Operation is "disable" or "demote")
            await db.Invitations.Where(i => i.IssuerId == userId && i.Closed == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Closed, DateTimeOffset.UtcNow));
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) throw new InvalidOperationException();
        await db.RevokeAsync(userId);
        return Results.Ok();
    }

    // Interactive secrets are read from the console, never supplied as command arguments.
    public static async Task<int> Command(IServiceProvider services, string command)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InvoiceDb>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Person>>();
        if (command == "--migrate") { await db.PrepareAsync(); return 0; }
        var email = Email(Prompt("Email"));
        if (email == "") return 2;
        var password = command == "--bootstrap" ? Prompt("Mật khẩu", true) : "";
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockAccessAsync();
        Person? user;
        string message;
        if (command == "--bootstrap")
        {
            if (await db.Users.AnyAsync()) { Console.Error.WriteLine("Đã khởi tạo."); return 3; }
            user = new Person { Email = email, UserName = email, FullName = "Quản trị hệ thống", SuperAdmin = true, EmailConfirmed = true };
            if (password.Length > 256 || !(await users.CreateAsync(user, password)).Succeeded)
            {
                Console.Error.WriteLine("Kiểm tra email và độ mạnh mật khẩu.");
                return 2;
            }
            message = "Đã tạo tài khoản. Đăng nhập để thiết lập xác thực hai bước.";
        }
        else
        {
            user = await users.FindByEmailAsync(email);
            if (user == null || user.Disabled) return 2;
            message = await users.GeneratePasswordResetTokenAsync(user);
        }
        db.Events.Add(new AuditEvent { Action = command, TargetId = user.Id, Result = 200 });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine(message);
        return 0;
    }
    static string Prompt(string label, bool secret = false)
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        Console.Error.Write(label + " → ");
        if (!secret) return Console.ReadLine() ?? "";
        var text = new System.Text.StringBuilder();
        for (; ; )
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) { Console.Error.WriteLine(); return text.ToString(); }
            if (key.Key == ConsoleKey.Backspace && text.Length > 0) text.Length--;
            if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
        }
    }
}
