using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed class BookChange
{
    public long Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Guid? TaskId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public required string Before { get; set; }
    public required string After { get; set; }
    public required string Note { get; set; }
    public DateOnly? Due { get; set; }
}

internal sealed class ExportJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid ActorId { get; set; }
    public required string Scope { get; set; }
    public Guid? MailboxId { get; set; }
    public required string Criteria { get; set; }
    public required string Stamp { get; set; }
    public required string Filename { get; set; }
    public required string Digest { get; set; }
    public int Bills { get; set; }
    public int Lines { get; set; }
    public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset Expires { get; set; } = DateTimeOffset.UtcNow.AddMinutes(10);
}

internal sealed partial class InvoiceDb
{
    public DbSet<BookChange> Changes => Set<BookChange>();
    public DbSet<ExportJob> Exports => Set<ExportJob>();

    // Normalize Vietnamese only once per write, including rows migrated from P2.
    static string Fold(string columns) =>
        $"""lower(translate(normalize({columns}, NFD), U&'\0111\0110\0300\0301\0303\0309\0323\0302\0306\031B', 'dd'))""";

    static void ConfigureBooks(ModelBuilder b)
    {
        b.Entity<LedgerInvoice>().Property<string>("VendorKey")
            .HasComputedColumnSql(Fold("\"Seller\" || ' ' || \"SellerTaxId\""), stored: true);
        b.Entity<LedgerInvoice>().Property<string>("BuyerKey")
            .HasComputedColumnSql(Fold("\"Buyer\" || ' ' || \"BuyerTaxId\""), stored: true);
        b.Entity<LedgerInvoice>().Property<string>("CodeKey")
            .HasComputedColumnSql(Fold("\"Number\" || ' ' || \"Template\" || \"Series\""), stored: true);
        b.Entity<LedgerItem>().Property<string>("ItemKey")
            .HasComputedColumnSql(Fold("\"Code\" || ' ' || \"Name\""), stored: true);
        b.Entity<ReviewTask>().Property(x => x.Version).IsConcurrencyToken();
        b.Entity<ReviewTask>().HasIndex(x => new { x.CompanyId, x.State, x.CreatedAt });
        b.Entity<Delivery>().HasIndex(x => new { x.CompanyId, x.MailboxId, x.ReceivedAt });
        var changes = b.Entity<BookChange>();
        changes.HasOne<Person>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        changes.HasOne<LedgerInvoice>().WithMany().HasForeignKey(x => new { x.CompanyId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        changes.HasOne<ReviewTask>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TaskId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        changes.ToTable("Changes", t => t.HasCheckConstraint("one_resource", "num_nonnulls(\"InvoiceId\", \"TaskId\") = 1"));
        b.Entity<ExportJob>().HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ExportJob>().HasOne<Person>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ExportJob>().HasIndex(x => x.Expires);
    }

    public Task TouchBooks(Guid company, CancellationToken ct) => Companies.Where(x => x.Id == company)
        .ExecuteUpdateAsync(u => u.SetProperty(x => x.Revision, x => x.Revision + 1), ct);
}
