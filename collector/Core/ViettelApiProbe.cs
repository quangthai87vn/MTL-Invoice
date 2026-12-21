using System.Globalization;
using System.Security;
using System.Text.Json;

namespace Collector;

public sealed record ApiProbeRow(string Number,string Template,string Issued,string Buyer,string BuyerTax,string Amount,
    string Xml="Chờ",string Pdf="Chờ",string Reason="",string? XmlPath=null,string? PdfPath=null)
{
    internal static ApiProbeRow From(ApiInvoice i){
        string Show(string s)=>s==""?"—":s;
        string amount=i.Total?.ToString("#,0.############################",CultureInfo.GetCultureInfo("vi-VN"))??"—";
        return new(i.InvoiceNo,i.TemplateCode,i.Issued?.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture)??"—",
            Show(i.Buyer),Show(i.BuyerTax),amount+(i.Currency==""?"":" "+i.Currency));
    }
    public bool HasXml=>XmlPath!=null;
    public bool HasPdf=>PdfPath!=null;
    internal ApiProbeRow Explain(string note)=>this with {Reason=Reason==""?note:Reason+" · "+note};
}

public readonly record struct ApiPeriod(DateOnly Start,DateOnly End)
{
    public override string ToString()=>FormattableString.Invariant($"{Start:dd/MM/yyyy} – {End:dd/MM/yyyy}");
}

public sealed record ApiProbeResult(string Step,string Folder,int? Source,long? Total,int Skipped,string Note,
    ApiProbeRow[] Rows,int Attempts,bool Finished,bool Stopped)
{
    public bool ListRejected {get;init;}
    public ApiPeriod[] Unconfirmed {get;init;}=[];
    public ApiPeriod? FailedPeriod {get;init;}
    public string? RunId {get;init;}
    public int Xml=>Rows.Count(r=>r.HasXml);
    public int Pdf=>Rows.Count(r=>r.HasPdf);
    public int Pairs=>Rows.Count(r=>r.HasXml&&r.HasPdf);
    public int Missing=>Rows.Length-Pairs;
    public string Counts=>Source==null?"Chưa có danh sách":
        $"{Source} dòng nguồn  ·  Chọn {Rows.Length}  ·  Bỏ qua {Skipped}  ·  XML {Xml}  ·  PDF {Pdf}"+
        (Total==null?"":$"  ·  Tổng API trong các tháng đã tra {Total}");
    public string Summary=>$"{Pairs}/{Rows.Length} đủ cặp  ·  {Missing} chưa đủ  ·  {Rows.Length-Xml} thiếu XML  ·  {Rows.Length-Pdf} thiếu PDF";
}

// The test path stays isolated. Only an explicitly opened company can start a persisted run.
public sealed class ViettelApiProbe
{
    readonly ViettelApiFiles files;
    readonly string tax;
    readonly HttpMessageHandler? mock;
    int started;
    public string Folder=>files.Folder;
    public bool CanOpen(string path)=>files.CanOpen(path);
    public ViettelApiProbe(string tax):this(tax,Store.Home,null){}
    internal ViettelApiProbe(string tax,string parent,HttpMessageHandler? handler)
    {
        this.tax=tax;
        mock=handler;
        files=new(parent,tax);
    }

    public Task<ApiProbeResult> CollectAsync(ApiCompany company,Store store,SecureString password,DateOnly from,DateOnly to,
        ApiSettings filters,bool refresh,IProgress<string>? status,CancellationToken ct,string? retry=null,string? onlyKey=null,IProgress<ApiProbeResult>? meter=null){
        company.Validate();
        if(tax!=company.Tax)throw new Stop("Sai MST công ty.");
        store.CheckApiCompany(company);
        return Execute(company.User,password,from,to,meter,ct,filters.InvoiceType,filters.Adjustment,
            new ApiArchive(store,company,filters,retry==null&&refresh,retry,onlyKey),status,company:company,onlyKey:onlyKey);
    }

    public Task<ApiProbeResult> RunAsync(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,int invoiceType=0,int adjustment=1)=>
        Execute(user,password,from,to,progress,ct,invoiceType,adjustment,null,null);

