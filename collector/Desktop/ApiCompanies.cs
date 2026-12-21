using System.IO;
using System.Security;
using System.Windows;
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
        SetupLink.Content="Web và tệp";
        SetupLink.ToolTip="Quay lại hồ sơ Web và nhập tệp";
        NewRun.Content="＋  Thu thập API";
        MissingButton.Click-=ImportFiles;MissingButton.Click-=Resume;MissingButton.Click+=Resume;
        MissingButton.Content="Tải phần thiếu";
        ShowReport(null);
        vm.Notify();
    }
    void LeaveApi(){
        if(apiCompany==null)return;
        store?.Dispose();store=webStore;webStore=null;
        apiCompany=null;current=webCurrent;selectedBundle=webBundle;
        SetupLink.Content="Cấu hình";SetupLink.ToolTip="Cấu hình";
        NewRun.Content="＋  Thu thập mới";
        SetControls();ShowReport(null);
        Runs.ItemsSource=null;Exports.ItemsSource=null;
        if(!smoke)LoadData();
    }
    async void OpenApiCompany(object sender,RoutedEventArgs e){
        if(vm.Busy||smoke)return;
        try{
            var previous=apiCompany!=null?report?.Run:null;
            Scope? seed=Vendor=="VIETTEL"&&Scope.ValidTax(Tax.Text.Trim())?
                new(Companies.Text.Trim(),Tax.Text.Trim(),default,default):null;
            var dialog=new ApiCompanyDialog(home,apiCompany,seed,
                previous?.Scope.From.ToDateTime(TimeOnly.MinValue)??From.SelectedDate,
                previous?.Scope.To.ToDateTime(TimeOnly.MinValue)??To.SelectedDate,
                previous==null?null:DB.ApiFilter(previous.Id)){Owner=this};
            if(dialog.ShowDialog()!=true)return;
            using var password=dialog.Password;
            var company=dialog.Company;
            await Work(async ct=>{
                await UseApi(company);
                if(password==null)return "Đang xem kho API  ·  "+DB.Root;
                var probe=new ViettelApiProbe(company.Tax);
                var progress=new Progress<string>(s=>{
                    if(running&&cancel?.Token==ct&&!ct.IsCancellationRequested){vm.Message=company.Tax+"  ·  "+s;vm.Notify();}
                });
                var start=dialog.StartDate;var end=dialog.EndDate;
                var filters=dialog.Filters;var refresh=dialog.Refresh.IsChecked==true;
                var result=await Task.Run(()=>probe.CollectAsync(company,DB,password,start,end,filters,refresh,progress,ct));
                if(result.Source==null)return result.Step+" Bảng bên dưới chỉ hiển thị lịch sử đã lưu.";
                return (paused?"Đã tạm dừng. ":result.Step+"  ")+result.Summary+"  ·  "+result.Note;
            },password!=null);
        }catch(Exception ex){vm.Message=Workflow.Message(ex);vm.Notify();}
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
        await UseApi(one);await LoadAsync();
        if(DB.Root!=one.Root||Company.Text!=one.Name)throw new Exception("API company A");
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
        if(ColPdf.Visibility!=Visibility.Visible||!Summary.Text.Contains("54/56")||filtered.Count!=56)throw new Exception("PDF column");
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
        await UseApi(two);await LoadAsync();
        if(DB.Root!=two.Root||Seller.Text.Contains(one.Tax))throw new Exception("API company B");
        Nav.SelectedIndex=4;Nav.SelectedIndex=0;
        if(DB!=normal||apiCompany!=null)throw new Exception("return to Web");
    }
}
