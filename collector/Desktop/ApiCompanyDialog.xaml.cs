using Microsoft.Win32;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Collector;

internal partial class ApiCompanyDialog : Window
{
    readonly ApiCatalog catalog;
    ApiCompany? selected;
    internal ApiCompany Company {get;private set;}=null!;
    internal SecureString? Password {get;private set;}
    internal ApiSettings Filters=>new(int.Parse((string)InvoiceType.SelectedValue),int.Parse((string)Adjustment.SelectedValue));
    internal DateOnly StartDate=>DateOnly.FromDateTime(From.SelectedDate!.Value);
    internal DateOnly EndDate=>DateOnly.FromDateTime(To.SelectedDate!.Value);

    internal ApiCompanyDialog(string home,ApiCompany? active,Scope? seed,DateTime? from,DateTime? to,ApiSettings? filters=null){
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-16);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-16);
        catalog=new(home);
        SellerTax.TextChanged+=(_,_)=>PreviewFolder();
        Folder.TextChanged+=(_,_)=>PreviewFolder();
        Login.TextChanged+=(_,_)=>ShowSecretHint();
        Closed+=(_,_)=>Secret.Clear();
        var all=catalog.All();
        SelectCompany.ItemsSource=all;
        var current=all.FirstOrDefault(c=>c.Tax==(active?.Tax??seed?.Tax))??all.FirstOrDefault();
        if(current!=null)SelectCompany.SelectedItem=current;
        else{
            Fill(null);
            if(seed!=null){
                CompanyName.Text=seed.Company;SellerTax.Text=Login.Text=seed.Tax;
            }
        }
        From.SelectedDate=from??new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
        To.SelectedDate=to??DateTime.Today;
        if(filters!=null){
            InvoiceType.SelectedValue=filters.InvoiceType.ToString();
            Adjustment.SelectedValue=filters.Adjustment.ToString();
        }
    }
    ApiCompany Input()=>new(CompanyName.Text.Trim(),SellerTax.Text.Trim(),Login.Text.Trim(),Folder.Text);
    void PreviewFolder(){
        var c=Input();
        Destination.Text=c.Folder.Length>0&&Scope.ValidTax(c.Tax)?"Kho riêng  ·  "+Path.Combine(c.Folder,"Viettel-"+c.Tax,Store.DirectoryName):
            "Chọn thư mục trước khi thu thập. Mỗi mã số thuế có một kho riêng.";
    }
    bool stored;
    void ShowSecretHint(){
        bool match=stored&&selected?.User==Login.Text.Trim();
        Hint.Text=match?"Mật khẩu đã lưu · Để trống để dùng lại":"Mật khẩu";
        Remember.IsChecked=match;
        ForgetButton.IsEnabled=stored;
        Secret.Clear();
    }
    void Fill(ApiCompany? item){
        selected=item;
        stored=item!=null&&catalog.Has(item);
        CompanyName.Text=item?.Name??"";
        SellerTax.IsReadOnly=item!=null;
        SellerTax.Text=item?.Tax??"";
        Login.Text=item?.User??"";
        Folder.Text=item?.Folder??"";
        ShowSecretHint();PreviewFolder();
        Refresh.IsChecked=false;
        Notice.Text="";
    }
    void Switch(object sender,SelectionChangedEventArgs e){
        if(SelectCompany.SelectedItem is ApiCompany c)Guard(()=>Fill(c));
    }
    void Add(object sender,RoutedEventArgs e){
        SelectCompany.SelectedItem=null;Fill(null);CompanyName.Focus();
    }
    void PickFolder(object sender,RoutedEventArgs e){
        var picker=new OpenFolderDialog{Title="Thư mục cha để lưu kho API của công ty"};
        if(Directory.Exists(Folder.Text))picker.InitialDirectory=Folder.Text;
        if(picker.ShowDialog(this)==true)Folder.Text=picker.FolderName;
    }
    void Guard(Action act){
        Notice.Foreground=Brushes.Firebrick;
        try{act();}
        catch(Stop ex){Notice.Text=ex.Message;}
        catch(CryptographicException){Notice.Text="Windows không mở được mật khẩu. Nhập lại và lưu trên máy này.";}
        catch(Exception){Notice.Text="Không đọc hoặc ghi được hồ sơ. Kiểm tra thư mục và quyền truy cập.";}
    }
    void Forget(object sender,RoutedEventArgs e)=>Guard(()=>{
        if(selected==null)return;
        catalog.Forget(selected);stored=false;ShowSecretHint();
        Notice.Foreground=Brushes.DarkGreen;Notice.Text="Đã xóa mật khẩu đã lưu trên máy.";
    });
    void Commit(bool run,bool close){
        var c=Input();c.Validate();
        if(run&&(From.SelectedDate==null||To.SelectedDate==null||StartDate>EndDate))throw new Stop("Kiểm tra lại ngày lập hóa đơn.");
        using var typed=Secret.SecurePassword;
        SecureString? session=null;
        try{
            if(run)session=typed.Length>0?typed.Copy():Remember.IsChecked==true?catalog.Restore(c):
                throw new Stop("Nhập mật khẩu S-Invoice trước khi tải.");
            // Validate the actual storage location before replacing a working profile.
            if(selected?.Root!=c.Root)c.Prepare();
            if(run||!close||selected!=c)catalog.Save(c,typed,Remember.IsChecked==true,selected==null);
            Company=c;
            if(close){
                Password=session;session=null;
                DialogResult=true;
            }else{
                var list=catalog.All();SelectCompany.ItemsSource=list;
                SelectCompany.SelectedItem=list.Single(i=>i.Tax==c.Tax);
                if(typed.Length>0&&!stored)Notice.Text="Đã lưu công ty. Nhập lại mật khẩu khi tải vì bạn chưa chọn ghi nhớ.";
                else Notice.Text="Đã lưu công ty và đường dẫn kho trên máy.";
                Notice.Foreground=Brushes.DarkGreen;
            }
        }finally{session?.Dispose();}
    }
    void Save(object sender,RoutedEventArgs e)=>Guard(()=>Commit(false,false));
    void Open(object sender,RoutedEventArgs e)=>Guard(()=>Commit(false,true));
    void Collect(object sender,RoutedEventArgs e)=>Guard(()=>Commit(true,true));
}
