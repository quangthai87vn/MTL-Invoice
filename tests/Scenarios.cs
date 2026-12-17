using MTLInvoice;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Collections.ObjectModel;
using MimeKit;

static class Scenarios
{
    const string Xml = """
    <?xml version="1.0" encoding="utf-8"?>
    <HDon xmlns="urn:test"><DLHDon><TTChung><SHDon>00000123</SHDon><KHHDon>C26AAA</KHHDon><NLap>2026-01-17</NLap></TTChung>
    <NDHDon><NBan><Ten>CÔNG TY CỔ PHẦN THƯƠNG MẠI MẪU</Ten><MST>0010000000</MST></NBan></NDHDon></DLHDon></HDon>
    """;
    const string Url = "https://www.meinvoice.vn/tra-cuu/?sc=_TESTONLY00&amp;m=example%40example.org";
    public static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAILED: " + label);
        Console.WriteLine("PASS " + label);
    }
    static void Add(Stream mbox, int year, string message, byte[]? data=null, string name="item.xml", string status="0001")
    {
        using var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress("Test", "sender@example.org"));
        mail.Date = new DateTimeOffset(year, 1, 18, 14, 0, 0, TimeSpan.FromHours(7));
        mail.Subject = "Thông báo hoá đơn điện tử";
        mail.Headers.Add("X-Mozilla-Status",status);
        var b = new BodyBuilder { HtmlBody=message };
        if (data!=null) ((MimePart)b.Attachments.Add(name,data)).ContentTransferEncoding=ContentEncoding.Base64;
        mail.Body=b.ToMessageBody();
        mbox.Write("From - Mon Jan 18 14:00:00 2026\r\n"u8);
        mail.WriteTo(mbox);
        mbox.Write("\r\n"u8);
    }
    public static async Task Offline()
    {
        var dir = Directory.CreateTempSubdirectory("mtl-invoice-checks-");
        try
        {
            string root = dir.FullName;
            var data = Encoding.UTF8.GetBytes(Xml.ReplaceLineEndings("\r\n"));
            var bill = Invoice.Parse(data)!;
            Check(bill is { Number:"00000123",Series:"C26AAA", Tax:"0010000000" } && bill.Issued==new DateTime(2026,1,17),"XML namespaces, issue date and leading zeros");
            Check(Invoice.Parse("<html><body>fail</body></html>"u8.ToArray())==null && Invoice.Parse("<x/>"u8.ToArray())==null,"ignore HTML and unrelated XML");
            Check(Invoice.Parse(Encoding.UTF8.GetBytes("<!DOCTYPE Invoice [<!ENTITY a 'bad'>]><Invoice><No>&a;</No><SellerName>x</SellerName></Invoice>"))==null,"reject DTD");
            Check(Portal.Identify(Url)?.Url.Query.Contains("&m=")==true && Portal.Identify(Url.Replace("https:","http:"))?.Url.Scheme=="https","decode HTML link and enforce HTTPS");
            var portals = new Dictionary<string,string>
            {
                ["Bkav"]="http://tracuu.ehoadon.vn/ABCDEF12345",
                ["EasyInvoice"]="http://demohd.easyinvoice.com.vn/Invoice/ViewFromEmail?token=fake",
                ["Mắt Bão"]="https://portal.matbao.in/Invoice/ViewFromEmail?token=fake&amp;tk=demo",
                ["eHoaDonDienTu"]="https://ehoadondientu.com/Tracuu.aspx?ma=test&amp;e=test&amp;l=vi",
                ["VNPT"]="https://demo.vnpt-invoice.com.vn/invoice/getinvoice?token=test"
            };
            foreach (var (provider, url) in portals)
            {
                var site = Portal.Identify(url)!;
                Check(site.Name==provider && site.Url.Scheme=="https" && site.Allows(site.Url) &&
                    !site.Allows(new Uri("https://example.org/")) && !site.Allows(new Uri(url.Replace("https:", "http:"))), "isolated HTTPS origin for "+provider);
            }
            foreach(var url in new[] {
                "https://tracuu.ehoadon.vn/login", "https://portal.matbao.in/Invoice/ViewFromEmail?tk=foo",
                "https://portal.matbao.in/Invoice/ViewFromEmail?token=a&token=b",
                "https://ehoadondientu.com/other.aspx?ma=test&e=test",
                "https://demo.easyinvoice.com.vn/Invoice/DownloadInvPdf?token=test",
                "https://demo.vnpt-invoice.com.vn.attacker.invalid/invoice/getinvoice?token=test"
            }) Check(Portal.Identify(url)==null,"reject invalid invoice path");
            foreach(var bad in new[]{"https://www.meinvoice.vn.fake.com/tra-cuu/?sc=ABCDEF","https://meinvoice.vn@evil.com/tra-cuu/?sc=ABCDEF","https://meinvoice.vn:8080/tra-cuu/?sc=ABCDEF","https://www.meinvoice.vn/tra-cuu","file:///tmp/x.xml","https://other.vn/get?sc=ABCDEF"})
                Check(Portal.Identify(bad)==null,"reject unsupported URL");
            using var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
            {
                archive.CreateEntry("file.pdf");
                using var part = archive.CreateEntry("../ignored.XML").Open();
                part.Write(data);
            }
            Check(Invoice.Unpack(zip.ToArray()).Single().Bytes.SequenceEqual(data),"ZIP returns original bytes without extracting paths");
            var profile = Directory.CreateDirectory(Path.Combine(root,"Profiles","example")).FullName;
            var server = Directory.CreateDirectory(Path.Combine(profile, "ImapMail", "demo")).FullName;
            File.WriteAllText(Path.Combine(profile,"prefs.js"), """
                user_pref("mail.server.server1.userName", "test@example.org");
                user_pref("mail.server.server1.directory-rel", "[ProfD]ImapMail/demo");
                user_pref("mail.server.server1.type", "imap");
                """);
            var path = Path.Combine(server,"INBOX");
            using (var box=File.Create(path))
            {
                foreach(var url in portals.Values) Add(box,2026,$"<a href=\"{url}\">Tra cứu</a>");
            }
            var parsed = Mail.Read(path,Options.First,null,(_,_)=>false,(_,_)=>throw new Exception("unknown portal"),default);
            Check(parsed.Pending.Select(x=>x.Source.Name).ToHashSet().SetEquals(portals.Keys),"five provider templates in one inbox");
            var boxes = Inbox.Find(root);
            var noNet = await new Sync().RunAsync(boxes,new Options(Path.Combine(root,"off"),Options.First,false),true,_=>{},default);
            Check(noNet is { Links: 5, Saved: 0, Reviews: 5 }, "offline switch covers every provider");
            using (var box=File.Create(path))
            {
                Add(box,2025,"outside",data);
                Add(box,2026,"deleted",data,status:"0008");
                Add(box,2026,$"<a href=\"{Url}\">look up</a>",data);
                Add(box,2026,"ZIP",zip.ToArray(),"bills.ZIP");
                Add(box,2026,$"<a href=\"{Url}\">look up</a>");
                Add(box,2026,"<a href=\"https://test.example.org/invoice\">Other</a>");
            }
            Check(Inbox.Find(root).Single().Path==path,"discover Thunderbird mailbox");
            var before = Mail.Hash(File.ReadAllBytes(path));
            var opts = new Options(Path.Combine(root,"out"),Options.First,false,false);
            var sync = new Sync();
            var rows = new List<Outcome>();
            var summary = await sync.RunAsync(boxes,opts,true,u=>{if (u.Row!=null)rows.Add(u.Row);},default);
            Check(summary is { Scanned:4, Unreadable:0, Links:1, Created:1, Saved:1, Reviews:2, Excel.Count:1, Excel.Updated:true },"date filter, deletion flag, attachment preference, no network, duplicate and Excel");
            Check(before == Mail.Hash(File.ReadAllBytes(path)),"mailbox unchanged");
            var entry=rows.Single(x=>x.File!=null).File!;
            var file=Path.Combine(opts.Output,entry.Relative);
            Check(File.ReadAllBytes(file).SequenceEqual(data),"original XML preserved exactly");
            var retry=await sync.RunAsync(boxes,opts,false,_=>{},default);
            Check(retry.Created==0 && retry.Saved==1,"repeat run is idempotent");
            await Multiple(root);
            var store = new Store(opts.Output);
            var request=new Request(rows[0].MailInfo,Portal.Identify(Url)!);
            store.Record(request,[entry]);
            Check(new Store(opts.Output).Cached(request).Length==1 && !File.ReadAllText(Path.Combine(opts.Output,".mtl-index.json")).Contains("TESTONLY"),"persistent cache excludes lookup code");
            File.WriteAllText(file,"unexpected file");
            Check(store.Cached(request).Length==0 && store.Save(bill,data,DateTime.Now).Created && File.ReadAllText(file)=="unexpected file","recover changed file without overwriting");
            File.Delete(file);
            Check(store.Cached(request).Length==0 && store.Save(bill,data,DateTime.Now).Created,"recover missing file");
            using var cts=new CancellationTokenSource();
            cts.Cancel();
            try { await sync.RunAsync(boxes,opts,false,_=>{},cts.Token); throw new Exception("not canceled"); }
            catch(OperationCanceledException){Check(true,"cancellation");}
        }
        finally { dir.Delete(true); }
    }

    static async Task Multiple(string root)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "multi")).FullName;
        var opts = new Options(Path.Combine(dir,"invoices"), Options.First, false);
        var a = new Inbox("a@example.org", Path.Combine(dir, "A"));
        var b = new Inbox("b@example.org", Path.Combine(dir, "B"));
        var c = new Inbox("c@example.org", Path.Combine(dir, "absent"));
        var data = Encoding.UTF8.GetBytes(Xml.Replace("</NBan>", """
            </NBan><NMua><Ten>Đỗ Hòa</Ten><MST>00123</MST></NMua>
            <DSHHDVu>
             <HHDVu><MHHDVu>A01</MHHDVu><THHDVu>Máy tính</THHDVu><TSuat>8%</TSuat></HHDVu>
             <HHDVu><MHHDVu>A02</MHHDVu><THHDVu>Dịch vụ</THHDVu><TSuat>KCT</TSuat></HHDVu>
            </DSHHDVu>
            <TToan><TgTCThue>1000</TgTCThue><TgTThue>80</TgTThue><TgTTTBSo>1080</TgTTTBSo></TToan>
            """));
        var undated = Path.Combine(dir, "dates");
        File.WriteAllText(undated, "From - Mon Jan 18 14:00:00 2026\r\nReceived: from mail.example.org; Sat, 17 Jan 2026 16:00:00 +0700\r\nFrom: sender@example.org\r\nSubject: invoice\r\n\r\ntest\r\n");
        var dates = Mail.Read(undated,Options.First,null,(_,_)=>false,(_,_)=>{},default);
        Check(dates is {Count:1,ViaReceived:1,Unreadable:0},"use received date for message without sender date");
        using (var box = File.Create(a.Path))
        {
            Add(box,2026,"a",data);
            Add(box,2026,$"<a href=\"{Url}\">lookup</a>");
        }
        using (var box = File.Create(b.Path))
        {
            Add(box,2026,"duplicate",data);
            Add(box,2026,"another", Encoding.UTF8.GetBytes(Xml.Replace("00000123","00000456").Replace("01-17","01-02")));
            Add(box,2026,$"<a href=\"{Url}\">lookup</a>");
        }
        var rows = new List<Outcome>();
        void Receive(Update u) { if (u.Row != null) rows.Add(u.Row); }
        var sync = new Sync();
        var result = await sync.RunAsync([a,b,c,a], opts, false, Receive, default);
        Check(result is { Scanned:5, Created:2, Saved:2, Links:1, Reviews:1, InboxCount:2, Excel.Count:2, Excel.ItemCount:2 }
            && result.Missing.SequenceEqual([c.Account]),"two inboxes, repeated path, missing file and one request per link");
        var item = rows.Single(x=>x.Number=="00000123");
        var other = rows.Single(x=>x.Number=="00000456");
        var pending = rows.Single(x=>x.File==null);
        Check(item.Receipts.Count==2 && pending.Receipts.Count==2 && rows.Count==3, "duplicate XML and link keep both recipients");
        var day = new DateTime(2026,1,17);
        var filter = new InvoiceFilter(day,day,b.Account,"Đính kèm","0123","c26","thuong mai","do hoa",1080,1080,"may tinh","8%");
        Check(filter.Count==12 && filter.Matches(item,"a01") && !filter.Matches(other) && !filter.Matches(pending), "inclusive XML dates, amounts, invoice, parties, product and VAT");
        Check(!(filter with {Tax="KCT"}).Matches(item) && !(filter with {Minimum=1081}).Matches(item)
            && !(filter with {To=day.AddDays(-1)}).Matches(item) && !(filter with {Account=c.Account}).Matches(item)
            && (filter with {Buyer="00123",Product="a02",Tax="KCT"}).Matches(item), "exclude other lines, dates, totals and recipients");
        Check(new InvoiceFilter(MissingBuyerTax:true).Matches(other) && !new InvoiceFilter(MissingBuyerTax:true).Matches(pending)
            && !new InvoiceFilter(MissingBuyerTax:true).Matches(item), "missing buyer tax applies only to parsed invoices");
        Check(InvoiceFilter.TryMoney("1.000.000,50",out var money) && money==1000000.5m && !InvoiceFilter.TryMoney("10.2",out _)
            && InvoiceFilter.TryMoney("-100",out var minus) && minus==-100, "Vietnamese money validation and negative totals");
        var master = Path.Combine(opts.Output,InvoiceWorkbook.FileName);
        var hash = Mail.Hash(File.ReadAllBytes(master));
        var export = Path.Combine(dir,"filtered.xlsx");
        InvoiceWorkbook.Export(export, rows.Where(x=>filter.Matches(x)).Append(item));
        static string Cell(string path, int sheet, string cell)
        {
            using var zip = ZipFile.OpenRead(path);
            using var input = zip.GetEntry($"xl/worksheets/sheet{sheet}.xml")!.Open();
            return System.Xml.Linq.XElement.Load(input).Descendants().Single(x=>x.Name.LocalName=="c" && (string?)x.Attribute("r")==cell).Value;
        }
        Check(Cell(export,1,"A7")==item.Number && Cell(export,2,"D5")=="A01" && Cell(export,2,"D6")=="A02" &&
            Cell(master,1,"A7")==other.Number && Cell(master,1,"A8")==item.Number,"filtered copy includes every matching invoice's lines, master date order");
        string Book(Inbox box) => Path.Combine(opts.Output,InvoiceWorkbook.WorkbookName(box.Account));
        Check(result.Mailboxes.Length==2 && File.Exists(Book(a)) && File.Exists(Book(b)) && !File.Exists(Book(c))
            && Cell(Book(a),1,"A1").Contains(a.Account) && Cell(Book(b),2,"A1").Contains(b.Account)
            && Cell(Book(a),1,"A7")==item.Number && Cell(Book(a),2,"D6")=="A02"
            && Cell(Book(b),1,"A7")==other.Number && Cell(Book(b),1,"A8")==item.Number
            && result.Mailboxes.Single(x=>x.Account==a.Account).Excel.Count==1,
            "independent two-sheet workbooks per scanned recipient with shared XML and different contents");
        Check(InvoiceWorkbook.WorkbookName("A@EXAMPLE.ORG")==InvoiceWorkbook.WorkbookName(a.Account)
            && !InvoiceWorkbook.WorkbookName(@"..\..\bad:address").Contains('\\'), "safe case-independent workbook names");
        var originalA=Mail.Hash(File.ReadAllBytes(Book(a)));
        var originalB=Mail.Hash(File.ReadAllBytes(Book(b)));
        using(var box = File.Create(c.Path)) Add(box,2026,"unresolved");
        var later=await sync.RunAsync([a,b,c], opts with { From=new DateTime(2026,12,1) }, false,_=>{},default);
        Check(later is {Scanned:0,Saved:0} && later.Mailboxes.Single(x=>x.Account==a.Account).Excel is {Count:1,Updated:false}
            && later.Mailboxes.Single(x=>x.Account==b.Account).Excel is {Count:2,Updated:false}
            && later.Mailboxes.Single(x=>x.Account==c.Account).Excel is {Count:0,ItemCount:0,Updated:true}
            && Cell(Book(c),2,"A5")=="" && Cell(Book(c),1,"C4").EndsWith("0")
            && originalA==Mail.Hash(File.ReadAllBytes(Book(a))) && originalB==Mail.Hash(File.ReadAllBytes(Book(b))),
            "empty recipient gets zero workbook, narrower mail date keeps independent history");
        try { InvoiceWorkbook.Export(master, rows); throw new Exception("replaced master"); }
        catch (IOException) { Check(hash==Mail.Hash(File.ReadAllBytes(master)), "filtered export preserves master"); }
        rows.Clear();
        var one = opts with { Accounts=["A@EXAMPLE.ORG","lost@example.org"] };
        var json = System.Text.Json.JsonSerializer.Serialize(one);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<Options>(json)!;
        var repeat = await sync.RunAsync([a,b], loaded,false,Receive,default);
        Check(repeat is { Scanned:2, Saved:1, Created:0, InboxCount:1, Excel.Count:2, Excel.Updated:false } &&
            repeat.Missing.SequenceEqual(["lost@example.org"]) && rows.All(x=>x.Accounts==a.Account), "saved selection, unavailable account and archive unchanged");
        var legacy = System.Text.Json.JsonSerializer.Deserialize<Options>("""{"Output":"demo","From":"2026-01-01","MisaEnabled":false}""")!;
        Check(!legacy.PortalsEnabled && legacy.SelectInboxes([a,b]).Length==2 && legacy.SelectInboxes([a,b,c]).Length==3,
            "old settings auto-detect new inboxes while retaining network choice");
        rows.Clear();
        new Store(opts.Output).Record(new Request(item.MailInfo,Portal.Identify(Url)!), [other.File!]);
        var lockA=Path.Combine(opts.Output,"~$"+Path.GetFileName(Book(a)));
        File.WriteAllText(lockA,"lock");
        using (var box=File.Create(c.Path)) Add(box,2026,"new receipt",data);
        var cached = await sync.RunAsync([a,b,c],opts,false,Receive,default);
        Check(cached.Mailboxes.Single(x=>x.Account==a.Account).Excel.Warning!=null
            && originalA==Mail.Hash(File.ReadAllBytes(Book(a)))
            && cached.Mailboxes.Single(x=>x.Account==c.Account).Excel is {Updated:true,Count:1,ItemCount:2}
            && Cell(Book(c),1,"A7")==item.Number && originalB==Mail.Hash(File.ReadAllBytes(Book(b))),
            "locked recipient does not block another workbook");
        File.Delete(lockA);
        var recovered=await sync.RunAsync([a],opts with {From=new DateTime(2026,12,1)},false,_=>{},default);
        Check(recovered.Mailboxes.Single().Excel is {Updated:true,Count:2} && Cell(Book(a),1,"A7")==other.Number
            && originalB==Mail.Hash(File.ReadAllBytes(Book(b))),"deferred update includes shared link retained through file lock");
        var linked=rows.Single(x=>x.Number==other.Number);
        Check(cached is {Created:0, Saved:2, Reviews:0} && linked.Receipts.Count==3 && linked.ViaLink
            && new InvoiceFilter(Account:a.Account,Source:"MISA").Matches(linked)
            && !new InvoiceFilter(Account:a.Account,Source:"Đính kèm").Matches(linked),
            "same source and inbox required after link/attachment merging");
    }

    public static void Render()
    {

        var app = new Application();
        var w = new MainWindow();
        const BindingFlags flags = BindingFlags.NonPublic|BindingFlags.Instance;
        var type = typeof(MainWindow);
        var rows = (ObservableCollection<Outcome>)type.GetField("rows",flags)!.GetValue(w)!;
        var item = Invoice.Parse(Encoding.UTF8.GetBytes(Xml))!;
        var day = new DateTime(2026,1,17);
        var letter = new Letter("test",day,"Thông báo phát hành hóa đơn điện tử","example.org","info@example.org");
        var sample=ExcelInvoice.Read(Encoding.UTF8.GetBytes(Xml))! with { Net=1000000, Vat=80000 };
        for (int i=0;i<10;i++)
            rows.Add(i==2 ? new(letter,"example.org",null,"Kiểm tra thư gốc trong Thunderbird.")
                : new(letter,i%2==0?"MISA":"Đính kèm",new Saved("sample.xml","",item with {Number=(123+i).ToString("D8")}),"sample"){Data=sample});
        w.Email.Text="Tất cả hộp thư";
        w.Connection.Text="Đã quét 3 hộp thư";
        w.Dot.Fill=Brushes.MediumSpringGreen;
        w.Auto.IsChecked=w.Network.IsChecked=true;
        w.NumMail.Text="18";w.NumReview.Text="1";w.NumFiles.Text="9";w.NumWeb.Text="4";
        w.From.SelectedDate=Options.First;
        w.Subtitle.Text="Thư từ 01/01/2026     ·     Quét lúc 08:45, 18/01/2026";
        w.PathLabel.Text=@"D:\KeToan\Hoa don XML";
        w.Results.SelectedIndex=0;
        type.GetField("ready",flags)!.SetValue(w,true);
        w.ReviewTab.IsChecked=true;
        Check(w.Results.Items.Count==1,"review tab");
        w.AllTab.IsChecked=true;
        w.Search.Text="thuong mai mau";
        Check(w.Results.Items.Count==9,"accent insensitive search");
        w.Search.Text="";
        w.Results.SelectedIndex=0;
        var boxes = new Inbox[]{new("info@example.org","a"),new("admin@example.org","b"),new("test@example.org","c")};
        type.GetField("current",flags)!.SetValue(w,boxes);
        type.GetField("latest",flags)!.SetValue(w,new Summary(18,0,4,0,9,1,new(9,false,null,9),3,[],
            [new("info@example.org",10,new(9,false,null,9)),new("admin@example.org",6,new(0,false)),new("test@example.org",2,new(0,false))]));
        type.GetMethod("SyncMailboxView",flags)!.Invoke(w,null);
        w.MailboxView.SelectedItem="admin@example.org";
        Check(w.NumMail.Text=="6" && w.NumFiles.Text=="0" && w.Results.Items.Count==0 &&
            w.OpenExcel.ToolTip.ToString()!.EndsWith("Hóa đơn - admin@example.org.xlsx"),"zero-data source opens its own file");
        w.MailboxView.SelectedItem=letter.Account;
        Check(w.NumMail.Text=="10" && w.NumFiles.Text=="9" && w.NumReview.Text=="1" && w.Results.Items.Count==10 &&
            w.OpenExcel.ToolTip.ToString()!.EndsWith("Hóa đơn - info@example.org.xlsx"),"source picker filters rows, stats and open path");
        var picker = new InboxPicker(boxes, null);
        Check(picker.Accounts==null && picker.Save.IsEnabled,"all accounts by default");
        Shot(picker,new Size(480,410),"boxes");
        picker.All.IsChecked=false;
        picker.All.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(!picker.Save.IsEnabled,"empty inbox selection disabled");
        var first=(CheckBox)picker.Choices.Children[0];
        first.IsChecked=true;
        first.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(picker.Save.IsEnabled && picker.Accounts!.Length==1,"switch to one manual account");
        var filter=new InvoiceFilter(Options.First,day,letter.Account,"Đính kèm",Seller:"thuong mai",Minimum:500000,Maximum:2000000);
        var dialog=new FilterWindow(filter,rows,boxes.Select(x=>x.Account));
        Shot(dialog,new Size(638,616),"filter");
        Check(dialog.AccountChoice.SelectedItem.ToString()==letter.Account && dialog.Minimum.Text=="500.000","filter restores selected account and amounts");
        type.GetField("filter",flags)!.SetValue(w,filter);
        w.Search.Text="mau";
        Check(w.Results.Items.Count==5 && w.ExportExcel.IsEnabled && w.Shown.Text.Contains("5.400.000"),"filtered UI across fields and aggregate total");
        Shot(w,new Size(1014,610),"ui-1014");
        w.ClearFilters.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(w.Results.Items.Count==10 && w.Search.Text=="" && w.MailboxView.SelectedIndex==0 &&
            w.OpenExcel.ToolTip.ToString()!.EndsWith("Hóa đơn.xlsx") && w.NumMail.Text=="18","clear fields and return to combined workbook");
        Shot(w,new Size(1200,740),"ui-1200");
        app.Shutdown();

        static void Shot(Window window, Size size, string name)
        {
            var content = (FrameworkElement)window.Content;
            content.Measure(size);
            content.Arrange(new Rect(size));
            content.UpdateLayout();
            content.Dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ContextIdle);
            content.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
            bmp.Render(content);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory(".work");
            using var dest=File.Create($".work/{name}.png");
            encoder.Save(dest);
        }
    }
}
