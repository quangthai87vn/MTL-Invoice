global using System.IO;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MimeKit;

namespace MTLInvoice;

public record Inbox(string Account, string Path)
{
    public string Profile { get; init; } = "";
    public string Protocol { get; init; } = "";
    public override string ToString() => Account;
    public static List<Inbox> Find(string? root = null, bool localOnly = false)
    {
        root ??= System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Thunderbird");
        bool Local(string path) => !localOnly || (!path.StartsWith(@"\\") && new DriveInfo(System.IO.Path.GetPathRoot(path)!).DriveType == DriveType.Fixed);
        var profiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ini = System.IO.Path.Combine(root, "profiles.ini");
        if (File.Exists(ini))
            foreach (var line in File.ReadLines(ini).Where(s => s.StartsWith("Path=")))
                profiles.Add(System.IO.Path.GetFullPath(line[5..].Trim(), root));
        var folder = System.IO.Path.Combine(root, "Profiles");
        if (Directory.Exists(folder)) profiles.UnionWith(Directory.GetDirectories(folder));
        var result = new List<Inbox>();
        foreach (var profile in profiles)
        {
            if (!Local(profile)) continue;
            var file = System.IO.Path.Combine(profile, "prefs.js");
            if (!File.Exists(file)) continue;
            var settings = new Dictionary<string, Dictionary<string, string>>();
            foreach (var line in File.ReadLines(file))
            {
                var m = Regex.Match(line, """^user_pref\("mail\.server\.(server\d+)\.(userName|type|directory-rel|directory)", (".*")\);""");
                if (!m.Success) continue;
                var id = m.Groups[1].Value;
                if (!settings.ContainsKey(id)) settings[id] = new();
                try { settings[id][m.Groups[2].Value] = JsonSerializer.Deserialize<string>(m.Groups[3].Value)!; }
                catch (JsonException) { }
            }
            foreach (var prefs in settings.Values)
            {
                if (prefs.GetValueOrDefault("type") is not ("imap" or "pop3")) continue;
                var rel = prefs.GetValueOrDefault("directory-rel", "");
                var dir = rel.StartsWith("[ProfD]") ? System.IO.Path.Combine(profile, rel[7..]) : prefs.GetValueOrDefault("directory");
                if (dir == null || !System.IO.Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\") || !prefs.TryGetValue("userName", out var email)) continue;
                var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, "INBOX"));
                if (Local(path) && File.Exists(path) && !result.Any(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                    result.Add(new(email, path) { Profile = profile, Protocol = prefs["type"] });
            }
        }
        return result;
    }
}

public record Portal(string Name, Uri Url, string[] Domains)
{
    // Only bind a PDF link printed in the same message as one validated VNPT XML link.
    // This companion URL remains in memory and never becomes a receipt key.
    internal Uri? Companion {get;init;}
    internal bool AllowsPdf(Uri uri) => Name=="VNPT"&&Allows(uri)&&uri.IdnHost==Url.IdnHost&&
        uri.AbsolutePath.Equals("/email/pdfdownload",StringComparison.OrdinalIgnoreCase)&&uri.Fragment==""&&
        uri.OriginalString.Length<=8192&&Regex.IsMatch(uri.Query,@"^\?token=[^&#\s]+$",RegexOptions.IgnoreCase);

    public bool Allows(Uri u) => u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == "" &&
        Domains.Any(d => u.IdnHost == d || u.IdnHost.EndsWith("." + d, StringComparison.Ordinal));

    // Only follow invoice lookup paths. Upgrade legacy templates to HTTPS before navigation.
    public static Portal? Identify(string href)
    {
        if (!Uri.TryCreate(WebUtility.HtmlDecode(href.Trim()), UriKind.Absolute, out var link) ||
            link.Scheme is not ("http" or "https") || !link.IsDefaultPort || link.UserInfo != "" || link.OriginalString.Length > 8192) return null;
        var u = new UriBuilder(link) { Scheme = "https", Port = -1, Fragment = "" }.Uri;
        var path = u.AbsolutePath.TrimEnd('/').ToLowerInvariant();
        var args = System.Web.HttpUtility.ParseQueryString(u.Query);
        bool Has(string key) => !string.IsNullOrWhiteSpace(args[key]) && args.GetValues(key)?.Length == 1;

        switch (u.IdnHost)
        {
            case "www.meinvoice.vn" or "meinvoice.vn" when path == "/tra-cuu" && Regex.IsMatch(args["sc"] ?? "", @"^[a-zA-Z0-9_-]{5,60}$"):
                return new("MISA", u, ["meinvoice.vn", "misa.vn", "misacdn.net", "misacdn.com"]);
            case "tracuu.ehoadon.vn" when Regex.IsMatch(path, @"^/[a-z0-9]{11}$") && u.Query.Length == 0:
                return new("Bkav", u, ["ehoadon.vn"]);
            case "portal.matbao.in" when path == "/invoice/viewfromemail" && Has("token"):
                return new("Mắt Bão", u, ["matbao.in"]);
            case "ehoadondientu.com" when path == "/tracuu.aspx" && Has("ma") && Has("e"):
                return new("eHoaDonDienTu", u, ["ehoadondientu.com"]);
            case var host when Regex.IsMatch(host, @"^[a-z0-9-]+\.easyinvoice\.com\.vn$") && path == "/invoice/viewfromemail" && Has("token"):
                return new("EasyInvoice", u, [host]);
            case var host when Regex.IsMatch(host, @"^[a-z0-9-]+\.vnpt-invoice\.com\.vn$") && path == "/invoice/getinvoice" && Has("token"):
                return new("VNPT", u, [host]);
            default: return null;
        }
    }

