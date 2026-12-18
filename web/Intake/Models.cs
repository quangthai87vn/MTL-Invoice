using Microsoft.EntityFrameworkCore;

namespace MTLInvoice.Web;

internal sealed class Mailbox
{
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public int AdminVersion { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Address { get; set; } = "";
    public string Host { get; set; } = "";
    public string Username { get; set; } = "";
    public string Secret { get; set; } = "";
    public DateOnly From { get; set; }
    public int Minutes { get; set; }
    public string Portals { get; set; } = "";
    public bool Automatic { get; set; }
    public bool Paused { get; set; }
    public DateTimeOffset ActiveFrom { get; set; }
    public DateTimeOffset? RetiredAt { get; set; }
    public DateTimeOffset? NextAt { get; set; }
    public int Failures { get; set; }
    public string? Issue { get; set; }
    public long? Validity { get; set; }
    public long? LastUid { get; set; }
    public int Version { get; set; }
}

internal sealed class SyncRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid MailboxId { get; set; }
    public Guid? RequestedBy { get; set; }
    public Guid? RequestedSession { get; set; }
    public string State { get; set; } = "";
    public DateTimeOffset QueuedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? Error { get; set; }
    public int Processed { get; set; }
    public int Received { get; set; }
}

internal sealed class MailMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid MailboxId { get; set; }
    public Guid RunId { get; set; }
    public string Folder { get; set; } = "";
    public long Validity { get; set; }
    public long Uid { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public string Sender { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string State { get; set; } = "";
}

internal sealed class PortalJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid MessageId { get; set; }
    public string Provider { get; set; } = "";
    public string ProtectedUrl { get; set; } = "";
    public string Key { get; set; } = "";
    public int Attempts { get; set; }
    public DateTimeOffset? RetryAt { get; set; }
    public bool Finished { get; set; }
}

internal sealed class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Digest { get; set; } = "";
    public string Relative { get; set; } = "";
    public long Size { get; set; }
    public string State { get; set; } = "";
    public string BuyerTax { get; set; } = "";
    public string Parser { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class Delivery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid? MailboxId { get; set; }
    public Guid? MessageId { get; set; }
    public Guid? MapId { get; set; }
    public Guid DocumentId { get; set; }
    public string Evidence { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset? ReceivedAt { get; set; }
}

internal sealed class LedgerInvoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid DocumentId { get; set; }
    public string BusinessKey { get; set; } = "";
    public DateOnly IssueDate { get; set; }
    public string Template { get; set; } = "";
    public string Series { get; set; } = "";
    public string Number { get; set; } = "";
    public string Seller { get; set; } = "";
    public string SellerTaxId { get; set; } = "";
    public string Buyer { get; set; } = "";
    public string BuyerTaxId { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal? Net { get; set; }
    public decimal? Vat { get; set; }
    public decimal Gross { get; set; }
    public bool ArithmeticWarning { get; set; }
    public bool Suspect { get; set; }
    public string ReviewStatus { get; set; } = "";
    public int Version { get; set; }
    public Guid? UpdatedBy { get; set; }
}

internal sealed class LedgerItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid InvoiceId { get; set; }
    public int Position { get; set; }
    public string LineNo { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal? Quantity { get; set; }
    public decimal? Price { get; set; }
    public decimal? Amount { get; set; }
    public string VatRate { get; set; } = "";
    public decimal? Discount { get; set; }
}

internal sealed class ReviewTask
{
    public int Version { get; set; } = 1;
    public DateOnly? Due { get; set; }
    public Guid? HandlerId { get; set; }
    public DateTimeOffset? CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid? MessageId { get; set; }
    public Guid? DocumentId { get; set; }
    public string Evidence { get; set; } = "";
    public string Reason { get; set; } = "";
    public string State { get; set; } = "";
}

internal sealed class HistoryMap
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public string Source { get; set; } = "";
    public Guid ApprovedBy { get; set; }
    public DateTimeOffset ApprovedAt { get; set; }
    public string TaxId { get; set; } = "";
}

