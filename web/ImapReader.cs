using System.Text.Json;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using MimeKit;
using AuthenticationException = MailKit.Security.AuthenticationException;

namespace MTLInvoice.Web;

internal sealed record Account(string Address, string Host, int Port, string User, string Password, bool Enabled = true);
internal sealed record Preferences(Account[] Accounts, DateTime From, int Minutes, string Portals, bool Automatic);
internal sealed record RunOptions(string From, int Minutes, string Portals, bool Automatic);
internal sealed record SwitchAccount(string Address, bool Enabled);

internal sealed class Vault
{
    public readonly string Root;
    public readonly string Archive;
    public string Seal(Guid company, Guid box, string purpose, string secret) =>
        provider.CreateProtector($"mtl.v2.{company:N}.{box:N}.{purpose}").Protect(secret);
    public string Open(Guid company, Guid box, string purpose, string secret) =>
        provider.CreateProtector($"mtl.v2.{company:N}.{box:N}.{purpose}").Unprotect(secret);
    private readonly IDataProtectionProvider provider;
    public Vault(IDataProtectionProvider keys)
    {
        provider = keys;
        Root = Path.GetFullPath(Environment.GetEnvironmentVariable("MTL_DATA") ?? ".local/data");
        Archive = Path.Combine(Root, "invoices");
        Directory.CreateDirectory(Archive);
    }

    public T? Load<T>(string key) where T : class
    {
        var file = Path.Combine(Root, key + ".bin");
        if (!File.Exists(file)) return null;
        var raw = provider.CreateProtector("mtl.v1." + key).Unprotect(File.ReadAllBytes(file));
        return JsonSerializer.Deserialize<T>(raw) ?? throw new InvalidDataException();
    }

    public void Save<T>(string key, T value)
    {
        var file = Path.Combine(Root, key + ".bin");
        var tmp = file + ".tmp";
        var raw = provider.CreateProtector("mtl.v1." + key).Protect(JsonSerializer.SerializeToUtf8Bytes(value));
        File.WriteAllBytes(tmp, raw);
        File.Move(tmp, file, true);
    }
}

internal sealed class ImapReader(Vault vault, Dictionary<string,string> issues, Action<string> progress) : IInboxReader
{
    private sealed record Entry(Letter? Letter, Saved[] Files, string[] Links, string[] Notes, bool? Counted);
    private sealed record Journal(uint Validity, DateTime From, Dictionary<uint, Entry> Messages);
    public static string Id(Account a) => Mail.Hash(JsonSerializer.SerializeToUtf8Bytes(new { a.Address, a.Host, a.Port, a.User }));
    private const uint MaxMessage = 48 * 1024 * 1024;

    private static Entry Inspect(MimeMessage mail, DateTime from, string address, Store store, HashSet<string> added)
    {
        List<Request> links = [];
        List<Saved> files = [];
        List<string> notes = [];
        Letter? letter = null;
        bool Attachment(Letter sender, MimePart part)
        {
            List<(Invoice Bill, byte[] Bytes)> docs;
            try { docs = Invoice.Unpack(Invoice.Decode(part)); }
            catch (Exception e) when (e is InvalidDataException or FormatException or NotSupportedException) { return false; }
            foreach (var doc in docs)
            {
                var (file, fresh) = store.Save(doc.Bill, doc.Bytes, sender.Date);
                files.Add(file);
                if (fresh) added.Add(file.Digest);
                letter = sender;
            }
            return docs.Count > 0;
        }
        var counted = Mail.Inspect(mail, from, null, address, Attachment,
            (l, why) => {letter = l; notes.Add(why);}, links, out _);
        letter ??= links.FirstOrDefault()?.Letter;
        return new(letter, files.ToArray(), links.Select(x => x.Source.Url.AbsoluteUri).ToArray(), notes.ToArray(), counted);
    }

