using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Collector;
public partial class MainWindow
{
    string PagePreference=>Path.Combine(home,"results-page-size.txt");
    int ReadPagePreference(){
        try{return File.Exists(PagePreference)?File.ReadAllText(PagePreference).Trim() switch{"10"=>0,"50"=>2,"100"=>3,_=>1}:1;}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return 1;}
    }
    void SavePagePreference(){
        try{File.WriteAllText(PagePreference,size.ToString());}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){vm.Message="Không lưu được cỡ trang cho lần mở sau.";vm.Notify();}
    }
    void DefaultSize(object sender,RoutedEventArgs e){PageSize.SelectedIndex=1;SavePagePreference();}
    void ReadTaxClick(object sender,RoutedEventArgs e){
        if(report is not Audit a||vm.Busy)return;
        Pane("Đọc lại mã từ kho",a.Run.Scope.ToString());
        Note("Xem trước từ lần kiểm tra kho gần nhất. Khi lưu, Collector đọc và băm lại từng XML. Không kết nối Viettel hoặc ghi lại XML.");
        Line("Tệp đúng khóa",a.Verified.ToString());
        Line("Có MCCQT",a.Items.Count(i=>i.Facts.XmlCode!="").ToString());
        Line("Chưa có mã trong tệp",a.Items.Count(i=>i.Entry.Verified&&i.Facts.XmlCode=="").ToString());
        Line("Có thể cập nhật mã",a.Items.Count(i=>!i.Facts.Indexed&&i.Facts.XmlCode!="").ToString());
        int n=a.Items.Count(i=>i.Entry.Verified&&!i.Facts.Indexed);
        Line("Ghi nhận mới",n.ToString());
        Note("Ghi lịch sử kiểm tra cả các tệp thiếu thẻ. Mã khác giữa XML và web được giữ riêng.");
        if(n>0)ActionButton("Lưu kết quả kiểm tra "+n+" tệp",async ()=>await Work(async ct=>{
            int added=await Task.Run(()=>DB.SaveXmlObservations(a),ct);
            return $"Đã lưu {added} kết quả kiểm tra XML. Tệp gốc giữ nguyên.";
        }));
        FilterAction("Xem mã không khớp",14);
        FilterAction("Xem dòng thiếu trạng thái",13);
    }
    static readonly string[] FieldNames=["Gửi CQT","Mã CQT","Kê khai thuế","Chuyển đổi"];
    void FactStats(object sender,RoutedEventArgs e){
        if(report is not Audit a||vm.Busy)return;
        if(a.Run.Scope.Mode=="Api"){SetFilter(24);return;}
        Pane("Bằng chứng trạng thái",a.Run.Scope.ToString());
        Note("Đếm các trường có bằng chứng hiện tại. Dữ liệu cũ và nhãn chưa xác định được tách riêng.");
        for(int j=0;j<4;j++){
            var values=a.Items.Select(i=>i.Facts.All[j]).ToArray();
            Line(FieldNames[j],$"{values.Count(f=>!f.Missing)} / {values.Length} · {values.Count(f=>f.Stale)} cũ");
        }
        Line("Có MCCQT trong XML",a.Items.Count(i=>i.Facts.XmlCode!="").ToString());
        Line("Đã ghi chỉ mục XML",a.Items.Count(i=>i.Facts.Indexed).ToString());
        Line("Lệch mã",a.Items.Count(i=>i.Facts.Mismatch).ToString());
        Line("Chờ nghiệp vụ",a.Related.ToString());
        FilterAction("Thiếu trạng thái",13);FilterAction("Mã không khớp",14);
        FilterAction("Dữ liệu cũ",21);FilterAction("CQT từ chối",15);FilterAction("Chờ phản hồi",16);
        Group("So sánh kỳ");
        var other=DB.History().Where(x=>x.Id!=a.Run.Id&&x.Scope.SameSource(a.Run.Scope)&&x.Complete&&
            (x.Scope.From!=a.Run.Scope.From||x.Scope.To!=a.Run.Scope.To)&&
            (!a.Issued||x.Note.Contains("lọc theo ngày phát hành"))).Take(8).ToList();
        if(!a.Known||other.Count==0)Note("Cần hai danh sách đầy đủ cùng hồ sơ, nguồn, mẫu, ký hiệu và căn cứ ngày.");
        else foreach(var run in other)ActionButton(run.Scope.From.ToString("dd/MM/yyyy")+" – "+run.Scope.To.ToString("dd/MM/yyyy")+" · "+Time(run.Started),()=>{
            var b=DB.Rows(run.Id);
            var left=a.Items.Select(i=>i.Row.Key).ToHashSet();var right=b.Select(i=>i.Key).ToHashSet();
            Pane("So sánh theo khóa",a.Run.Scope.ToString());
            Line("Trùng khóa",left.Intersect(right).Count().ToString());
            Line("Chỉ kỳ đang mở",left.Except(right).Count().ToString());
            Line("Chỉ kỳ đối chiếu",right.Except(left).Count().ToString());
            Group("Chỉ kỳ đang mở");
            foreach(var row in a.Items.Where(i=>!right.Contains(i.Row.Key)))Line(row.Code,row.Row.Day);
            Group($"Chỉ kỳ {run.Scope.From:dd/MM/yyyy} – {run.Scope.To:dd/MM/yyyy}");
            foreach(var row in b.Where(i=>!left.Contains(i.Key)))Line(row.Series+row.Number,row.Day);
        });
    }
    bool syncing;
    async void SyncTaxClick(object sender,RoutedEventArgs e){
        if(report is not Audit a||vm.Busy)return;
        var scope=a.Run.Scope;
        if(scope.Mode=="Api")scope=scope with{Portal="https://vinvoice.viettel.vn/"};
        if(scope.Portal=="")scope=scope with{Portal=profiles.Items.FirstOrDefault(p=>p.Tax==scope.Tax&&p.Provider=="VIETTEL")?.Portal??""};
        if(browser is not Viettel v){
            Pane("Đồng bộ trạng thái Viettel",a.Run.Scope.ToString());
            Note("Mở phiên riêng và tự đăng nhập. Chọn Hóa đơn đã phát hành, Ngày phát hành, Tất cả trạng thái, bỏ các bộ lọc nâng cao rồi nhấn lại Đồng bộ trạng thái Viettel.");
            ActionButton("Mở Viettel và đăng nhập",async ()=>await Work(async ct=>{
                Publisher.Validate(scope.Portal);
                if(browser!=null)await browser.DisposeAsync();
                browser=await Viettel.Open(scope.Portal);
                return "Đăng nhập thủ công, mở Hóa đơn đã phát hành rồi nhấn Đồng bộ trạng thái Viettel.";
            }));
            return;
        }
        syncing=true;
        try{
            await Work(async ct=>{
                var result=await Task.Run(async ()=>{
                    StatusRead read;
                    var request=a with{Run=a.Run with{Scope=scope}};
                    try{read=await v.ReadStatuses(request,msg=>Dispatcher.InvokeAsync(()=>{if(syncing){vm.Message=msg;vm.Notify();}}),ct);}
                    catch(OperationCanceledException){throw new Stop("Đã hủy đồng bộ. Giữ nguyên kết quả trước.");}
                    catch{
                        var t=DateTimeOffset.UtcNow.ToString("O");
                        if(scope.Mode!="Api")DB.SaveObservations(a,a.Items.ToDictionary(x=>x.Row.Key,x=>WebReading.Failed(t,"READ_ERROR")),t);
                        throw;
                    }
                    ct.ThrowIfCancellationRequested();
                    if(scope.Mode=="Api"&&read.Rows.Count==0)throw new Stop("Không có dòng Web khớp khóa, mẫu và ngày phát hành API. Giữ nguyên dữ liệu cũ.");
                    DB.SaveObservations(a,read.Rows,read.At);
                    return read;
                });
                return $"Đã đồng bộ {result.Rows.Count}/{a.Items.Count} khóa · {result.Pages} trang · {result.Extra} khóa ngoài danh sách · {result.Absent} chưa đối chiếu được. Xem Thiếu trạng thái.";
            });
        }finally{syncing=false;vm.Notify();}
    }
    void TaxDetails(CheckedRow item){
        var f=item.Facts;
        Group("Bằng chứng Viettel và XML");
        if(f.Mismatch)Note("Mã không khớp. Giữ cả hai nguồn để kiểm tra.",true);
        for(int j=0;j<4;j++){
            var x=f.All[j];
            if(j==1&&item.MissingXmlCode){
                Line(FieldNames[j],"XML không có thẻ MCCQT");
                Note("Tệp đã lưu không có mã CQT để đối chiếu. Kiểm tra mục Mã CQT trên S-Invoice khi cần.");
                continue;
            }
            Line(FieldNames[j],x.Label);
            if(x.Unavailable)continue;
            Note(x.Info+(x.Raw!=""&&j!=1&&x.Raw!=x.Value?"\nNhãn gốc · "+x.Raw:""),x.Missing);
            if(j==1){
                if(f.RemoteEvidence.Tried!="")Note("Trên web · "+f.RemoteEvidence.Info,f.RemoteEvidence.Stale);
                foreach(var pair in new[]{("XML",f.XmlCode),("Viettel",f.WebCode)}){
                    if(pair.Item2=="")continue;
                    Line("Mã từ "+pair.Item1,pair.Item2);
                    var copy=new Button{Content="Sao chép mã từ "+pair.Item1,HorizontalAlignment=HorizontalAlignment.Left};
                    copy.Click+=(_,_)=>Safe(()=>{Clipboard.SetText(pair.Item2);copy.Content="Đã sao chép";});
                    Contents.Children.Add(copy);
                }
            }
        }
        if(f.All.Any(x=>x.Unavailable))
            Note("Xem trên S-Invoice để kiểm tra các trạng thái chưa có dữ liệu API.");
        else Note("Dấu kê khai trên S-Invoice không xác nhận việc nộp tờ khai. Chuyển đổi là lập bản giấy.");
        if(f.History>0){
            var history=DB.ObservationHistory(report!.Run.Id,item.Row.Key);
            var detail=new Expander{Header="Lịch sử quan sát · "+f.History,Content=Label(string.Join("\n\n",history)),Margin=new(0,10,0,4)};
            Contents.Children.Add(detail);
        }
    }
}
