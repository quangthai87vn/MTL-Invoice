using Microsoft.Playwright;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace MTLInvoice;

public sealed class PortalBrowser : IAsyncDisposable
{
    IPlaywright? _driver;
    IBrowser? _browser;
    public string Step { get; private set; } = "";
    public async Task CheckEdgeAsync(CancellationToken token)
    {
        Step = "Mở Microsoft Edge";
        Environment.SetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH", AppContext.BaseDirectory);
        _driver ??= await Playwright.CreateAsync().WaitAsync(TimeSpan.FromSeconds(20), token);
        if (_browser?.IsConnected != true)
            _browser = await _driver.Chromium.LaunchAsync(new()
            {
                Channel = OperatingSystem.IsWindows() ? "msedge" : null,
                Headless = true, ChromiumSandbox = true, Timeout = 20000
            }).WaitAsync(token);
    }

    public async Task<byte[]> GetAsync(Portal portal, CancellationToken token, bool pdf = false)
    {
        if (Portal.Identify(portal.Url.AbsoluteUri) is not { } approved || approved.Name != portal.Name)
            throw new InvalidOperationException("Đường dẫn không được hỗ trợ.");
        if(pdf&&approved.Name=="VNPT"){
            if(portal.Companion is not {} companion||!approved.AllowsPdf(companion))throw new InvalidDataException();
            approved=approved with{Url=companion};
        }
        await CheckEdgeAsync(token).WaitAsync(TimeSpan.FromSeconds(30),token);
        var context = await _browser!.NewContextAsync(new()
        {
            AcceptDownloads = true, ServiceWorkers = ServiceWorkerPolicy.Block,
            Locale = "vi-VN", ViewportSize = new() { Width = 1560, Height = 960 }
        }).WaitAsync(TimeSpan.FromSeconds(15),token);
        try
        {
            await context.RouteAsync("**/*", async route =>
            {
                var ok = Uri.TryCreate(route.Request.Url, UriKind.Absolute, out var url) && approved.Allows(url);
                if (ok) await route.ContinueAsync();
                else await route.AbortAsync();
            }).WaitAsync(TimeSpan.FromSeconds(10),token);
            return await Download(context, approved, pdf).WaitAsync(TimeSpan.FromSeconds(60), token);
        }
        finally
        {
            try { await context.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException) { }
        }
    }