    public static IEnumerable<Portal> Extract(MimeMessage mail)
    {
        var urls = new List<string>();
        var companions=new List<Uri>();
        if (mail.HtmlBody is string html && html.Length <= 2_000_000)
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);
            foreach (var a in doc.DocumentNode.Descendants("a"))
            {
                var href=a.GetAttributeValue("href","");
                urls.Add(href);
                if(a.InnerText.Contains("PDF",StringComparison.OrdinalIgnoreCase)&&
                    Uri.TryCreate(WebUtility.HtmlDecode(href),UriKind.Absolute,out var link)&&link.Scheme is "http" or "https"&&
                    link.IsDefaultPort&&link.UserInfo==""&&link.OriginalString.Length<=8192)
                    companions.Add(new UriBuilder(link){Scheme="https",Port=-1}.Uri);
            }
        }
        if (mail.TextBody is string text && text.Length <= 2_000_000)
            foreach (Match m in Regex.Matches(text, """https?://[^\s<>"']+""")) urls.Add(m.Value.TrimEnd('.', ',', ')'));
        var portals=urls.Select(Identify).OfType<Portal>()
            .DistinctBy(x => x.Name == "MISA" ? System.Web.HttpUtility.ParseQueryString(x.Url.Query)["sc"] : x.Url.AbsoluteUri)
            .Take(11).ToArray();
        if(portals.Length<=10&&portals.Count(p=>p.Name=="VNPT")==1){
            int index=Array.FindIndex(portals,p=>p.Name=="VNPT");
            var found=companions.Where(portals[index].AllowsPdf).Distinct().Take(2).ToArray();
            if(found.Length==1)portals[index]=portals[index] with{Companion=found[0]};
        }
        return portals.Take(10);
    }
}

public record Letter(string Id, DateTime Date, string Subject, string Domain, string Account = "") { public string DateSource {get;init;} = ""; }
public record Request(Letter Letter, Portal Source)
{
    internal string Sender { get; init; } = "";
    public string Key => Mail.Hash(Encoding.UTF8.GetBytes(Source.Url.AbsoluteUri));
}
public record Scan(int Count, int Unreadable, List<Request> Pending, int WithoutDate = 0, int ViaReceived = 0);

