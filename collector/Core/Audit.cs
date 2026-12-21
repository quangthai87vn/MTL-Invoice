using System.Text;
using System.Text.Json;
using System.IO.Compression;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Collector;

public record PageProof(int Pass,string Section,int Page,int Raw,int Keys,int Total,string Digest,string Stamp,string Sort,int Unknown=0);
public sealed record CheckedRow(Entry Entry,int Position,string Result,string Zip,string Part,string Received,string Origin,string Attempts)
{
    public DateOnly? PublicationDay=>Row.Publication?Row.Date:
        Row.Source=="api"&&DateOnly.TryParseExact(Row.Web?.Clock,"dd/MM/yyyy",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out var day)?day:null;
    public bool HasPdf {get;init;}
    public TaxFacts Facts {get;init;}=TaxFacts.Empty;
    public string XmlState=>Entry.Verified?"Đã xác minh":Result;
    public string Business=>TaxFacts.Business(Entry);
    public Row Row=>Entry.Row;
    public string Code=>Row.Web?.RawId.TrimStart('#',' ') is {Length:>0} raw?raw:Row.Series+Row.Number;
    public string Buyer=>Entry.Buyer!=""?Entry.Buyer:Row.Web?.Buyer??"";
    public string BuyerTax=>Entry.BuyerTax!=""?Entry.BuyerTax:Row.Web?.BuyerTax??"";
    public bool Packed=>Zip=="Đã vào gói";
    public bool Review=>Result=="Cần kiểm tra";
    public bool MissingXmlCode=>Row.Source=="api"&&Entry.Verified&&Entry.Preview?.TaxReason=="NO_MCCQT"&&Facts.Code.Reason=="NO_MCCQT";
    public bool NeedsAttention=>Row.Source=="api"
        ? !HasPdf||!Entry.Verified||Facts.Mismatch||Review&&!Entry.ImportOnly
        : Review||Missing;
    public bool Missing=>Result is "Thiếu XML" or "Lỗi tải";
    public string How=>Entry.Status switch{"Đã tải"=>"Tải mới","Đã có"=>"Có sẵn",_=>Entry.Reason};
    public decimal? Delta(Func<Money,decimal?> field)=>Row.Listed is {Currency.Length:>0} s && Entry.Amounts is Money a &&
        s.Currency==a.Currency?field(a)-field(s):null;
    public static string Norm(string v)=>string.Concat(v.ToLowerInvariant().Replace('đ','d').Normalize(NormalizationForm.FormD)
        .Where(char.IsLetterOrDigit));
    public bool Matches(string needle)=>needle==""||new[]{Code,Row.Series,Row.Number,Entry.Number,Row.Symbol+Row.Number,
        Buyer,BuyerTax,Row.Web?.Buyer,Row.Web?.BuyerTax,Row.Day,Row.Status,Entry.Reason}.Any(s=>s!=null&&Norm(s).Contains(needle)) ||
        Entry.Preview?.Items.Any(p=>Norm(p.Name).Contains(needle)||Norm(p.Code).Contains(needle))==true;
}
public record Audit(Run Run,List<CheckedRow> Items,List<Receipt> Outside,List<PageProof> Pages,Options Options,
    Bundle? Bundle,bool ZipVerified,string[] Errors,int Received,int Repeated,int Tries,string CheckedAt)
{
    public bool Inventory=>Options.ListOnly;
    public bool Known=>Run.Complete && Items.All(e=>e.Row.Valid) && (Pages.Count==0 ||
        Pages.Where(p=>p.Pass==0).Sum(p=>p.Keys)==Items.Count);
    public int Verified=>Items.Count(i=>i.Entry.Verified);
    public int VerifiedNew=>Items.Count(i=>i.Entry.Verified&&i.Facts.NewFile);
    public int Related=>Items.Count(i=>i.Business!="");
    public int Good=>Items.Count(e=>e.Entry.Ready);
    public int Review=>Items.Count(e=>e.Review);
    public int Missing=>Items.Count(e=>e.Missing);
    public int Fresh=>Items.Count(e=>e.Entry.Status=="Đã tải");
    public int Packed=>Items.Count(e=>e.Packed);
    public int Eligible=>Options.NewOnly?Fresh:Good;
    public int Unknown=>Pages.Sum(p=>p.Unknown);
    public int? Raw=>Pages.Count==0||Unknown>0?null:Pages.Where(p=>p.Pass==0).Sum(p=>p.Raw);
    public bool Explained=>Errors.Length==0&&Known&&ZipVerified&&!Options.NewOnly&&Review>0&&Items.All(i=>i.Packed==i.Entry.Ready&&i.Review!=i.Packed);
    public bool Issued=>Items.Any(i=>i.Row.Publication)||Run.Note.Contains("lọc theo ngày phát hành");
    public string Basis=>Issued?"Ngày phát hành":"Ngày lập";
    public CheckedRow? RelatedTo(CheckedRow row){
        if(row.Entry.Reference is not Row target)return null;
        return Items.SingleOrDefault(i=>i.Row.Key==target.Key&&i.Entry.XmlDate==target.Date&&i.Entry.Preview!=null);
    }
    public string Summary=>Run.Scope.Mode=="Api"&&Run.State==ApiSettings.MatchedState?
        $"Đã đối soát {Items.Count} hóa đơn có số · {Verified} XML đã xác minh · {Packed} XML trong ZIP · {Items.Count(i=>i.Entry.ImportOnly)} chờ xử lý trước khi nhập.":
        !Known?"Chưa xác định đủ kỳ. "+Run.Note:
        Items.Count==0?(Raw>0?"Không có hóa đơn phù hợp bộ lọc.":"Không có hóa đơn trong kỳ."):
        Inventory?"Chỉ lập danh sách. Không yêu cầu tải XML hoặc tạo gói.":
        Errors.Length>0?"Gói lỗi. "+Errors[0]:
        Explained?$"ZIP có {Packed}/{Items.Count} hóa đơn. {Review} chờ kiểm tra trước khi nhập. Thiếu {Missing} XML.":
        Missing>0?$"Còn thiếu {Missing} XML theo danh sách nguồn.":
        ZipVerified && Good==Items.Count&&Packed==Eligible?$"Đã đối chiếu {Good} XML · {Packed}/{Eligible} trong gói {(Options.NewOnly?"chỉ tệp mới":"toàn kỳ")}. Chưa xác nhận nhập.":
        $"{Items.Count} khóa · {Packed} XML trong gói · {Review} cần kiểm tra · {(ZipVerified?"Đã đọc lại ZIP":"Chưa xác nhận gói")}";
    public void Diagnostics(string path){
        using var ms=new MemoryStream();
        using(var w=new StreamWriter(ms,new UTF8Encoding(true),1024,true)){
            w.WriteLine("row;field;source;at;attempt;reason;status;stale");
            foreach(var i in Items){
                string digest=Files.Sha(Encoding.UTF8.GetBytes(Run.Id+"/"+i.Row.Key))[..12];
                var facts=i.Facts.All.Append(i.Facts.RemoteEvidence).ToArray();
                string[] names=["sent","code","declared","converted","web_code"];
                for(int j=0;j<facts.Length;j++){
                    var f=facts[j];
                    var safe=f.Reason=="UNMAPPED"?"UNMAPPED":f.Label;
                    w.WriteLine(string.Join(';',new[]{digest,names[j],f.Source,f.At,f.Tried,f.Reason,safe,f.Stale?"1":"0"}.Select(t=>Packages.Cell(t))));
                }
            }
        }
        Files.Atomic(path,ms.ToArray());
    }
    public void Export(string path,IEnumerable<CheckedRow>? filter=null)
    {
        using var ms=new MemoryStream();
        using(var w=new StreamWriter(ms,new UTF8Encoding(true),1024,true)){
            void Write(params object?[] cells)=>w.WriteLine(string.Join(';',cells.Select(Packages.Cell)));
            Write("Lượt","MST bán","STT nguồn","Trang","Mã","Mẫu nguồn","Mẫu","Ký hiệu","Số","Ngày nguồn","Căn cứ","Giờ VN","Ngày lập XML","Người mua","MST mua",
                "Tiền nguồn","Trước thuế nguồn","Thuế nguồn","Tổng nguồn","Tiền XML","Trước thuế XML","Thuế XML","Tổng XML","Δ trước thuế","Δ thuế","Δ tổng",
                "Trạng thái","Gửi CQT","Mã CQT","Phản hồi","Kết quả xét gói","Chi tiết","SHA-256","ZIP","Phần","Nhập","Tham chiếu","Kiểm tra UTC","Số XML","Nguồn nhận","Nhật ký","Tệp XML","Nghiệp vụ","Gửi CQT cập nhật","Mã CQT cập nhật","Kê khai thuế","Chuyển đổi","Bằng chứng trường");
            foreach(var i in filter??Items){
                var r=i.Row;var e=i.Entry;var b=r.Listed;var a=e.Amounts;
                Write(Run.Id,r.Tax,r.Web?.Index,r.Web?.Page,i.Code,r.Web?.RawForm,r.Form,r.Series,r.Number,r.Day,Basis,r.Web?.Clock,e.XmlDate?.ToString("dd/MM/yyyy"),i.Buyer,i.BuyerTax,
                    b?.Currency,b?.Net,b?.Vat,b?.Paid,a?.Currency,a?.Net,a?.Vat,a?.Paid,i.Delta(x=>x.Net),i.Delta(x=>x.Vat),i.Delta(x=>x.Paid),
                    e.Issue,r.Web?.Sent,r.Web?.Code,e.TaxReply,i.Result,i.How,e.Hash,i.Zip,i.Part,"Chưa xác nhận",e.Related,CheckedAt,e.XmlNumber,i.Origin,i.Attempts,i.XmlState,i.Business,i.Facts.Sent.Label,i.Facts.Code.Label,
                    i.Facts.Declared.Label,i.Facts.Converted.Label,i.Facts.Trace);
            }
            if(filter==null){
                Write("Phạm vi",Run.Scope.Company,Run.Scope.ToString(),Run.Scope.Form,Run.Scope.Mode,Run.Started,Basis,Run.State,Summary);
                Write("Tệp XML đã xác minh",Verified,"Chờ nghiệp vụ",Related,"Đủ điều kiện gói",Good,"Đã nhập","Chưa xác nhận");
                Write("Dòng web",Raw,"Thiếu nhận diện",Unknown,"Khóa",Items.Count,"Đạt",Good,"Cần kiểm tra",Review,"Thiếu",Known&&!Inventory?Missing:null,
                    "Tệp nhận",Received,"Trùng",Repeated,"Xung đột",Items.Count(i=>i.Entry.Status=="Xung đột"),"Lô",Tries,"Trong gói",Packed,"Phạm vi ZIP",Options.NewOnly?"Chỉ tệp mới":"Toàn kỳ");
                foreach(var x in Outside)Write("Tệp ngoài danh sách",x.Hash,x.Reason,x.Attempt);
                foreach(var p in Pages)Write("Trang",p.Pass,p.Section,p.Page,p.Raw,p.Keys,p.Total,p.Digest,p.Stamp,p.Sort);
                foreach(var issue in Errors)Write("Gói lỗi",issue);
            }
        }
        Files.Atomic(path,ms.ToArray());
    }
}
public sealed partial class Store
{
    // Append evidence using separate ticket types. Historical C4/C5 rows remain unchanged.
    internal void RecordOptions(string id,Options opt)=>Exec("INSERT INTO batches VALUES($0,$1,$2,0,'OPTIONS')",id,"options-"+id,Json(opt));
    internal void RecordPage(string id,int pass,Sheet page,int unknown=0){
        var proof=new PageProof(pass,page.Source,page.Page,page.Raw,page.Rows.Count,page.Total,page.Fingerprint,Now,
            page.Rows.FirstOrDefault()?.Web?.Sort is {Length:>0} sort?sort:"Thứ tự nguồn",unknown);
        Exec("INSERT INTO batches VALUES($0,$1,$2,0,'PAGE')",id,Guid.NewGuid().ToString("N"),Json(proof));
    }
    internal static void LinkReplacements(List<Entry> entries){
        var originals=entries.Select((entry,index)=>(entry,index)).Where(x=>x.entry.Verified)
            .ToDictionary(x=>x.entry.Row.Key,x=>x.index);
        var links=entries.Select((entry,index)=>(entry,index))
            .Where(x=>x.entry.Verified&&x.entry.Row.Status=="Hóa đơn thay thế"&&x.entry.Reference!=null)
            .GroupBy(x=>x.entry.Reference!.Key);
        foreach(var group in links){
            if(group.Count()!=1||!originals.TryGetValue(group.Key,out int index))continue;
            var (replacement,position)=group.Single();
            var prior=entries[index];
            if(prior.XmlDate!=replacement.Reference!.Date||prior.Row.Status!="Nhóm gốc"||
               prior.Row.Tax!=replacement.Row.Tax||replacement.XmlDate<prior.XmlDate)continue;
            entries[index]=prior with{Replaced=true};
            if(replacement.ReplacementCandidate&&prior.Ready)
                entries[position]=replacement with{ImportOnly=true};
        }
    }
    public Audit AuditRun(Run run,Bundle? selected=null)
    {
        var entries=Check(run);
        if(run.Scope.Mode=="Api")LinkReplacements(entries);
        var pages=Query("SELECT selection FROM batches WHERE run=$0 AND state='PAGE' ORDER BY rowid",r=>JsonSerializer.Deserialize<PageProof>(r.GetString(0))!,run.Id);
        var options=Query("SELECT selection FROM batches WHERE run=$0 AND state='OPTIONS'",r=>JsonSerializer.Deserialize<Options>(r.GetString(0))!,run.Id)
            .FirstOrDefault()??new Options(run.State=="Đã lập danh sách");
        var batches=Query("SELECT selection,attempt,state FROM batches WHERE run=$0 AND attempt>0 AND state NOT IN ('PAGE','OPTIONS','SUMMARY')",
            r=>(Keys:JsonSerializer.Deserialize<string[]>(r.GetString(0))!,Attempt:r.GetInt32(1),State:r.GetString(2)),run.Id);
        var receipts=Receipts(run.Id);
        var stamps=Query("SELECT hash,min(stamp) FROM receipts WHERE hash<>'' AND k<>'' GROUP BY hash",r=>(Hash:r.GetString(0),Time:r.GetString(1))).ToDictionary(x=>x.Hash,x=>x.Time);
        var bundle=selected??Bundles(run.Id).FirstOrDefault();
        var matches=new Dictionary<string,string>();var errors=new List<string>();
        bool verified=false;
        if(bundle!=null){
            try{
                string folder=Full(bundle.Folder);
                var m=JsonSerializer.Deserialize<Manifest>(Files.Read(Full(Path.Combine(bundle.Folder,"manifest.json")),Files.Max))!;
                if(m.Format!="MTL-C4-1"||m.Run!=run.Id||m.Scope!=(run.Scope with{Portal=""})||m.Details.Count!=entries.Count||
                   m.Details.Select(x=>x.Invoice.Key).Distinct().Count()!=entries.Count||m.Parts.Select(x=>x.Name).Distinct().Count()!=m.Parts.Count)
                    throw new Stop("Bảng kê không khớp lượt thu thập.");
                options=options with {NewOnly=m.NewOnly};
                var index=m.Details.ToDictionary(d=>d.Invoice.Key);
                if(entries.Any(e=>!index.TryGetValue(e.Row.Key,out var d)||d.Invoice!=e.Row))
                    throw new Stop("Khóa hoặc dữ liệu nguồn không khớp bảng kê.");
                var seen=new HashSet<string>();
                foreach(var p in m.Parts){
                    try{
                        if(!Regex.IsMatch(p.Name,@"^MTL-(MISA|VIETTEL)-BANRA_[0-9-]+_[0-9]{8}_[0-9]{8}_part[0-9]{3,}\.zip$"))throw new Stop("Tên ZIP không hợp lệ.");
                        var bytes=Files.Read(Full(Path.Combine(bundle.Folder,p.Name)),Files.Max);
                        if(Files.Sha(bytes)!=p.Sha256||bytes.Length!=p.Size)errors.Add("SHA-256 hoặc kích thước ZIP thay đổi.");
                        var xml=Files.Unpack(bytes,true);
                        using var zip=new ZipArchive(new MemoryStream(bytes,false));
                        for(int j=0;j<xml.Count;j++){
                            try{
                                var bill=Reader.Parse(xml[j]);var k=bill.Identity.Key;var hash=Files.Sha(xml[j]);
                                if(!seen.Add(k)){matches.Remove(k);errors.Add("Trùng khóa trong ZIP.");continue;}
                                if(index.TryGetValue(k,out var d)&&d.Package==p.Name&&d.Hash==hash&&d.Amounts==bill.Amounts&&
                                    d.Invoice.DateMatches(bill.Identity)&&(!d.Invoice.Publication||d.XmlDate==bill.Identity.Date)&&
                                    zip.Entries[j].FullName==hash+".xml"&&Versions(run,k).Contains(hash))matches[k]=p.Name;
                                else errors.Add("Có XML không khớp bảng kê.");
                            }catch(Stop){errors.Add("Một XML trong gói không đọc được.");}
                        }
                    }catch(Exception){errors.Add("Không đọc được phần ZIP hoặc thiếu tệp.");}
                }
                if(matches.Count!=bundle.Count || matches.Count!=index.Values.Count(d=>d.Package!=""))errors.Add("Thiếu thành viên so với bảng kê.");
                if(m.Parts.Count>0)verified=Packages.Verify(folder)==bundle.Count && errors.Count==0;
                else if(bundle.Count>0||Directory.EnumerateFiles(folder,"*.zip").Any())errors.Add("Sai số phần ZIP.");
            }catch(Exception ex){errors.Add(ex is Stop?ex.Message:"Không đọc được gói hoặc bảng kê.");}
        }
        var observations=LatestFacts(run.Id);
        var fresh=Docs(run.Scope.Tax).Where(d=>d.First==run.Id).Select(d=>d.Hash).ToHashSet();
        var byKey=receipts.ToLookup(x=>x.Key);
        var items=entries.Select((e,i)=>{
            string key=e.Row.Key;
            string attempts=string.Join(" · ",batches.Where(b=>b.Keys.Contains(key)).Select(b=>$"#{b.Attempt} {b.State}")
                .Concat(byKey[key].Select(r=>r.Reason)));
            string result=e.Ready?"Đã xác minh":e.Status!="Thiếu"||e.Hash!=""?"Cần kiểm tra":
                attempts.Contains("Tệp trả riêng không đạt")?"Cần kiểm tra":options.ListOnly?"Chỉ kiểm kê":run.State=="Đang chạy"?"Chờ tải":!run.Complete?
                (run.Note.Contains("quyền")?"Không có quyền":"Chưa kiểm tra lại"):
                attempts.Contains("báo lỗi tải")?"Lỗi tải":"Thiếu XML";
            if(result=="Cần kiểm tra"&&e.Hash==""&&e.Status=="Thiếu")e=e with {Reason=receipts.First(x=>x.Key==key&&x.Reason.StartsWith("Tệp trả riêng")).Reason};
            string part=matches.GetValueOrDefault(key,"");
            string zip=part!=""?"Đã vào gói":bundle==null?"Chưa kiểm tra ZIP":options.NewOnly&&e.Status=="Đã có"?"Ngoài phạm vi":
                errors.Count>0&&e.Ready?"Gói lỗi":"Chưa vào gói";
            return new CheckedRow(e,i+1,result,zip,part,stamps.GetValueOrDefault(e.Hash,""),
                e.Hash==""?"":string.Join(", ",Origins(run.Scope.Tax,e.Hash)),attempts){
                    HasPdf=ApiPdf(run,key)!=null,
                    Facts=TaxFacts.Resolve(run,e,observations.GetValueOrDefault(key),fresh.Contains(e.Hash),Now)
                };
        }).ToList();
        var outside=receipts.Where(x=>x.Key==""&&x.Reason!="Gói gốc có tệp kèm").ToList();
        return new(run,items,outside,pages,options,bundle,verified,errors.Distinct().ToArray(),
            receipts.Count(x=>x.Hash!=""&&!IsExtra(x)),receipts.Count(x=>x.Reason=="Trùng SHA-256"),batches.Count,Now);
    }
}
