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
    internal bool WholeMonth=>Start.Day==1&&End==Start.AddDays(DateTime.DaysInMonth(Start.Year,Start.Month)-1);
    internal bool Contains(DateOnly day)=>day>=Start&&day<=End;
    public override string ToString()=>FormattableString.Invariant($"{Start:dd/MM/yyyy} – {End:dd/MM/yyyy}");
}

public sealed record ApiProbeResult(string Step,string Folder,int? Source,long? Total,int Skipped,string Note,
    ApiProbeRow[] Rows,int Attempts,bool Finished,bool Stopped)
{
    public bool MatchedNumbered {get;init;}
    public int ControlWithoutNumber {get;init;}
    public bool OnlyUnnumbered {get;init;}
    public bool DownloadMatched=>Finished&&!Stopped&&Missing==0&&Pairs>0&&!StillPartial&&
        (MatchedNumbered||OnlyUnnumbered&&Unconfirmed.Length==0&&Pairs==Source-Skipped);
    public string Diagnostics {get;init;}="";
    public string[] Issues {get;init;}=[];
    public int Reused=>Rows.Sum(r=>(r.Xml=="Có sẵn"?1:0)+(r.Pdf=="Có sẵn"?1:0));
    public int NewFiles=>Xml+Pdf-Reused;
    public string Coverage=>$"{Source-Skipped}/{Source} dòng hợp lệ · {Pairs}/{Rows.Length} đủ cặp · {Skipped} cần đối chiếu";
    public bool ListRejected {get;init;}
    public ApiPeriod[] Unconfirmed {get;init;}=[];
    public ApiPeriod? FailedPeriod {get;init;}
    public ApiPeriod? OptionalGap {get;init;}
    public bool StillPartial {get;init;}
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
        ApiSettings filters,bool refresh,IProgress<string>? status,CancellationToken ct,string? retry=null,string? onlyKey=null,IProgress<ApiProbeResult>? meter=null,ApiPeriod? leaveUnconfirmed=null,HashSet<string>? repairKeys=null){
        if(repairKeys!=null&&(retry==null||onlyKey!=null||repairKeys.Count==0))throw new Stop("Chọn hóa đơn trong đúng lượt cần tải bù.");
        company.Validate();
        if(tax!=company.Tax)throw new Stop("Sai MST công ty.");
        store.CheckApiCompany(company);
        if(leaveUnconfirmed is {} skip&&(retry!=null||onlyKey!=null||from>=to||
            ApiSample.MonthCount(from,to)<2||!skip.WholeMonth||
            !ApiSample.Months(from,to).Any(m=>m.Start==skip.Start&&m.End==skip.End)))
            throw new Stop("Chỉ cho phép để lại một khoảng tháng khớp kỳ trong lượt tải mới.");
        return Execute(company.User,password,from,to,meter,ct,filters.InvoiceType,filters.Adjustment,
            new ApiArchive(store,company,filters,retry==null&&refresh,retry,onlyKey,repairKeys),status,company:company,onlyKey:onlyKey,leaveUnconfirmed:leaveUnconfirmed);
    }

    public Task<ApiProbeResult> RunAsync(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,int invoiceType=0,int adjustment=1)=>
        Execute(user,password,from,to,progress,ct,invoiceType,adjustment,null,null);

    public Task<ApiProbeResult> TestAsync(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,bool connectOnly,int invoiceType=0,int adjustment=1)=>
        Execute(user,password,from,to,progress,ct,invoiceType,adjustment,null,null,connectOnly?1:20);

    async Task<ApiProbeResult> Execute(string user,SecureString password,DateOnly from,DateOnly to,
        IProgress<ApiProbeResult>? progress,CancellationToken ct,int invoiceType,int adjustment,ApiArchive? archive,IProgress<string>? status,int trial=0,ApiCompany? company=null,string? onlyKey=null,ApiPeriod? leaveUnconfirmed=null)
    {
        using var secret=password;
        if(Interlocked.Exchange(ref started,1)!=0)throw new Stop("Mỗi lượt kiểm tra chỉ chạy một lần.");
        if(string.IsNullOrWhiteSpace(user)||user.Length>256||secret.Length is 0 or >1024)
            throw new Stop("Nhập tên đăng nhập và mật khẩu S-Invoice.");
        if(from>to)throw new Stop("Từ ngày phải trước hoặc bằng Đến ngày.");
        if(invoiceType is <0 or >6||adjustment is not (0 or 1 or 3 or 5 or 7 or 9 or 11))
            throw new Stop("Kiểm tra loại và trạng thái điều chỉnh của hóa đơn.");
        var traceLog=new System.Text.StringBuilder();
        ApiSample? sample=null;
        ApiPeriod[] gaps=[];
        ApiPeriod? failedPeriod=null,optionalGap=null;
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
            var state=new ApiProbeResult(step,archive?.Db.Root??Folder,sample?.Source,gaps.Length>0||archive?.PreserveGap==true?null:sample?.Total,sample?.Skipped??0,
                sample?.Note??(gaps.Length>0?"Chưa xác nhận · "+string.Join(", ",gaps.AsEnumerable()):""),
                [..rows],attempts,finished,stopped){
                MatchedNumbered=finished&&!stopped&&sample?.MatchedNumbered==true,
                ControlWithoutNumber=sample?.ControlWithoutNumber??0,
                OnlyUnnumbered=sample is {Skipped:>0,OnlyUnnumbered:true},
                Diagnostics=finished?traceLog.ToString():"",Issues=finished&&sample!=null?[..sample.Issues]:[],
                RunId=archive?.Run?.Id,ListRejected=listRejected,Unconfirmed=gaps,FailedPeriod=failedPeriod,OptionalGap=optionalGap,StillPartial=archive?.PreserveGap==true};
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
            if(archive?.Run!=null&&!archive.PreserveGap){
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
            ApiPeriod activeMonth=default;
            // A period can be split or set aside only before its first page
            // reaches AddPage. Never accept half a page sequence.
            bool splitNext=true;
            async Task<bool> ReadPeriod(ApiPeriod period){
                bool confirm=false;
                int page=ViettelApiClient.FirstPage;
                while(true){
                    ct.ThrowIfCancellationRequested();
                    var info=$"{period} · Tháng {window}/{months} · Trang {page} · Đã đọc {pending.Source} dòng";
                    if(!confirm||page!=ViettelApiClient.FirstPage)
                        Update(phase="Đã xác thực · "+(confirm?"getInvoicesAll":"getInvoices")+" · "+info);
                    var trace=new ApiListTrace(confirm,period,window,months,page,pending.Source,invoiceType,adjustment,
                        archive?.AllowPartial==true,archive==null?"trial":archive.Retrying?"retry":leaveUnconfirmed==null?"new":"new-excluding");
                    try{
                        using var response=await client.List(tax,period.Start,period.End,page,invoiceType,adjustment,ct,confirm,trace).ConfigureAwait(false);
                        ct.ThrowIfCancellationRequested();
                        if(confirm)ApiSample.CheckConfirmation(response.RootElement,tax,invoiceType,adjustment);
                        bool more=pending.AddPage(response.RootElement,tax,page,period,confirm,invoiceType,adjustment);
                        trace.Code="OK";
                        if(trial==1||!more){
                            trace.Decision=trial==1?"TEST_DONE":"ACCEPT_PERIOD";
                            if(confirm)checkedWindows++;
                            return true;
                        }
                        trace.Decision="NEXT_PAGE";
                        page=checked(page+1);
                    }catch(ApiProblem ex){
                        trace.CanCheck=ex.CanCheckList;trace.CanSplit=ex.CanSplitPeriod;
                        if(!ex.ListRejected)throw;
                        pending.OnlyNoRecords&=trace.NoRecords;
                        bool first=page==ViettelApiClient.FirstPage;
                        if(first&&!confirm&&ex.CanCheckList){
                            trace.Decision="CHECK_LIST";
                            confirm=true;
                            Update(phase="Đã xác thực · getInvoices HTTP 400 · "+ex.ListClass+" · Đối chiếu getInvoicesAll · "+info);
                            continue;
                        }
                        if(first&&ex.CanSplitPeriod&&archive is {AllowPartial:true}&&(months>1||period.Start!=period.End)){
                            trace.Decision=period==activeMonth&&period.Start!=period.End&&splitNext?"SPLIT":"UNCONFIRMED";
                            return false;
                        }
                        failedPeriod=period;
                        if(first&&confirm&&ex.ManualOnly&&months>1&&period.WholeMonth&&
                            archive is {AllowPartial:true,Retrying:false}&&onlyKey==null&&
                            leaveUnconfirmed==null&&period==activeMonth&&!ct.IsCancellationRequested){
                            optionalGap=period;trace.Decision="STOP_OFFER_OTHER_MONTHS";
                        }
                        throw;
                    }finally{
                        if(ct.IsCancellationRequested){trace.Decision="CANCEL";optionalGap=null;}
                        traceLog.AppendLine(trace.ToString());
                    }
                }
            }
            foreach(var (start,end) in ApiSample.Months(from,to)){
                window++;
                var month=new ApiPeriod(start,end);
                activeMonth=month;
                if(leaveUnconfirmed==month){
                    // The previous job did not commit its pending list. Validate every other month anew.
                    pending.Unconfirmed(month);
                    Update(phase=$"Chưa xác nhận theo lựa chọn · {month}");
                    continue;
                }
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
            pending.Complete(months-(leaveUnconfirmed.HasValue?1:0));
            if(leaveUnconfirmed is {} left)pending.Note+=$" · Tạm để lại theo lựa chọn sau HTTP 400 · {left}";
            if(splitMonths>0)pending.Note+=$" · Chia nhỏ {splitMonths} tháng";
            if(checkedWindows>0)pending.Note+=$" · Đã đối chiếu {checkedWindows} kỳ qua getInvoicesAll sau HTTP 400";
            gaps=pending.Gaps.ToArray();
            if(pending.Incomplete&&pending.Source==0){
                listRejected=true;
                return Report("HTTP 400 · Chưa đủ dữ liệu để xác nhận kỳ trống. Chưa tải tệp.",true,true);
            }
            sample=pending;
            if(trial==20&&sample.Items.Count>20)sample.Items.RemoveRange(20,sample.Items.Count-20);
            ct.ThrowIfCancellationRequested();
            archive?.Start(sample,from,to);
            if(archive?.PreserveGap==true){
                gaps=archive.Db.ApiGaps(archive.Run!.Id);
                sample.Note+=" · Chưa đủ kỳ · "+string.Join(", ",gaps.AsEnumerable());
            }
            rows=sample.Items.Select(ApiProbeRow.From).ToArray();
            if(rows.Length==0)archive?.Finish(sample,rows,ct);
            if(sample.Source==0)return Report(FormattableString.Invariant($"Không có hóa đơn theo bộ lọc từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}. Chưa kiểm tra được quyền tải tệp."),true);
            if(rows.Length==0)return Report("Đã kết nối nhưng không có khóa đủ điều kiện tải.",true,true);
            for(index=0;index<rows.Length;index++){
                ct.ThrowIfCancellationRequested();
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
                        if(pdf&&gaps.Length>0&&!row.HasXml)
                            throw new ApiProblem("Chưa xác nhận ngày lập XML. Không lưu PDF.");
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
                            if(gaps.Any(g=>g.Contains(xml.Date)))
                                throw new ApiProblem($"Ngày lập XML {xml.Date:dd/MM/yyyy} thuộc khoảng chưa xác nhận. Không lưu cặp.",skipPair:true);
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
                // Only after a normal all-groups download. Do not query a period the
                // user excluded, broaden a filter, retry a denial or change the saved list.
                if(sample.Incomplete&&invoiceType==0&&adjustment==0&&months is >1 and <=12&&
                    leaveUnconfirmed==null&&onlyKey==null&&!archive.Retrying&&rows.All(r=>r.HasXml&&r.HasPdf)){
                    Update(phase="Đang đối soát các khóa hóa đơn toàn kỳ với Viettel");
                    var period=new ApiPeriod(from,to);
                    var trace=new ApiListTrace(false,period,months,months,1,pending.Source,0,0,true,"control",true);
                    try{
                        using var control=await client.Control(tax,period,ct,trace).ConfigureAwait(false);
                        sample.Note+=" · "+sample.Reconcile(control.RootElement,tax,period,ct);
                        trace.Code="OK";trace.Decision=sample.MatchedNumbered?"NUMBERED_MATCH":"COMPARE_ONLY";
                    }catch(ApiProblem e){
                        // No further API call after this optional check. Always finish local exports.
                        trace.Decision="CONTROL_UNAVAILABLE";
                        sample.Note+=" · Chưa đối soát được toàn kỳ · "+e.Message;
                    }finally{
                        if(ct.IsCancellationRequested)trace.Decision="CANCEL";
                        traceLog.AppendLine(trace.ToString());
                    }
                    ct.ThrowIfCancellationRequested();
                }
                Update(phase="Đang kiểm tra kho và tạo gói XML");
                archive.Finish(sample,rows,ct);
                Update(phase="Đang tạo bản xuất XML và PDF");
                var copies=archive.Db.ExportCopies(company!,archive.Run!.Id,ct,onlyKey);
                sample.Note+=" · "+copies;
            }
            int complete=rows.Count(r=>r.HasXml&&r.HasPdf);
            return Report(archive?.PreserveGap==true?"Đã xử lý một hóa đơn. Lượt cũ vẫn chưa đủ kỳ. Chọn Tra lại cả kỳ để xác nhận.":
                sample.MatchedNumbered?$"Đã đối soát {rows.Length} hóa đơn có số với báo cáo toàn kỳ của Viettel.":
                sample.Incomplete?"Đã xử lý các khoảng có danh sách. Cần đối chiếu phần còn lại trước khi tính đủ kỳ.":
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
