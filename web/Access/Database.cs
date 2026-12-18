using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MTLInvoice.Web;

internal sealed class Person : IdentityUser<Guid>
{
    public required string FullName { get; set; }
    public bool SuperAdmin { get; set; }
    public bool Disabled { get; set; }
}

internal sealed class Company
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string ShortName { get; set; }
    public required string TaxId { get; set; }
    public required string ProposedEmail { get; set; }
    public string Status { get; set; } = "Pending";
    public long Revision { get; set; }
}

internal static class Roles
{
    public const string Admin = "Admin", Accountant = "Accountant", Viewer = "Viewer", Super = "SuperAdmin";
    public static bool CanAssign(Person actor, string role) =>
        role is Accountant or Viewer || actor.SuperAdmin && role == Admin;
}

internal sealed class CompanyMember
{
    public Guid CompanyId { get; set; }
    public Guid UserId { get; set; }
    public Person User { get; set; } = null!;
    public required string Role { get; set; }
    public DateTimeOffset AssignedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int Version { get; set; } = 1;
}

internal sealed class Invitation
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid IssuerId { get; set; }
    public required string Email { get; set; }
    public required string Role { get; set; }
    public required string Digest { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset? Closed { get; set; }
}

internal sealed class WebSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset Expires { get; set; }
}

internal sealed class AuditEvent
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? TargetId { get; set; }
    public required string Action { get; set; }
    public int Result { get; set; }
}

internal sealed partial class InvoiceDb(DbContextOptions<InvoiceDb> options)
    : IdentityDbContext<Person, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanyMember> Members => Set<CompanyMember>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<WebSession> Sessions => Set<WebSession>();
    public DbSet<AuditEvent> Events => Set<AuditEvent>();

    public async Task PrepareAsync()
    {
        // Avoid a failed history query in the PostgreSQL log on a completely new volume.
        await this.GetService<IHistoryRepository>().CreateIfNotExistsAsync();
        await Database.MigrateAsync();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        ConfigureIntake(b);
        ConfigureBooks(b);
        b.Entity<Person>().HasIndex(u => u.NormalizedEmail).IsUnique();
        b.Entity<Company>().HasIndex(c => c.TaxId).IsUnique();
        b.Entity<Company>().HasIndex(c => c.ProposedEmail).IsUnique();
        b.Entity<CompanyMember>().HasKey(m => new { m.CompanyId, m.UserId });
        b.Entity<CompanyMember>().Property(m => m.Version).IsConcurrencyToken();
        b.Entity<CompanyMember>().HasOne<Company>().WithMany().HasForeignKey(m => m.CompanyId);
        b.Entity<CompanyMember>().HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId);
        b.Entity<CompanyMember>().ToTable(t => t.HasCheckConstraint("member_role",
            "\"Role\" IN ('Admin','Accountant','Viewer')"));
        b.Entity<Invitation>().HasIndex(i => i.Digest).IsUnique();
        b.Entity<Invitation>().HasOne<Company>().WithMany().HasForeignKey(i => i.CompanyId);
        b.Entity<Invitation>().HasOne<Person>().WithMany().HasForeignKey(i => i.IssuerId);
        b.Entity<WebSession>().HasOne<Person>().WithMany().HasForeignKey(s => s.UserId);
        b.Entity<AuditEvent>().HasIndex(e => new { e.CompanyId, e.At });
    }

    // Serialize administrative writes, including CLI bootstrap, across processes.
    public Task LockAccessAsync() => Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(74290171)");
    public Task ExpireReportsAsync(Guid userId, Guid? companyId = null) =>
        Exports.Where(x => x.ActorId == userId && (companyId == null || x.CompanyId == companyId)
            && x.Expires > DateTimeOffset.UtcNow).ExecuteUpdateAsync(u => u.SetProperty(x => x.Expires, DateTimeOffset.UtcNow));
    public async Task RevokeAsync(Guid userId)
    {
        await Sessions.Where(s => s.UserId == userId).ExecuteDeleteAsync();
        await ExpireReportsAsync(userId);
    }
    public Task<bool> NeedsMfaAsync(Person user) => user.SuperAdmin ? Task.FromResult(true) :
        Members.AnyAsync(m => m.UserId == user.Id && m.RevokedAt == null && m.Role == Web.Roles.Admin);

    public static string Connection()
    {
        var file = Environment.GetEnvironmentVariable("MTL_DB_PASSWORD_FILE") ?? "/run/secrets/db_password";
        var password = File.ReadAllText(file).Trim();
        if (password.Length < 24) throw new InvalidOperationException("Thiếu bí mật PostgreSQL.");
        return new NpgsqlConnectionStringBuilder
        {
            Host = "db",
            Database = "invoice",
            Username = "invoice_app",
            Password = password,
            IncludeErrorDetail = false,
            LogParameters = false
        }.ConnectionString;
    }
}

// The tooling only needs the model. Never open a live connection to scaffold a migration.
internal sealed class DesignFactory : IDesignTimeDbContextFactory<InvoiceDb>
{
    public InvoiceDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<InvoiceDb>()
        .UseNpgsql("Host=localhost;Database=design_only").Options);
}
