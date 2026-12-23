using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Collector;

public partial class MainWindow
{
    ApiCompany? apiCompany;
    ApiCompany? activeCompany;
    readonly Dictionary<(string Tax,string User),DateTime> testedAccounts=[];
    sealed record DownloadOptions(DateTime? From,DateTime? To,int InvoiceType,int Adjustment,bool Recheck,bool Advanced,bool Original,bool DefaultOriginal);
    readonly Dictionary<string,DownloadOptions> downloadOptions=[];
    void RememberOptions(){
        if(apiCompany is {} c)downloadOptions[c.Tax]=new(DFrom.SelectedDate,DTo.SelectedDate,DInvoiceType.SelectedIndex,
            DAdjustment.SelectedIndex,Recheck.IsChecked==true,Advanced.IsExpanded,Naming0.IsChecked==true,c.OriginalNames);
    }
    Store? webStore;
    string? webCurrent;
    Bundle? webBundle;

    bool IsActiveRun(Run r)=>apiCompany==null
        ?r.Scope.Tax==Tax.Text.Trim()&&r.Scope.Provider==Vendor&&r.Scope.Mode!="Api"
        :r.Scope.Tax==apiCompany.Tax&&r.Scope.Mode=="Api";

    async Task UseApi(ApiCompany company){
        if(remainingPlan!=null)CloseMeter(this,new());
        var lastWebId=current;var lastWebBundle=selectedBundle;
        RememberOptions();RememberSales();
        var previous=activeCompany;
        ClearMail();
        current=null;selectedBundle=null;
        Runs.ItemsSource=Exports.ItemsSource=null;
        ShowReport(null);
        var enabled=company.User.Length>0;
        Store? next=null;
        try{
            if(enabled)next=apiCompany!=null&&company.Root.Equals(store?.Root,StringComparison.OrdinalIgnoreCase)?store:await Task.Run(company.Open);
        }catch{if(previous!=null)await SwitchInbox(previous);throw;}
        if(previous==null){webStore=store;webCurrent=lastWebId;webBundle=lastWebBundle;}
        else if(next!=store)store?.Dispose();
        store=next;
        activeCompany=company;
        apiCompany=enabled?company:null;
        await SwitchInbox(company);
        current=null;selectedBundle=null;
        Go(ViewId.Sales);
        vm.PathLabel=store?.Root??incoming!.Root;
        ProviderName.Text="API Viettel";
        hideApiHistory=false;oneTime?.Dispose();oneTime=null;
        Runs.ItemsSource=Exports.ItemsSource=null;
        var options=downloadOptions.GetValueOrDefault(company.Tax);
        DInvoiceType.SelectedIndex=options?.InvoiceType??0;DAdjustment.SelectedIndex=options?.Adjustment??0;
        Recheck.IsChecked=options?.Recheck??false;Advanced.IsExpanded=options?.Advanced??false;
        if(options!=null){DFrom.SelectedDate=options.From;DTo.SelectedDate=options.To;}
        else PickPeriod(2);
        bool original=options!=null&&options.DefaultOriginal==company.OriginalNames?options.Original:company.OriginalNames;
        if(original)Naming0.IsChecked=true;else Naming1.IsChecked=true;
        MissingButton.Click-=ImportFiles;MissingButton.Click-=Resume;MissingButton.Click+=Resume;
        MissingButton.Content="Tải phần thiếu";
        ShowReport(null);
        vm.Notify();
    }
    void LeaveApi(){
        if(activeCompany==null)return;
        RememberOptions();RememberSales();ClearMail();activeCompany=null;
        store?.Dispose();store=webStore;webStore=null;
        if(remainingPlan!=null)CloseMeter(this,new());
        apiCompany=null;current=webCurrent;selectedBundle=webBundle;
        hideApiHistory=false;oneTime?.Dispose();oneTime=null;
        new CompanyBook(home).Select(null);
        SetControls();ShowReport(null);
        Runs.ItemsSource=null;Exports.ItemsSource=null;
    }
    SecureString? oneTime;
    bool hideApiHistory;
    record ProfileCard(ApiCompany Profile,bool Other,bool Saved,MailSource[] Connections){
        public string Mail=>Connections.Length>0?$"{Connections.Count(x=>x.Enabled&&x.Server!=null)} IMAP · {Connections.Count(x=>x.Enabled&&x.Server==null)} Thunderbird":"Chưa gắn";
        public Visibility CanDownload=>V(Profile.User!="");
        public string Label=>Other?"Chọn công ty":"•  Đang chọn";
        public string Fill=>Other?"White":"#EBF3FF";
        public string Line=>Other?"#E1E6EE":"#F36B82";
        public string Hue=>Other?"#3374ED":"#D51E41";
        public string Tint=>Other?"#EAF3FF":"#FFEBEF";
        public string Status=>Saved?"•  Đã cấu hình":Profile.User==""?"Chưa cấu hình":"Chưa ghi nhớ";
        public string StatusColor=>Saved?"#E4F7F0":"#EFF3FA";
        public string ActionColor=>Other?"White":"#D51E41";
        public string ActionText=>Other?"#152238":"White";
    }
    void ProfileListView(){
        var catalog=new ApiCatalog(home);
        var book=new CompanyBook(home);
        var profiles=book.All().OrderByDescending(c=>c.Tax==activeCompany?.Tax)
            .Select(c=>new ProfileCard(c,c.Tax!=activeCompany?.Tax,catalog.Has(c),book.Plan(c).Boxes)).ToList();
        Cards.ItemsSource=profiles;NoProfiles.Visibility=V(profiles.Count==0);
        CompanyCount.Text=$"{profiles.Count} công ty · Mỗi MST có một kho riêng.";
    }
    void ChooseCompany(object sender,RoutedEventArgs e)=>Safe(()=>{
        var profiles=new CompanyBook(home).All().Select(c=>(c.ToString(),(Action)(()=>NavigateProfile(c,DefaultView(c))))).ToList();
        profiles.Add(("Công ty & kết nối",()=>Go(ViewId.Companies)));
        profiles.Add(("Thêm công ty",()=>Edit(null,ViewId.Companies)));
        Menu(sender,profiles.ToArray());
    });
    void PickCompany(object sender,RoutedEventArgs e){
        if(sender is Button {DataContext:ProfileCard card} b)NavigateProfile(card.Profile,b.Tag!=null?ViewId.Download:DefaultView(card.Profile));
    }
    ViewId DefaultView(ApiCompany company)=>company.User==""||IsIncoming?ViewId.Inbox:ViewId.Sales;
    void NavigateProfile(ApiCompany profile,ViewId target){
        if(vm.Busy)return;
        if(profile==activeCompany)Go(target);
        else Activate(profile,target);
    }
    async void Activate(ApiCompany profile,ViewId target,SecureString? secret=null,bool import=false){
        if(vm.Busy){secret?.Dispose();return;}
        await Work(async ct=>{
            await UseApi(profile);
            oneTime=secret;secret=null;
            new CompanyBook(home).Select(profile);
            Go(target);
            return "";
        });
        secret?.Dispose();
        if(activeCompany==profile&&vm.Message==""){
            RestoreSales();
            if(target==ViewId.Companies)Route(target);
            if(import)ImportLegacy();
        }
    }
    void AddCompany(object sender,RoutedEventArgs e)=>Edit(null,ViewId.Companies);
    void EditCompany(object sender,RoutedEventArgs e)=>Edit(((ProfileCard)((Button)sender).DataContext).Profile,ViewId.Companies);
    void ConfigureClick(object sender,RoutedEventArgs e){
        if(activeCompany==null&&new CompanyBook(home).All().Count>0)Go(ViewId.Companies);
        else Edit(activeCompany,ViewId.Download,2);
    }
    void Edit(ApiCompany? company,ViewId target,int tab=0,string? connection=null)=>Safe(()=>{
        Scope? seed=target==ViewId.Download&&company==null&&Vendor=="VIETTEL"&&Scope.ValidTax(Tax.Text.Trim())?
            new(Companies.Text.Trim(),Tax.Text.Trim(),default,default):null;
        var dialog=new ApiCompanyDialog(home,company,seed,DFrom.SelectedDate,DTo.SelectedDate,discovery:Discovery){Owner=this};
        dialog.SelectTab(tab);
        if(tab==1&&connection!=null)dialog.FocusSource(connection);
        Dim(true);
        try{
            if(dialog.ShowDialog()==true){
                var key=(dialog.Company.Tax,dialog.Company.User);
                if(dialog.ConnectedAt is {} timestamp)testedAccounts[key]=timestamp;
                else testedAccounts.Remove(key);
                Activate(dialog.Company,dialog.ImportRequested||dialog.Company.User==""?ViewId.Inbox:target,dialog.Password,dialog.ImportRequested);
            }
            else if(here==ViewId.Companies)ProfileListView();
            else UpdateDownload();
        }finally{Dim(false);}
    });
    void OpenLegacy(object sender,RoutedEventArgs e){
        if(vm.Busy)return;
        var selected=activeCompany;
        LeaveApi();
        if(selected!=null&&!smoke){
            var prior=profiles.Items.FirstOrDefault(s=>s.Tax==selected.Tax);
            var today=DateOnly.FromDateTime(TodayVn);
            ClearStatement();
            SelectScope(prior??new Scope(selected.Name,selected.Tax,new(today.Year,today.Month,1),today,Provider:"VIETTEL"));
            current=null;selectedBundle=null;
        }
        Go(ViewId.Web);Setup.ScrollToHome();
        if(!smoke)LoadData();
    }
    static DateTime TodayVn=>TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SE Asia Standard Time").Date;
    void PickPeriod(int n){
        var today=TodayVn;
        var first=new DateTime(today.Year,today.Month,1);
        DFrom.SelectedDate=n switch{0=>today,1=>today.AddDays(-6),2=>first,3=>first.AddMonths(-1),_=>new DateTime(today.Year,1,1)};
        DTo.SelectedDate=n==3?first.AddDays(-1):today;
        foreach(Button b in Shortcuts.Children){
            bool active=b.Tag.ToString()==n.ToString();
            b.Background=ColorOf(active?"#FFF1F4":"#FFFFFF");b.BorderBrush=ColorOf(active?"#FFB8C6":"#DBE3ED");
            b.Foreground=ColorOf(active?"#D51E41":"#152238");
        }
    }
    void Shortcut(object sender,RoutedEventArgs e)=>PickPeriod(int.Parse((string)((Button)sender).Tag));
    void DateChanged(object sender,SelectionChangedEventArgs e){
        if(Shortcuts!=null)foreach(Button b in Shortcuts.Children){b.ClearValue(BackgroundProperty);b.ClearValue(BorderBrushProperty);b.ClearValue(ForegroundProperty);}
        UpdateDownload();
    }
    void LastDay(object sender,RoutedEventArgs e)=>DFrom.SelectedDate=DTo.SelectedDate;
    void PrepareDownload(){
        DownloadView.ScrollToTop();UpdateDownload();
    }
    void NamingChanged(object sender,RoutedEventArgs e)=>UpdateDownload();
    void UpdateDownload(){
        if(DownloadButton==null)return;
        bool saved=apiCompany!=null&&(oneTime!=null||new ApiCatalog(home).Has(apiCompany));
        MethodText.Text=saved?"Viettel S-Invoice · Đã cấu hình":"Viettel S-Invoice · Cần cấu hình";
        ConfigDot.Fill=ColorOf(saved?"#08AB7D":"#DE8424");
        StartCaption.Text=saved?"Tải hóa đơn":"Cấu hình API";
        DownloadCompany.Text=apiCompany?.Name??"Chưa chọn công ty API";
        DownloadTax.Text=apiCompany==null?"":"MST  "+apiCompany.Tax;
        DownloadTax.Visibility=V(apiCompany!=null);
        CopyPath.Text=apiCompany?.Exports??"Chọn công ty để xem thư mục";
        bool original=Naming0.IsChecked==true;
        var row=apiCompany==null?null:report?.Items.FirstOrDefault(x=>x.Row.Date!=default&&x.Row.Date.ToDateTime(TimeOnly.MinValue)>=DFrom.SelectedDate&&x.Row.Date.ToDateTime(TimeOnly.MinValue)<=DTo.SelectedDate)?.Row;
        string stem=row==null?(original?"Mẫu-KýHiệu-Số":(DTo.SelectedDate??TodayVn).ToString("yyyyMMdd")+"_KýHiệu_SốHĐ"):Store.PreviewName(row,original);
        PreviewHint.Text=original?"Tên thay thế nếu thiếu tên gốc":"Xem trước tên tệp";
        PreviewXML.Text=stem+".xml";PreviewPDF.Text=stem+".pdf";
    }
    void TryAll(object sender,RoutedEventArgs e){
        if(apiCompany==null){ConfigureClick(sender,e);return;}
        new ViettelApiDialog(apiCompany.Name,apiCompany.Tax,DFrom.SelectedDate,DTo.SelectedDate){Owner=this}.ShowDialog();
    }
    void DownloadClick(object sender,RoutedEventArgs e){
        if(DFrom.SelectedDate==null||DTo.SelectedDate==null||DFrom.SelectedDate>DTo.SelectedDate){vm.Message="Kiểm tra lại kỳ hóa đơn.";vm.Notify();return;}
        RunApi(false);
    }
    sealed record PendingOtherMonths(ApiCompany Profile,ApiCompany Target,DateOnly Start,DateOnly End,
        ApiSettings Filters,bool Refresh,ApiPeriod Gap);
    PendingOtherMonths? remainingPlan;
    void ResetOtherMonths(){
        remainingPlan=null;
        ContinueSecret.Clear();
        ConfirmGap.Text=IssueText.Text="";
        ConfirmGap.Visibility=ConfirmMonths.Visibility=ContinueLogin.Visibility=IssueList.Visibility=Visibility.Collapsed;
        IssueList.IsExpanded=false;
        IssueList.Header="Xem lý do từng dòng";
        ApiTraceClipboard.Bind(CopyTrace,null);
        MeterScroll.ScrollToTop();
        OtherMonths.Visibility=Visibility.Collapsed;
    }
    void OtherMonthsClick(object sender,RoutedEventArgs e){
        if(vm.Busy||remainingPlan is not {} plan)return;
        if(!ReferenceEquals(apiCompany,plan.Profile)){CloseMeter(sender,e);return;}
        ConfirmGap.Text=$"Tạo lượt mới từ {plan.Start:dd/MM/yyyy} đến {plan.End:dd/MM/yyyy} cho MST {plan.Target.Tax}. "+
            $"Bỏ qua {plan.Gap}. Lịch sử sẽ ghi Chưa đủ kỳ và ZIP sẽ ghi Gói chưa đủ.";
        ConfirmGap.Visibility=ConfirmMonths.Visibility=Visibility.Visible;
        OtherMonths.Visibility=RetryDay.Visibility=Visibility.Collapsed;
        if(oneTime==null&&!new ApiCatalog(home).Has(plan.Profile)){
            ContinueLogin.Visibility=Visibility.Visible;
            ContinueSecret.Focus();
        }
        MeterScroll.ScrollToBottom();
    }
    void ConfirmMonthsClick(object sender,RoutedEventArgs e){
        if(vm.Busy||remainingPlan is not {} plan||ConfirmMonths.Visibility!=Visibility.Visible)return;
        if(!ReferenceEquals(apiCompany,plan.Profile)){CloseMeter(sender,e);return;}
        RunApi(false,plan:plan);
    }
    void CopyTraceClick(object sender,RoutedEventArgs e)=>ApiTraceClipboard.Copy(CopyTrace);
    void OfferOtherMonths(PendingOtherMonths plan){
        if(!ReferenceEquals(apiCompany,plan.Profile)||vm.Busy)return;
        remainingPlan=plan;
        MeterCounts.Text+=$"\nCó thể tra lại các tháng khác, để {plan.Gap} ở trạng thái chưa xác nhận.";
        OtherMonths.Visibility=Visibility.Visible;
    }
    void ProgressScreen(string company){
        ResetOtherMonths();
        Dim(true);Meter.Visibility=Visibility.Visible;Fade(Meter);
        MeterTitle.Text="Tải XML và PDF";MeterCompany.Text=company;
        CancelDownload.Visibility=Visibility.Visible;
        ShowLedger.Visibility=RetryDay.Visibility=BackDownload.Visibility=Visibility.Collapsed;
        Bar.Foreground=ColorOf("#D51E41");Bar.IsIndeterminate=true;Bar.Value=0;MeterStep.Text="Đang xác thực";MeterCounts.Text=Percent.Text="";
    }
    void DisplayProgress(ApiProbeResult result){
        int n=result.Rows.Length,done=result.Rows.Count(r=>r.Xml is not ("Chờ" or "Đang tải" or "Chưa tải")&&r.Pdf is not ("Chờ" or "Đang tải" or "Chưa tải"));
        int reused=result.Reused;
        MeterStep.Text=result.Step.StartsWith("Hóa đơn ")?"Đang tải XML và PDF":result.Step;
        Bar.IsIndeterminate=n==0&&!result.Finished;
        Bar.Value=n==0?0:100d*done/n;
        bool review=result.Stopped||result.Finished&&result.Missing>0||result.StillPartial||result.Unconfirmed.Length>0||result.Skipped>0;
        bool matched=result.DownloadMatched;
        Percent.Text=n==0?"":review?$"{done}/{n}":Bar.Value.ToString("0")+"%";
        Bar.Foreground=ColorOf(matched?"#078463":review?"#D77A0C":"#D51E41");
        MeterCounts.Text=n==0?"":$"Đã xử lý {done}/{n} hóa đơn · {result.Xml} XML · {result.Pdf} PDF · {result.Pairs} đủ cặp · {done-result.Pairs} thiếu · {result.NewFiles} tệp mới · {reused} tệp có sẵn";
        if(matched){
            MeterCounts.Text=$"{result.Xml} XML · {result.Pdf} PDF · {result.NewFiles} tệp mới · {reused} tệp có sẵn"+
                $"\nDanh sách tháng có {result.Skipped} dòng chưa có số hóa đơn."+
                (result.MatchedNumbered?$" Báo cáo toàn kỳ có {result.ControlWithoutNumber} dòng chưa có số.":"");
            return;
        }
        if(result.Finished&&result.Source>0){
            var coverage=result.Skipped>0?result.Coverage:$"{result.Source} dòng đã nhận · {result.Pairs}/{n} đủ cặp";
            MeterCounts.Text=coverage+$"\nChọn {n} hóa đơn · {result.Xml} XML · {result.Pdf} PDF · {result.NewFiles} tệp mới · {reused} tệp có sẵn";
            if(result.Unconfirmed.Length>0)MeterCounts.Text+="\nTổng toàn kỳ chưa xác định · Gói chưa đủ";
        }
    }
    void CloseMeter(object sender,RoutedEventArgs e){ResetOtherMonths();Meter.Visibility=Visibility.Collapsed;Dim(false);}
    void MeterLedger(object sender,RoutedEventArgs e){CloseMeter(sender,e);Go(ViewId.Sales);}
    DateOnly? suggestedDay;
    DateOnly? suggestedStart;
    ApiSettings? suggestedFilters;
    void SuggestDay(ApiProbeResult? result,ApiSettings settings,DateOnly from,DateOnly to,bool retry){
        suggestedDay=suggestedStart=null;
        suggestedFilters=null;
        RetryDay.Visibility=Visibility.Collapsed;
        if(apiCompany==null||result==null||result.MatchedNumbered)return;
        if(result.Unconfirmed.Length>0||result.FailedPeriod is {} failed&&(failed.Start!=from||failed.End!=to)){
            if(result.Stopped&&!result.ListRejected)return;
            var gap=result.Unconfirmed.Length>0?result.Unconfirmed[0]:result.FailedPeriod!.Value;
            // A contiguous gap may span several months. Offer just the newest affected month.
            var first=new DateOnly(gap.End.Year,gap.End.Month,1);
            suggestedStart=gap.Start>first?gap.Start:first;
            suggestedDay=gap.End;
            suggestedFilters=settings;
            RetryDay.Content=FormattableString.Invariant($"Chọn {suggestedStart:dd/MM} – {gap.End:dd/MM/yyyy}");
            if(!result.Stopped)MeterCounts.Text+="\nĐể kiểm tra lại toàn bộ, mở Xem hóa đơn → Cần kiểm tra → Tra lại cả kỳ.";
            RetryDay.Visibility=Visibility.Visible;
            return;
        }
        if(retry||!result.ListRejected&&result.Source!=0)return;
        try{suggestedDay=DB.LastApiDay(apiCompany.Tax,settings,from,to);}
        catch(Microsoft.Data.Sqlite.SqliteException){ /* A missing hint must not obscure the result. */ }
        if(suggestedDay is {} date){
            MeterCounts.Text+=FormattableString.Invariant($"\nLịch sử cùng bộ lọc có XML ngày {date:dd/MM/yyyy}. Chọn ngày này để thử lại.");
            RetryDay.Content=FormattableString.Invariant($"Chọn {date:dd/MM/yyyy}");
        }else{
            if(from==to)return;
            suggestedDay=to;
            RetryDay.Content="Chỉ chọn ngày cuối";
        }
        RetryDay.Visibility=Visibility.Visible;
    }
    void RetryDayClick(object sender,RoutedEventArgs e){
        if(suggestedDay is not {} day)return;
        CloseMeter(sender,e);Go(ViewId.Download);
        DFrom.SelectedDate=(suggestedStart??day).ToDateTime(TimeOnly.MinValue);
        DTo.SelectedDate=day.ToDateTime(TimeOnly.MinValue);
        if(suggestedFilters is {} filters){
            DInvoiceType.SelectedValue=filters.InvoiceType.ToString();
            DAdjustment.SelectedValue=filters.Adjustment.ToString();
        }
    }
    void FinishMeter(ApiProbeResult? result,string message,ApiSettings settings,DateOnly start,DateOnly end,bool retry){
        ApiTraceClipboard.Bind(CopyTrace,result);
        if(result!=null){
            DisplayProgress(result);
            IssueText.Text=string.Join(Environment.NewLine,result.Issues.Select(i=>i.Replace(
                "NEGATIVE_NUMBER_NO_SUFFIX","Chỉ có ký hiệu và số âm, chưa có số để tải")));
            if(result.MatchedNumbered){
                IssueList.Header="Chi tiết đối soát theo tháng";
                IssueText.Text="Viettel trả về “Không tìm thấy bản ghi” cho "+string.Join(", ",result.Unconfirmed.AsEnumerable())+
                    ". Đã kiểm tra lại bằng báo cáo toàn kỳ. Các dòng chưa có số được thống kê riêng ở mỗi nguồn, không cộng dồn.\n"+IssueText.Text;
            }
            IssueList.Visibility=V(result.MatchedNumbered||result.Issues.Length>0);
        }
        bool show=result?.RunId!=null&&report?.Run.Id==result.RunId;
        MeterTitle.Text=result?.ListRejected==true?"Chưa xác nhận được danh sách":result?.Stopped!=false?"Đã dừng tải":result.Unconfirmed.Length>0?"Đã tải một phần · Chưa đủ kỳ":result.Source==0?"Kỳ không có hóa đơn":"Kết quả tải hóa đơn";
        if(result is {Stopped:false,StillPartial:true})MeterTitle.Text="Tải bù · Chưa đủ kỳ";
        else if(result is {Stopped:false,Unconfirmed.Length:0,Skipped:>0})MeterTitle.Text="Có dòng nguồn cần đối chiếu";
        if(result is {Stopped:false,Unconfirmed.Length:>0,Missing:0,Pairs:>0})
            MeterTitle.Text=$"Đã tải đủ {result.Pairs} cặp đã chọn · Chưa đủ kỳ";
        MeterStep.Text=message;
        if(result?.DownloadMatched==true){
            MeterTitle.Text=$"Đã tải đủ {result.Pairs} cặp XML và PDF";
            MeterStep.Text=result.MatchedNumbered?result.Step:"Đã lấy đủ tệp cho các hóa đơn có số trong danh sách.";
            if(show&&report!.Items.Any(i=>i.MissingXmlCode))
                MeterCounts.Text+=$"\n{report.Items.Count(i=>i.MissingXmlCode)} XML không có thẻ MCCQT. Xem trong Bộ lọc → XML không có MCCQT.";
            if(show&&report!.ZipVerified&&report.Items.Any(i=>i.Entry.ImportOnly))
                MeterCounts.Text+=$"\nGói nhập có {report.Packed} XML. {report.Items.Count(i=>i.Entry.ImportOnly)} hóa đơn thay thế được lưu riêng để kiểm tra trước khi nhập.";
        }
        else if(result!=null)MeterCounts.Text+=(result.Note==""?"":"\n"+result.Note);
        Bar.IsIndeterminate=false;CancelDownload.Visibility=Visibility.Collapsed;
        ShowLedger.Visibility=V(show);BackDownload.Visibility=Visibility.Visible;SuggestDay(result,settings,start,end,retry);
    }
    async void RunApi(bool retry,string? key=null,PendingOtherMonths? plan=null,HashSet<string>? repairKeys=null){
        if(vm.Busy)return;
        var profile=apiCompany;
        if(profile==null){ConfigureClick(this,new());return;}
        if(plan!=null&&(retry||key!=null||!ReferenceEquals(profile,plan.Profile)))return;
        var previous=retry?report?.Run:null;
        if(retry&&previous==null)return;
        try{
            var company=plan?.Target??(profile with{OriginalNames=Naming0.IsChecked==true});
            var start=plan?.Start??previous?.Scope.From??DateOnly.FromDateTime(DFrom.SelectedDate!.Value);
            var end=plan?.End??previous?.Scope.To??DateOnly.FromDateTime(DTo.SelectedDate!.Value);
            var settings=plan?.Filters??(previous==null?new ApiSettings(int.Parse((string)DInvoiceType.SelectedValue),int.Parse((string)DAdjustment.SelectedValue)):DB.ApiFilter(previous.Id));
            bool refresh=plan?.Refresh??(Recheck.IsChecked==true);
            SecureString password;
            if(plan!=null&&ContinueLogin.Visibility==Visibility.Visible){
                password=ContinueSecret.SecurePassword;
                ContinueSecret.Clear();
                if(password.Length==0){password.Dispose();ContinueSecret.Focus();return;}
            }else{
                try{password=oneTime??new ApiCatalog(home).Restore(profile);oneTime=null;}
                catch(Exception){
                    if(plan==null){Edit(profile,ViewId.Download,2);return;}
                    ContinueLogin.Visibility=Visibility.Visible;
                    ContinueSecret.Focus();
                    MeterScroll.ScrollToBottom();
                    return;
                }
            }
            using var owned=password;
            ProgressScreen(company.Name+" · MST "+company.Tax);
            ApiProbeResult? result=null;
            await Work(async ct=>{
                var progress=new Progress<ApiProbeResult>(p=>{
                    if(running&&cancel?.Token==ct&&!ct.IsCancellationRequested)DisplayProgress(p);
                });
                hideApiHistory=true;ShowReport(null);selectedBundle=null;
                var probe=new ViettelApiProbe(company.Tax);
                result=await Task.Run(()=>probe.CollectAsync(company,DB,password,start,end,settings,refresh,null,ct,previous?.Id,key,progress,plan?.Gap,repairKeys));
                current=result.RunId;hideApiHistory=current==null;
                return result.Step;
            },true);
            FinishMeter(result,vm.Message,settings,start,end,retry);
            if(!retry&&plan==null&&result?.OptionalGap is {} gap)
                OfferOtherMonths(new(profile,company,start,end,settings,refresh,gap));
            vm.Message="";vm.Notify();UpdateDownload();
        }catch(Exception ex){CloseMeter(this,new());vm.Message=Workflow.Message(ex);vm.Notify();}
    }

