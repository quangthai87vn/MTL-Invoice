using System.Globalization;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;

namespace MTLInvoice.Web;

internal sealed record Snapshot(Outcome[] Rows, Summary? Summary, Dictionary<string,string> Issues, DateTimeOffset? At);

// Keep the last completed scan available even if automatic scanning is disabled.
// Re-read the invoice details from validated XML. Do not persist raw email or links here.
internal sealed record CachedRow(Letter Mail, string Source, Saved? File, string Note, Receipt[] Receipts)
{
    public Outcome Restore(Store store)
    {
        var file = File != null && store.Valid(File) ? File : null;
        ExcelInvoice? data = null;
        if (file != null)
        {
            try { data = ExcelInvoice.Read(System.IO.File.ReadAllBytes(Path.Combine(store.Root,file.Relative))); }
            catch (Exception e) when (e is FormatException or OverflowException) { }
        }
        var row = new Outcome(Mail,Source,file,file == null && File != null ? "Tệp đã lưu bị thiếu hoặc thay đổi." : Note) { Data=data };
        row.Receipts.UnionWith(Receipts);
        return row;
    }
}
internal sealed record SavedScan(CachedRow[] Rows, Summary Summary, Dictionary<string,string> Issues, DateTimeOffset At);
internal sealed class InvoiceWorker : BackgroundService
{
    private readonly Vault vault;
    private readonly SemaphoreSlim signal = new(0, 1);
    private readonly object gate = new();
    private readonly Dictionary<string,string> issues = new();
    private readonly Sync engine;
    private readonly string hostHint = Environment.GetEnvironmentVariable("MTL_IMAP_HOST")?.Trim() ?? "";
    private readonly string[] addresses = (Environment.GetEnvironmentVariable("MTL_IMAP_ACCOUNTS") ?? "")
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(address=>address.ToLowerInvariant()).Distinct()
        .Where(address=>MailAddress.TryCreate(address,out var mail) && mail.Address==address).ToArray();
    private volatile Preferences settings;
    private volatile Snapshot snapshot = new([],null,new(),null);
    private volatile string progress = "";
    private bool busy, manual;
    private Guid requestedSession;
    private readonly IServiceScopeFactory scopes;
    public bool Conflicts(string address)
    {
        lock (gate)
            return (busy || manual || settings.Automatic) && settings.Accounts.Any(a => a.Enabled && a.Address == address);
    }
    private DateTimeOffset? next;
    public Snapshot Data => snapshot;
    public Preferences Settings => settings;
    public InvoiceWorker(Vault store, IServiceScopeFactory scopeFactory)
    {
        scopes = scopeFactory;
        vault = store;
        settings = vault.Load<Preferences>("settings") ?? new([], Options.First, 5, "off", true);
        // The SQL restore pauses company inboxes. Pause the encrypted legacy schedule
        // before starting its loop as well, including after subsequent restarts.
        var pause = Path.Combine(vault.Root, ".pause-legacy-after-restore");
        if (File.Exists(pause))
        {
            settings = settings with { Automatic = false };
            vault.Save("settings", settings);
            File.Delete(pause);
        }
        engine = new Sync(new ImapReader(vault, issues, s => progress = s));
    }

    public object Status()
    {
        lock (gate)
        {
            var s = snapshot;
            return new {
                busy = busy || manual, progress, next, last = s.At, settings.Automatic, settings.Minutes, settings.Portals,
                from = settings.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hostHint, suggestions = addresses.Except(settings.Accounts.Select(a=>a.Address)).ToArray(),
                accounts = settings.Accounts.Select(a => new {
                    a.Address, a.Host, a.Port, a.User, a.Enabled,
                    issue = s.Issues.GetValueOrDefault(a.Address),
                    report = s.Summary?.Mailboxes.FirstOrDefault(m => m.Account == a.Address),
                    excelReady = File.Exists(Path.Combine(vault.Archive,InvoiceWorkbook.WorkbookName(a.Address)))
                }),
                master = File.Exists(Path.Combine(vault.Archive,InvoiceWorkbook.FileName)),
                s.Summary, revision = s.At?.UtcTicks.ToString()
            };
        }
    }

    public string? Update(Func<Preferences, Preferences> change)
    {
        lock (gate)
        {
            if (busy || manual) return "Đang đồng bộ. Hãy đợi lượt này hoàn tất.";
            Preferences updated;
            try { updated = change(settings); }
            catch (ArgumentException) { return "Cấu hình không hợp lệ. Kiểm tra ngày, địa chỉ, máy chủ và mật khẩu."; }
            vault.Save("settings",updated);
            settings = updated;
            if(signal.CurrentCount==0) signal.Release();
            return null;
        }
    }

    public static Preferences SetSchedule(Preferences p, RunOptions opt)
    {
        if(!DateTime.TryParseExact(opt.From,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var from)
            || from.Year < 1990 || opt.Minutes is < 1 or > 1440 || opt.Portals is not ("off" or "misa" or "all"))
            throw new ArgumentException();
        return p with {From=from,Minutes=opt.Minutes,Portals=opt.Portals,Automatic=opt.Automatic};
    }