    public Task<ApiProbeResult> TestAsync(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,bool connectOnly,int invoiceType=0,int adjustment=1)=>
        Execute(user,password,from,to,progress,ct,invoiceType,adjustment,null,null,connectOnly?1:20);

    async Task<ApiProbeResult> Execute(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,int invoiceType,int adjustment,ApiArchive? archive,IProgress<string>? status,int trial=0,ApiCompany? company=null,string? onlyKey=null)
    {
        using var secret=password;
        if(Interlocked.Exchange(ref started,1)!=0)throw new Stop("Mỗi lượt kiểm tra chỉ chạy một lần.");
        if(string.IsNullOrWhiteSpace(user)||user.Length>256||secret.Length is 0 or >1024)
            throw new Stop("Nhập tên đăng nhập và mật khẩu S-Invoice.");
        if(from>to)throw new Stop("Từ ngày phải trước hoặc bằng Đến ngày.");
        if(invoiceType is <0 or >6||adjustment is not (1 or 3 or 5 or 7 or 9 or 11))
            throw new Stop("Kiểm tra loại và trạng thái điều chỉnh của hóa đơn.");
        ApiSample? sample=null;
        ApiPeriod[] gaps=[];
        ApiPeriod? failedPeriod=null;
        ApiProbeRow[] rows=[];
        int attempts=0,index=-1;
        bool pdf=false,listRejected=false;
        string phase="Chuẩn bị thư mục";
        long last=0;
        void Update(string step){
            status?.Report(step);
            if(progress!=null && (rows.Length<=100 || Environment.TickCount64-last>=250)){
                last=Environment.TickCount64;Report(step);
            }
        }
        ApiProbeResult Report(string step,bool finished=false,bool stopped=false){
            var state=new ApiProbeResult(step,archive?.Db.Root??Folder,sample?.Source,gaps.Length>0?null:sample?.Total,sample?.Skipped??0,
                sample?.Note??(gaps.Length>0?"Chưa xác nhận · "+string.Join(", ",gaps.AsEnumerable()):""),
                [..rows],attempts,finished,stopped){RunId=archive?.Run?.Id,ListRejected=listRejected,Unconfirmed=gaps,FailedPeriod=failedPeriod};
            progress?.Report(state);
            return state;
        }
        ApiProbeResult Halt(string error){
            if(index>=0&&index<rows.Length){
                var row=rows[index].Explain((pdf?"PDF":"XML")+" · "+error);
                rows[index]=pdf?row with{Pdf="Dừng"}:row with{Xml="Dừng"};
            }
            for(int j=0;j<rows.Length;j++){
                var r=rows[j];
                rows[j]=r with{Xml=r.Xml=="Chờ"?"Chưa tải":r.Xml,Pdf=r.Pdf=="Chờ"?"Chưa tải":r.Pdf};
            }
            if(archive?.Run!=null){
                try{archive.Db.State(archive.Run.Id,gaps.Length>0?ApiSettings.PartialState:"Gián đoạn",
                    (gaps.Length>0?sample!.Note+" · ":"")+phase+" · "+error);}
                catch(Exception){error+=" Không cập nhật được lịch sử. Kiểm tra ổ lưu.";}
            }
            return Report(phase+" · "+error,true,true);
        }

        try{
            ct.ThrowIfCancellationRequested();
            if(archive==null&&trial!=1)files.Create();
            using var client=new ViettelApiClient(mock);
            Update(phase="Đang xác thực");
            await client.Login(user.Trim(),secret,ct).ConfigureAwait(false);
            int months=ApiSample.MonthCount(from,to),window=0;
            var pending=new ApiSample();
            int checkedWindows=0,splitMonths=0;
            // A period can be split or set aside only before its first page
            // reaches AddPage. Never accept half a page sequence.
            async Task<bool> ReadPeriod(ApiPeriod period){
                bool confirm=false;
                for(int page=ViettelApiClient.FirstPage;;page=checked(page+1)){
                    ct.ThrowIfCancellationRequested();
                    var info=$"{period} · Tháng {window}/{months} · Trang {page} · Đã đọc {pending.Source} dòng";
                    phase="Đã xác thực · "+(confirm?"getInvoicesAll":"getInvoices")+" · "+info;
                    Update(phase);
                    JsonDocument document;
                    try{
                        try{
                            document=await client.List(tax,period.Start,period.End,page,invoiceType,adjustment,ct,confirm).ConfigureAwait(false);
                        }catch(ApiProblem ex) when(!confirm&&page==ViettelApiClient.FirstPage&&ex.CanCheckList){
                            ct.ThrowIfCancellationRequested();
                            confirm=true;
                            Update(phase="Đã xác thực · getInvoices HTTP 400 · Đối chiếu getInvoicesAll · "+info);
                            document=await client.List(tax,period.Start,period.End,page,invoiceType,adjustment,ct,true).ConfigureAwait(false);
                        }
                    }catch(ApiProblem ex) when(ex.ListRejected){
                        if(page==ViettelApiClient.FirstPage&&ex.CanSplitPeriod&&archive is {AllowPartial:true}&&
                            (months>1||period.Start!=period.End))return false;
                        failedPeriod=period;
                        throw;
                    }
                    using var response=document;
                    ct.ThrowIfCancellationRequested();
                    if(confirm)ApiSample.CheckConfirmation(response.RootElement,tax,invoiceType,adjustment);
                    bool more=pending.AddPage(response.RootElement,tax,page);
                    if(trial==1||!more){
                        if(confirm)checkedWindows++;
                        return true;
                    }
                }
            }
            bool splitNext=true;
            foreach(var (start,end) in ApiSample.Months(from,to)){
                window++;
                var month=new ApiPeriod(start,end);
                if(await ReadPeriod(month).ConfigureAwait(false)){
                    splitNext=true;
                    if(trial==1){
                        sample=pending;
                        return Report("Xác thực thành công · Đọc danh sách thành công"+(checkedWindows>0?" qua getInvoicesAll":"")+" · "+pending.Source+" dòng trang đầu.",true);
                    }
                    continue;
                }
                // Bound extra calls on long runs of ambiguous months. After two
                // rejected halves, wait for a successful month before splitting again.
                if(start==end||!splitNext){
                    pending.Unconfirmed(month);
                    continue;
                }
                splitMonths++;
                var middle=start.AddDays((end.DayNumber-start.DayNumber)/2);
                splitNext=false;
                foreach(var half in new ApiPeriod[]{new(middle.AddDays(1),end),new(start,middle)}){
                    if(await ReadPeriod(half).ConfigureAwait(false))splitNext=true;
                    else pending.Unconfirmed(half);
                }
            }
            ct.ThrowIfCancellationRequested();
            pending.Complete(months);
            if(splitMonths>0)pending.Note+=$" · Chia nhỏ {splitMonths} tháng";
            if(checkedWindows>0)pending.Note+=$" · Đã đối chiếu {checkedWindows} kỳ qua getInvoicesAll sau HTTP 400";
            gaps=pending.Gaps.ToArray();
            if(pending.Incomplete&&pending.Source==0){
                listRejected=true;
                return Report("HTTP 400 · Chưa đủ dữ liệu để xác nhận kỳ trống. Chưa tải tệp.",true,true);
            }
            sample=pending;
            if(trial==20&&sample.Items.Count>20)sample.Items.RemoveRange(20,sample.Items.Count-20);
            archive?.Start(sample,from,to);
            rows=sample.Items.Select(ApiProbeRow.From).ToArray();
            if(rows.Length==0)archive?.Finish(sample,rows,ct);
            if(sample.Source==0)return Report(FormattableString.Invariant($"Không có hóa đơn theo bộ lọc từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}. Chưa kiểm tra được quyền tải tệp."),true);
            if(rows.Length==0)return Report("Đã kết nối nhưng không có khóa đủ điều kiện tải.",true,true);
            for(index=0;index<rows.Length;index++){
                var item=sample.Items[index];
                var cached=archive?.Db.BeginApiFile(archive.Run!,item,archive.Filters)??("","");
                foreach(bool isPdf in new[]{false,true}){
                    pdf=isPdf;
                    string format=pdf?"PDF":"XML";
                    phase=$"Hóa đơn {index+1}/{rows.Length} · {format}";
                    ct.ThrowIfCancellationRequested();
                    var row=rows[index];
                    rows[index]=pdf?row with{Pdf="Đang tải"}:row with{Xml="Đang tải"};
                    Update(phase);
                    try{
                        ct.ThrowIfCancellationRequested();
                        if(archive is {Refresh:false} &&
                            archive.Db.CachedApiFile(archive.Run!,item.Id,pdf?cached.Item2:cached.Item1,pdf) is byte[] saved){
                            var existing=archive.Retrying&&archive.Db.ApiPath(archive.Run!,item.Id,pdf,pdf?cached.Item2:cached.Item1) is {} recorded?
                                recorded:archive.Db.SaveApiFile(archive.Run!,archive.Expected[index],pdf,saved);
                            rows[index]=pdf?row with{Pdf="Có sẵn",PdfPath=existing}:row with{Xml="Có sẵn",XmlPath=existing};
                            continue;
                        }
                        attempts++;
                        string name="";
                        var data=await client.Download(item,pdf,ct,n=>name=n).ConfigureAwait(false);
                        ct.ThrowIfCancellationRequested();
                        if(pdf)ViettelApiFiles.ValidatePdf(data);
                        else{
                            var xml=ViettelApiFiles.Xml(data,item.Id,ct);
                            // §7.7 filters by creation date. issueDate can legitimately be outside this range.
                            if(xml.Date<from||xml.Date>to)
                                throw new ApiProblem($"Ngày lập XML {xml.Date:dd/MM/yyyy} ngoài kỳ đã chọn. Không lưu cặp.",skipPair:true);
                            data=xml.Data;name=xml.Name;
                            if(xml.Date!=item.Issued)row=row.Explain($"Ngày lập XML {xml.Date:dd/MM/yyyy}");
                        }
                        string path=archive!=null?archive.Db.SaveApiFile(archive.Run!,archive.Expected[index],pdf,data):files.Save(item.Id,pdf,data,ct);
                        archive?.Db.NameFile(item.Id,Files.Sha(data),name,pdf);
                        rows[index]=pdf?row with{Pdf="Mở PDF",PdfPath=path}:row with{Xml="Mở XML",XmlPath=path};
                    }
                    catch(ApiProblem e) when(!e.Halt){
                        archive?.Db.Log(archive.Run!.Id,item.Id.Key,"","API báo lỗi tải "+format+" · "+e.Message);
                        row=row.Explain(format+" · "+e.Message);
                        rows[index]=pdf?row with{Pdf="Lỗi"}:row with{Xml="Lỗi",Pdf=e.SkipPair?"Bỏ qua":"Chờ"};
                        if(e.SkipPair)break;
                    }
                }
            }
            index=-1;
            ct.ThrowIfCancellationRequested();
            if(archive!=null){
                Update(phase="Đang kiểm tra kho và tạo gói XML");
                archive.Finish(sample,rows,ct);
                Update(phase="Đang tạo bản xuất XML và PDF");
                var copies=archive.Db.ExportCopies(company!,archive.Run!.Id,ct,onlyKey);
                sample.Note+=" · "+copies;
            }
            int complete=rows.Count(r=>r.HasXml&&r.HasPdf);
            return Report(sample.Incomplete?"Đã xử lý các khoảng có danh sách. Cần đối chiếu phần còn lại trước khi tính đủ kỳ.":
                complete<rows.Length?"Đã kiểm tra xong. Xem lý do tại các dòng thiếu tệp.":
                sample.Skipped>0?"Đã đủ cặp cho các hóa đơn được chọn. Có dòng nguồn bị loại, cần đối chiếu.":
                "Đã tải đủ tệp theo bộ lọc.",true);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){return Halt("Đã hủy. Các tệp hoàn tất được giữ lại.");}
        catch(ApiProblem e){listRejected=e.ListRejected;return Halt(e.Message);}
        catch(Stop e){return Halt(e.Message);}
        catch(UnauthorizedAccessException){return Halt("Windows từ chối quyền ghi thư mục lưu.");}
        catch(IOException){return Halt("Lỗi ổ đĩa. Kiểm tra dung lượng, đường dẫn và quyền ghi.");}
        catch(Exception){return Halt("Không xử lý được dữ liệu. Kiểm tra cấu trúc phản hồi và môi trường Windows.");}
    }
}
