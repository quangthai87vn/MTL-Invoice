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
        SourceInitialized+=(_,_)=>{
            if(Owner is MainWindow w){
                var p=w.Surface.PointToScreen(new Point(0,0));
                var point=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(p);
                Top=point.Y;Left=point.X+w.Surface.ActualWidth-Width;Height=w.Surface.ActualHeight;
            }
        };
        Closing+=(_,e)=>{if(checking!=null){checking.Cancel();e.Cancel=true;}};
        catalog=new(home);
        SellerTax.TextChanged+=(_,_)=>PreviewFolder();
        Folder.TextChanged+=(_,_)=>PreviewFolder();
        Login.TextChanged+=(_,_)=>ShowSecretHint();
        Closed+=(_,_)=>Secret.Clear();
        var all=catalog.All();
        SelectCompany.ItemsSource=all;
        var current=all.FirstOrDefault(c=>c.Tax==(active?.Tax??seed?.Tax));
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
    ApiCompany Input()=>new(CompanyName.Text.Trim(),SellerTax.Text.Trim(),Login.Text.Trim(),Folder.Text,DefaultNames.SelectedIndex==1);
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
        EditorTitle.Text=item==null?"Thêm công ty":"Cấu hình công ty";
        DefaultNames.SelectedIndex=item?.OriginalNames==true?1:0;
        SellerTax.Background=item==null?Brushes.White:Brushes.WhiteSmoke;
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
    CancellationTokenSource? checking;
    ViettelApiProbe? probe;
    void CancelEdit(object sender,RoutedEventArgs e){
        if(checking!=null)checking.Cancel();else Close();
    }
    void ExploreTrial(object sender,RoutedEventArgs e)=>Guard(()=>{
        if(probe!=null&&probe.CanOpen(probe.Folder))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(probe.Folder){UseShellExecute=true});
    });
    void CopyTraceClick(object sender,RoutedEventArgs e)=>ApiTraceClipboard.Copy(CopyTrace);
    async void Try(object sender,RoutedEventArgs e){
        if(checking!=null)return;
        ApiTraceClipboard.Bind(CopyTrace,null);
        bool connect=((Button)sender).Tag as string=="connect";
        using var cts=new CancellationTokenSource();
        try{
            var c=Input();
            if(!Scope.ValidTax(c.Tax)||From.SelectedDate==null||To.SelectedDate==null||StartDate>EndDate)
                throw new Stop("Kiểm tra mã số thuế và ngày lập.");
            var start=StartDate;var end=EndDate;var filters=Filters;
            using var typed=Secret.SecurePassword;
            using var secret=typed.Length>0?typed.Copy():Remember.IsChecked==true?catalog.Restore(c):throw new Stop("Nhập mật khẩu để kiểm tra.");
            checking=cts;Form.IsEnabled=SaveProfile.IsEnabled=false;
            TrialFolder.Visibility=Visibility.Collapsed;
            Notice.Foreground=Brushes.SteelBlue;Notice.Text="Đang xác thực…";
            probe=new ViettelApiProbe(c.Tax);
            var progress=new Progress<ApiProbeResult>(p=>{if(checking==cts)Notice.Text=p.Step;});
            var result=await Task.Run(()=>probe.TestAsync(c.User,secret,start,end,progress,cts.Token,connect,filters.InvoiceType,filters.Adjustment));
            ApiTraceClipboard.Bind(CopyTrace,result);
            Notice.Foreground=result.Stopped||result.Missing>0||result.Skipped>0?Brushes.Firebrick:Brushes.DarkGreen;
            Notice.Text=result.Step+(connect||result.Source==null?"":" "+result.Coverage);
            TrialFolder.Visibility=!connect&&probe.CanOpen(probe.Folder)?Visibility.Visible:Visibility.Collapsed;
        }catch(Stop ex){Notice.Foreground=Brushes.Firebrick;Notice.Text=ex.Message;}
        catch(Exception){Notice.Foreground=Brushes.Firebrick;Notice.Text="Kiểm tra tài khoản và nhập lại mật khẩu.";}
        finally{checking=null;Form.IsEnabled=SaveProfile.IsEnabled=true;}
    }
    async void Save(object sender,RoutedEventArgs e){
        if(checking!=null||!Form.IsEnabled)return;
        Form.IsEnabled=SaveProfile.IsEnabled=false;
        Notice.Foreground=Brushes.SteelBlue;Notice.Text="Đang lưu…";
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if(!IsVisible)return;
        Guard(()=>{
            var c=Input();c.Validate();
            if(selected==null&&catalog.All().Any(i=>i.Tax==c.Tax))throw new Stop("MST đã có hồ sơ. Chọn công ty trong danh sách để sửa.");
            if(selected!=null&&c.Tax!=selected.Tax)throw new Stop("Không thể thay đổi MST của công ty.");
            using var typed=Secret.SecurePassword;
            if(selected?.Root!=c.Root)c.Prepare();
            catalog.Save(c,typed,Remember.IsChecked==true,selected==null);
            if(Remember.IsChecked!=true&&typed.Length>0)Password=typed.Copy();
            Company=c;
            DialogResult=true;
        });
        Form.IsEnabled=SaveProfile.IsEnabled=true;
    }
}
