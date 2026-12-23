using System.Text;
using Collector;
using MimeKit;
using MTLInvoice;

partial class Program {
    // A small text PDF with real object offsets, so validation and extraction run as in the desktop app.
    static byte[] InvoiceFixture(int n,string seller=Tax,string buyer="0000000002-001",string suffix=""){
        string contents=$"BT /F1 10 Tf 10 720 Td (MST: {seller} MST: {buyer} Ky hieu: 1C26TAA So: {n} Ngay 12/05/2026 {suffix}) Tj ET\n";
        string[] objects=["<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1000 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {contents.Length} >>\nstream\n{contents}endstream"];
        var output=new StringBuilder("%PDF-1.4\n");
        var xref=new StringBuilder("xref\n0 6\n0000000000 65535 f \n");
        for(int i=0;i<objects.Length;i++){
            xref.Append($"{output.Length:D10} 00000 n \n");
            output.Append($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int start=output.Length;
        output.Append(xref).Append($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }

    static async Task PairTests(MailPlan p,Action<bool,string> check){
        static Portal Vnpt(string host,string extra=""){
            using var msg=new MimeMessage();
            msg.Body=new TextPart("html"){Text=$"""
                <a href="https://demo.vnpt-invoice.com.vn/invoice/getinvoice?token=xml">XML</a>
                <a href="https://{host}/Email/PdfDownload?token=pdf">Tải PDF</a>{extra}
                """};
            return Portal.Extract(msg).Single();
        }
        const string host="demo.vnpt-invoice.com.vn";
        check(Vnpt(host).Companion!=null&&Vnpt("other.vnpt-invoice.com.vn").Companion==null&&
            Vnpt(host,"<a href='https://demo.vnpt-invoice.com.vn/email/pdfdownload?token=other'>PDF</a>").Companion==null,
            "VNPT requires one explicit PDF on same tenant, independent tokens");
        var viewer=Portal.Identify("https://ehoadondientu.com/Tracuu.aspx?ma=one&e=two")!;
        check(PortalBrowser.InvoiceViewer(viewer,"window.open('/invoices/sample.pdf', '_blank');",null)?.AbsolutePath=="/invoices/sample.pdf"&&
            PortalBrowser.InvoiceViewer(viewer,null,"/invoices/sample.pdf")!=null&&
            PortalBrowser.InvoiceViewer(viewer,"window.open('https://example.org/ad.pdf')","/other.pdf")==null&&
            PortalBrowser.InvoiceViewer(viewer,null,"//a.ehoadondientu.com/sample.pdf")==null&&
            PortalBrowser.InvoiceViewer(viewer,"window.open('/ad')",null)==null&&
            PortalBrowser.InvoiceViewer(viewer,"window.open('/test.pdf'+token)",null)==null&&
            PortalBrowser.InvoiceViewer(viewer,null,"http://ehoadondientu.com/sample.pdf")==null,
            "eHoaDonDienTu explicit invoice viewer, no advertisement, script expression or cross-origin PDF");
        var b=p.Boxes[0];
        var run=new MailRun();
        byte[] X(int n)=>Xml(R(n),buyer:p.Tax);
        byte[] P(int n)=>InvoiceFixture(n);
        int attempts=0;
        Task<byte[]> Pdf(Portal src,CancellationToken ct){
            attempts++;
            if(src.Url.Query.Contains("fail"))throw new IOException();
            return Task.FromResult(P(6));
        }
        await using var browser=new PortalBrowser();
        using(var db=new IncomingLedger(p)){
            db.Begin(run);
            MailBatch Batch(bool links=false)=>new(db,p,b with{Follow=links},run,_=>{},null,default,fetchPdf:Pdf);
            var batch=Batch();
            List<Request> Send(string id,params (string name,byte[] data)[] parts){
                using var message=new MimeMessage();
                message.From.Add(new MailboxAddress("Example","invoice@example.test"));
                var body=new BodyBuilder{TextBody="Hoa don dien tu so 12345"+(id.StartsWith("link")?" https://www.meinvoice.vn/tra-cuu?sc="+id:"")};
                foreach(var (name,data) in parts)body.Attachments.Add(name,data);
                message.Body=body.ToMessageBody();
                var list=new List<Request>();
                batch.Inspect(new Letter(id,new(2026,5,12),"Hoa don dien tu so 12345","example.test"),message,list);
                return list;
            }
            Purchase FileFor(int n)=>db.ByHash(Mail.Hash(X(n)))!;
            FileState State(int n)=>db.Status(FileFor(n));
            Send("first",("a.pdf",P(1)),("b.xml",X(1)));
            Send("reverse",("invoices.zip",Zip(("3.pdf",P(2)),("3.xml",X(3)),("2.xml",X(2)),("2.pdf",P(3)))));
            check(Enumerable.Range(1,3).All(i=>State(i).Pair&&File.ReadAllBytes(db.VerifiedPath(FileFor(i).Hash,true)).SequenceEqual(P(i))),
                "separate PDF before XML and inverted multi-invoice ZIP preserve bytes");
            Send("only",("a.xml",X(4)));
            check(!State(4).Pair&&!State(4).GetPdf&&State(4).Label=="Chỉ có XML","XML only has no automatic retry");
            Send("later",("a.pdf",P(4)));
            Send("pdfonly",("new.pdf",P(20)));
            check(State(4).Pair&&FileFor(20)==null&&run.Added==4,"later PDF with known sender, no new invoice from PDF");
            var matchKey=FileFor(1).Key;
            string fields=" ky hieu: 1c26taa so: 00000001 ngay 12/05/2026";
            var header="mst: 0000000001-003 ma so thue: 0000000002 "+fields+" don vi ban hang : chi nhanh ma so thue : ";
            check(InvoicePdf.Matches(header+Tax+" ho ten nguoi mua hang : ma so thue : "+p.Tax,matchKey,FileFor(1).Date)&&
                !InvoicePdf.Matches(header+"0000000003 ho ten nguoi mua hang : ma so thue : "+p.Tax,matchKey,FileFor(1).Date),
                "VNPT distinct seller and buyer after provider header");
            check(InvoicePdf.Matches("nguoi mua hang (buyer): mst: "+p.Tax+" mst: "+Tax+fields,matchKey,FileFor(1).Date)&&
                !InvoicePdf.Matches("mst: "+p.Tax+" mst: "+Tax+fields,matchKey,FileFor(1).Date)&&
                !InvoicePdf.Matches("mst: "+Tax+" mst: "+p.Tax+fields.Replace("12/05","13/05"),matchKey,FileFor(1).Date),
                "buyer-first form needs explicit label, reject inconsistent dates");
            check(InvoicePdf.Matches("mst: "+Tax+" mst: "+p.Tax+
                " mau so (form): 1 ky hieu (serial): c26taa so (no.): 00000002",FileFor(2).Key,FileFor(2).Date)&&
                !InvoicePdf.Matches("mst: "+Tax+" mst: "+p.Tax+
                " mau so (form): 1 ky hieu (serial): c26taa",matchKey,FileFor(1).Date),
                "form number cannot substitute for invoice number");
            Send("wrong",("a.xml",X(5)),("a.pdf",InvoiceFixture(5,p.Tax,Tax)),("b.pdf",P(9)));
            Send("ambiguous",("a.xml",X(7)),("a.pdf",P(7)),("b.pdf",InvoiceFixture(7,suffix:"extra")));
            Send("foreign",("x.xml",Xml(R(8),buyer:"0000000003")),("y.pdf",P(8)));
            check(!State(5).Pair&&State(5).Review&&!State(7).Pair&&FileFor(8)==null,"reject reversed taxes, other numbers, ambiguous PDFs and foreign XML");
            var req=Send("linkSample123",("x.xml",X(6))).Single();
            var src=batch.Origin(req.Letter,req.Source.Name,req.Key);
            await batch.Link(req,src,browser);
            check(attempts==0&&State(6).Reason==IncomingLedger.Blocked,"opt-out respected when XML attached");
            batch=Batch(true);
            db.Receive(run,X(6),src);
            await batch.Link(req,src,browser);
            await batch.Link(req,src,browser);
            check(attempts==1&&State(6).Pair,"cached XML does not block PDF, no repeat on intact pair");
            var fail=Send("linkfail123",("x.xml",X(9))).Single();
            await batch.Link(fail,batch.Origin(fail.Letter,fail.Source.Name,fail.Key),browser);
            check(State(9).Reason==IncomingLedger.Retry&&State(9).GetPdf,"offline failure remains retryable");
            var old=db.VerifiedPath(FileFor(1).Hash,true);
            File.WriteAllBytes(old,P(2));
            check(!State(1).Pair&&State(1).Review,"tampered PDF downgraded");
            try{db.VerifiedPath(FileFor(1).Hash,true);throw new Exception("unsafe open");}catch(Stop){}
            db.Pair(run,[FileFor(1)],[P(1)],batch.Origin(req.Letter,"Đính kèm"),"");
            db.Finish(run,"OK");
        }
        using(var db=new IncomingLedger(p)){
            check(db.Rows().Count(v=>v.State.Pair)==5&&db.Rows().Count(v=>v.Approved)==8,"restart offline, Excel does not require PDF");
            db.VerifiedPath(Mail.Hash(X(1)),true);
        }
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        var aborted=await MailRepair.Run(p,[Mail.Hash(X(9))],new(p.Tax),_=>{},cancel.Token);
        check(aborted.State=="Đã hủy","repair cancellation preserves progress");
        try{await MailRepair.Run(p,[],new(Tax),_=>{},default);throw new Exception("wrong company");}catch(Stop){}
        string single=Path.Combine(p.Parent,"file.pdf"), xml=Path.Combine(p.Parent,"file.xml");
        File.WriteAllBytes(single,P(1));File.WriteAllBytes(xml,X(1));
        using var store=new Store(p.Parent);
        var sale=store.Import(S,[single,xml],null,false,default);
        var result=store.AuditRun(sale).Items.Single();
        check(result.HasPdf&&result.Entry.Verified&&store.SalePdf(sale,result.Entry)!=null,"file import keeps verified sales PDF beside XML");
    }
}
