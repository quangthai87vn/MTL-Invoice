using Collector;
using System.Text;
using System.Text.Json;
using System.IO.Compression;

partial class Program
{
    static void CheckBoard(string root,string output)
    {
        var s=Viet with {Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        var rows=Enumerable.Range(1,54).Select(n=>{
            string status=n is 12 or 47?"Bị thay thế":n is 13 or 48?"Hóa đơn thay thế":"Đã phát hành";
            var r=R(n) with {Source="viettel",Number=(n<=50?51-n:55-n).ToString(),Series=n<=50?"C26TYA":"C26TYB",Status=status};
            return r with{Web=new(true,(n-1)/10+1,n,"#"+r.Series+r.Number,"1/001","23:59:59","Đơn vị thử "+n,"",(n%5) switch {1=>"CQT chấp nhận",2=>"Chưa gửi",3=>"Đã gửi",4=>"Đã gửi chờ phản hồi",_=>"CQT từ chối"},"",n%3==0?"Đã chuyển đổi":"Chưa chuyển đổi",n%2==0?"Đã đánh dấu":"Chưa đánh dấu","","",""),
                Listed=new Money("VND",100000*n,8000*n,108000*n,-1)};
        }).ToArray();
        string name="Công ty kiểm thử Đối Chiếu";
        byte[] Make(Row r,int i)=>Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Xml(r with{Date=s.From.AddDays(-1)},net:100000*i,vat:8000*i))
            .Replace("<NBan>","<NBan><Ten>Công ty mô phỏng</Ten>")
            .Replace("<HHDVu>",$"<HHDVu><STT>01</STT><MHHDVu>SP{i:D3}</MHHDVu><THHDVu>{(i is 1 or 21 or 54?"Bàn phím":"Màn hình")}</THHDVu><SLuong>1</SLuong><DGia>{100000*i}</DGia><TSuat>8%</TSuat>")
            .Replace("</DLHDon>","</DLHDon><MCCQT>TESTCODE"+i.ToString("D16")+"</MCCQT>")
            .Replace("<NMua>","<NMua><HVTNMHang>"+name+" "+i+"</HVTNMHang>"));
        var data=rows.Select((r,i)=>Make(r,i+1)).ToArray();
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,"source.json"),JsonSerializer.Serialize(rows));
        File.WriteAllBytes(Path.Combine(output,"original.zip"),Zip(data.Select((x,i)=>($"{i}.xml",x)).ToArray()));
        using var db=new Store(root);
        Run Begin(Row[] list){
            var run=db.Start(s);db.Expect(run.Id,list);db.RecordOptions(run.Id,new());
            int page=0;
            foreach(var part in list.Chunk(10))
                db.RecordPage(run.Id,0,new Sheet("viettel",++page,list.Length,1,part.ToList(),part.Length,Files.Sha(JsonSerializer.SerializeToUtf8Bytes(part))));
            return run;
        }
        Audit End(Run run,bool pack=true,bool onlyNew=false){
            db.State(run.Id,"Đã đối chiếu","Đã so nguồn",true);
            if(pack)Packages.Create(db,run.Id,onlyNew);
            return db.AuditRun(db.Get(run.Id));
        }
        var first=Begin(rows);
        var expected=rows.ToDictionary(x=>x.Key);
        foreach(var d in data)db.Receive(first,d,expected);
        var a=End(first);
        Check(a is {Good:50,Missing:0,Packed:50,Review:4,Explained:true,Raw:54,Fresh:50}&&a.Pages.Count==6&&
            a.Items.All(x=>x.Entry.XmlDate==s.From.AddDays(-1))&&a.Items[0].Matches("doichieu"),"issued vs XML dates");
        a=End(Begin(rows));
        Check(a.Fresh==0&&a.Explained&&a.Items.Where(i=>i.Review).Select(i=>i.Position).SequenceEqual([12,13,47,48]),"50 existing 4 held");
        TestBoardExport(db,a,root);
        a.Diagnostics(Path.Combine(root,"masked.csv"));
        var masked=File.ReadAllText(Path.Combine(root,"masked.csv"));
        Check(!masked.Contains(name)&&!masked.Contains(Tax)&&!masked.Contains("TESTCODE")&&!masked.Contains("C26TYA"),"masked diagnostics");
        Check(a.Items.All(x=>!x.Facts.Incomplete)&&a.Verified==54&&a.Related==4,"evidence coverage");
        a.Export(Path.Combine(root,"full.csv"));
        a.Export(Path.Combine(root,"partial.csv"),a.Items.Where(i=>i.Review));
        Check(File.ReadAllLines(Path.Combine(root,"partial.csv")).Length==5,"filtered CSV");
        var newer=Begin(rows);
        a=End(newer,true,true);
        Check(a.Good==50&&a.Packed==0&&a.Eligible==0&&a.Items.Count(i=>i.Zip=="Ngoài phạm vi")==50,"only new scope");
        var clear=rows.Select(x=>x with{Status="Đã phát hành"}).ToArray();
        var clean=Begin(clear);
        foreach(var d in data)db.Receive(clean,d,clear.ToDictionary(x=>x.Key));
        a=End(clean);
        Check(a.Good==54&&a.Packed==54&&a.ZipVerified,"54 matched");
        string zip=Directory.GetFiles(Folder(db,clean),"*.zip").Single();
        using(var z=ZipFile.Open(zip,ZipArchiveMode.Update))z.GetEntry(Files.Sha(data[7])+".xml")!.Delete();
        a=db.AuditRun(db.Get(clean.Id));
        Check(a.Good==54&&a.Packed==53&&!a.ZipVerified&&a.Items.Single(i=>!i.Packed).Position==8,"zip gap");
        var repack=Packages.Create(db,clean.Id);
        using(var z=ZipFile.Open(Directory.GetFiles(repack,"*.zip").Single(),ZipArchiveMode.Update)){
            string filename=Files.Sha(data[9])+".xml";
            z.GetEntry(filename)!.Delete();using var stream=z.CreateEntry(filename).Open();stream.Write(Make(clear[9],12));
        }
        a=db.AuditRun(db.Get(clean.Id));
        Check(!a.ZipVerified&&a.Good==54&&a.Packed==53&&!a.Items[9].Packed,"different member");
        File.Delete(db.Full(a.Items[0].Entry.Path));
        a=db.AuditRun(db.Get(clean.Id));
        Check(a.Good==53&&a.Items[0].Review&&a.Missing==0,"missing original after receipt");
        using var other=new Store(root+"-other");
        var lost=other.Start(s);other.Expect(lost.Id,rows);
        foreach(var item in data.Take(50))other.Receive(lost,item,expected);
        foreach(int number in Enumerable.Range(100,4))other.Receive(lost,Xml(R(number)),expected);
        other.State(lost.Id,"Đã đối chiếu","",true);
        var outside=other.AuditRun(other.Get(lost.Id));
        Check(outside.Missing==4&&outside.Outside.Count==4,"4 outside cannot replace 4 missing");
        var empty=Begin([]);var none=End(empty);
        Check(none.Summary=="Không có hóa đơn trong kỳ.","empty set");
        Console.WriteLine("PASS board 54/50/4, six pages, 50 existing, source vs XML days, filtered CSV, missing/hash changed ZIP, lost file, outside, empty");
    }
}
