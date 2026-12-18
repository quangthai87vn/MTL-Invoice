using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MTLInvoice;

static class PreservationCases
{
    const string Box = "old@example.org";
    const string Example = """
        <HDon><DLHDon>
          <TTChung><NLap>2026-11-30</NLap><KHMSHDon>1</KHMSHDon><KHHDon>C26A</KHHDon>
            <SHDon>000007</SHDon><DVTTe>USD</DVTTe><TTHDLQuan><TCHDon>2</TCHDon></TTHDLQuan></TTChung>
          <NDHDon>
            <NBan><Ten>Seller</Ten><MST>0000000001</MST></NBan>
            <NMua><Ten>Buyer</Ten><MST>0000000002-001</MST></NMua>
            <DSHHDVu>
              <HHDVu><STT>02</STT><THHDVu>Adjustment</THHDVu><ThTien>-10.25</ThTien><TSuat>0%</TSuat></HHDVu>
              <HHDVu><STT>01</STT><THHDVu>Other</THHDVu><ThTien>1</ThTien><TSuat>KCT</TSuat></HHDVu>
            </DSHHDVu>
            <TToan><TgTCThue>-9.25</TgTCThue><TgTThue>0</TgTThue><TgTTTBSo>-9.24</TgTTTBSo></TToan>
          </NDHDon>
        </DLHDon></HDon>
        """;

    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("mtl-preserve-");
        try
        {
            var store = new Store(dir.FullName);
            var received = new DateTime(2026,12,2);
            var original = Encoding.UTF8.GetBytes(Example);
            var saved = store.Save(Invoice.Parse(original)!,original,received).File;
            var data = ExcelInvoice.Read(original)!;
            var row = new Outcome(new Letter("m",received,"Invoice","example.org",Box),"Đính kèm",saved,"") {Data=data};
            Scenarios.Check(data.BuyerTax=="0000000002-001" && row.Issued==new DateTime(2026,11,30) &&
                new InvoiceFilter(To:new DateTime(2026,11,30)).Matches(row) &&
                !new InvoiceFilter(From:new DateTime(2026,12,1)).Matches(row),"branch MST and November invoice received in December");
            var boxes = new Dictionary<string,int>{{Box,1}};
            var result = InvoiceWorkbook.UpdateAll(store.Root,boxes,[row],default).Mailboxes.Single().Excel;
            var workbook = Path.Combine(store.Root,InvoiceWorkbook.WorkbookName(Box));
            var previous = Mail.Hash(File.ReadAllBytes(workbook));
            using (var zip = ZipFile.OpenRead(workbook))
            {
                XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                Dictionary<string,XElement> Cells(int n)
                {
                    using var stream = zip.GetEntry($"xl/worksheets/sheet{n}.xml")!.Open();
                    return XElement.Load(stream).Descendants(x+"c").ToDictionary(c=>c.Attribute("r")!.Value);
                }
                var h=Cells(1);
                var g=Cells(2);
                Scenarios.Check(result.Warning!=null && h["J7"].Element(x+"f")==null &&
                    h["J7"].Value=="-9.24" && h["J4"].Element(x+"v")!.Value=="-9.24",
                    "single-currency adjustment retains XML total and warns on arithmetic mismatch");
                Scenarios.Check(g["C5"].Value=="02" && g["C6"].Value=="01" &&
                    g["J5"].Value=="0" && g["J6"].Value=="KCT" && g["I5"].Value=="-10.25",
                    "source line order, negative decimal, zero VAT versus KCT");
            }
            var membership = Path.Combine(store.Root,$".mtl-inbox-{Box}.json");
            var history = File.ReadAllBytes(membership);
            Scenarios.Check(JsonSerializer.Deserialize<string[]>(history)!.SequenceEqual([Mail.Hash(original)]),
                "legacy inbox index matches original XML bytes");
            File.WriteAllText(membership,"[broken");
            var blocked = InvoiceWorkbook.UpdateAll(store.Root,boxes,[],default).Mailboxes.Single().Excel;
            Scenarios.Check(blocked.Warning!=null && !blocked.Updated && Mail.Hash(File.ReadAllBytes(workbook))==previous
                && File.ReadAllText(membership)=="[broken","corrupt membership preserves workbook and original index for recovery");
            File.WriteAllBytes(membership,history);
            var path=Path.Combine(store.Root,saved.Relative);
            File.Move(path,path+".missing");
            var missing = InvoiceWorkbook.UpdateAll(store.Root,boxes,[],default).Mailboxes.Single().Excel;
            Scenarios.Check(missing.Warning!=null && File.ReadAllBytes(membership).SequenceEqual(history) &&
                Directory.GetFiles(dir.FullName,"*.xlsx",SearchOption.AllDirectories).Any(p=>Mail.Hash(File.ReadAllBytes(p))==previous),
                "missing XML flagged, previous workbook recoverable and membership retained");
            File.Move(path+".missing",path);
            var restored=InvoiceWorkbook.UpdateAll(store.Root,boxes,[],default).Mailboxes.Single().Excel;
            Scenarios.Check(restored is {Count:1,ItemCount:2} && store.Valid(saved),"restored XML rebuilds history without mail");
            var variant=Encoding.UTF8.GetBytes(Example.Replace("-9.24","-9.25"));
            var second=store.Save(Invoice.Parse(variant)!,variant,received).File;
            Scenarios.Check(saved.Digest!=second.Digest && store.Valid(saved) && store.Valid(second)
                && original.SequenceEqual(File.ReadAllBytes(path)) && variant.SequenceEqual(File.ReadAllBytes(Path.Combine(store.Root,second.Relative))),
                "same business key and different SHA-256 keep both original versions for review");
            var noDate=Encoding.UTF8.GetBytes(Example.Replace("<NLap>2026-11-30</NLap>",""));
            Scenarios.Check(ExcelInvoice.Read(noDate)==null,"missing issue date cannot enter the workbook");
        }
        finally { dir.Delete(true); }
    }
}
