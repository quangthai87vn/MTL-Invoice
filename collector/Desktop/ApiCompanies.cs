using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Collector;

public partial class MainWindow
{
    ApiCompany? apiCompany;
    Store? webStore;
    string? webCurrent;
    Bundle? webBundle;

    bool IsActiveRun(Run r)=>apiCompany==null
        ?r.Scope.Tax==Tax.Text.Trim()&&r.Scope.Provider==Vendor&&r.Scope.Mode!="Api"
        :r.Scope.Tax==apiCompany.Tax&&r.Scope.Mode=="Api";

    async Task UseApi(ApiCompany company){
        if(apiCompany==null||!company.Root.Equals(DB.Root,StringComparison.OrdinalIgnoreCase)){
            var next=await Task.Run(company.Open);
            if(apiCompany==null){webStore=store;webCurrent=current;webBundle=selectedBundle;}
            else store?.Dispose();
            store=next;
        }
        apiCompany=company;
        current=null;selectedBundle=null;
        Nav.SelectedIndex=0;
        vm.PathLabel=DB.Root;
        ProviderName.Text="API Viettel";
        hideApiHistory=false;oneTime?.Dispose();oneTime=null;
        Runs.ItemsSource=Exports.ItemsSource=null;
        DInvoiceType.SelectedIndex=DAdjustment.SelectedIndex=0;Recheck.IsChecked=false;
        Advanced.IsExpanded=false;
        if(company.OriginalNames)Naming0.IsChecked=true;else Naming1.IsChecked=true;
        MissingButton.Click-=ImportFiles;MissingButton.Click-=Resume;MissingButton.Click+=Resume;
        MissingButton.Content="Tải phần thiếu";
        ShowReport(null);
        vm.Notify();
    }
    void LeaveApi(){
        if(apiCompany==null)return;
        store?.Dispose();store=webStore;webStore=null;
        apiCompany=null;current=webCurrent;selectedBundle=webBundle;
        hideApiHistory=false;oneTime?.Dispose();oneTime=null;
        new ApiCatalog(home).Select(null);
        SetControls();ShowReport(null);
        Runs.ItemsSource=null;Exports.ItemsSource=null;
    }
    SecureString? oneTime;
    bool hideApiHistory;
    record ProfileCard(ApiCompany Profile,bool Other,bool Saved){
        public string Label=>Other?"Chọn công ty":"•  Đang chọn";
        public string Fill=>Other?"White":"#EBF3FF";
        public string Line=>Other?"#E1E6EE":"#F36B82";
        public string Hue=>Other?"#3374ED":"#D51E41";
        public string Tint=>Other?"#EAF3FF":"#FFEBEF";
        public string Status=>Saved?"•  Đã cấu hình":"•  Chưa ghi nhớ";
        public string StatusColor=>Saved?"#E4F7F0":"#EFF3FA";
        public string ActionColor=>Other?"White":"#D51E41";
        public string ActionText=>Other?"#152238":"White";
    }
    void ProfileListView(){
        var catalog=new ApiCatalog(home);
        var profiles=catalog.All().OrderByDescending(c=>c.Tax==apiCompany?.Tax)
            .Select(c=>new ProfileCard(c,c.Tax!=apiCompany?.Tax,catalog.Has(c))).ToList();
        Cards.ItemsSource=profiles;NoProfiles.Visibility=V(profiles.Count==0);
        CompanyCount.Text=$"{profiles.Count} công ty · Mỗi MST có một kho riêng.";
    }
    void ChooseCompany(object sender,RoutedEventArgs e)=>Safe(()=>{
        var profiles=new ApiCatalog(home).All().Select(c=>(c.ToString(),(Action)(()=>NavigateProfile(c,0)))).ToList();
        profiles.Add(("Công ty & API",()=>Nav.SelectedIndex=5));
        profiles.Add(("Thêm công ty",()=>Edit(null,5)));
        Menu(sender,profiles.ToArray());
    });
    void PickCompany(object sender,RoutedEventArgs e){
        if(sender is Button {DataContext:ProfileCard card} b)NavigateProfile(card.Profile,b.Tag!=null?1:0);
    }
    void NavigateProfile(ApiCompany profile,int target){
        if(vm.Busy)return;
        if(profile==apiCompany)Nav.SelectedIndex=target;
        else Activate(profile,target);
    }
    async void Activate(ApiCompany profile,int target,SecureString? secret=null){
        if(vm.Busy){secret?.Dispose();return;}
        await Work(async ct=>{
            await UseApi(profile);
            oneTime=secret;secret=null;
            new ApiCatalog(home).Select(profile);
            Nav.SelectedIndex=target;
            return "";
        });
        secret?.Dispose();
        if(target==5&&Nav.SelectedIndex==5&&vm.Message=="")Route(5);
    }
    void AddCompany(object sender,RoutedEventArgs e)=>Edit(null,5);
    void EditCompany(object sender,RoutedEventArgs e)=>Edit(((ProfileCard)((Button)sender).DataContext).Profile,5);
    void ConfigureClick(object sender,RoutedEventArgs e){
        if(apiCompany==null&&new ApiCatalog(home).All().Count>0)Nav.SelectedIndex=5;
        else Edit(apiCompany,1);
    }
    void Edit(ApiCompany? company,int target)=>Safe(()=>{
        Scope? seed=target==1&&company==null&&Vendor=="VIETTEL"&&Scope.ValidTax(Tax.Text.Trim())?
            new(Companies.Text.Trim(),Tax.Text.Trim(),default,default):null;
        var dialog=new ApiCompanyDialog(home,company,seed,DFrom.SelectedDate,DTo.SelectedDate){Owner=this};
        Dim(true);
        try{
            if(dialog.ShowDialog()==true)Activate(dialog.Company,target,dialog.Password);
            else if(Nav.SelectedIndex==5)ProfileListView();
            else UpdateDownload();
        }finally{Dim(false);}
    });
    void OpenLegacy(object sender,RoutedEventArgs e)=>Legacy(null);
    void Legacy(bool? files){
        if(vm.Busy)return;
        var company=apiCompany;
        LeaveApi();
        if(files!=null){
            if(company!=null){
                ClearStatement();
                var match=profiles.Items.FirstOrDefault(x=>x.Tax==company.Tax&&x.Provider=="VIETTEL");
                SelectScope((match??new Scope(company.Name,company.Tax,default,default,Provider:"VIETTEL")) with{
                    From=DateOnly.FromDateTime(DFrom.SelectedDate!.Value),To=DateOnly.FromDateTime(DTo.SelectedDate!.Value),Mode=files.Value?"File":"Web"});
            }else{
                selecting=true;ModeBox.SelectedIndex=files.Value?1:0;selecting=false;SetControls();
                From.SelectedDate=DFrom.SelectedDate;To.SelectedDate=DTo.SelectedDate;
            }
        }
        Nav.SelectedIndex=-1;Route(6);Setup.ScrollToHome();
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
        if(apiCompany!=null)Method0.IsChecked=true;
        else if(LocalFiles)Method2.IsChecked=true;
        else if(Scope.ValidTax(Tax.Text.Trim()))Method1.IsChecked=true;
        else Method0.IsChecked=true;
        DownloadView.ScrollToTop();UpdateDownload();
    }
    void MethodChanged(object sender,RoutedEventArgs e)=>UpdateDownload();
    void NamingChanged(object sender,RoutedEventArgs e)=>UpdateDownload();
    void UpdateDownload(){
        if(DownloadButton==null)return;
        bool api=Method0.IsChecked==true,file=Method2.IsChecked==true;
        bool saved=apiCompany!=null&&(oneTime!=null||new ApiCatalog(home).Has(apiCompany));
        Advanced.Visibility=Configure.Visibility=Naming.Visibility=PreviewNames.Visibility=V(api);
        MethodText.Text=api?"Viettel S-Invoice · "+(saved?"Đã cấu hình":"Cần cấu hình"):file?"Bảng kê, XML hoặc ZIP":"MISA meInvoice hoặc Viettel S-Invoice · Đăng nhập thủ công";
        ConfigDot.Fill=ColorOf(api&&!saved?"#DE8424":"#08AB7D");
        string date=!api&&!file&&(apiCompany!=null||Vendor=="VIETTEL")?" ngày phát hành":" ngày lập";
        DFromLabel.Text="Từ"+date;DToLabel.Text="Đến"+date;
        DownloadTitle.Text=api?"Tải XML và PDF":file?"Nhập tệp trên máy":"Đăng nhập Web";
        StartCaption.Text=api?saved?"Tải hóa đơn":"Cấu hình API":file?"Chọn nguồn và tệp":"Mở cấu hình Web";
        CopyPath.Text=api?apiCompany?.Exports??"Chưa chọn công ty":(webStore??store)?.Root??"—";
        bool original=Naming0.IsChecked==true;
        var row=report?.Items.FirstOrDefault(x=>x.Row.Date!=default&&x.Row.Date.ToDateTime(TimeOnly.MinValue)>=DFrom.SelectedDate&&x.Row.Date.ToDateTime(TimeOnly.MinValue)<=DTo.SelectedDate)?.Row;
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
        if(Method0.IsChecked==true)RunApi(false);else Legacy(Method2.IsChecked==true);
    }
    void ProgressScreen(string company){
        Dim(true);Meter.Visibility=Visibility.Visible;Fade(Meter);
        MeterTitle.Text="Tải XML và PDF";MeterCompany.Text=company;
        CancelDownload.Visibility=Visibility.Visible;
        ShowLedger.Visibility=RetryDay.Visibility=BackDownload.Visibility=Visibility.Collapsed;
        Bar.Foreground=ColorOf("#D51E41");Bar.IsIndeterminate=true;Bar.Value=0;MeterStep.Text="Đang xác thực";MeterCounts.Text=Percent.Text="";
    }
    void DisplayProgress(ApiProbeResult result){
        int n=result.Rows.Length,done=result.Rows.Count(r=>r.Xml is not ("Chờ" or "Đang tải" or "Chưa tải")&&r.Pdf is not ("Chờ" or "Đang tải" or "Chưa tải"));
        int reused=result.Rows.Sum(r=>(r.Xml=="Có sẵn"?1:0)+(r.Pdf=="Có sẵn"?1:0));
        MeterStep.Text=result.Step.StartsWith("Hóa đơn ")?"Đang tải XML và PDF":result.Step;
        Bar.IsIndeterminate=n==0&&!result.Finished;
        Bar.Value=n==0?0:100d*done/n;
        Percent.Text=n==0?"":result.Unconfirmed.Length>0?$"{done}/{n}":Bar.Value.ToString("0")+"%";
        Bar.Foreground=ColorOf(result.Unconfirmed.Length>0?"#D77A0C":"#D51E41");
        MeterCounts.Text=n==0?"":$"Đã xử lý {done}/{n} hóa đơn · {result.Xml} XML · {result.Pdf} PDF · {result.Pairs} đủ cặp · {done-result.Pairs} thiếu · {reused} tệp có sẵn";
    }
    void CloseMeter(object sender,RoutedEventArgs e){Meter.Visibility=Visibility.Collapsed;Dim(false);}
    void MeterLedger(object sender,RoutedEventArgs e){CloseMeter(sender,e);Nav.SelectedIndex=0;}
    DateOnly? suggestedDay;
    DateOnly? suggestedStart;
    ApiSettings? suggestedFilters;
    void SuggestDay(ApiProbeResult? result,ApiSettings settings,DateOnly from,DateOnly to,bool retry){
        suggestedDay=suggestedStart=null;
        suggestedFilters=null;
        RetryDay.Visibility=Visibility.Collapsed;
        if(apiCompany==null||result==null)return;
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
        CloseMeter(sender,e);Nav.SelectedIndex=1;
        DFrom.SelectedDate=(suggestedStart??day).ToDateTime(TimeOnly.MinValue);
        DTo.SelectedDate=day.ToDateTime(TimeOnly.MinValue);
        if(suggestedFilters is {} filters){
            DInvoiceType.SelectedValue=filters.InvoiceType.ToString();
            DAdjustment.SelectedValue=filters.Adjustment.ToString();
        }
    }
    void FinishMeter(ApiProbeResult? result,string message,ApiSettings settings,DateOnly start,DateOnly end,bool retry){
        if(result!=null)DisplayProgress(result);
        bool show=result?.RunId!=null&&report?.Run.Id==result.RunId;
        MeterTitle.Text=result?.ListRejected==true?"Chưa xác nhận được danh sách":result?.Stopped!=false?"Đã dừng tải":result.Unconfirmed.Length>0?"Đã tải một phần · Chưa đủ kỳ":result.Source==0?"Kỳ không có hóa đơn":"Kết quả tải hóa đơn";
        MeterStep.Text=message;
        if(result!=null)MeterCounts.Text+=(result.Note==""?"":"\n"+result.Note);
        Bar.IsIndeterminate=false;CancelDownload.Visibility=Visibility.Collapsed;
        ShowLedger.Visibility=V(show);BackDownload.Visibility=Visibility.Visible;SuggestDay(result,settings,start,end,retry);
    }
    async void RunApi(bool retry,string? key=null){
        if(vm.Busy)return;
        var profile=apiCompany;
        if(profile==null){ConfigureClick(this,new());return;}
        var previous=retry?report?.Run:null;
        if(retry&&previous==null)return;
        try{
            var company=profile with{OriginalNames=Naming0.IsChecked==true};
            var start=previous?.Scope.From??DateOnly.FromDateTime(DFrom.SelectedDate!.Value);
            var end=previous?.Scope.To??DateOnly.FromDateTime(DTo.SelectedDate!.Value);
            var settings=previous==null?new ApiSettings(int.Parse((string)DInvoiceType.SelectedValue),int.Parse((string)DAdjustment.SelectedValue)):DB.ApiFilter(previous.Id);
            bool refresh=Recheck.IsChecked==true;
            SecureString password;
            try{password=oneTime??new ApiCatalog(home).Restore(profile);oneTime=null;}
            catch(Exception){Edit(profile,1);return;}
            using var owned=password;
            ProgressScreen(company.Name+" · MST "+company.Tax);
            ApiProbeResult? result=null;
            await Work(async ct=>{
                var progress=new Progress<ApiProbeResult>(p=>{
                    if(running&&cancel?.Token==ct&&!ct.IsCancellationRequested)DisplayProgress(p);
                });
                hideApiHistory=true;ShowReport(null);selectedBundle=null;
                var probe=new ViettelApiProbe(company.Tax);
                result=await Task.Run(()=>probe.CollectAsync(company,DB,password,start,end,settings,refresh,null,ct,previous?.Id,key,progress));
                current=result.RunId;hideApiHistory=current==null;
                return result.Step;
            },true);
            FinishMeter(result,vm.Message,settings,start,end,retry);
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
        Nav.SelectedIndex=5;
        NavigateProfile(one,1);
        if(oneTime?.Length!=secret.Length||Nav.SelectedIndex!=1||StartCaption.Text!="Tải hóa đơn")throw new Exception("one-time password on profile card");
        Nav.SelectedIndex=0;
        var stamp=new DateOnly(2026,1,15);
        var scope=new Scope(one.Name,one.Tax,stamp,stamp,Provider:"VIETTEL",Mode:"Api");
        var data=Enumerable.Range(1,56).Select(n=>{
            var row=new Row(one.Tax,"1","C26TAA",n.ToString(),stamp,"Nhóm gốc",Source:"api",Listed:new Money("VND",100,8,108,-1));
            var entry=new Entry(row,"Đã tải",Amounts:row.Listed){Buyer="Khách hàng mô phỏng "+n};
            return new CheckedRow(entry,n,"Đã xác minh","Đã vào gói","","","",""){HasPdf=n<=54};
        }).ToList();
        ShowReport(new Audit(new("sim-api",scope,DateTimeOffset.UtcNow.ToString("O"),"Cần kiểm tra",true,""),
            data,[],[],new(),new("package","","",56),true,[],56,0,0,""));
        UpdateLayout();
        if(ColFiles.Visibility!=Visibility.Visible||!Summary.Text.Contains("54/56")||filtered.Count!=56)throw new Exception("PDF column");
        SetFilter(22);if(filtered.Count!=2)throw new Exception("missing PDFs");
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
        if(!Period.Text.Contains("Chưa đủ kỳ")||!MissingButton.IsEnabled||(string)MissingButton.Content!="Tra lại cả kỳ")
            throw new Exception("partial year must allow recheck");
        ShowReport(savedReport);
        await CaptureLedger(one,secret);
        await UseApi(two);await LoadAsync();
        if(oneTime!=null||DB.Root!=two.Root||Seller.Text.Contains(one.Tax))throw new Exception("API company B");
        Nav.SelectedIndex=5;OpenLegacy(this,new());Nav.SelectedIndex=0;
        if(DB!=normal||apiCompany!=null)throw new Exception("return to Web");
    }
}
