using Collector;
using MTLInvoice;
using System.Text;
using System.IO.Compression;
using System.Xml.Linq;

partial class Program
{
    static readonly XNamespace Xl="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static XElement PartXml(string path,string name)
    {
        using var zip=ZipFile.OpenRead(path);
        using var stream=zip.GetEntry("xl/"+name+".xml")!.Open();
        return XElement.Load(stream);
    }
    static XElement Cell(XElement sheet,string address)=>sheet.Descendants(Xl+"c").Single(c=>(string?)c.Attribute("r")==address);
    static XElement Header(string path)=>PartXml(path,"worksheets/sheet1");
    static XElement Items(string path)=>PartXml(path,"worksheets/sheet2");
    static decimal Value(XElement sheet,string address)=>(decimal)Cell(sheet,address).Element(Xl+"v")!;
    static string? Formula(XElement sheet,string address)=>(string?)Cell(sheet,address).Element(Xl+"f");

    static void TestBoardExport(Store db,Audit audit,string root)
    {
        var rows=audit.Items;
        var original=db.Bundles(audit.Run.Id).ToArray();
        var plan=new SalesSource(audit,rows,[]).Inspect(db).Choose();
        Check(plan is {Count:50,Lines:50,SourceCount:54,Excluded.Length:4} &&
            plan.Excluded.All(x=>x.Reason.Contains("thay thế",StringComparison.OrdinalIgnoreCase)),"50 of 54");
        string output=plan.Save(db,Path.Combine(root,"filtered.xlsx"));
        var main=Header(output);
        Check(Value(main,"C4")==50 && Value(main,"F4")==rows.Where(r=>r.Entry.Ready).Sum(x=>x.Entry.Amounts!.Net) &&
            Value(main,"H4")==plan.Vat && Value(main,"J4")==plan.Paid &&
            Items(output).Descendants(Xl+"row").Count()==55 && plan.Invoices.All(x=>x.Date.Day==11),"all pages, date and sums");
        var three=rows.Where(x=>x.Matches("banphim")).ToArray();
        var preview=new SalesSource(audit,three,three.TakeLast(2).Select(x=>x.Row.Key)).Inspect(db);
        Check(preview.Choose().Count==3 && preview.Choose(true).Count==2,"filtered/selected");
        var none=new SalesSource(audit,[],[]).Inspect(db).Choose();
        Reject(()=>none.Save(db,output),"empty");
        Check(none.SourceCount==0 && original.SequenceEqual(db.Bundles(audit.Run.Id)) && db.AuditRun(audit.Run).Good==50,"unchanged");
        Console.WriteLine("PASS sales Viettel 54/50/4, date basis, product search 3, chosen 2, 0, ZIP state unchanged");
    }

