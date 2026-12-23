using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MTLInvoice;

namespace Collector;

public partial class MainWindow {
    readonly InboxView inbox=new();
    readonly DispatcherTimer schedule=new(){Interval=TimeSpan.FromMinutes(5)};
    readonly Dictionary<string,InboxView.State> savedFilters=[];
    MailPlan? incoming;
    MailRun? pastMail;
    List<MailRun> history=[];
    List<PurchaseView> purchases=[];
    string? Discovery=>smoke?Path.Combine(home,"Thunderbird"):null;
    bool mailWorking;
    void InitIncoming(){
        BuyHost.Content=inbox;
        inbox.ConfigureAction=ConfigureMail;
        inbox.FilterAction=PurchaseFilters;
        inbox.DirectoryAction=()=>Safe(OpenDirectory);
        inbox.ResultsAction=()=>{if((pastMail??history.FirstOrDefault()) is {} run)ShowScanResults(run);};
        inbox.DetailAction=(r,open)=>Safe(()=>ShowPurchase(r,open));
        inbox.LeaveAction=()=>{
            if(incoming==null)return;
            pastMail=null;
            inbox.Set(purchases,history.FirstOrDefault(),incoming,savedFilters.GetValueOrDefault(incoming.Tax),false);
            DisplayIncoming();
        };
        inbox.Set([],null,null,null,false);
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }
    record SalesFilter(string Search,int Filter,IssuedFilter Criteria,string Query,DateOnly? From,DateOnly? To,bool Published);
    readonly Dictionary<string,SalesFilter> outgoingFilters=[];
    void RememberSales(){
        if(activeCompany!=null)outgoingFilters[activeCompany.Tax]=new(Search.Text,FilterBox.SelectedIndex,criteria,IssuedQuery.Text,fromLimit,toLimit,byPublication);
    }
    void RestoreSales(){
        if(activeCompany==null||!outgoingFilters.TryGetValue(activeCompany.Tax,out var f))return;
        changing=true;Search.Text=f.Search;FilterBox.SelectedIndex=f.Filter;criteria=f.Criteria;IssuedQuery.Text=f.Query;
        fromLimit=f.From;toLimit=f.To;byPublication=f.Published;IssuedBasis.SelectedIndex=f.Published?0:1;
        LimitFrom.SelectedDate=IssuedFrom.SelectedDate=f.From?.ToDateTime(TimeOnly.MinValue)??report?.Run.Scope.From.ToDateTime(TimeOnly.MinValue);
        LimitTo.SelectedDate=IssuedTo.SelectedDate=f.To?.ToDateTime(TimeOnly.MinValue)??report?.Run.Scope.To.ToDateTime(TimeOnly.MinValue);
        foreach(var (box,text) in new[]{(IssuedModel,criteria.Form),(IssuedSeries,criteria.Series),(IssuedState,criteria.State),(IssuedTax,criteria.Sent),(Issued04,criteria.Report)})
            if(box.Items.Count>0)box.SelectedIndex=Math.Max(0,box.Items.IndexOf(text));
        changing=false;ApplyFilter();
    }
    void ClearMail(){
        if(incoming!=null&&pastMail==null)savedFilters[incoming.Tax]=inbox.Snapshot();
        history=[];purchases=[];incoming=null;pastMail=null;
        MailPeriod.Text=MailStatus.Text="";
        inbox.Set([],null,null,null,false);
    }
    async Task SwitchInbox(ApiCompany company){
        incoming=new CompanyBook(home).Plan(company);
        try{await ReadInbox(savedFilters.GetValueOrDefault(company.Tax));}
        catch(Exception){MailPeriod.Text="Không đọc được kho mua vào. Kiểm tra thư mục và quyền truy cập.";}
    }
    async Task ReadInbox(InboxView.State? state){
        if(incoming is not {} plan)return;
        var id=pastMail?.Id;
        var data=await Task.Run(()=>{
            if(!Directory.Exists(plan.Root))return (rows:new List<PurchaseView>(),runs:new List<MailRun>());
            using var ledger=new IncomingLedger(plan);
            return (rows:ledger.Rows(),runs:ledger.History.ToList());
        });
        if(!ReferenceEquals(incoming,plan))return;
        purchases=data.rows;history=data.runs;
        pastMail=history.Find(x=>x.Id==id);
        var rows=purchases;
        if(pastMail!=null){
            rows=purchases.Where(r=>r.File!=null&&pastMail.Files.Contains(r.File.Hash)).ToList();
            IncomingLedger.AddIssues(rows,pastMail.Issues);
        }
        inbox.Set(rows,pastMail??history.FirstOrDefault(),plan,state,pastMail!=null);
        SyncCounts();DisplayIncoming();
    }
    void SyncCounts(){
        int a=purchases.Count(x=>x.NeedsReview),b=report?.Items.Count(RequiresAttention)??0;
        NavCount.Text=(a+b).ToString();
        Badge.Visibility=V(Brand.Visibility==Visibility.Visible&&a+b>0);
        ReviewBuy.Content="Đầu vào  "+a;ReviewSell.Content="Đầu ra  "+b;
        ReviewBuy.Foreground=buyReview?Brushes.Crimson:Brushes.SlateGray;
        ReviewSell.Foreground=!buyReview?Brushes.Crimson:Brushes.SlateGray;
        var enabled=incoming?.Boxes.Where(b=>b.Enabled).ToArray()??[];
        var errors=enabled.Count(b=>MailCollector.Last(history,b)?.Error==true);
        MailStatus.Text=$"{enabled.Length} kết nối · {errors} lỗi";
        MailStatus.Foreground=ColorOf(errors>0?"#AC372F":enabled.Length>0?"#087D65":"#637991");
    }
    void DisplayIncoming(){
        if(here==ViewId.Review&&pastMail!=null){
            pastMail=null;
            inbox.Set(purchases,history.FirstOrDefault(),incoming,incoming==null?null:savedFilters.GetValueOrDefault(incoming.Tax),false);
        }
        inbox.reviewing=here==ViewId.Review;
        var run=pastMail??history.FirstOrDefault();
        MailPeriod.Text=(pastMail==null?"Email":"Lịch sử · "+pastMail.Source)+"  ·  "+MailStatus.Text+
            (run==null?"  ·  Chưa quét":$"  ·  {run.Time:HH:mm · dd/MM/yyyy}  ·  {run.State}");
        MailPeriod.ToolTip=run?.Summary;
        inbox.Draw();
    }
    void MergeHistory(IEnumerable<PastRow> sales){
        var rows=sales.ToList();
        if(activeCompany!=null){
            var scope=new Scope(activeCompany.Name,activeCompany.Tax,default,default);
            rows.AddRange(history.Select(r=>new PastRow(r.Id,r.Time.ToString("dd/MM/yyyy HH:mm"),scope,r.State,null,r.Added,null,null){Mail=r}));
        }
        Runs.ItemsSource=rows.OrderByDescending(x=>x.Mail?.Time??(DateTime.TryParse(x.Time,out var t)?t:default)).ToArray();
    }
    void ShowMailHistory(MailRun run){
        if(incoming==null||!history.Contains(run))return;
        if(pastMail==null)savedFilters[incoming.Tax]=inbox.Snapshot();
        pastMail=run;Go(ViewId.Inbox);ReloadMail();
    }
    async void ReloadMail(){
        if(incoming==null||vm.Busy)return;
        var state=pastMail==null?inbox.Snapshot():null;
        await Work(async _=>{await ReadInbox(state);return pastMail?.Summary??"";});
    }
    void OpenDirectory(){
        if(incoming is not {} plan||vm.Busy||mailWorking)return;
        SupplierDirectory directory=new([],[]);
        if(Directory.Exists(plan.Root)){
            using var ledger=new IncomingLedger(plan);
            directory=ledger.DirectoryView(purchases);
        }
        var dialog=new SupplierDialog(plan,directory){Owner=this};
        schedule.Stop();
        try{
            if(dialog.ShowDialog()!=true)return;
        }finally{if(!smoke&&!closing)schedule.Start();}
        if(dialog.Rescan){ScanMail(false);return;}
        if(dialog.Contact is not {} contact)return;
        pastMail=null;
        inbox.Set(purchases,history.FirstOrDefault(),plan,new(new(Seller:contact.Tax),contact.Sender,0,1,1,"Date",true,0,contact),false);
        DisplayIncoming();
    }
    void ConfigureMail()=>Edit(activeCompany,ViewId.Inbox,1);
    void StartSchedule(){
        schedule.Tick+=(_,_)=>{
            if(vm.Busy||closing||Overlay.IsVisible||Shade.IsVisible||!IsEnabled)return;
            Safe(()=>{
                var book=new CompanyBook(home);
                if(book.All().Select(book.Plan).Any(p=>p.Boxes.Any(b=>b.Enabled&&(b.Scheduled??p.Auto))))ScanMail(true);
            });
        };
        schedule.Start();
    }
    void ScanNow(object sender,RoutedEventArgs e){
        var enabled=incoming?.Boxes.Where(b=>b.Enabled).ToArray()??[];
        if(enabled.Length==0){ConfigureMail();return;}
        if(enabled.Length==1){ScanMail(false);return;}
        var menu=new List<(string,Action)>{("Tất cả kết nối đang bật",()=>ScanMail(false))};
        foreach(var b in enabled)menu.Add((b.Label,()=>ScanMail(false,b.Id)));
        Menu(sender,menu.ToArray());
    }
    void ShowScanResults(MailRun run){
        Pane("Kết quả quét",run.State+" · "+run.Summary);
        foreach(var r in run.Results){
            Group(r.Label);Line("Đã quét",r.Read+" thư · "+r.Added+" XML mới");Note(r.Status);
            if(r.Error&&incoming?.Boxes.Any(x=>x.Id==r.Id&&x.Enabled)==true){
                if(!r.Blocked)ActionButton("Thử lại nguồn này",()=>ScanMail(false,r.Id));
                ActionButton("Cấu hình email",()=>Edit(activeCompany,ViewId.Inbox,1,r.Id));
            }
        }
    }
    async void ScanMail(bool automatic,string? only=null){
        if(vm.Busy||mailWorking||closing)return;
        mailWorking=true;schedule.Stop();MailRun? completed=null;
        try{
            await Work(async ct=>{
                var book=new CompanyBook(home);
                var plans=automatic?book.All().Select(book.Plan).Where(p=>p.Boxes.Any(b=>b.Enabled&&(b.Scheduled??p.Auto))).ToArray():new[]{new CompanyBook(home).Plan(activeCompany!)};
                var result=new List<string>();
                foreach(var plan in plans){
                    if(ct.IsCancellationRequested)break;
                    bool mine=plan.Tax==incoming?.Tax;
                    var progress=new Progress<string>(msg=>{
                        if(mine&&incoming?.Tax==plan.Tax&&mailWorking&&cancel?.Token==ct&&!ct.IsCancellationRequested){vm.Message=msg;vm.Notify();}
                    });
                    try{
                        var chosen=only==null?plan:plan with{Boxes=plan.Boxes.Where(b=>b.Id==only).ToArray()};
                        var run=await Task.Run(()=>MailCollector.ScanAsync(chosen,Discovery,((IProgress<string>)progress).Report,ct,
                            access:book.Access(plan.Tax),automatic:automatic));
                        if(mine){
                            if(!automatic)completed=run;
                            var state=pastMail==null?inbox.Snapshot():savedFilters.GetValueOrDefault(plan.Tax);
                            pastMail=null;await ReadInbox(state);
                            result.Add(run.State+" · "+run.Summary);
                        }
                    }catch(Exception ex) when(automatic&&!ct.IsCancellationRequested){
                        result.Add(mine?Workflow.Message(ex):"Một lịch quét không hoàn tất. Kiểm tra cấu hình nguồn.");
                    }
                }
                return string.Join(Environment.NewLine,result);
            });
            if(completed?.Results.Count>0&&!closing)ShowScanResults(completed);
        }finally{mailWorking=false;if(!closing&&!smoke)schedule.Start();}
    }
    void ShowPurchase(PurchaseView row,bool open){
        if(incoming is not {} plan)return;
        if(open&&row.File!=null){
            using var db=new IncomingLedger(plan);db.Verified(row.File);
            Process.Start(new ProcessStartInfo(db.Location(row.File)){UseShellExecute=true});return;
        }
        Pane(row.WaitingLink?"Chờ tải XML · "+row.Origins[0].Source:row.Data==null?"Cần kiểm tra":"Hóa đơn "+row.Data.Number,activeCompany+" · Đầu vào");
        if(row.WaitingLink)Note("Đã nhận diện liên kết tra cứu. Chưa tải XML hoặc kiểm tra MST người mua. Để tải, bật “Tải XML qua liên kết” cho kết nối này, lưu công ty và quét lại.");
        else if(row.NeedsReview)Note(row.Reason,true);
        if(row.File!=null){
            Line("Tệp XML",row.File.Hash+".xml");
            Line("SHA-256",row.File.Hash);
        }
        if(row.Data is {} data){
            Group("Thông tin hóa đơn");
            Line("Nhà cung cấp",data.Seller);Line("MST người bán",data.SellerTax);
            Line("MST người mua",data.BuyerTax);Line("Ngày lập",data.Date.ToString("dd/MM/yyyy"));
            Line("Mẫu và ký hiệu",data.Series);Line("Tính chất",row.Nature);
            Line("Thanh toán",data.Total?.ToString("#,##0.##")+" "+row.Currency);
            foreach(var line in data.Items)Line(line.Code+" "+line.Name,$"{line.Quantity} × {line.Price} · {line.Amount} · {line.Tax}");
            Note("Đã đối chiếu MST và SHA-256. Chưa xác minh chữ ký số.");
            ActionButton("Mở XML gốc",()=>ShowPurchase(row,true));
        }
        Group("Nguồn nhận");
        foreach(var src in row.Origins){
            Line(src.Method+" · "+src.Source,src.Account);
            if(src.Sender!="")Line("Email gửi",src.Sender);
            if(src.Host!="")Line("Cổng tra cứu",src.Host);
            if(src.DateSource!="")Line("Căn cứ ngày nhận",src.DateSource);
            if(src.Received!=DateTime.MinValue)Line("Ngày thư",src.Received.ToString("dd/MM/yyyy HH:mm"));
            if(src.Message.Length>=12)Line("Mã đối chiếu thư",src.Message[..12]);
        }
        if(!row.Approved){
            ActionButton("Cấu hình email",ConfigureMail);
            var id=row.Origins.FirstOrDefault()?.ConnectionId;
            if(incoming.Boxes.Any(b=>b.Enabled&&b.Id==id))ActionButton("Quét lại nguồn này",()=>ScanMail(false,id));
            else if(incoming.Boxes.Any(b=>b.Enabled))ActionButton("Quét lại sau khi đồng bộ",()=>ScanMail(false));
        }
    }
    void PurchaseFilters(){
        var f=inbox.Filter;
        Pane("Bộ lọc đầu vào","Ngày lập XML hoặc ngày thư nếu chưa có XML");
        DatePicker Date(string label,DateTime? d){
            Contents.Children.Add(Label(label,true));var input=new DatePicker{SelectedDate=d,Margin=new Thickness(0,4,0,9)};
            Contents.Children.Add(input);return input;
        }
        TextBox Field(string label,string value){
            Contents.Children.Add(Label(label,true));var input=new TextBox{Text=value,Margin=new Thickness(0,4,0,9)};
            Contents.Children.Add(input);return input;
        }
        var start=Date("Từ ngày",f.From);var end=Date("Đến ngày",f.To);
        var number=Field("Số hóa đơn",f.Number);var symbol=Field("Mẫu / ký hiệu",f.Series);var seller=Field("Nhà cung cấp / MST",f.Seller);
        var buyer=Field("Người mua / MST",f.Buyer);var product=Field("Mặt hàng",f.Product);var vat=Field("Thuế suất",f.Tax);
        var min=Field("Tổng tiền từ",f.Minimum?.ToString()??"");var max=Field("Đến",f.Maximum?.ToString()??"");
        var via=Field("Nguồn (Đính kèm, MISA, VNPT…)",f.Source);
        ActionButton("Áp dụng",()=>{
            if(start.SelectedDate>end.SelectedDate||!InvoiceFilter.TryMoney(min.Text,out var a)||!InvoiceFilter.TryMoney(max.Text,out var b)||a>b)
                throw new Stop("Kiểm tra lại ngày và số tiền.");
            inbox.Filter=new(start.SelectedDate,end.SelectedDate,f.Account,via.Text.Trim(),number.Text,symbol.Text,seller.Text,buyer.Text,a,b,product.Text,vat.Text);
            inbox.Draw(true);
        });
        ActionButton("Xóa bộ lọc",()=>{inbox.Method.SelectedIndex=0;inbox.Account.SelectedIndex=0;inbox.Query.Clear();inbox.Filter=new();inbox.Draw(true);});
    }
    void BuyExport(object sender,RoutedEventArgs e){
        if(incoming is not {} plan){ConfigureMail();return;}
        var ids=inbox.VisibleRows.Where(x=>x.Row.Approved).Select(x=>x.Row.File!.Hash).ToHashSet();
        var options=new List<(string,Action)>{("Tổng hợp toàn kho · "+plan.Tax,()=>ExportPurchases(plan,"",null)),
            ($"Theo bộ lọc · {ids.Count} hóa đơn trên mọi trang",()=>ExportPurchases(plan,"",ids))};
        foreach(var box in plan.Boxes.DistinctBy(b=>b.MailboxId))options.Add((box.Label,()=>ExportPurchases(plan,box.MailboxId,null)));
        Menu(sender,options.ToArray());
    }
    async void ExportPurchases(MailPlan plan,string id,HashSet<string>? filter){
        if(plan!=incoming||vm.Busy)return;
        await Work(async ct=>{
            try{
                var path=await Task.Run(()=>PurchaseReports.Export(plan,id,filter,ct));
                Explore(Path.GetDirectoryName(path)!);return "Đã xuất "+path;
            }catch(IOException){return "Đóng Excel và kiểm tra quyền ghi. Tệp cũ được giữ nguyên.";}
        });
    }
    async void ImportLegacy(){
        if(vm.Busy)return;
        if(incoming is not {} plan){Go(ViewId.Companies);return;}
        try{
            var picker=new OpenFolderDialog{Title="Chọn thư mục XML của MTL Invoice 1.5"};
            var settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MTLInvoice","settings.json");
            if(!smoke&&File.Exists(settings)){
                try{var old=JsonSerializer.Deserialize<MTLInvoice.Options>(File.ReadAllBytes(settings));
                    if(old?.Output is {} path&&Local.Safe(path)&&Directory.Exists(path))picker.InitialDirectory=path;
                }catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException){}
            }
            if(picker.ShowDialog(this)!=true)return;
            string folder=picker.FolderName;
            OldPreview? preview=null;
            await Work(async ct=>{preview=await Task.Run(()=>OldArchive.Preview(plan,folder,ct));return "";});
            if(preview==null||closing||plan!=incoming)return;
            Pane("Nhập từ MTL Invoice 1.5",activeCompany!.ToString());
            Note(preview.ToString());Note("Thư mục cũ được giữ nguyên. Chỉ gắn nguồn khi bạn chọn rõ INBOX tương ứng.");
            var mapping=new Dictionary<string,ComboBox>();
            foreach(string account in preview.Files.SelectMany(f=>f.Membership).Distinct()){
                Contents.Children.Add(Label(account,true));
                var choices=new ComboBox{ItemsSource=new[]{"Không rõ hộp thư"}.Concat(plan.Boxes.Select(b=>b.Label)).ToArray(),SelectedIndex=0,Margin=new Thickness(0,3,0,10)};
                mapping.Add(account,choices);Contents.Children.Add(choices);
            }
            if(preview.Files.Count>0)ActionButton("Xác nhận sao chép và tạo Excel",()=>ConfirmImport(plan,preview,
                mapping.Where(p=>p.Value.SelectedIndex>0).ToDictionary(p=>p.Key,p=>plan.Boxes[p.Value.SelectedIndex-1])));
        }catch(Exception ex){vm.Message=Workflow.Message(ex);vm.Notify();}
    }
    async void ConfirmImport(MailPlan plan,OldPreview preview,Dictionary<string,MailSource> mapping){
        if(plan!=incoming||vm.Busy)return;
        mailWorking=true;
        await Work(async ct=>{
            var run=await Task.Run(()=>OldArchive.Import(plan,preview,mapping,ct));
            pastMail=null;Go(ViewId.Inbox);await ReadInbox(null);
            if(ct.IsCancellationRequested)return run.State+" · "+run.Summary;
            await Task.Run(()=>{
                PurchaseReports.Export(plan,ct:ct);
                foreach(var box in mapping.Values.DistinctBy(b=>b.MailboxId))PurchaseReports.Export(plan,box.MailboxId,ct:ct);
            });
            return run.State+" · "+run.Summary+" · Đã cập nhật Excel";
        });
        mailWorking=false;
    }
}
