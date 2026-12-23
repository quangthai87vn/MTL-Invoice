using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Collector;

public sealed class CollectorViewModel : INotifyPropertyChanged
{
    public string Message {get;set;}="";
    public string PathLabel {get;set;}="";
    public bool Busy {get;set;}
    public bool Idle=>!Busy;
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Notify()=>PropertyChanged?.Invoke(this,new(null));
}
record ProfileList(string Parent,List<Scope> Items);
record PastRow(string Id,string Time,Scope Scope,string State,Counts? Stats,int? Xml,int? Pdf,int? Pairs){
    public MailRun? Mail {get;init;}
    public string Direction=>Mail==null?"Đầu ra":"Đầu vào";
    public string SourceName=>Mail?.Source??Scope.Channel;
    public string Description=>Mail?.Summary??Scope.ToString();
    public string Total=>Mail?.Read.ToString()??Stats?.Expected.ToString()??"—";
    public string Period=>Mail?.Period??$"{Scope.From:dd/MM/yyyy} – {Scope.To:dd/MM/yyyy}";
    public string Outcome=>Pairs!=null&&Stats?.Expected>Pairs&&State=="Cần kiểm tra"?$"•  {Stats.Expected-Pairs} cần kiểm tra":"•  "+State;
    public string Tint=>State=="Hoàn tất"?"#E4F7F0":"#FFF3DE";
}
record PackageRow(string Id,Bundle Bundle,string Time,Scope Scope,int? Expected){
    public string Period=>$"{Scope.From:dd/MM/yyyy} – {Scope.To:dd/MM/yyyy}";
    public string Info=>$"{Scope.Provider} · {Scope.Tax} · {Time} · Gói bán ra, không nhập vào kho mua vào.";
    public string Files=>Expected==null?Bundle.Count.ToString():$"{Bundle.Count}/{Expected}";
    public string Import=>Bundle.Count==0?"Chưa có gói":"Chưa xác nhận";
    public string Tint=>Expected>0&&Expected==Bundle.Count&&Bundle.State=="Đã tạo gói"?"#E4F7F0":"#FFF3DE";
}

