using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using MTLInvoice;

static class ExcelCases
{
    static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static string Example(string number, string date) => $"""
        <TDiep xmlns="urn:test">
          <TTChung><NLap>2025-01-01</NLap></TTChung>
          <DLieu><HDon><DLHDon>
          <TTChung><SHDon>{number}</SHDon><KHHDon>C26TVN</KHHDon><KHMSHDon>1</KHMSHDon><NLap>{date}</NLap></TTChung>
          <NDHDon>
          <NBan><Ten>=TEST()</Ten><MST>0012345678</MST></NBan>
          <NMua><Ten>Người mua</Ten><MST>0000000000</MST></NMua>
          <TToan><TgTCThue>1000</TgTCThue><TgTThue>80</TgTThue><TgTTTBSo>1080</TgTTTBSo></TToan>
          </NDHDon></DLHDon></HDon></DLieu>
        </TDiep>
        """;

    static XElement Sheet(string path, int number = 1)
    {
        using var zip = ZipFile.OpenRead(path);
        using var stream = zip.GetEntry($"xl/worksheets/sheet{number}.xml")!.Open();
        return XElement.Load(stream);
    }
    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("mtl-workbook-");
        try
        {
            var root = dir.FullName;
            var folder = Directory.CreateDirectory(Path.Combine(root,"2026","11")).FullName;
            var output = Path.Combine(root,InvoiceWorkbook.FileName);
            File.WriteAllText(Path.Combine(folder,"A.xml"),Example("00000800","2026-10-10"));
            File.Copy(Path.Combine(folder,"A.xml"),Path.Combine(folder,"B.xml"));
            var one = InvoiceWorkbook.Update(root);
            Scenarios.Check(one is { Count:1, Updated:true, Warning:null }, "Excel deduplicates identical XML");
            var hash = Mail.Hash(File.ReadAllBytes(output));
            Scenarios.Check(!InvoiceWorkbook.Update(root).Updated && hash==Mail.Hash(File.ReadAllBytes(output)), "unchanged archive leaves Excel alone");
            File.WriteAllText(Path.Combine(folder,"C.xml"),Example("00000810","2026-03-10"));
            File.WriteAllText(Path.Combine(folder,"D.xml"),Example("00000811","2026-11-11"));
            var marker = Path.Combine(root,"~$"+InvoiceWorkbook.FileName);
            File.WriteAllText(marker,"lock");
            try { InvoiceWorkbook.Update(root); throw new Exception("lock ignored"); }
            catch (IOException) { Scenarios.Check(hash==Mail.Hash(File.ReadAllBytes(output)),"locked file preserved"); }
            File.Delete(marker);
            Scenarios.Check(InvoiceWorkbook.Update(root).Count==3,"retry after Excel closes");
            var sheet = Sheet(output);
            var cells = sheet.Descendants(X+"c").ToDictionary(c=>c.Attribute("r")!.Value);
            string Value(string address) => cells[address].Value;
            Scenarios.Check(Value("A7")=="00000810" && Value("A8")=="00000800" && Value("A9")=="00000811"
                && Value("C7")==new DateTime(2026,3,10).ToOADate().ToString(), "late arrival placed by XML date");
            Scenarios.Check(Value("B7")=="1C26TVN" && Value("E7")=="0012345678" && Value("G7")=="0000000000" &&
                cells["D7"].Element(X+"f")==null && Value("D7")=="=TEST()", "text IDs, VAT series and literal seller name");
            Scenarios.Check(cells["J4"].Element(X+"v")!.Value=="3240" && cells["J9"].Element(X+"f")!.Value.Contains("H9:I9"),"Excel formulas and cached totals");
            var row = ExcelInvoice.Read(File.ReadAllBytes(Path.Combine(folder,"C.xml")))!;
            var big = Path.Combine(root,"large.xlsx");
            InvoiceWorkbook.Write(big, Enumerable.Range(1,510).Select(i=>row with {Number=i.ToString()}).ToArray(),default);
            var many = Sheet(big);
            Scenarios.Check(many.Element(X+"autoFilter")!.Attribute("ref")!.Value=="A6:J516" &&
                many.Descendants(X+"f").Any(f=>f.Value=="SUM(J7:J516)"),"filter and totals extend past row 500");
            File.AppendAllText(output,"edited");
            File.WriteAllText(Path.Combine(folder,"E.xml"),Example("00000001","2026-12-01"));
            InvoiceWorkbook.Update(root);
            Scenarios.Check(Directory.GetFiles(Path.Combine(root,"Sao lưu Excel")).Length==1,"manual edits are backed up");
            var purchase = Example("00000810","2026-03-10").Replace("<TToan>", """
                <DSHHDVu>
                  <HHDVu><STT>1</STT><MHHDVu>00042</MHHDVu><THHDVu>=Tên hàng</THHDVu><SLuong>2</SLuong><DGia>99.80</DGia><ThTien>200</ThTien><TSuat>8%</TSuat></HHDVu>
                  <HHDVu><STT>2</STT><THHDVu>Hàng giảm giá</THHDVu><DVTinh>Hộp</DVTinh><SLuong>1</SLuong><DGia>850</DGia><STCKhau>50</STCKhau><ThTien>800</ThTien><TSuat>KCT</TSuat></HHDVu>
                </DSHHDVu><TToan>
                """);
            var change = Path.Combine(folder,"C.xml");
            File.WriteAllText(change,purchase);
            var result = InvoiceWorkbook.Update(root);
            Scenarios.Check(result is {Updated:true,ItemCount:2},"line-only changes refresh summary workbook");
            var goods = Sheet(output,2);
            var detail = goods.Descendants(X+"c").ToDictionary(c=>c.Attribute("r")!.Value);
            Scenarios.Check(detail["A5"].Value=="00000810" && detail["B5"].Value=="1C26TVN" &&
                detail["D5"].Value=="00042" && detail["D6"].Value=="" && detail["E5"].Element(X+"f")==null,
                "item identifiers, literal text and blanks");
            Scenarios.Check(detail["J5"].Value=="0.08" && detail["J6"].Value=="KCT" &&
                detail["I5"].Element(X+"f")!.Value.Contains("ROUND") && detail["I6"].Value=="800" &&
                detail["I7"].Element(X+"v")!.Value=="1000","tax, rounding and discount totals");
            Scenarios.Check(goods.Element(X+"autoFilter")!.Attribute("ref")!.Value=="A4:J6" &&
                goods.Descendants(X+"mergeCell").Any(x=>(string?)x.Attribute("ref")=="A7:F7") &&
                goods.Descendants(X+"dataValidation").Any(x=>(string?)x.Attribute("sqref")=="J5:J6"),"detail ranges follow row count");
            File.WriteAllText(change,purchase.Replace("00042","00321"));
            Scenarios.Check(InvoiceWorkbook.Update(root).Updated && !InvoiceWorkbook.Update(root).Updated,
                "item code change is saved once");
        }
        finally { dir.Delete(true); }
    }
}