    internal async Task<byte[]> Download(IBrowserContext context, Portal site, bool pdf = false)
    {
        // MISA can download a preview PDF before, or even after, the XML click.
        // Listen on popups too, but only consider files from the explicit selection.
        var format=pdf?"PDF":"XML";
        var downloads = Channel.CreateBounded<IDownload>(16);
        int armed = site.Name == "MISA" || pdf && site.Name == "eHoaDonDienTu" ? 0 : 1;
        context.Page += (_, p) => p.Download += (_, file) =>
        {
            if (Volatile.Read(ref armed) == 1) downloads.Writer.TryWrite(file);
        };
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(14000);
        Step = $"Truy cập {site.Name}";
        try
        {
            var response = await page.GotoAsync(site.Url.AbsoluteUri, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 25000 });
            if (response?.Ok != true || !site.Allows(new Uri(page.Url))) throw new InvalidDataException();
            Step = $"Chọn {format} trên {site.Name}";
            switch (site.Name)
            {
                case "VNPT":
                    // Some browsers render XML in a tab instead of starting a download.
                    if (pdf) {
                        var mime=response.Headers.GetValueOrDefault("content-type")??"";
                        if(mime.Contains("application/pdf",StringComparison.OrdinalIgnoreCase)||
                           mime.Contains("application/zip",StringComparison.OrdinalIgnoreCase)){
                            if(!long.TryParse(response.Headers.GetValueOrDefault("content-length"),out var size)||
                               size is <=0 or >Invoice.PackageLimit)throw new InvalidDataException();
                            return await response.BodyAsync();
                        }
                        if(mime.Contains("xml",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                        await page.Locator("a[download$='.pdf' i]:visible,button:visible").Filter(new(){
                            HasTextRegex=new Regex(@"(?:Tải|Download).*\bPDF\b", RegexOptions.IgnoreCase)
                        }).First.ClickAsync();
                        break;
                    }
                    if (response.Headers.GetValueOrDefault("content-type")?.Contains("xml", StringComparison.OrdinalIgnoreCase) == true)
                        return await response.BodyAsync();
                    break;
                case "MISA":
                    var xml = await SelectMisa(page,format);
                    Volatile.Write(ref armed, 1);
                    await xml.ClickAsync();
                    break;
                case "Bkav":
                    await SelectBkav(page, site,format);
                    break;
                case "eHoaDonDienTu":
                    if(!pdf)await page.Locator("a#linkxml:visible").First.ClickAsync();
                    else{
                        // "Tải XML PDF ... hàng loạt" is a software advertisement. The actual
                        // invoice opens inline in Edge. Request that exact file as a download.
                        var button=page.Locator("a#linkpdf:visible, a[download$='.pdf' i]:visible");
                        if(await button.CountAsync()!=0){
                            Volatile.Write(ref armed,1);
                            await button.ClickAsync();
                        }else{
                            var viewer=page.Locator("a:visible").Filter(new(){
                                HasTextRegex=new Regex(@"^\s*Xem\s+(?:hóa|hoá)\s+đơn\s*$",RegexOptions.IgnoreCase)
                            });
                            var action=await viewer.GetAttributeAsync("onclick");
                            var file=InvoiceViewer(site,action,await viewer.GetAttributeAsync("href"));
                            if(file==null)throw new InvalidDataException();
                            Volatile.Write(ref armed,1);
                            await page.EvaluateAsync("""
                                url => {
                                  const a = document.createElement('a');
                                  a.href = url;
                                  a.download = 'invoice.pdf';
                                  a.click();
                                }
                                """,file.AbsoluteUri);
                        }
                    }
                    break;
                case "EasyInvoice":
                    await page.Locator("button:visible").Filter(new() { HasTextRegex = new Regex(@"Tải\s+(?:tệp\s+)?"+format+@"\b", RegexOptions.IgnoreCase) }).First.ClickAsync();
                    break;
                case "Mắt Bão":
                    await page.Locator(pdf?"button[id^='btn_pdf_']:visible":"button[id^='btn_xml_']:visible").First.ClickAsync();
                    break;
                default: throw new InvalidDataException();
            }
        }
        // Chromium aborts the document navigation when VNPT replies with an attachment.
        catch (PlaywrightException e) when (site.Name == "VNPT" && (e.Message.Contains("net::ERR_ABORTED") || e.Message.Contains("Download is starting"))) { }
        Step = $"Nhận {format} từ {site.Name}";
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        var rejected = false;
        try
        {
            while (true)
            {
                var download = await downloads.Reader.ReadAsync(limit.Token);
                try
                {
                    var path = await download.PathAsync().WaitAsync(limit.Token);
                    if (path == null || new FileInfo(path).Length > Invoice.PackageLimit) throw new InvalidDataException();
                    var bytes = await File.ReadAllBytesAsync(path, limit.Token);
                    if (pdf ? bytes.AsSpan().StartsWith("%PDF-"u8) || bytes.AsSpan().StartsWith("PK"u8)
                            : site.Name != "MISA" || Invoice.Unpack(bytes).Count != 0) return bytes;
                    if(pdf&&site.Name=="VNPT"&&Invoice.Unpack(bytes).Count>0)
                        throw new InvalidDataException("Liên kết VNPT trả XML, chưa thấy PDF.");
                    rejected = true;
                }
                catch (Exception e) when (site.Name == "MISA" &&
                    e is PlaywrightException or IOException or InvalidDataException or NotSupportedException)
                { rejected = true; }
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            if (rejected) throw new InvalidDataException($"Cổng không trả về {format} hóa đơn đọc được.");
            throw new TimeoutException();
        }
    }

    internal static Uri? InvoiceViewer(Portal site,string? action,string? href)
    {
        if(site.Name!="eHoaDonDienTu"||site.Url.IdnHost!="ehoadondientu.com"||!site.Allows(site.Url))return null;
        if(!string.IsNullOrWhiteSpace(action)){
            if(action.Length>8192)return null;
            var target=Regex.Match(action, """^\s*(?:return\s+)?window\.open\(\s*['"]([^'"\\\s]+)['"]\s*[,)]""");
            if(!target.Success)return null;
            href=target.Groups[1].Value;
        }
        return href is {Length:>0 and <=8192}&&Uri.TryCreate(site.Url,href,out var file)&&
            site.Allows(file)&&file.IdnHost==site.Url.IdnHost&&file.Fragment==""&&
            file.AbsolutePath.Contains("pdf",StringComparison.OrdinalIgnoreCase)?file:null;
    }

    static async Task SelectBkav(IPage page, Portal site,string format)
    {
        // The dialog has a separate frame. Do not click the XML upload input on the host page.
        for (var attempt = 0; attempt < 40; attempt++)
        {
            foreach (var frame in page.Frames)
            {
                if (!Uri.TryCreate(frame.Url, UriKind.Absolute, out var url) || !site.Allows(url)) continue;
                var menu = frame.Locator("#divDownloads #btnDownload:visible");
                if (await menu.CountAsync() == 0) continue;
                await menu.First.ClickAsync();
                await frame.Locator($"a#LinkDown{format}:visible").First.ClickAsync();
                return;
            }
            await Task.Delay(350);
        }
        throw new TimeoutException();
    }

    async Task<ILocator> SelectMisa(IPage page,string format)
    {
        Step = "Tìm nút Tải hóa đơn";
        var menu = page.GetByText(new Regex(@"^Tải (?:hóa|hoá) đơn$", RegexOptions.IgnoreCase))
            .Filter(new() { Visible = true }).First;
        await menu.HoverAsync();
        Step = "Chọn định dạng "+format;
        var xml = page.GetByText(new Regex(@"^Tải (?:hóa|hoá) đơn (?:dạng |định dạng )?"+format+"$", RegexOptions.IgnoreCase))
            .Filter(new() { Visible = true }).First;
        try { await xml.WaitForAsync(new() { Timeout = 1800 }); }
        catch (TimeoutException) { await menu.ClickAsync(); }
        await xml.WaitForAsync(new() { Timeout = 6000 });
        return xml;
    }

    public async ValueTask DisposeAsync()
    {
        try { if (_browser != null) await _browser.CloseAsync().WaitAsync(TimeSpan.FromSeconds(6)); }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException) { }
        finally { _driver?.Dispose(); }
    }
}