public partial class MainWindow : Window
{
    enum ViewId { Inbox,Sales,Download,Review,History,Packages,Companies,Web }
    ViewId here=ViewId.Sales;
    bool buyReview;
    bool IsIncoming=>here==ViewId.Inbox||here==ViewId.Review&&buyReview;
    readonly CollectorViewModel vm=new();
    readonly string home;
    readonly bool smoke;
    Store? store;
    Store DB=>store??throw new Stop("Chọn lại thư mục kho trong Cấu hình.");
    ProfileList profiles;
    IPublisher? browser;
    IPublisher Browser=>browser!=null && browser.Provider==Vendor && !LocalFiles?browser:throw new Stop("Mở đúng phiên Web của nhà cung cấp và tự đăng nhập trước.");
    CancellationTokenSource? cancel;
    bool paused,closing;
    string? current;
    Bundle? selectedBundle;
    string Config=>Path.Combine(home,"profiles.json");
    public MainWindow(bool smoke)
    {
        this.smoke=smoke;
        home=smoke?Path.Combine(Path.GetTempPath(),"collector-smoke-"+Guid.NewGuid().ToString("N")):Store.Home;
        Directory.CreateDirectory(home);
        InitializeComponent();
        DataContext=vm;InitBoard();InitIncoming();
        vm.PropertyChanged+=(_,_)=>UpdateActivity();
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-12);Width=Math.Min(Width,SystemParameters.WorkArea.Width-12);
        profiles=File.Exists(Config)?JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(Config))!:new(home,[]);
        ProviderBox.SelectionChanged+=ChangeProvider;ModeBox.SelectionChanged+=ChangeMode;
        Tax.TextChanged+=(_,_)=>{DestinationLabel();UpdateIdentityHeading();};
        Companies.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_,_)=>{if(Setup.IsVisible)Dispatcher.InvokeAsync(UpdateIdentityHeading);}),true);
        var today=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SE Asia Standard Time");
        From.SelectedDate=new DateTime(today.Year,today.Month,1);To.SelectedDate=today.Date;
        Series.ItemsSource=new[]{"Tất cả"};
        if(profiles.Items.Count>0)SelectScope(profiles.Items[0]);else SetControls();
        PickPeriod(2);Naming1.IsChecked=true;
        Go(ViewId.Sales);ShowReport(null);
        Title=$"MTL Invoice Collector C5 · {ReleaseUpdate.Current} · Viettel API r5.4.1 · Hai chiều hóa đơn";
        Loaded+=Initialize;
        if(!smoke)Closed+=FinishUpdates;
    }
    async void Initialize(object sender,RoutedEventArgs e){
        Loaded-=Initialize;
        vm.Busy=true;vm.Message="Đang đọc kho và kiểm tra XML…";vm.Notify();
        try{
            store=await Task.Run(()=>new Store(profiles.Parent));DestinationLabel();
            if(!smoke){
                if(new CompanyBook(home).Active() is {} last){
                    await UseApi(last);
                    Go(last.User==""?ViewId.Inbox:ViewId.Sales);
                }else if(profiles.Items.Count==0)Go(ViewId.Companies);
                StartSchedule();
            }
            await LoadAsync();
            vm.Message=store?.NeedsRecovery>0?$"{DB.NeedsRecovery} tệp cần kiểm tra lại trong kho.":"";
        }catch(Exception ex){vm.Message=Workflow.Message(ex);}
        vm.Busy=false;vm.Notify();
        if(closing){Close();return;}
        if(smoke) Smoke(this,EventArgs.Empty);
        else StartUpdates();
    }
    async void Smoke(object? sender,EventArgs e)
    {
        ContentRendered-=Smoke;
        try{
            if(store==null)throw new Exception();
            ShowUpdates();
            if(SheetTitle.Text!=UpdateHeading||installed||updateRequest!=null||!Title.Contains(ReleaseUpdate.Current.ToString()))
                throw new Exception("Portable update view");
            ClosePane(this,new());
            if(Environment.GetEnvironmentVariable("MTL_COLLECTOR_SMOKE_BROWSER")=="1") await Misa.Smoke();
            foreach(var i in new[]{ViewId.Inbox,ViewId.Download,ViewId.Review,ViewId.History,ViewId.Packages,ViewId.Companies,ViewId.Sales}){Go(i);UpdateLayout();}
            var old=JsonSerializer.Deserialize<Scope>("""{"Company":"Công ty mô phỏng","Tax":"0000000001-001","From":"2026-05-01","To":"2026-05-31","Series":""}""")!;
            if(old.Provider!="MISA"||old.Mode!="Web")throw new Exception();
            await TestApiCompanies(old);
            await TestInbox();
            Remember(old);
            if(ApiButton.Visibility!=Visibility.Collapsed||ModeBox.SelectedIndex!=0||ModeBox.Items.Count!=2)throw new Exception("MISA modes");
            ProviderBox.SelectedIndex=1;
            if(ApiButton.Visibility!=Visibility.Visible||ModeBox.SelectedIndex!=0)throw new Exception("Viettel API entry");
            var api=new ViettelApiDialog(old.Company,old.Tax,From.SelectedDate,To.SelectedDate){Owner=this,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
            api.Show();api.UpdateLayout();
            if(api.LoginName.Text!=old.Tax||api.StartDay.SelectedDate!=From.SelectedDate||api.EndDay.SelectedDate!=To.SelectedDate||
                api.FolderButton.IsEnabled||!api.RunButton.IsEnabled||api.Secret.SecurePassword.Length!=0)throw new Exception("API form");
            // Exercise the result grid with synthetic data only, without ever submitting the form.
            if(api.InvoiceType.SelectedValue as string!="0"||api.Adjustment.SelectedValue as string!="0")throw new Exception("API filters");
            api.InvoiceType.SelectedIndex=1;
            api.Adjustment.SelectedValue="11";
            if(api.InvoiceType.SelectedValue as string!="1"||api.Adjustment.SelectedValue as string!="11")throw new Exception("API filter codes");
            api.Adjustment.SelectedIndex=0;
            var previousPeriod=(From.SelectedDate,To.SelectedDate);
            api.EndDay.SelectedDate=new DateTime(2026,12,18);
            api.OneDayButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if(api.StartDay.SelectedDate!=api.EndDay.SelectedDate||previousPeriod!=(From.SelectedDate,To.SelectedDate)||api.EndDay.SelectedDate!=new DateTime(2026,12,18))
                throw new Exception("API day picker");
            api.Display(new ApiProbeResult("Đã xác thực · getInvoices · HTTP 400",home,null,null,0,"",[],0,true,true));
            if(!api.Empty.Text.Contains("Chưa nhận được danh sách")||!api.Status.Text.Contains("HTTP 400"))throw new Exception("API list error");
            api.StartDay.SelectedDate=api.EndDay.SelectedDate=new DateTime(2026,5,12);
            var apiRows=Enumerable.Range(1,20).Select(i=>new ApiProbeRow($"C26TAA{i:D8}","1/001","12/05/2026",
                "Khách hàng mô phỏng","0000000003","108.000 VND","Mở XML",i<=2?"Lỗi":"Mở PDF",
                i<=2?"PDF · Dữ liệu thử không hợp lệ":"","test.xml",i<=2?null:"test.pdf")).ToArray();
            api.Display(new ApiProbeResult("Đã kiểm tra xong. Xem lý do tại các dòng thiếu tệp.",home,20,20,0,"",apiRows,40,true,false));
            api.UpdateLayout();
            if(api.Results.Items.Count!=20||!api.Summary.Text.Contains("18/20")||!api.Summary.Text.Contains("2 thiếu PDF"))throw new Exception("API results");
            var content=(FrameworkElement)api.Content;
            var shot=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
            shot.Render(content);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot));
            using(var stream=File.Create(Path.Combine(home,"viettel-api.png")))encoder.Save(stream);
            api.Close();
            ModeBox.SelectedIndex=1;FormBox.Text="1";
            if(ApiButton.Visibility!=Visibility.Visible)throw new Exception("Viettel file mode");
            var scope=ReadScope();
            Remember(scope);
            ProviderBox.SelectedIndex=0;
            if(ReadScope()!=old||profiles.Items[0]!=old)throw new Exception();
            Remember(old);
            if(JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(Config))!.Items[0]!=old)throw new Exception();
            ProviderBox.SelectedIndex=1;
            if(ReadScope()!=scope||!LocalFiles||scope.Provider!="VIETTEL"||profiles.Items.Count!=2)throw new Exception();
            // The main download screen must not inherit a Web/file profile or its output folder.
            foreach(int mode in new[]{0,1}){
                ModeBox.SelectedIndex=mode;
                NewClick(this,new());UpdateLayout();
                if(!DownloadView.IsVisible||Setup.IsVisible||!Configure.IsVisible||!Advanced.IsVisible||
                    !Naming1.IsVisible||StartCaption.Text!="Cấu hình API"||DownloadTax.IsVisible||
                    CopyPath.Text!="Chọn công ty để xem thư mục"||ModeBox.SelectedIndex!=mode)
                    throw new Exception("API download after legacy mode "+mode);
                DownloadClick(this,new());
                if(here!=ViewId.Companies||vm.Busy||ModeBox.SelectedIndex!=mode)throw new Exception("choose API company before download");
            }
            Go(ViewId.Sales);
            string? sample=Environment.GetEnvironmentVariable("MTL_COLLECTOR_SMOKE_SAMPLE");
            if(!string.IsNullOrEmpty(sample)){
                var map=new Mapping(this,new Statements(Path.Combine(sample,"bang-ke.csv")),scope,true);
                if(map.ShowDialog()!=true||map.Rows.Length!=10)throw new Exception();
                var test=DB.Import(scope,[Path.Combine(sample,"01-lan-dau.zip")],map.Rows,false,default);
                current=test.Id;await LoadAsync();
                if(report?.Good!=7||report.Repeated!=1||report.Items.Count!=10)throw new Exception();
                OpenDetail(report.Items.First(x=>x.Entry.Ready));ClosePane(this,new());
                await TestSwitch(scope,sample);
                await TestBoard(sample);
                foreach(var i in new[]{ViewId.Inbox,ViewId.Download,ViewId.Review,ViewId.History,ViewId.Packages,ViewId.Companies,ViewId.Sales}){Go(i);UpdateLayout();}
                SetControls();
            }
            vm.Notify();
            await Task.Delay(300);
            var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var f=File.Create(Path.Combine(home,"start.png"));png.Save(f);
            Application.Current.Shutdown(0);
        }catch(Exception ex){
            File.WriteAllText(Path.Combine(home,"smoke-error.txt"),ex.ToString());Application.Current.Shutdown(4);
        }
    }
    void SelectScope(Scope s){
        selecting=true;
        ProviderBox.SelectedIndex=s.Provider=="VIETTEL"?1:0;
        ModeBox.SelectedIndex=s.Mode=="File"?1:0;
        Companies.ItemsSource=profiles.Items.Where(x=>x.Provider==s.Provider).ToList();
        Companies.SelectedItem=profiles.Items.FirstOrDefault(x=>x.Provider==s.Provider&&x.Tax==s.Tax);
        Companies.Text=s.Company;Tax.Text=s.Tax;FormBox.Text=s.Form;PortalBox.Text=s.Portal;
        From.SelectedDate=s.From.ToDateTime(TimeOnly.MinValue);To.SelectedDate=s.To.ToDateTime(TimeOnly.MinValue);
        Series.Text=s.Series==""?"Tất cả":s.Series;
        selecting=false;SetControls();
    }
    void ProfileSelected(object sender,SelectionChangedEventArgs e){
        if(!selecting && Companies.SelectedItem is Scope s && Series!=null){ClearStatement();SelectScope(s);current=null;if(store!=null&&!smoke)LoadData();}
    }
    Scope ReadScope(){
        if(From.SelectedDate==null||To.SelectedDate==null)throw new Stop("Chọn đủ hai ngày lọc.");
        string series=Series.Text.Trim().ToUpperInvariant();
        var s=new Scope(Companies.Text.Trim(),Tax.Text.Trim(),DateOnly.FromDateTime(From.SelectedDate.Value),
            DateOnly.FromDateTime(To.SelectedDate.Value),series=="TẤT CẢ"?"":series,Vendor,LocalFiles?"File":"Web",FormBox.Text.Trim(),Vendor=="VIETTEL"?PortalBox.Text.Trim():"");
        s.Validate();return s;
    }
    void Persist(ProfileList? value=null){
        var tmp=Config+".part";File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(value??profiles));File.Move(tmp,Config,true);
    }
    void Remember(Scope s){
        int pos=profiles.Items.FindIndex(x=>x.Provider==s.Provider);
        profiles.Items.RemoveAll(x=>x.Tax==s.Tax&&x.Provider==s.Provider);
        profiles.Items.Insert(pos<0?profiles.Items.Count:pos,s);
        Persist();SelectScope(s);
    }
    void SaveProfile(object sender,RoutedEventArgs e)=>Safe(()=>{Remember(ReadScope());current=null;LoadData();vm.Message="Đã lưu hồ sơ trên máy.";});
    void Safe(Action action){
        if(vm.Busy)return;
        try{action();}catch(Exception ex){vm.Message=Workflow.Message(ex);}vm.Notify();
    }
    async void Folder(object sender,RoutedEventArgs e){
        if(vm.Busy)return;
        var dialog=new OpenFolderDialog{Title="Chọn thư mục cha hoặc kho MTL-Collector-Store có sẵn"};
        if(dialog.ShowDialog()!=true)return;
        await Work(_=>SwitchStore(dialog.FolderName));
    }
    void DestinationLabel(){
        vm.PathLabel=store?.Root??"";
        var tax=Tax.Text.Trim();
        var path=Path.Combine(vm.PathLabel,Vendor,Scope.ValidTax(tax)?tax:"[MST]","[năm]","[tháng]","XML");
        XmlDestination.Text=store==null?"Chưa mở kho.":$"XML theo ngày lập sẽ lưu tại {path}";
    }
    async Task<string> SwitchStore(string selected){
        var parent=Store.SelectedParent(selected);
        if(store!=null&&Path.Combine(parent,Store.DirectoryName).Equals(DB.Root,StringComparison.OrdinalIgnoreCase))
            return "Đang dùng kho này.";
        var updated=profiles with{Parent=parent};
        var next=await Task.Run(()=>new Store(parent));
        // Keep the old DB and selection together if Windows cannot save the new path.
        try{Persist(updated);}catch{next.Dispose();throw;}
        var old=store;
        store=next;profiles=updated;current=null;selectedBundle=null;
        old?.Dispose();ClearStatement();ShowReport(null);DestinationLabel();
        return "Đã chuyển kho. Các lượt tiếp theo chỉ lưu vào kho vừa chọn. Tệp và lịch sử kho cũ vẫn ở chỗ cũ.";
    }
    static string Time(string iso)=>iso==""?"—":DateTimeOffset.Parse(iso).ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm:ss");
    async Task LoadAsync(){
        if(store==null){MergeHistory([]);return;}
        var runs=DB.History();var stats=DB.Snapshots();
        var counts=apiCompany==null?null:DB.ApiHistoryCounts();
        MergeHistory(runs.Select(x=>{
            var snapshot=stats.GetValueOrDefault(x.Id);
            var files=counts?.GetValueOrDefault(x.Id);
            return new PastRow(x.Id,Time(x.Started)[..16],x.Scope,x.State,snapshot,
                files?.Xml??(snapshot?.New+snapshot?.Existing),files?.Pdf,files?.Complete);
        }).ToArray());
        Exports.ItemsSource=runs.SelectMany(r=>DB.Bundles(r.Id).Select(b=>new PackageRow(r.Id,b,Time(b.Time),r.Scope,stats.GetValueOrDefault(r.Id)?.Expected))).ToArray();
        var candidate=runs.FirstOrDefault(x=>x.Id==current);
        if(candidate==null||!IsActiveRun(candidate))
            candidate=runs.FirstOrDefault(IsActiveRun);
        current=candidate?.Id;
        if(selectedBundle!=null&&DB.Bundles(current??"").All(b=>b.Folder!=selectedBundle.Folder))selectedBundle=null;
        var a=candidate==null||hideApiHistory?null:await Task.Run(()=>DB.AuditRun(candidate,selectedBundle));
        if(apiCompany==null){var symbol=Series.Text;Series.ItemsSource=new[]{"Tất cả"}.Concat(a?.Items.Select(x=>x.Row.Series).Distinct()??[]).ToList();Series.Text=symbol;}
        ShowReport(a);
    }
    async void LoadData(){
        if(store==null||vm.Busy)return;
        vm.Busy=true;vm.Notify();
        try{await LoadAsync();}catch(Exception ex){ShowReport(null);vm.Message=Workflow.Message(ex);}
        finally{vm.Busy=false;vm.Notify();if(closing)Close();}
    }
    void Navigate(object sender,SelectionChangedEventArgs e){
        if(e.OriginalSource==Nav&&Setup!=null&&Enum.TryParse<ViewId>(Nav.SelectedValue as string,out var id))Route(id);
    }
    void Go(ViewId id){
        if(id is ViewId.Download or ViewId.Web){Nav.SelectedItem=null;Route(id);}
        else if((string?)Nav.SelectedValue==id.ToString())Route(id);
        else Nav.SelectedValue=id.ToString();
    }
    void ReviewDirection(object sender,RoutedEventArgs e){
        buyReview=sender==ReviewBuy;
        Route(ViewId.Review);
    }
    void Route(ViewId id){
        Choices.IsOpen=false;
        if(id==ViewId.Review&&here!=id)buyReview=here==ViewId.Inbox||activeCompany?.User=="";
        here=id;
        TitleText.Text=id switch {ViewId.Inbox=>"Hóa đơn đầu vào",ViewId.Download=>"Tải hóa đơn",ViewId.Review=>"Cần kiểm tra",ViewId.History=>"Lịch sử thu thập",ViewId.Packages=>"Gói XML bán ra",ViewId.Companies=>"Công ty & kết nối",ViewId.Web=>"Web và tệp",_=>"Hóa đơn đầu ra"};
        bool board=id==ViewId.Sales||id==ViewId.Review&&!buyReview;
        BuyHost.Visibility=BuyScan.Visibility=V(IsIncoming);
        BuyExcel.Visibility=MailPeriod.Visibility=V(id==ViewId.Inbox);
        ReviewTabs.Visibility=V(id==ViewId.Review);
        Stats.Visibility=V(id==ViewId.Sales);TablePanel.Visibility=SalesButton.Visibility=V(board);
        NewRun.Visibility=V(id is ViewId.Sales or ViewId.History or ViewId.Packages or ViewId.Web);
        MissingButton.Visibility=V(id==ViewId.Review&&!buyReview);
        NewProfile.Visibility=CompaniesView.Visibility=V(id==ViewId.Companies);
        HistoryPanel.Visibility=V(id is ViewId.History or ViewId.Packages);
        PackagesView.Visibility=V(id==ViewId.Packages);Past.Visibility=V(id==ViewId.History);
        Setup.Visibility=V(id==ViewId.Web);Period.Visibility=V(id==ViewId.Sales);
        CompanyCount.Visibility=V(id is ViewId.History or ViewId.Packages or ViewId.Companies);
        if(id is ViewId.History or ViewId.Packages)CompanyCount.Text=Company.Text;
        ToHistory.Visibility=DownloadView.Visibility=V(id==ViewId.Download);
        if(board)ApplyFilter();
        BookVisibility();
        if(!vm.Busy){vm.Message="";vm.Notify();}
        UpdateIdentityHeading();
        try{
            SyncCounts();
            if(IsIncoming)DisplayIncoming();
            if(id==ViewId.Companies)ProfileListView();
            if(id==ViewId.Download)PrepareDownload();
        }catch(Exception ex){vm.Message=Workflow.Message(ex);vm.Notify();}
    }
    void NewClick(object sender,RoutedEventArgs e)=>Go(ViewId.Download);
    void GoLedger(object sender,RoutedEventArgs e)=>Go(ViewId.Sales);
    void GoHistory(object sender,RoutedEventArgs e)=>Go(ViewId.History);
    void UpdateActivity(){
        Activity.Visibility=V(vm.Message!=""&&Meter.Visibility!=Visibility.Visible);
        Alert.Text=vm.Message;
        MailProgress.Visibility=V(vm.Busy&&mailWorking);
        Pause.Visibility=V(vm.Busy&&running);CancelButton.Visibility=V(vm.Busy&&(running||syncing||checkingSeller||mailWorking));
        Dismiss.Visibility=V(!vm.Busy);
    }
    bool running,checkingSeller;
    void DismissClick(object sender,RoutedEventArgs e){vm.Message="";vm.Notify();}
    void RefreshAudit(object sender,RoutedEventArgs e){vm.Message="";LoadData();}
    void OptionChanged(object sender,RoutedEventArgs e){
        if(StartButton==null)return;
        bool list=ListOnly.IsChecked==true&&!LocalFiles;
        StartButton.Content=list?"Lập danh sách":"Thu thập XML";
        Force.IsEnabled=OnlyNew.IsEnabled=!list;
    }
    void CheckBundle(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(sender is Button {DataContext:PackageRow selected})Exports.SelectedItem=selected;
        if(Exports.SelectedItem is not PackageRow row)throw new Stop("Chọn gói để đối chiếu.");
        var r=DB.Get(row.Id);if(apiCompany==null){ClearStatement();SelectScope(r.Scope);}hideApiHistory=false;current=r.Id;selectedBundle=row.Bundle;
        Go(ViewId.Sales);LoadData();
    });
    void PickRun(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(sender is Button {DataContext:PastRow selected})Runs.SelectedItem=selected;
        if(Runs.SelectedItem is not PastRow past)throw new Stop("Chọn một lần thu thập.");
        if(past.Mail!=null){ShowMailHistory(past.Mail);return;}
        if(apiCompany==null){ClearStatement();SelectScope(past.Scope);}hideApiHistory=false;current=past.Id;selectedBundle=null;Go(ViewId.Sales);LoadData();
        vm.Message="Đã mở lần "+past.Time+(apiCompany!=null?" · "+past.State:LocalFiles?". Chọn Bổ sung XML / ZIP hoặc chuyển sang Đăng nhập Web.":". Tiếp tục sẽ lập lại danh sách và đối chiếu từng khóa.");
    });
    static void Explore(string path){
        if(!Directory.Exists(path))throw new Stop("Không tìm thấy thư mục.");
        Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={path}});
    }
    void OpenFolder(object sender,RoutedEventArgs e)=>Safe(()=>Explore(DB.Root));
    string XmlFolder(){
        // For several months open their common year, or the seller folder across years.
        var folders=report?.Items.Where(i=>i.Entry.Path.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))
            .Select(i=>Path.GetDirectoryName(i.Entry.Path)!).Distinct(StringComparer.OrdinalIgnoreCase).ToList()??[];
        if(folders.Count==0)throw new Stop("Lượt này chưa có XML trong kho đang chọn. Kiểm tra đường dẫn ở Thu thập mới.");
        var common=folders[0];
        while(!string.IsNullOrEmpty(common)){
            if(folders.All(d=>d.Equals(common,StringComparison.OrdinalIgnoreCase)||
                d.StartsWith(common+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))return DB.Full(common);
            common=Path.GetDirectoryName(common);
        }
        return DB.Root;
    }
    void OpenXml(object sender,RoutedEventArgs e)=>Safe(()=>Explore(XmlFolder()));
    void OpenPackage(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(sender is Button {DataContext:PackageRow selected})Exports.SelectedItem=selected;
        if(Exports.SelectedItem is not PackageRow row)throw new Stop("Chọn gói cần mở.");
        Explore(DB.Full(row.Bundle.Folder));
    });
    async Task Work(Func<CancellationToken,Task<string>> action,bool latest=false)
    {
        if(vm.Busy)return;
        running=latest;paused=false;using var control=new CancellationTokenSource();cancel=control;vm.Busy=true;vm.Message="Đang chuẩn bị…";vm.Notify();
        try{vm.Message=await action(control.Token);}
        catch(Exception ex){vm.Message=paused?"Đã tạm dừng. Nhấn Tiếp tục để kiểm tra lại danh sách.":Workflow.Message(ex);}
        finally{
            cancel=null;running=false;
            try{if(latest && store!=null&&apiCompany==null)current=DB.History().FirstOrDefault(IsActiveRun)?.Id;if(latest)selectedBundle=null;await LoadAsync();}
            catch(Exception ex){ShowReport(null);vm.Message=Workflow.Message(ex);}
            vm.Busy=false;vm.Notify();if(closing)Close();
        }
    }
    async void Login(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var scope=ReadScope();if(scope.Provider=="VIETTEL")Publisher.Validate(scope.Portal);Remember(scope);
        if(browser!=null)await browser.DisposeAsync();
        browser=null;
        browser=scope.Provider=="VIETTEL"?await Viettel.Open(scope.Portal):await Misa.Open();
        if(scope.Provider=="VIETTEL")return "Tự đăng nhập S-Invoice và mở Hóa đơn đã phát hành. Hiện tên doanh nghiệp và MST. Nên kiểm tra danh sách trước.";
        return "Tự đăng nhập MISA, mở Hóa đơn rồi kiểm tra MST. Không nhập mật khẩu vào Collector.";
    });
    async void VerifyCompany(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var s=ReadScope();
        if(Browser is Viettel viettel){
            checkingSeller=true;
            try{
                vm.Message="Đang chờ Viettel hiển thị đơn vị và MST (tối đa 20 giây). Giữ mở Hóa đơn đã phát hành.";
                vm.Notify();
                await viettel.WaitForSeller(s,true,ct);
            }finally{checkingSeller=false;}
        }else await Browser.Guard(s,true);
        return $"Đã xác minh {s.Tax} · {Browser.Company}.";
    });
    async void CloseBrowser(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(browser!=null)await browser.DisposeAsync();browser=null;return "Đã đóng phiên Web.";
    });
    void Interrupt(object sender,RoutedEventArgs e){
        paused=sender==Pause;cancel?.Cancel();vm.Message="Đang dừng ở bước an toàn…";vm.Notify();
    }
    void Start(object sender,RoutedEventArgs e)=>Collect(false);
    void Resume(object sender,RoutedEventArgs e){if(apiCompany!=null)RunApi(true);else Collect(true);}
    void Retry(CheckedRow item){
        if(report==null)return;
        if(apiCompany!=null){RunApi(true,item.Row.Key);return;}
        SelectScope(report.Run.Scope);
        if(LocalFiles){ImportFiles(this,new());return;}
        Collect(true,item.Row.Key);
    }
    async void Collect(bool resume,string? single=null)=>await Work(async ct=>{
        if(resume&&report!=null){
            ClearStatement();
            var retry=report.Run.Scope;
            if(retry.Mode=="File"&&!LocalFiles)retry=retry with {Mode="Web",Portal=PortalBox.Text.Trim()};
            SelectScope(retry);ListOnly.IsChecked=report.Inventory;OnlyNew.IsChecked=report.Options.NewOnly;
        }
        var s=ReadScope();var store=DB;var m=Browser;var prev=current;
        if(resume&&(prev==null||!store.Get(prev).Scope.SamePeriod(s)))throw new Stop("Mở đúng lần thu thập trong Lịch sử để tiếp tục.");
        Remember(s);
        var listOnly=ListOnly.IsChecked==true;
        var opt=new Options(listOnly,!listOnly&&!resume&&Force.IsChecked==true,!listOnly&&OnlyNew.IsChecked==true,single);
        Go(ViewId.Sales);ShowReport(null);
        var live=new Dictionary<string,CheckedRow>();
        var flow=new Workflow(store,m,msg=>Dispatcher.InvokeAsync(()=>{if(running){vm.Message=s.Tax+" · "+msg;vm.Notify();}}),
            (r,entries,status)=>Dispatcher.InvokeAsync(()=>{
                if(!running||entries.Length==0)return;
                foreach(var row in entries){
                    int position=live.GetValueOrDefault(row.Row.Key)?.Position??live.Count+1;
                    string result=status!=""?status:row.Ready?"Đã xác minh":row.Status=="Thiếu"&&row.Hash==""?"Lỗi tải":"Cần kiểm tra";
                    live[row.Row.Key]=new CheckedRow(row,position,result,"Chưa kiểm tra ZIP","","","",""){Facts=TaxFacts.Resolve(r,row,(null,0),row.Status=="Đã tải",r.Started)};
                }
                var active=live[entries[^1].Row.Key];
                page=(active.Position-1)/size+1;
                ShowReport(new Audit(r,live.Values.ToList(),[],[],opt,null,false,[],0,0,0,""));
                if(Results.Items.OfType<DisplayRow>().FirstOrDefault(x=>x.Source==active) is DisplayRow display)Results.ScrollIntoView(display);
            }));
        var run=await Task.Run(()=>flow.Collect(s,opt,resume?prev:null,ct));
        current=run.Id;
        var b=DB.Bundles(run.Id).FirstOrDefault();
        return b==null?"Đã kiểm tra danh sách. Chưa tải XML.":$"{b.State} · {b.Count} XML. Xem Gói XML bán ra để mở thư mục.";
    },true);
    async void ImportFiles(object sender,RoutedEventArgs e){
        var picker=new OpenFileDialog{Multiselect=true,Filter="XML, PDF và ZIP|*.xml;*.pdf;*.zip"};
        if(picker.ShowDialog()!=true)return;
        await Work(async ct=>{
            var s=ReadScope();var db=DB;var files=picker.FileNames;var only=OnlyNew.IsChecked==true;
            if(statement!=null&&!statementScope!.SamePeriod(s))throw new Stop("Phạm vi đã đổi. Chọn lại hoặc bỏ bảng kê.");
            var prior=current==null?null:db.Get(current);
            Row[]? expected=statement;
            if(expected==null&&!ignorePrior&&prior!=null&&prior.Scope.SamePeriod(s)&&prior.Complete){
                var old=db.Rows(prior.Id);
                if(old.Count>0 && MessageBox.Show(this,$"Dùng lại {old.Count} khóa từ lần {Time(prior.Started)} để đối chiếu? Chọn Không để chỉ đọc tệp.",
                    "Danh sách đã lưu",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)expected=old.ToArray();
            }
            Remember(s);
            Go(ViewId.Sales);ShowReport(null);
            var run=await Task.Run(()=>db.Import(s,files,expected,only,ct));
            current=run.Id;
            return run.Note+" · "+db.Bundles(run.Id).First().State;
        },true);
    }
    async void Repack(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var id=current??throw new Stop("Chọn lần thu thập trong Lịch sử.");
        var only=sender is bool chosen?chosen:report?.Options.NewOnly??false;selectedBundle=null;
        await Task.Run(()=>Packages.Create(DB,id,only,ct));
        return DB.Bundles(id).First().State+". Mở mục Gói XML bán ra để xem.";
    });
    async void VerifyPackage(object sender,RoutedEventArgs e){
        var pick=new OpenFolderDialog{Title="Thư mục chứa manifest.json và các ZIP"};
        if(pick.ShowDialog()!=true)return;
        await Work(async ct=>{
            int n=await Task.Run(()=>Packages.Verify(pick.FolderName,ct));
            return $"Đã đối chiếu {n} XML với bảng kê. Chưa kiểm tra chữ ký số.";
        });
    }
    bool allowClose;
    async void OnClosing(object? sender,CancelEventArgs e){
        schedule.Stop();
        updateTimer.Stop();
        updateRequest?.Cancel();
        if(allowClose)return;
        if(vm.Busy){closing=true;cancel?.Cancel();e.Cancel=true;return;}
        ResetOtherMonths();oneTime?.Dispose();webStore?.Dispose();webStore=null;
        if(browser!=null){
            e.Cancel=true;allowClose=true;IsEnabled=false;await Task.Yield();
            await browser.DisposeAsync();store?.Dispose();Close();
        }else store?.Dispose();
    }
}
