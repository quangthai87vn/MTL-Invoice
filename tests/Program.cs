using MTLInvoice;
using System.IO;
// Single-account diagnostics must never guess which local mailbox to read.
Inbox SelectedInbox()
{
    var address = Environment.GetEnvironmentVariable("MTL_INVOICE_ACCOUNT")?.Trim();
    if (string.IsNullOrEmpty(address))
        throw new InvalidOperationException("Hãy đặt MTL_INVOICE_ACCOUNT cho hộp thư cần kiểm tra.");
    return Inbox.Find().Single(i => i.Account.Equals(address, StringComparison.OrdinalIgnoreCase));
}

if (args.Contains("--sync-all") || args.Contains("--inventory-all"))
{
    System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    var boxes = Inbox.Find();
    var opts = new Options(Path.GetFullPath("Hoa don XML"), Options.First, !args.Contains("--local"));
    if (args.Contains("--inventory-all"))
    {
        var index = new Store(opts.Output);
        foreach (var b in boxes)
        {
            int files = 0, checks = 0;
            var s = Mail.Read(b.Path, opts.From, null, (_, p) => {
                try {
                    var count = Invoice.Unpack(Invoice.Decode(p)).Count;
                    files += count;
                    return count > 0;
                } catch (Exception e) when (e is InvalidDataException or FormatException or NotSupportedException) { return false; }
            }, (_,_)=>checks++, default, b.Account);
            Console.WriteLine($"{b.Account}: {s.Count} letters, {files} attachments, {checks} unresolved, {s.Unreadable} unreadable ({s.WithoutDate} no date), {s.ViaReceived} using Received");
            foreach(var g in s.Pending.GroupBy(p=>p.Source.Name))
                Console.WriteLine($"{g.Key}: {g.Count()} links, {g.Count(x=>index.Cached(x).Length==0)} new");
        }
    }
    else
    {
        var rows = new List<Outcome>();
        var sum = await new Sync().RunAsync(boxes, opts, true, u => {
            if (u.Row != null) rows.Add(u.Row);
            if (u.Message.Length>0) Console.WriteLine(u.Message);
        }, default);
        Console.WriteLine(sum);
        foreach (var report in sum.Mailboxes)
            Console.WriteLine($"{InvoiceWorkbook.WorkbookName(report.Account)}: {report.Excel}");
        foreach (var b in boxes)
        {
            var found=rows.Where(r=>r.Receipts.Any(x=>x.Account==b.Account)).ToList();
            Console.WriteLine($"{b.Account}: {found.Count(x=>x.File!=null)} XML, {found.Count(x=>x.File==null)} reviews");
        }
        Console.WriteLine($"Multiple accounts: {rows.Count(x=>x.File!=null && x.Receipts.Select(r=>r.Account).Distinct().Count()>1)}");
        foreach(var g in rows.Where(x=>x.File==null).GroupBy(x=>(x.Source,x.Note)))
            Console.WriteLine($"{g.Key.Source}: {g.Count()} {g.Key.Note}");
    }
}
if (args.Contains("--excel"))
    Console.WriteLine(InvoiceWorkbook.Update(Path.GetFullPath("Hoa don XML")));

if(args.Length == 0) { await Scenarios.Offline(); ExcelCases.Run(); PreservationCases.Run(); }
if(args.Contains("--render")) {
 var thread=new Thread(Scenarios.Render);
 thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
}
if (args.Contains("--sync-mtl")) {
 var inbox=SelectedInbox();
 var options=new Options(Path.GetFullPath("Hoa don XML"),Options.First,!args.Contains("--local"));
 var engine=new Sync();
 var sum=await engine.RunAsync([inbox],options,true,p=>{
   if(p.Message.Length>0)Console.WriteLine(p.Message);
   if(p.Row is {File:null} r)Console.WriteLine("review "+r.Source+" "+r.Note);
 },default);
 Console.WriteLine(sum);
}



if(args.Contains("--audit-mtl"))
{
    var inbox=SelectedInbox();
    var scan=Mail.Read(inbox.Path,Options.First,null,(_,p)=>Invoice.Unpack(Invoice.Decode(p)).Count>0,
        (l,_)=>Console.WriteLine("check "+l.Domain),default);
    var store=new Store(Path.GetFullPath("Hoa don XML"));
    foreach(var group in scan.Pending.GroupBy(r=>r.Source.Name))
    {
        int valid=0,matched=0,checkedNos=0,mismatched=0;
        foreach(var request in group)
        {
            var docs=store.Cached(request);
            if(docs.Length==0) continue;
            var bills=docs.Select(d=>Invoice.Parse(File.ReadAllBytes(Path.Combine(store.Root,d.Relative)))).ToArray();
            if(bills.Any(b=>b==null)) continue;
            valid++;
            var num=System.Text.RegularExpressions.Regex.Match(Mail.Plain(request.Letter.Subject),@"(?:hoa\s*don(?: dien tu)?|hddt)\s+(?:so\s*:?\s*)?(\d{1,10})\b");
            if(!num.Success) continue;
            checkedNos++;
            if(bills.Any(b=>b!.Number.TrimStart('0')==num.Groups[1].Value.TrimStart('0'))) matched++;
            else mismatched++;
        }
        Console.WriteLine($"{group.Key}: XML {valid}/{group.Count()} | number in subject {checkedNos} matched {matched} discrepancies {mismatched}");
    }
}