internal sealed class Quarantine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CompanyId { get; set; }
    public Guid? DocumentId { get; set; }
    public string Evidence { get; set; } = "";
    public string Source { get; set; } = "";
    public string Digest { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

internal sealed partial class InvoiceDb
{
    public DbSet<Mailbox> Mailboxes => Set<Mailbox>();
    public DbSet<SyncRun> Runs => Set<SyncRun>();
    public DbSet<MailMessage> Messages => Set<MailMessage>();
    public DbSet<PortalJob> PortalJobs => Set<PortalJob>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Delivery> Receipts => Set<Delivery>();
    public DbSet<LedgerInvoice> Invoices => Set<LedgerInvoice>();
    public DbSet<LedgerItem> InvoiceItems => Set<LedgerItem>();
    public DbSet<ReviewTask> ReviewTasks => Set<ReviewTask>();
    public DbSet<Quarantine> Quarantine => Set<Quarantine>();
    public DbSet<HistoryMap> HistoryMaps => Set<HistoryMap>();

    static void ConfigureIntake(ModelBuilder b)
    {
        // Every relationship between tenant objects carries their owner through the FK.
        void Owner<T>() where T : class =>
            b.Entity<T>().HasOne<Company>().WithMany().HasForeignKey("CompanyId").OnDelete(DeleteBehavior.Restrict);
        void Link<T, P>(string id) where T : class where P : class =>
            b.Entity<T>().HasOne<P>().WithMany().HasForeignKey("CompanyId", id)
                .HasPrincipalKey("CompanyId", "Id").OnDelete(DeleteBehavior.Restrict);
        Owner<Mailbox>();
        Owner<SyncRun>();
        Owner<MailMessage>();
        Owner<PortalJob>();
        Owner<Document>();
        Owner<Delivery>();
        Owner<LedgerInvoice>();
        Owner<LedgerItem>();
        Owner<ReviewTask>();
        Owner<HistoryMap>();
        Owner<Quarantine>();
        Link<SyncRun, Mailbox>("MailboxId");
        Link<MailMessage, SyncRun>("RunId");
        Link<MailMessage, Mailbox>("MailboxId");
        Link<PortalJob, MailMessage>("MessageId");
        Link<Delivery, MailMessage>("MessageId");
        Link<Delivery, Mailbox>("MailboxId");
        Link<Delivery, HistoryMap>("MapId");
        Link<Delivery, Document>("DocumentId");
        Link<LedgerInvoice, Document>("DocumentId");
        Link<LedgerItem, LedgerInvoice>("InvoiceId");
        Link<ReviewTask, MailMessage>("MessageId");
        Link<ReviewTask, Document>("DocumentId");
        Link<Quarantine, Document>("DocumentId");

        var boxes = b.Entity<Mailbox>();
        boxes.HasIndex(x => x.CompanyId).IsUnique().HasFilter("\"RetiredAt\" IS NULL");
        boxes.HasIndex(x => x.Address).IsUnique().HasFilter("\"RetiredAt\" IS NULL");
        boxes.Property(x => x.Version).IsConcurrencyToken();
        b.Entity<SyncRun>().HasIndex(x => x.MailboxId).IsUnique().HasFilter("\"FinishedAt\" IS NULL");
        b.Entity<SyncRun>().HasIndex(x => new { x.CompanyId, x.QueuedAt });
        b.Entity<MailMessage>().HasIndex(x => new { x.MailboxId, x.Folder, x.Validity, x.Uid }).IsUnique();
        b.Entity<PortalJob>().HasIndex(x => new { x.MessageId, x.Key }).IsUnique();
        b.Entity<Document>().HasIndex(x => new { x.CompanyId, x.Digest }).IsUnique();
        b.Entity<Delivery>().HasIndex(x => new { x.CompanyId, x.Evidence }).IsUnique();
        b.Entity<Delivery>().ToTable("Receipts", t => t.HasCheckConstraint("source_kind",
            """("MapId" IS NOT NULL AND "MailboxId" IS NULL AND "MessageId" IS NULL) OR ("MapId" IS NULL AND "MailboxId" IS NOT NULL AND "MessageId" IS NOT NULL)"""));
        b.Entity<HistoryMap>().HasIndex(x => x.Source).IsUnique();
        b.Entity<HistoryMap>().HasOne<Person>().WithMany().HasForeignKey(x => x.ApprovedBy);
        b.Entity<ReviewTask>().HasIndex(x => new { x.CompanyId, x.Evidence }).IsUnique();
        b.Entity<Quarantine>().HasIndex(x => x.Evidence).IsUnique();
        b.Entity<Quarantine>().ToTable("Quarantine", t => t.HasCheckConstraint("known_document_owner",
            "\"DocumentId\" IS NULL OR \"CompanyId\" IS NOT NULL"));
        var bills = b.Entity<LedgerInvoice>();
        bills.ToTable("Invoices");
        bills.HasIndex(x => x.DocumentId).IsUnique();
        bills.HasIndex(x => new { x.CompanyId, x.BusinessKey });
        bills.HasIndex(x => new { x.CompanyId, x.IssueDate, x.Number, x.Id }).IsDescending(false, true, true, true);
        bills.HasIndex(x => new { x.CompanyId, x.ReviewStatus, x.IssueDate });
        bills.HasIndex(x => new { x.CompanyId, x.SellerTaxId });
        bills.Property(x => x.Version).IsConcurrencyToken();
        b.Entity<LedgerItem>().HasIndex(x => new { x.CompanyId, x.InvoiceId, x.Position }).IsUnique();
    }
}