    public static Preferences SetAccount(Preferences p, Account a)
    {
        if (string.IsNullOrWhiteSpace(a.Address) || a.Address.Length>150 ||
            !MailAddress.TryCreate(a.Address,out var email) || email.Address != a.Address ||
            Uri.CheckHostName(a.Host) != UriHostNameType.Dns || !a.Host.Contains('.') ||
            a.Port != 993 || string.IsNullOrWhiteSpace(a.Password) || a.Password.Length>1024 ||
            string.IsNullOrWhiteSpace(a.User) || a.User.Length>254) throw new ArgumentException();
        a = a with {Address=a.Address.ToLowerInvariant(), Host=a.Host.ToLowerInvariant()};
        return p with { Accounts = p.Accounts.Where(x=>x.Address!=a.Address).Append(a).OrderBy(x=>x.Address).ToArray() };
    }

    public bool RunNow(Guid session)
    {
        lock(gate)
        {
            if (busy || manual || !settings.Accounts.Any(a=>a.Enabled)) return false;
            requestedSession = session;
            manual = true;
            if(signal.CurrentCount==0) signal.Release();
            return true;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            var last = vault.Load<SavedScan>("last-scan");
            if(last != null)
            {
                var store = new Store(vault.Archive);
                snapshot = new(last.Rows.Select(r=>r.Restore(store)).ToArray(),last.Summary,last.Issues,last.At);
                progress="Đã mở kết quả đã lưu";
            }
        }
        catch(Exception e) when(e is IOException or System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException)
        {
            progress="Chưa mở được kết quả gần nhất. Hãy quét lại.";
        }
        while (!ct.IsCancellationRequested)
        {
            bool run, forced;
            Preferences p;
            lock(gate)
            {
                p=settings;
                forced=manual;
                manual=false;
                next=null;
                run=busy=(forced || p.Automatic) && p.Accounts.Any(a=>a.Enabled);
            }
            if(run)
            {
                try
                {
                    issues.Clear();
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<InvoiceDb>();
                    if (forced && await Security.Current(db, requestedSession) is not { IsSystemAdmin: true })
                    {
                        progress = "Đã hủy quét do quyền thay đổi";
                        lock (gate) busy = false;
                        continue;
                    }
                    // Company mailboxes own the schedule. Never scan the same active
                    // address from the legacy archive, including after an upgrade.
                    var active = await db.Mailboxes.Where(m => m.RetiredAt == null)
                        .Select(m => m.Address).ToArrayAsync(ct);
                    foreach (var address in active)
                        if (p.Accounts.Any(a => a.Enabled && a.Address == address))
                            issues[address] = "Đã chuyển sang sổ công ty. Tắt hộp thư này trong kho cũ.";
                    if (!p.Accounts.Any(a => a.Enabled && !active.Contains(a.Address)))
                    {
                        progress = "Hộp thư đã chuyển sang sổ công ty";
                        lock (gate) busy = false;
                        await signal.WaitAsync(TimeSpan.FromMinutes(p.Minutes),ct);
                        continue;
                    }
                    progress="Đang kết nối IMAP…";
                    var opts=new Options(vault.Archive, p.From, p.Portals!="off", p.Automatic) { MisaOnly=p.Portals=="misa" };
                    var sources=p.Accounts.Where(a=>a.Enabled && !active.Contains(a.Address)).Select(a=>new Inbox(a.Address, ImapReader.Id(a)));
                    var rows=new List<Outcome>();
                    var result=await engine.RunAsync(sources,opts,forced,update=>{
                        if(update.Row!=null) rows.Add(update.Row);
                        if(update.Message.Length>0) progress=update.Message;
                    },ct);
                    foreach(var missing in result.Missing) issues.TryAdd(missing,"Không thể đọc hộp thư.");
                    var at=DateTimeOffset.UtcNow;
                    snapshot=new(rows.ToArray(), result, new(issues), at);
                    var previous = rows.Select(r => new CachedRow(r.MailInfo,r.Source,r.File,r.Note,r.Receipts.ToArray())).ToArray();
                    vault.Save("last-scan",new SavedScan(previous,result,issues,at));
                    progress=issues.Count>0 ? "Có hộp thư cần kiểm tra" : "Đã đồng bộ";
                }
                catch(OperationCanceledException) when(ct.IsCancellationRequested) { return; }
                catch(Exception e)
                {
                    Console.Error.WriteLine($"Đồng bộ không hoàn tất ({e.GetType().Name}).");
                    progress="Lỗi đồng bộ. Kiểm tra ổ đĩa, quyền ghi và khóa dữ liệu.";
                }
            }
            TimeSpan wait=Timeout.InfiniteTimeSpan;
            lock(gate)
            {
                busy=false;
                if (settings.Automatic && settings.Accounts.Any(a=>a.Enabled))
                {
                    wait=TimeSpan.FromMinutes(settings.Minutes);
                    next=DateTimeOffset.UtcNow.Add(wait);
                }
            }
            await signal.WaitAsync(wait,ct);
        }
    }
}
