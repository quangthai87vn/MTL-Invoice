using Collector;
using System.Text;
using Microsoft.Data.Sqlite;
using System.IO.Compression;
using System.Text.Json;

partial class Program
{
    static Scope Viet=>S with {Provider="VIETTEL",Mode="File",Form="1"};
    static Row Sale(int n)=>R(n) with {Source="",Number=(n*2).ToString("00000000")};
    static byte[] Original(int n)=>Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Xml(Sale(n)))
        .Replace("<NMua>","<NMua><Ten>Khách lẻ thử</Ten>").Replace("<ThTien>","<MHHDVu>SKU</MHHDVu><THHDVu>Hàng thử</THHDVu><SLuong>1</SLuong><ThTien>"));
    static string Folder(Store db,Run r)=>db.Full(db.Bundles(r.Id).First().Folder);
    static byte[] Xlsx(string csv,bool formula=false)
    {
        var cells=csv.Trim().Split('\n').Select(line=>"<row>"+string.Concat(line.Trim().Split(';').Select((v,i)=>
            $"<c r='{(char)('A'+i)}1' t='inlineStr'><is><t>{v}</t></is></c>"))+(formula?"<c r='J1'><f>1+1</f></c>":"")+"</row>");
        return Zip(("xl/workbook.xml","<workbook><sheets><sheet name='Test' id='1'/></sheets></workbook>"u8.ToArray()),
            ("xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='1' Target='worksheets/sheet1.xml'/></Relationships>"u8.ToArray()),
            ("xl/worksheets/sheet1.xml",Encoding.UTF8.GetBytes("<worksheet><sheetData>"+string.Concat(cells)+"</sheetData></worksheet>")));
    }
    static async Task C5(string output)
    {
        Directory.CreateDirectory(output);
        string root=Path.Combine(Path.GetTempPath(),"MTL-Viettel-Tests-"+Guid.NewGuid().ToString("N"));
        string Save(string name,byte[] data){var f=Path.Combine(output,name);File.WriteAllBytes(f,data);return f;}
        var startsWithZero="04E0"+new string('B',60);
        Check(Packages.Cell(startsWithZero)=="\""+startsWithZero+"\"" && Packages.Cell("00000002")=="\"'00000002\"" &&
            Packages.Cell("\t+1").StartsWith("\"'"),"literal hash, leading zeros and CSV safety");
        var items=Enumerable.Range(1,7).Select(i=>("data/a.xml",Original(i))).ToList();
        items.Add(("data/a.xml",Original(3)));items.Add(("other/b.xml",Xml(Sale(8) with{Tax="0000000001"})));
        items.Add(("view/try.pdf","%PDF-sample"u8.ToArray()));
        var zip=Save("01-lan-dau.zip",Zip(items.ToArray()));
        var add=Save("02-bo-sung.zip",Zip(Enumerable.Range(8,3).Select(i=>("other/a.xml",Original(i))).ToArray()));
        var statement="MST bán;Mẫu số;Ký hiệu;Số hóa đơn;Ngày lập;Tiền tệ;Trước thuế;Thuế GTGT;Thanh toán\n"+
            string.Concat(Enumerable.Range(1,10).Select(i=>$"{Tax};1;C26TAA;{2*i};12/05/2026;VND;100;8;108\n"));
        var csv=Save("bang-ke.csv",Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(statement)).ToArray());
        var xl=Path.Combine(root+"-map.xlsx");File.WriteAllBytes(xl,Xlsx(statement));
        var data=new Statements(csv).Values(0);
        var list=Statements.Map(Viet,data,0,Statements.Guess(data[0]),false);
        var book=new Statements(xl).Values(0);
        Check(list.Length==10 && list.SequenceEqual(Statements.Map(Viet,book,0,Statements.Guess(book[0]),false)),"CSV and XLSX");
        File.WriteAllBytes(xl,Xlsx(statement,true));Reject(()=>new Statements(xl).Values(0),"formula");
        Console.WriteLine("PASS CSV / XLSX mapping, no formula execution, sparse keys");
        using(var db=new Store(root))
        {
            var first=db.Import(Viet,[zip],list,false,default);
            var check=db.PreviewRows(first);var events=db.Receipts(first.Id);
            Check(check.Count(e=>e.Ready)==7 && check.Where(e=>e.Status=="Thiếu").Select(e=>e.Row.Number).SequenceEqual(["16","18","20"]),"missing set");
            Check(events.Count(x=>x.Reason=="Trùng SHA-256")==1 && events.Count(x=>x.Reason=="PDF đính kèm")==1&&
                events.Count(x=>x.Reason=="Sai MST bên bán.")==1,"duplicate PDF and tax");
            Check(db.Snapshots()[first.Id]==new Counts(10,7,0,3,0,0,1,1,1),"counts");
            Check(Store.Totals(check).Single(t=>t.Field=="Thanh toán")==new Comparison("VND","Thanh toán",7,756,756,0),"totals");
            Check(check[0].Number=="00000002"&&check[0].Row.Number=="2","original number");
            Check(check[0].Buyer=="Khách lẻ thử"&&db.Inspect(check[0]).Items.Single().Code=="SKU","preview");
            Check(Packages.Verify(Folder(db,first))==7,"partial package");
            CopyReport(Folder(db,first),Path.Combine(output,"KQ-07"));
            var second=db.Import(Viet,[add],list,false,default);
            Check(db.Check(second).Count(e=>e.Status=="Đã có")==7&&Packages.Verify(Folder(db,second))==10,"complete 10");
            CopyReport(Folder(db,second),Path.Combine(output,"KQ-10"));
            Check(Packages.Verify(Packages.Create(db,second.Id,true))==3,"only new");
            var repeat=db.Import(Viet,[zip,add],list,false,default);
            Check(db.Check(repeat).Count(e=>e.Ready)==10&&db.Check(repeat).Sum(e=>e.Amounts!.Paid)==1080,"same files");
            var noList=db.Import(Viet,[add],null,false,default);
            Check(!noList.Complete && noList.Note=="Đã đọc 3 hóa đơn từ tệp • Chưa đối chiếu toàn kỳ" &&
                db.Bundles(noList.Id)[0].State=="Gói chưa đủ","file only");
            Check(db.Snapshots()[noList.Id].Expected==null,"no list");
            var guarded=list.Select((r,i)=>i==0?r with {Status="Bản nháp"}:r).ToArray();
            var draft=db.Import(Viet,[zip],guarded,false,default);
            var supplemental=db.Import(Viet,[zip],null,false,default);
            Check(!db.Check(draft)[0].Ready && !db.Check(supplemental).Single(e=>e.Row.Key==list[0].Key).Ready,
                "a plain file must not clear known draft hold");
            var altered=list.ToArray();altered[2]=altered[2] with {Listed=new Money("VND",101,7,108,-1)};
            altered[3]=altered[3] with {Listed=new Money("USD",100,8,108,-1)};
            var delta=db.Import(Viet,[],altered,false,default);
            Check(db.Check(delta).Count(e=>e.Reason.Contains("Bảng kê"))==2&&Packages.Verify(Folder(db,delta))==8,"amount mismatches");
            Console.WriteLine("PASS Viettel 7/10, 1 duplicate, 1 wrong MST, PDF, 3 missing, then 10/10, repeat, file-only, separate currencies");
            Check(db.Snapshots()[first.Id].New==7&&db.Snapshots()[second.Id].Existing==7,"history after supplement");
            var misa=db.Start(S);
            db.Receive(misa,Original(1),null);
            db.Receive(misa,Xml(Sale(1) with{Series="C26MBB"}),null);
            Check(db.Origins(Tax,Files.Sha(Original(1))).Count==2 && db.Check(misa).Count==2 && db.Check(second).Count==10,"vendor origins and two series");
            Check(Packages.Verify(Packages.Create(db,misa.Id))==2,"vendor boundaries");
            db.Receive(misa,Xml(Sale(1),net:110),null);
            Check(db.Check(second)[0].Status=="Xung đột"&&db.Conflicts(second,check[0]).Count==2,"conflict");
            var bad=db.Start(Viet);
            db.Receive(bad,Zip(("../a.xml",Original(1))),null);
            db.Receive(bad,Zip(("t.xml","<TBao/>"u8.ToArray()),("x.p7s","dummy"u8.ToArray()),("readme.txt","text"u8.ToArray())),null);
            Check(db.Receipts(bad.Id).Count(Store.IsExtra)==4 && db.Rows(bad.Id).Count==0,"sidecars and path");
            var adjust=db.Start(Viet);
            db.Receive(adjust,Xml(R(80),"USD",-100,"<TTHDLQuan><TCHDon>3</TCHDon><SHDCLQuan>66</SHDCLQuan></TTHDLQuan>",vat:-8),null);
            db.Receive(adjust,Xml(R(81),"VND",30,"<TTHDLQuan><TCHDon>2</TCHDon></TTHDLQuan>"),null);
            Check(db.Check(adjust).All(e=>!e.Ready)&&db.Check(adjust)[0].Amounts!.Paid==-108&&db.Check(adjust)[1].Type=="Thay thế","adjustment and replacement");
            var gone=db.Full(db.Check(second)[5].Path);
            File.Delete(gone);Check(db.Check(second)[5].Status=="Thiếu","lost file");
            Console.WriteLine("PASS cross-source SHA, conflict, mixed ZIP, negative USD, replacement, missing file");
        }
        CheckBoard(root+"-audit",Path.Combine(output,"board"));
        await BrowserViet(root+"-web");
    }
    static void CopyReport(string source,string target){
        Directory.CreateDirectory(target);foreach(var f in Directory.GetFiles(source))File.Copy(f,Path.Combine(target,Path.GetFileName(f)),true);
    }
}