    public async Task<Scan> ReadAsync(Inbox box, Options options, Store store, Action<Letter, Saved, bool> received,
        Action<Letter, string> review, CancellationToken ct)
    {
        var account = vault.Load<Preferences>("settings")!.Accounts.Single(a => a.Address == box.Account);
        var key = "imap-" + Id(account);
        var journal = vault.Load<Journal>(key);
        var added = new HashSet<string>();
        var skipped = 0;
        try
        {
            using var client = new ImapClient { Timeout = 45000 };
            await client.ConnectAsync(account.Host, account.Port, SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(account.User, account.Password, ct);
            var folder = client.Inbox;
            await folder.OpenAsync(FolderAccess.ReadOnly, ct);
            var ids = await folder.SearchAsync(SearchQuery.NotDeleted.And(SearchQuery.DeliveredAfter(options.From.Date.AddDays(-1))), ct);
            bool reset = journal == null || journal.Validity != folder.UidValidity || journal.From != options.From;
            if (journal == null || reset)
                journal = new(folder.UidValidity, options.From, new());
            var cache = journal.Messages;
            var current = ids.Select(x => x.Id).ToHashSet();
            var gone = cache.Keys.Where(id => !current.Contains(id)).ToArray();
            foreach (var id in gone) cache.Remove(id);
            var pending = ids.Where(uid => !cache.TryGetValue(uid.Id, out var entry) ||
                !entry.Files.All(store.Valid)).OrderByDescending(uid => uid.Id).ToArray();
            int n = 0;
            foreach (var chunk in pending.Chunk(100))
            {
                ct.ThrowIfCancellationRequested();
                var sizes = await folder.FetchAsync(chunk, MessageSummaryItems.UniqueId | MessageSummaryItems.Size, ct);
                foreach (var item in sizes)
                {
                    ct.ThrowIfCancellationRequested();
                    var uid = item.UniqueId;
                    if (!chunk.Contains(uid)) continue;
                    n++;
                    if (n == 1 || n % 10 == 0) progress($"Đọc {box.Account} · {n}/{pending.Length} thư mới");
                    if (item.Size is null or > MaxMessage)
                    {
                        cache[uid.Id] = new(null, [], [], [], null);
                        continue;
                    }
                    try
                    {
                        using var mail = await folder.GetMessageAsync(uid, ct);
                        cache[uid.Id] = Inspect(mail, options.From, box.Account, store, added);
                    }
                    catch (Exception ex) when (ex is FormatException or MessageNotFoundException or InvalidDataException)
                    { skipped++; }
                }
                vault.Save(key, journal);
            }
            if (pending.Length == 0 && (gone.Length > 0 || reset))
                vault.Save(key, journal);
            await client.DisconnectAsync(true, ct);
        }
        catch (Exception e) when (e is AuthenticationException or SslHandshakeException or MailKit.ProtocolException
            or CommandException or IOException or System.Net.Sockets.SocketException or TimeoutException or System.Security.Authentication.AuthenticationException)
        {
            ct.ThrowIfCancellationRequested();
            issues[box.Account] = e switch {
                AuthenticationException => "Đăng nhập IMAP thất bại. Kiểm tra tên đăng nhập và mật khẩu ứng dụng.",
                SslHandshakeException or System.Security.Authentication.AuthenticationException => "Không xác minh được kết nối TLS. Kiểm tra tên máy chủ và chứng chỉ.",
                _ => "Chưa đồng bộ xong. Kiểm tra máy chủ IMAP, kết nối và dung lượng lưu trữ."
            };
            if (journal == null || journal.From != options.From) throw new IOException("IMAP unavailable",e);
            issues[box.Account] += " Đang hiển thị dữ liệu đã lưu.";
        }
        var messages = journal.Messages.Values;
        var requests = new List<Request>();
        foreach (var message in messages)
        {
            if (message.Letter is not { } letter) continue;
            foreach (var f in message.Files)
            {
                if (store.Valid(f)) received(letter, f, added.Remove(f.Digest));
                else review(letter,"Tệp đã lưu bị thiếu hoặc thay đổi.");
            }
            foreach (var note in message.Notes) review(letter,note);
            foreach (var link in message.Links)
                if (Portal.Identify(link) is { } portal) requests.Add(new(letter, portal));
        }
        return new(messages.Count(x => x.Counted == true), skipped + messages.Count(x => x.Counted == null), requests);
    }
}