    async Task TestApiCompanies(Scope old){
        var normal=DB;
        var catalog=new ApiCatalog(home);
        var one=new ApiCompany("Công ty mô phỏng A",old.Tax,"user-a",home);
        var two=one with {Name="Công ty mô phỏng B",Tax="0000000002",User="user-b"};
        const string marker="MO-PHONG-đ-42!";
        using var secret=new SecureString();
        foreach(char c in marker)secret.AppendChar(c);
        catalog.Save(one,secret,true,true);catalog.Save(two,secret,false,true);
        using var read=catalog.Restore(one);
        if(read.Length!=secret.Length||catalog.Has(two)||catalog.Has(one with{User=two.User})||
            catalog.All().Count!=2||Directory.EnumerateFiles(Path.Combine(home,"ViettelApiCompanies")).Any(p=>File.ReadAllText(p).Contains(marker)))
            throw new Exception("DPAPI profile isolation");
        var dialog=new ApiCompanyDialog(home,one,null,From.SelectedDate,To.SelectedDate){Owner=this,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
        dialog.Show();dialog.UpdateLayout();
        if(dialog.Remember.IsChecked!=true||dialog.Secret.SecurePassword.Length!=0||dialog.SellerTax.Text!=one.Tax)throw new Exception("restore");
        var panel=(FrameworkElement)dialog.Content;
        var image=new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        image.Render(panel);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var f=File.Create(Path.Combine(home,"companies.png")))png.Save(f);
        dialog.Secret.Password=marker;dialog.SelectCompany.SelectedIndex=1;
        if(dialog.Secret.SecurePassword.Length!=0||dialog.Remember.IsChecked==true||dialog.Login.Text!=two.User)
            throw new Exception("switch account");
        dialog.Close();catalog.Forget(one);
        if(catalog.Has(one))throw new Exception("forget");
        // Simulate a legacy profile, a stale Windows secret and an account change.
        string legacy=Path.Combine(home,"ViettelApiCompanies",one.Tax+".json");
        File.WriteAllText(legacy,System.Text.Json.JsonSerializer.Serialize(new{one.Name,one.Tax,one.User,one.Folder,Protected=new byte[]{1,2,3}}));
        catalog.Select(one);
        if(new ApiCatalog(home).Active()!=one)throw new Exception("r4 profile default");
        try{using var invalid=catalog.Restore(one);throw new Exception("bad DPAPI");}
        catch(System.Security.Cryptography.CryptographicException){}
        catalog.Save(one,secret,true,false);
        using(var restored=new ApiCatalog(home).Restore(one))if(restored.Length!=marker.Length)throw new Exception("restart");
        using(var blank=new SecureString()){
            catalog.Save(one with{User="changed"},blank,false,false);
            if(catalog.Has(one))throw new Exception("user change");
            catalog.Save(one,blank,false,false);
        }
        await UseApi(one);await LoadAsync();
        if(DB.Root!=one.Root||Company.Text!=one.Name)throw new Exception("API company A");
        oneTime=secret.Copy();
        Go(ViewId.Companies);
        NavigateProfile(one,ViewId.Download);
        if(oneTime?.Length!=secret.Length||here!=ViewId.Download||StartCaption.Text!="Tải hóa đơn")throw new Exception("one-time password on profile card");
        Go(ViewId.Sales);
        var stamp=new DateOnly(2026,1,15);
        var scope=new Scope(one.Name,one.Tax,stamp,stamp,Provider:"VIETTEL",Mode:"Api");
        var data=Enumerable.Range(1,56).Select(n=>{
            var row=new Row(one.Tax,"1","C26TAA",n.ToString(),default,n==27?"Hóa đơn thay thế":"Nhóm gốc",Source:"api",
                Listed:new Money("VND",100,8,108,-1),Web:new(false,0,n,"C26TAA"+n,"1/001","15/01/2026","","","","","","","","",""){IssueTime=$"14:{n:00}:15"});
            var customer=n%4==0?"Người mua mẫu "+n:"CÔNG TY TNHH KIỂM THỬ "+n;
            var entry=new Entry(row,"Đã tải",Amounts:row.Listed){
                Buyer=customer,XmlDate=stamp.AddDays(-1),Replaced=n==25,
                Preview=new(customer,"",[]){BuyerPerson=n%4==0?customer:"",BuyerCompany=n%4!=0?customer:""}
            };
            var when=DateTimeOffset.UtcNow.ToString("O");
            var f=TaxFacts.Empty with{
                Converted=TaxFacts.Read(3,"Chưa chuyển đổi","Web",when),Declared=TaxFacts.Read(2,"Chưa kê khai","Web",when),
                Code=TaxFacts.Read(1,"MOCK123456789","XML",when),
                Sent=n==32?new(Reason:"API_UNAVAILABLE"):TaxFacts.Read(0,"CQT chấp nhận","Web",when)};
            return new CheckedRow(entry,n,"Đã xác minh","Đã vào gói","","","",""){HasPdf=n<=54,Facts=f};
        }).ToList();
        ShowReport(new Audit(new("sim-api",scope,DateTimeOffset.UtcNow.ToString("O"),"Cần kiểm tra",true,""),
            data,[],[],new(),new("package","","",56),true,[],56,0,0,""));
        UpdateLayout();
        if(IssuedActions.Visibility!=Visibility.Visible||IssuedStatus.Visibility!=Visibility.Visible||!Summary.Text.Contains("54/56")||filtered.Count!=56)throw new Exception("PDF column");
        await TestIssuedBoard();
        SetFilter(22);if(filtered.Count!=2||CountAll.Text!="2"||Grand.Text!=DisplayRow.F(216)+" ₫"||GoodCount.Text!="0")throw new Exception("filtered API totals");
        SetFilter(0);page=3;DrawPage();
        if(Results.Items.Count!=16||SalesSnapshot().Count!=56)throw new Exception("multi page");
        SwitchMode(WebTab,new());UpdateLayout();
        if(ColPdf.Visibility!=Visibility.Visible||ColNet.Visibility!=Visibility.Visible)throw new Exception("API source view");
        SwitchMode(AuditTab,new());UpdateLayout();
        var screen=new RenderTargetBitmap((int)Surface.ActualWidth,(int)Surface.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        screen.Render(Surface);
        var grid=new PngBitmapEncoder();grid.Frames.Add(BitmapFrame.Create(screen));
        using(var f=File.Create(Path.Combine(home,"api-board.png")))grid.Save(f);
        var savedReport=report!;
        ShowReport(savedReport with{Run=savedReport.Run with{State=ApiSettings.PartialState,Complete=false}});
        if(CountAll.Text!="56"||Grand.Text!=DisplayRow.F(6048)+" ₫"||!Period.Text.Contains("Chưa đủ kỳ")||!MissingButton.IsEnabled||(string)MissingButton.Content!="Tra lại cả kỳ")
            throw new Exception("partial year must allow recheck");
        ShowReport(savedReport);
        // Simulate the unsaved-password path without sending any requests.
        oneTime?.Dispose();oneTime=null;
        var missing=new ApiPeriod(new(2026,8,1),new(2026,8,31));
        var plan=new PendingOtherMonths(one,one with{OriginalNames=true},new(2026,1,1),new(2026,12,21),new(1,3),true,missing);
        ProgressScreen(one.ToString());
        OfferOtherMonths(plan);
        OtherMonths.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!ConfirmGap.Text.Contains("01/08/2026")||ContinueLogin.Visibility!=Visibility.Visible||
            ConfirmMonths.Visibility!=Visibility.Visible||remainingPlan!=plan)throw new Exception("missing password must retain plan");
        ConfirmMonths.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(vm.Busy||remainingPlan!=plan)throw new Exception("empty secret must not start");
        ContinueSecret.Password="temporary simulation";
        BackDownload.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(ContinueSecret.SecurePassword.Length!=0||remainingPlan!=null||Meter.IsVisible)throw new Exception("dismiss must clear secret");
        await CaptureLedger(one,secret);
        ProgressScreen(apiCompany!.ToString());
        OfferOtherMonths(plan with{Profile=apiCompany,Target=apiCompany});
        OtherMonthsClick(this,new());
        ContinueSecret.Password="temporary simulation";
        await UseApi(two);await LoadAsync();
        if(remainingPlan!=null||Meter.IsVisible||ContinueSecret.SecurePassword.Length!=0||oneTime!=null||DB.Root!=two.Root||Seller.Text.Contains(one.Tax))throw new Exception("API company B");
        Go(ViewId.Companies);OpenLegacy(this,new());Go(ViewId.Sales);
        if(DB!=normal||apiCompany!=null)throw new Exception("return to Web");
    }
}