public static class Mail
{
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    public static string Plain(string text) => new string(text.ToLowerInvariant().Replace('đ','d')
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    public static Scan Read(string file, DateTime start, DateTime? end, Func<Letter, MimePart, bool> attachment,
        Action<Letter, string> review, CancellationToken ct, string account = "") =>
        ReadMessages(file, start, end, ct, account, (letter, mail, pending) =>
            InspectLegacy(letter, mail, attachment, review, pending), false);

    internal static Scan ReadMessages(string file, DateTime start, DateTime? end, CancellationToken ct, string account,
        Action<Letter, MimeMessage, List<Request>> inspect, bool byReceipt, Action<int>? progress = null)
    {
        var pending = new List<Request>();
        int count = 0, unreadable = 0, withoutDate = 0, viaReceived = 0;
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
#if WINDOWS && !COLLECTOR
        var parser = new MimeParser(stream, MimeFormat.Mbox, persistent: true);
#else
        var parser = new MimeParser(stream, MimeFormat.Mbox);
#endif
        while (!parser.IsEndOfStream && parser.Position < length)
        {
            ct.ThrowIfCancellationRequested();
            var offset = parser.Position;
            MimeMessage mail;
            try { mail = parser.ParseMessage(ct); }
            catch (FormatException)
            {
                unreadable++;
                if (parser.Position <= offset) break;
                continue;
            }
            using (mail)
            {
                var match = Visit(mail, start, end, account, inspect, pending, out var fallback, byReceipt);
                if (match == null) { unreadable++; withoutDate++; }
                if (fallback) viaReceived++;
                if (match == true) progress?.Invoke(count + 1);
                if (match == true) count++;
            }
        }
        if (stream.Length < length) throw new IOException("Hộp thư đang được Thunderbird thu gọn.");
        return new(count, unreadable, pending.OrderByDescending(x => x.Letter.Date).DistinctBy(x => (x.Key, byReceipt ? x.Letter.Id : "")).ToList(), withoutDate, viaReceived);
    }

    // Shared MIME handling for Thunderbird mbox and read-only IMAP.
    // Null indicates a missing date, false means the message is outside the scan.
    public static bool? Inspect(MimeMessage mail, DateTime start, DateTime? end, string account,
        Func<Letter, MimePart, bool> attachment, Action<Letter, string> review, List<Request> pending, out bool usedReceived) =>
        Visit(mail, start, end, account, (letter, message, links) =>
            InspectLegacy(letter, message, attachment, review, links), pending, out usedReceived, false);

    internal static bool? Visit(MimeMessage mail, DateTime start, DateTime? end, string account,
        Action<Letter, MimeMessage, List<Request>> inspect, List<Request> pending, out bool usedReceived,
        bool byReceipt, DateTimeOffset? serverDate = null)
    {
        usedReceived = false;
        if (serverDate == null && ushort.TryParse(mail.Headers["X-Mozilla-Status"], NumberStyles.HexNumber, null, out var flags) && (flags & 8) != 0) return false;
        var sent = serverDate ?? mail.Date;
        if (byReceipt && serverDate == null && mail.Headers["Received"] is { } stamp && stamp.LastIndexOf(';') >= 0 &&
            MimeKit.Utils.DateUtils.TryParse(stamp[(stamp.LastIndexOf(';') + 1)..].Trim(), out var receipt))
        {
            sent = receipt;
            usedReceived = true;
        }
        if (sent == DateTimeOffset.MinValue)
        {
            // When Date is missing, use the timestamp from the receiving mail server.
            var received = mail.Headers["Received"];
            if (received == null || received.LastIndexOf(';') < 0 ||
                !MimeKit.Utils.DateUtils.TryParse(received[(received.LastIndexOf(';') + 1)..].Trim(), out sent))
            { return null; }
            usedReceived = true;
        }
        var date = byReceipt ? sent.ToOffset(TimeSpan.FromHours(7)).DateTime : sent.LocalDateTime;
        if (date.Date < start.Date || date.Date > end?.Date) return false;
        var domain = mail.From.Mailboxes.FirstOrDefault()?.Address.Split('@').Last().ToLowerInvariant() ?? "";
        var subject = Regex.Replace(mail.Subject ?? "", @"\s+", " ").Trim();
        if (subject.Length > 350) subject = subject[..350];
        var id = Hash(Encoding.UTF8.GetBytes(mail.MessageId ?? $"{date:O}|{subject}|{domain}"));
        var letter = new Letter(id, date, subject, domain, account) { DateSource = serverDate != null ? "IMAP" : usedReceived ? "Received" : "Date" };
        inspect(letter, mail, pending);
        return true;
    }

    static void InspectLegacy(Letter letter, MimeMessage mail, Func<Letter, MimePart, bool> attachment,
        Action<Letter, string> review, List<Request> pending)
    {
        var domain = letter.Domain;
        var title = Plain(letter.Subject);
        var isInvoice = Regex.IsMatch(title, @"hoa\s*don|invoice|hddt|hd dt") &&
            !(domain == "google.com" && title.StartsWith("cam on ban da dien vao bieu mau"));
        bool saved = false, invalid = false;
        foreach (var part in mail.BodyParts.OfType<MimePart>())
        {
            var ext = Path.GetExtension(part.FileName ?? "").ToLowerInvariant();
            var type = part.ContentType.MimeType.ToLowerInvariant();
            bool xml = ext == ".xml" || type is "text/xml" or "application/xml";
            if (!xml && ext != ".zip" && type != "application/zip") continue;
            if (attachment(letter, part)) saved = true;
            else if (xml || isInvoice) invalid = true;
        }
        if (saved)
        {
            if (invalid) review(letter, "Có thêm tệp không đọc được hoặc không phải hóa đơn.");
            return;
        }
        if (!isInvoice && !invalid && !Regex.IsMatch(domain, "invoice|hoadon|matbao|softdreams")) return;
        try
        {
            var links = Portal.Extract(mail).ToArray();
            if (links.Length > 0) pending.AddRange(links.Select(p => new Request(letter, p)));
            else if (invalid || isInvoice)
                review(letter, invalid ? "Tệp XML/ZIP không hợp lệ hoặc không đúng mẫu hóa đơn." : "Không có XML hoặc liên kết được hỗ trợ. Kiểm tra thư gốc.");
        }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException)
        { review(letter, "Không đọc được nội dung thư."); }
    }
}
