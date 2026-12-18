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
    public string Subtitle {get;set;}="Hóa đơn bán ra  ·  MISA meInvoice";
    public string Message {get;set;}="Nhập hồ sơ và kỳ lập, sau đó mở MISA để tự đăng nhập.";
    public string PathLabel {get;set;}="";
    public string Current {get;set;}="Chưa chọn lần thu thập.";
    public bool Busy {get;set;}
    public Visibility BusyVisibility=>Busy?Visibility.Visible:Visibility.Collapsed;
    public bool Idle=>!Busy;
    public string ExpectedLabel {get;set;}="Danh sách kỳ vọng";
    public int Expected {get;set;}
    public string Got {get;set;}="0  /  0";
    public string Holds {get;set;}="0  /  0";
    public int Dup {get;set;}
    public List<Entry> VisibleRows {get;set;}=[];
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Notify()=>PropertyChanged?.Invoke(this,new(null));
}
record ProfileList(string Parent,List<Scope> Items);
record PastRow(string Id,string Time,Scope Scope,string State,Counts? Stats);
record PackageRow(string Time,string Tax,string State,int N,string Folder,string Import);

public partial class MainWindow : Window
{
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
    List<Entry> all=[];
    string Config=>Path.Combine(home,"profiles.json");
    public MainWindow(bool smoke)
    {
        this.smoke=smoke;
        home=smoke?Path.Combine(Path.GetTempPath(),"collector-smoke-"+Guid.NewGuid().ToString("N")):Store.Home;
        Directory.CreateDirectory(home);
        InitializeComponent();
        DataContext=vm;
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-12);Width=Math.Min(Width,SystemParameters.WorkArea.Width-12);
        profiles=File.Exists(Config)?JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(Config))!:new(home,[]);
        ProviderBox.SelectionChanged+=ChangeProvider;ModeBox.SelectionChanged+=ChangeMode;
        var today=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"SE Asia Standard Time");
        From.SelectedDate=new DateTime(today.Year,today.Month,1);To.SelectedDate=today.Date;
        Series.ItemsSource=new[]{"Tất cả"};
        if(profiles.Items.Count>0)SelectScope(profiles.Items[0]);else SetControls();
        FilterBox.ItemsSource=new[]{"Tất cả kết quả","Thiếu","Cần kiểm tra","Xung đột","Cách ly","Đã có","Đã tải","Tệp kèm"};
        FilterBox.SelectedIndex=0;
        try{store=new(profiles.Parent);vm.PathLabel=DB.Root;LoadData();
            if(DB.NeedsRecovery>0)vm.Message=$"{DB.NeedsRecovery} tệp thiếu, đang ghi dở hoặc cần đối chiếu lại. Mở Lịch sử và tiếp tục.";
        }
        catch(Exception ex){vm.Message=Workflow.Message(ex);}
        Nav.SelectedIndex=0;
        if(smoke)ContentRendered+=Smoke;
    }
    async void Smoke(object? sender,EventArgs e)
    {
        ContentRendered-=Smoke;
        try{
            if(store==null)throw new Exception();
            if(Environment.GetEnvironmentVariable("MTL_COLLECTOR_SMOKE_BROWSER")=="1") await Misa.Smoke();
            foreach(int i in new[]{1,2,3,4,0}){Nav.SelectedIndex=i;UpdateLayout();}
            var old=JsonSerializer.Deserialize<Scope>("""{"Company":"Công ty mô phỏng","Tax":"0000000001-001","From":"2026-05-01","To":"2026-05-31","Series":""}""")!;
            if(old.Provider!="MISA"||old.Mode!="Web")throw new Exception();
            Remember(old);
            ProviderBox.SelectedIndex=1;ModeBox.SelectedIndex=1;FormBox.Text="1";
            var scope=ReadScope();
            Remember(scope);
            ProviderBox.SelectedIndex=0;
            if(ReadScope()!=old||profiles.Items[0]!=old)throw new Exception();
            Remember(old);
            if(JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(Config))!.Items[0]!=old)throw new Exception();
            ProviderBox.SelectedIndex=1;
            if(ReadScope()!=scope||!LocalFiles||scope.Provider!="VIETTEL"||profiles.Items.Count!=2)throw new Exception();
            string? sample=Environment.GetEnvironmentVariable("MTL_COLLECTOR_SMOKE_SAMPLE");
            if(!string.IsNullOrEmpty(sample)){
                var map=new Mapping(this,new Statements(Path.Combine(sample,"bang-ke.csv")),scope,true);
                if(map.ShowDialog()!=true||map.Rows.Length!=10)throw new Exception();
                var test=DB.Import(scope,[Path.Combine(sample,"01-lan-dau.zip")],map.Rows,false,default);
                current=test.Id;LoadData();
                if(all.Count(x=>x.Ready)!=7||vm.Dup!=1||vm.Expected!=10)throw new Exception();
                Results.SelectedItem=all.First(x=>x.Ready);InspectRow(this,new());
                foreach(int i in new[]{1,2,3,4,0}){Nav.SelectedIndex=i;UpdateLayout();}
                vm.Message=test.Note;statement=map.Rows;statementScope=scope;StatementButton.Content="Bảng kê · 10 khóa…";SetControls();
            }
            vm.Notify();
            await Task.Delay(300);
            var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var f=File.Create(Path.Combine(home,"start.png"));png.Save(f);
            Application.Current.Shutdown(0);
        }catch(Exception ex){
            File.WriteAllText(Path.Combine(home,"smoke-error.txt"),ex.GetType().Name+" "+ex.StackTrace);Application.Current.Shutdown(4);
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
        if(!selecting && Companies.SelectedItem is Scope s && Series!=null){ClearStatement();SelectScope(s);current=null;if(store!=null)LoadData();}
    }
    Scope ReadScope(){
        if(From.SelectedDate==null||To.SelectedDate==null)throw new Stop("Chọn đủ hai ngày lập.");
        string series=Series.Text.Trim().ToUpperInvariant();
        var s=new Scope(Companies.Text.Trim(),Tax.Text.Trim(),DateOnly.FromDateTime(From.SelectedDate.Value),
            DateOnly.FromDateTime(To.SelectedDate.Value),series=="TẤT CẢ"?"":series,Vendor,LocalFiles?"File":"Web",FormBox.Text.Trim(),Vendor=="VIETTEL"?PortalBox.Text.Trim():"");
        s.Validate();return s;
    }
    void Persist(){
        var tmp=Config+".part";File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(profiles));File.Move(tmp,Config,true);
    }
    void Remember(Scope s){
        int pos=profiles.Items.FindIndex(x=>x.Provider==s.Provider);
        profiles.Items.RemoveAll(x=>x.Tax==s.Tax&&x.Provider==s.Provider);
        profiles.Items.Insert(pos<0?profiles.Items.Count:pos,s);
        Persist();SelectScope(s);
    }
    void SaveProfile(object sender,RoutedEventArgs e)=>Safe(()=>{Remember(ReadScope());vm.Message="Đã lưu hồ sơ trên máy.";});
    void Safe(Action action){
        if(vm.Busy)return;
        try{action();}catch(Exception ex){vm.Message=Workflow.Message(ex);}vm.Notify();
    }
    void Folder(object sender,RoutedEventArgs e)=>Safe(()=>{
        var dialog=new OpenFolderDialog{Title="Chọn nơi tạo thư mục MTL-Collector-Store"};
        if(dialog.ShowDialog()!=true)return;
        string parent=dialog.FolderName;
        if(Path.GetFileName(parent)=="MTL-Collector-Store")parent=Path.GetDirectoryName(parent)!;
        if(Path.GetFullPath(parent).Equals(Path.GetFullPath(profiles.Parent),StringComparison.OrdinalIgnoreCase)&&store!=null)return;
        var next=new Store(parent);ClearStatement();store?.Dispose();store=next;current=null;profiles=profiles with{Parent=parent};
        Persist();vm.PathLabel=next.Root;LoadData();vm.Message="Đã mở kho riêng. Dữ liệu kho cũ giữ nguyên.";
    });
    static string Time(string iso)=>DateTimeOffset.Parse(iso).ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    void LoadData(){
        if(store==null)return;
        var runs=DB.History();var stats=DB.Snapshots();
        Runs.ItemsSource=runs.Select(x=>new PastRow(x.Id,Time(x.Started),x.Scope,x.State,stats.GetValueOrDefault(x.Id))).ToArray();
        Exports.ItemsSource=runs.SelectMany(r=>DB.Bundles(r.Id).Select(b=>new PackageRow(Time(b.Time),r.Scope.Provider+" · "+r.Scope.Tax,b.State,b.Count,b.Folder,b.Count==0?"Chưa có gói":Packages.Wait))).ToArray();
        current??=runs.FirstOrDefault(x=>x.Scope.Tax==Tax.Text&&x.Scope.Provider==Vendor)?.Id;
        var run=runs.FirstOrDefault(r=>r.Id==current);
        all=run==null?[]:DB.PreviewRows(run);
        vm.ExpectedLabel=run is {Complete:false}?"Khóa ghi nhận":"Danh sách kỳ vọng";
        vm.Expected=all.Count;
        vm.Got=$"{all.Count(x=>x.Status=="Đã tải")}  /  {all.Count(x=>x.Status=="Đã có")}";
        var receipts=run==null?[]:DB.Receipts(run.Id);
        vm.Dup=receipts.Count(x=>x.Reason=="Trùng SHA-256");
        if(run!=null)all.AddRange(receipts.Where(x=>x.Key==""&&x.Reason!=""&&x.Reason!="Gói gốc có tệp kèm").Select(x=>new Entry(
            new Row(run.Scope.Tax,"","","—",default),Store.IsExtra(x)?"Tệp kèm":"Cách ly",x.Reason,x.Hash)));
        vm.Holds=$"{all.Count(x=>x.Status=="Thiếu")}  /  {all.Count(x=>!x.Ready && x.Status!="Thiếu" && x.Status!="Tệp kèm")}";
        vm.Current=run==null?"Chưa chọn lần thu thập.":$"{run.Scope}  ·  {run.State}  ·  {run.Note}";
        var symbol=Series.Text; Series.ItemsSource=new[]{"Tất cả"}.Concat(all.Select(x=>x.Symbol).Where(x=>x!="").Distinct()).ToList();Series.Text=symbol;
        ApplyFilter();
    }
    void ApplyFilter(){
        if(Nav==null||FilterBox==null||Empty==null)return;
        bool review=Nav.SelectedIndex==2;
        vm.VisibleRows=all.Where(r=>(!review||!r.Ready)&&(FilterBox.SelectedIndex<=0||r.Status==FilterBox.SelectedItem?.ToString())).ToList();
        Empty.Visibility=vm.VisibleRows.Count==0&&(Nav.SelectedIndex is 0 or 2)?Visibility.Visible:Visibility.Collapsed;
        EmptyText.Text=all.Count==0?"Kết quả sẽ hiển thị tại đây sau khi lập danh sách.":"Không có mục khớp bộ lọc.";
        vm.Notify();
    }
    void FilterRows(object sender,SelectionChangedEventArgs e)=>ApplyFilter();
    void Navigate(object sender,SelectionChangedEventArgs e){
        int i=Nav.SelectedIndex;if(i<0||Settings==null)return;
        TitleText.Text=((ListBoxItem)Nav.SelectedItem).Content.ToString();
        void Show(UIElement el,bool visible)=>el.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        Show(Settings,i is 0 or 4);Show(OptionsBar,i==0);Show(Actions,i==0);Show(Tools,i is 0 or 2);
        Show(Stats,i is 0 or 2);Show(Results,i is 0 or 2);Show(Past,i==1);Show(PackagesView,i==3);Show(Help,i==4);
        ProgressArea.Margin=new Thickness(0,0,0,i is 0 or 2?0:14);
        vm.Subtitle=new[]{"Tải XML từ phân hệ Phát hành hóa đơn","Chọn một lần thu thập để xem hoặc tiếp tục","Các ngoại lệ của lần đang chọn","Gói bán ra và bảng kê đã tạo trên máy","Hồ sơ doanh nghiệp và phiên trình duyệt"}[i];
        FilterBox.SelectedIndex=0;ApplyFilter();
    }
    void ShowReason(object sender,SelectionChangedEventArgs e){
        if(Results.SelectedItem is Entry item && item.Reason!="" && !vm.Busy){
            vm.Message=item.Reason+(item.Related!=""?" · "+item.Related:"");vm.Notify();
        }
    }
    void PickRun(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(Runs.SelectedItem is not PastRow past)throw new Stop("Chọn một lần thu thập.");
        ClearStatement();SelectScope(past.Scope);current=past.Id;LoadData();Nav.SelectedIndex=0;
        vm.Message="Đã mở lần "+past.Time+(LocalFiles?". Chọn Bổ sung XML / ZIP hoặc chuyển sang Đăng nhập Web.":". Tiếp tục sẽ lập lại danh sách và đối chiếu từng khóa.");
    });
    static void Explore(string path){
        if(!Directory.Exists(path))throw new Stop("Không tìm thấy thư mục.");
        Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={path}});
    }
    void OpenFolder(object sender,RoutedEventArgs e)=>Safe(()=>Explore(DB.Root));
    void OpenPackage(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(Exports.SelectedItem is not PackageRow row)throw new Stop("Chọn gói cần mở.");
        Explore(DB.Full(row.Folder));
    });
    async Task Work(Func<CancellationToken,Task<string>> action,bool latest=false)
    {
        if(vm.Busy)return;
        paused=false;using var control=new CancellationTokenSource();cancel=control;vm.Busy=true;vm.Message="Đang chuẩn bị…";vm.Notify();
        try{vm.Message=await action(control.Token);}
        catch(Exception ex){vm.Message=paused?"Đã tạm dừng. Nhấn Tiếp tục để kiểm tra lại danh sách.":Workflow.Message(ex);}
        finally{
            cancel=null;vm.Busy=false;
            try{if(latest && store!=null)current=DB.History().FirstOrDefault(x=>x.Scope.Tax==Tax.Text.Trim()&&x.Scope.Provider==Vendor)?.Id;LoadData();}
            catch(Exception ex){vm.Message=Workflow.Message(ex);}
            vm.Notify();if(closing)Close();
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
        var s=ReadScope();await Browser.Guard(s,true);return $"Đã xác minh {s.Tax} · {Browser.Company}.";
    });
    async void CloseBrowser(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        if(browser!=null)await browser.DisposeAsync();browser=null;return "Đã đóng phiên Web.";
    });
    void Interrupt(object sender,RoutedEventArgs e){
        paused=sender==Pause;cancel?.Cancel();vm.Message="Đang dừng ở bước an toàn…";vm.Notify();
    }
    void Start(object sender,RoutedEventArgs e)=>Collect(false);
    void Resume(object sender,RoutedEventArgs e)=>Collect(true);
    async void Collect(bool resume)=>await Work(async ct=>{
        var s=ReadScope();var store=DB;var m=Browser;var prev=current;
        if(resume&&(prev==null||!store.Get(prev).Scope.SamePeriod(s)))throw new Stop("Mở đúng lần thu thập trong Lịch sử để tiếp tục.");
        Remember(s);
        var opt=new Options(!resume&&ListOnly.IsChecked==true,!resume&&Force.IsChecked==true,OnlyNew.IsChecked==true);
        var flow=new Workflow(store,m,msg=>Dispatcher.InvokeAsync(()=>{if(vm.Busy){vm.Message=s.Tax+" · "+msg;vm.Notify();}}));
        var run=await Task.Run(()=>flow.Collect(s,opt,resume?prev:null,ct));
        current=run.Id;
        var b=DB.Bundles(run.Id).FirstOrDefault();
        return b==null?"Đã kiểm tra danh sách. Chưa tải XML.":$"{b.State} · {b.Count} XML. Xem Gói nhập để mở thư mục.";
    },true);
    async void ImportFiles(object sender,RoutedEventArgs e){
        var picker=new OpenFileDialog{Multiselect=true,Filter="XML và ZIP|*.xml;*.zip"};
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
            var run=await Task.Run(()=>db.Import(s,files,expected,only,ct));
            current=run.Id;
            return run.Note+" · "+db.Bundles(run.Id).First().State;
        },true);
    }
    async void Repack(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        var id=current??throw new Stop("Chọn lần thu thập trong Lịch sử.");
        var only=OnlyNew.IsChecked==true;
        await Task.Run(()=>Packages.Create(DB,id,only,ct));
        return DB.Bundles(id).First().State+". Mở mục Gói nhập để xem.";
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
        if(allowClose)return;
        if(vm.Busy){closing=true;cancel?.Cancel();e.Cancel=true;return;}
        if(browser!=null){
            e.Cancel=true;allowClose=true;IsEnabled=false;await Task.Yield();
            await browser.DisposeAsync();store?.Dispose();Close();
        }else store?.Dispose();
    }
}