    static void SalesChecks(string destination)
    {
        string dir=Path.Combine(Path.GetTempPath(),"collector-sales-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(destination);
        using var db=new Store(dir);
        const string lines="""
            <HHDVu><STT>001</STT><MHHDVu>000012</MHHDVu><THHDVu>Bộ kết nối USB-C</THHDVu><DVTinh>Bộ</DVTinh><SLuong>2</SLuong><DGia>150000</DGia><ThTien>300000</ThTien><TSuat>8%</TSuat></HHDVu>
            <HHDVu><STT>2</STT><MHHDVu>000012</MHHDVu><THHDVu>Dịch vụ cài đặt tại chỗ</THHDVu><DVTinh>Giờ</DVTinh><SLuong>1.25</SLuong><DGia>165000.4</DGia><ThTien>206251</ThTien><TSuat>8%</TSuat></HHDVu>
            <HHDVu><STT>3</STT><THHDVu>Vận chuyển đã trừ chiết khấu</THHDVu><DVTinh>Lượt</DVTinh><SLuong>1</SLuong><DGia>85000</DGia><STCKhau>10000</STCKhau><ThTien>75000</ThTien><TSuat>KCT</TSuat></HHDVu>
            """;
        byte[] Example(Row r,string customer,string details,string net,string vat,string total,string buyer="")=>
            Encoding.UTF8.GetBytes($"""
                <TDiep xmlns="urn:sales-fixture"><TTChung><SHDon>WRONG</SHDon></TTChung><HDon><DLHDon>
                <TTChung><KHMSHDon>{r.Form}</KHMSHDon><KHHDon>{r.Series}</KHHDon><SHDon>{r.Number}</SHDon>
                <NLap>{r.Date:yyyy-MM-dd}</NLap><DVTTe>VND</DVTTe></TTChung>
                <NDHDon><NBan><Ten>Công ty TNHH Thiết bị Minh An (mô phỏng)</Ten><MST>{r.Tax}</MST></NBan><NMua><Ten/><HVTNMHang>{customer}</HVTNMHang><MST>{buyer}</MST></NMua>
                <DSHHDVu>{details}</DSHHDVu><TToan><TgTCThue>{net}</TgTCThue><TgTThue>{vat}</TgTThue><TgTTTBSo>{total}</TgTTTBSo></TToan>
                </NDHDon></DLHDon></HDon></TDiep>
                """);
        var a=Example(R(3),"Nguyễn An",lines,"581251","40500","621751");
        var b=Example(R(2) with {Date=S.From},"Công ty Phương Nam (mô phỏng)",
            "<HHDVu><STT>1</STT><MHHDVu>TB-02</MHHDVu><THHDVu>Thiết bị kết nối</THHDVu><DVTinh>Chiếc</DVTinh><SLuong>2.5</SLuong><DGia>20450.1252</DGia><ThTien>51125.313</ThTien><TSuat>8%</TSuat></HHDVu>",
            "51125.313","4090.025","55215.338","0000000012");
        var c=Example(R(3,1),"Khách lẻ","<HHDVu><STT>1</STT><THHDVu>Hỗ trợ bảo hành</THHDVu><ThTien>0</ThTien><TSuat>0%</TSuat></HHDVu>","0","0","0");
        string xml=Path.Combine(dir,"original.xml"),zip=Path.Combine(dir,"original.zip");
        File.WriteAllBytes(xml,a);File.WriteAllBytes(zip,Zip(("two.xml",b),("three.xml",c),("copy.xml",a)));
        var imported=db.Import(S,[xml,zip],null,false,default);
        var audit=db.AuditRun(db.Get(imported.Id));
        SalesPlan Plan(Audit report)=>new SalesSource(report,report.Items,[]).Inspect(db).Choose();
        var sample=Plan(audit);
        Check(sample is {Count:3,Lines:5,Net:632376.313m,Vat:44590.025m,Paid:676966.338m} && audit.Repeated==1,"sample totals");
        string path=sample.Save(db,Path.Combine(destination,sample.SuggestedName));
        var inv=Header(path);var goods=Items(path);
        Check(Cell(inv,"A7").Value=="00000002" && Cell(inv,"B7").Value=="1C26TAA" && Cell(inv,"F9").Value=="Nguyễn An" &&
            Cell(inv,"E7").Value==Tax && Cell(inv,"G8").Value=="" && Value(inv,"J8")==0 &&
            Cell(inv,"B8").Value=="1C26MBB" && Cell(inv,"B9").Value=="1C26TAA","identifiers");
        Check(Cell(goods,"C7").Value=="001" && Cell(goods,"D7").Value=="000012" && Value(goods,"J7")==0.08m &&
            Formula(goods,"I7")!.Contains("G7*H7") && Formula(goods,"I8")!.Contains("ROUND(G8*H8,0)") &&
            Formula(goods,"I9")==null && Value(goods,"I9")==75000 && Cell(goods,"J9").Value=="KCT","line formulas");
        var product=new SalesSource(audit,audit.Items.Where(x=>x.Matches("usbc")),[]).Inspect(db).Choose();
        Check(product is {Count:1,Lines:3,Paid:621751},"whole document on product match");
        Console.WriteLine("PASS XML/ZIP, namespaces, branch, retail, date, repeated code, leading zeros, series, item search 1/3, totals, fractional, KCT, discount, ROUND, 0%");
        var same=audit.Items[0];
        Check(new SalesSource(audit,[same,same],[]).Inspect(db).Choose() is {Count:1,Excluded.Length:1},"duplicate source row");
        var locked=Path.Combine(dir,"locked.xlsx");
        File.WriteAllText(locked,"previous");
        using(var handle=File.Open(locked,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Check(sample.Save(db,locked).EndsWith("locked (1).xlsx"),"collision on locked workbook");
        Check(File.ReadAllText(locked)=="previous","preserve existing workbook");
        Reject(()=>sample.Save(db,xml),"not xlsx");
        var changed=db.Full(same.Entry.Path);
        using(var handle=File.Open(changed,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(Plan(audit).Count==2,"locked XML");
        var orig=File.ReadAllBytes(changed);
        File.WriteAllBytes(changed,[..orig,32]);
        try { sample.Save(db,locked);throw new Exception("stale"); }
        catch(SalesChanged ex) {Check(ex.Refreshed.Choose().Count==2,"reconfirm");}
        File.WriteAllBytes(changed,orig);
        var cancel=new CancellationTokenSource();
        try {sample.Save(db,locked,cancel.Token,new CancelAtEnd(cancel));throw new Exception("cancel");}
        catch(OperationCanceledException){}
        Check(!Directory.EnumerateFiles(dir,"*.tmp").Any() && !File.Exists(Path.Combine(dir,"locked (2).xlsx")),"cleanup");
        Console.WriteLine("PASS duplicate SHA, locked output and input, preserve existing, reject other extensions, changed XML refresh, cancel and cleanup");

        var run=db.Start(S);
        void Feed(byte[] document)=>db.Receive(run,document,null);
        Feed(Xml(R(10),"USD"));Feed(Xml(R(11)));Feed(Xml(R(12),""));
        Feed(Xml(R(13)));Feed(Xml(R(13),net:99));
        Feed(Xml(R(14),net:-100,vat:-8,extra:"<TCHDon>3</TCHDon>"));
        Feed(Example(R(15),"Sai tổng",lines,"581251","40500","621750"));
        Feed(Example(R(16),"Không dòng","","0","0","0"));
        Feed(Example(R(17),"=1+1","<HHDVu><STT>01</STT><MHHDVu>@test</MHHDVu><THHDVu>+literal</THHDVu><DVTinh>-unit</DVTinh><ThTien>-5</ThTien><TSuat>8.125%</TSuat></HHDVu><HHDVu><TChat>4</TChat><THHDVu>Ghi chú</THHDVu><SLuong>2</SLuong><DGia>4</DGia></HHDVu>","-5","-0.5","-5.5"));
        var mixed=db.AuditRun(run);
        Check(mixed.Bundle==null,"independent of package");
        var preview=new SalesSource(mixed,mixed.Items,[]).Inspect(db);
        var vnd=preview.Choose();var usd=preview.Choose(false,"USD");
        Check(vnd is {Currency:"VND",Count:2,Lines:3,Excluded.Length:6} && usd is {Count:1,Paid:108} && vnd.Choices.Length==2,"currencies/holds");
        Check(vnd.Excluded.Any(x=>x.Reason.Contains("Điều chỉnh"))&&vnd.Excluded.Any(x=>x.Reason.Contains("SHA-256")),"hold reasons");
        var safe=vnd.Save(db,Path.Combine(dir,"literal.xlsx"));
        var text=Items(safe);
        foreach(var (sheet,address,value) in new[]{(Header(safe),"F8","=1+1"),(text,"D6","@test"),(text,"E6","+literal"),(text,"F6","-unit")})
            Check(Cell(sheet,address).Value==value && (string?)Cell(sheet,address).Attribute("t")=="inlineStr" && Formula(sheet,address)==null,"literal");
        Check(Value(text,"I6")==-5 && Value(text,"J6")==0.08125m && Cell(text,"I7").Value=="" && Formula(text,"I7")==null,"signed and missing");
        Reject(()=>SalesSource.ConvertXml(Xml(R(5) with {Tax="0000000009"}),S,R(5)),"wrong seller");
        Reject(()=>SalesSource.ConvertXml(a,S with {Series="C26OTHER"},R(3)),"series");
        Reject(()=>SalesSource.ConvertXml(a,S with {Form="2"},R(3)),"form");
        Reject(()=>SalesSource.ConvertXml(a,S with {To=S.From},R(3)),"period");
        var combined=R(42) with {Series="1C26TAA"};
        Check(SalesSource.ConvertXml(Xml(combined),S,combined).Series=="1C26TAA","model already included");
        Console.WriteLine("PASS MISA without ZIP, VND/USD, missing currency, negative adjustment hold, signed amounts, disagreement, zero items hold, conflict, wrong seller/series/form/period, literal text, blank description amount");

        var invoice=sample.Invoices[0] with {Items=[]};
        foreach(int count in new[]{1,494,495,510})
        {
            string test=Path.Combine(dir,count+".xlsx");
            var rows=Enumerable.Range(1,count).Select(n=>invoice with {Number=n.ToString("D8")}).ToArray();
            InvoiceWorkbook.WriteSales(test,rows,default);
            var h=Header(test);int last=Math.Max(500,count+6);
            var book=PartXml(test,"workbook");
            Check(Formula(h,"C4")==$"COUNTA(A7:A{last})" && Formula(h,"J4")==$"SUM(J7:J{last})" &&
                (string?)h.Element(Xl+"autoFilter")!.Attribute("ref")==$"A6:J{last}" && Value(h,"C4")==count &&
                book.Descendants(Xl+"definedName").First().Value.EndsWith("$J$"+last) &&
                Formula(Items(test),"I6")=="SUM(I5:I5)","filter edge");
        }
        Console.WriteLine("PASS 1, 494, 495 and 510 invoices, FilterDatabase, formula caches, zero-item writer");
        CheckBoard(Path.Combine(dir,"vt"),Path.Combine(dir,"fixture"));
    }

    sealed class CancelAtEnd(CancellationTokenSource stop) : IProgress<int>
    {
        public void Report(int value) {if(value==100)stop.Cancel();}
    }
}
