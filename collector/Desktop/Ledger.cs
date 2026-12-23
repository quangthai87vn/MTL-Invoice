using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Collector;

public partial class MainWindow
{
    static void Fade(UIElement target){
        if(SystemParameters.ClientAreaAnimation)target.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170)){FillBehavior=FillBehavior.Stop});
    }
    void Dim(bool dim){
        Shade.Visibility=V(dim);
        Shell.Effect=dim?new BlurEffect{Radius=5}:null;
        Shell.IsEnabled=!dim;
        if(dim)Fade(Shade);
    }
    void SelectPage(object sender,RoutedEventArgs e){
        if(SelectAllPage.IsChecked==true)Results.SelectAll();else Results.UnselectAll();
    }
    void StatClick(object sender,RoutedEventArgs e){
        switch(((Button)sender).Tag){
            case "1":SetFilter(report?.Run.Scope.Mode=="Api"?23:3);break;
            case "2":Go(ViewId.Review);break;
            case "3":SwitchMode(WebTab,e);break;
            default:Go(ViewId.Sales);ClearSearch(sender,e);break;
        }
    }
    void FilterMenu(object sender,RoutedEventArgs e){Choices.PlacementTarget=FilterButton;Choices.IsOpen=true;}
    void PeriodMenu(object sender,RoutedEventArgs e){Choices.PlacementTarget=RangeButton;Choices.IsOpen=true;LimitFrom.Focus();}
    void ApplyLimits(object sender,RoutedEventArgs e){
        if(LimitFrom.SelectedDate>LimitTo.SelectedDate){vm.Message="Khoảng ngày không hợp lệ.";vm.Notify();return;}
        fromLimit=LimitFrom.SelectedDate is DateTime a?DateOnly.FromDateTime(a):null;
        toLimit=LimitTo.SelectedDate is DateTime b?DateOnly.FromDateTime(b):null;
        IssuedFrom.SelectedDate=LimitFrom.SelectedDate;IssuedTo.SelectedDate=LimitTo.SelectedDate;
        Choices.IsOpen=false;page=1;ApplyFilter();
    }
    static void Menu(object sender,params (string name,Action action)[] choices){
        var menu=new ContextMenu{PlacementTarget=(FrameworkElement)sender,Placement=PlacementMode.Bottom};
        foreach(var (name,action) in choices){
            if(name=="")continue;
            var opt=new MenuItem{Header=name,Padding=new Thickness(10,6,12,6)};
            opt.Click+=(_,_)=>action();menu.Items.Add(opt);
        }
        menu.IsOpen=true;
    }
    void ViewMenu(object sender,RoutedEventArgs e)=>Menu(sender,
        (HasPortal?"Danh sách Viettel":"",()=>PortalMode(sender,e)),(HasPortal?"Danh sách gọn":"Hóa đơn bán ra",()=>SwitchMode(sender,e)),("Đối chiếu XML",()=>SwitchMode(AuditTab,e)),
        (WebTab.Content.ToString()!,()=>SwitchMode(WebTab,e)),("Thứ tự gốc",()=>ResetSort(sender,e)),("Đặt lại 20 dòng",()=>DefaultSize(sender,e)));
    void MoreClick(object sender,RoutedEventArgs e){
        if(IsIncoming){
            Menu(sender,("Cấu hình email",()=>ConfigureMail()),("Nhập từ MTL Invoice 1.5",()=>ImportLegacy()),("Kiểm tra kho mua vào",()=>ReloadMail()),("Web và tệp",()=>OpenLegacy(sender,e)),("Cập nhật phần mềm",ShowUpdates),("Hướng dẫn",()=>HelpClick(sender,e)));
            return;
        }
        Menu(sender,
        ("Mở kho gốc",()=>OpenFolder(sender,e)),("Mở thư mục XML",()=>OpenXml(sender,e)),
        (apiCompany!=null&&report!=null?"Tạo lại bản xuất":"",()=>Recreate()),
        ("Kiểm tra kho",()=>RefreshAudit(sender,e)),("Đối chiếu gói XML",()=>OpenBundles(sender,e)),
        ("Kiểm tra thư mục ZIP",()=>VerifyPackage(sender,e)),("Tạo lại gói XML",()=>Repack(sender,e)),
        (ReadTax.Visibility==Visibility.Visible?"Đọc lại mã từ kho":"",()=>ReadTaxClick(sender,e)),
        (SyncTax.Visibility==Visibility.Visible?"Đồng bộ trạng thái Viettel":"",()=>SyncTaxClick(sender,e)),
        (ContinueButton.Visibility==Visibility.Visible?"Tiếp tục":"",()=>Resume(sender,e)),
        ("Xuất CSV",()=>CsvMenu(sender,e)),("Web và tệp",()=>OpenLegacy(sender,e)),
        ("Đóng phiên Web",()=>CloseBrowser(sender,e)),("Cập nhật phần mềm",ShowUpdates),("Hướng dẫn",()=>HelpClick(sender,e)));}
    void OpenCopies(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(IsIncoming){
            if(incoming==null)throw new Stop("Chọn công ty trước.");
            incoming.Validate();Local.Private(incoming.Root);Explore(incoming.Root);
        }else Explore(apiCompany!=null?Store.ExportFolder(apiCompany):DB.Root);
    });
    async void Recreate(){
        if(apiCompany is not {} c||report==null)return;
        var id=report.Run.Id;
        await Work(async ct=>{vm.Message="Đang kiểm tra và tạo lại bản xuất…";vm.Notify();
            return (await Task.Run(()=>DB.ExportCopies(c,id,ct))).ToString();});
    }
    void OpenDocument(object sender,RoutedEventArgs e){
        if(detailView is {} view&&detailItem is {} current&&sender is Button action){
            var format=(string)action.Tag;
            if(format=="PDF"?!current.Files.Pdf:!current.Files.Xml)ClosePane(this,e);
            Safe(()=>FileClick(view,current,format));return;
        }
        if(sender is Button {DataContext:DisplayRow row} b)Safe(()=>ShowFile(row.Source,b.Tag as string=="PDF"));
    }
    void ShowFile(CheckedRow row,bool pdf){
        if(report==null||!report.Items.Contains(row))throw new Stop("Chọn hóa đơn trong lượt đang mở.");
        var entry=row.Entry;
        string? file=pdf?DB.SalePdf(report.Run,entry):entry.Verified&&DB.Intact(entry.Path,entry.Hash)?DB.Full(entry.Path):null;
        if(file==null){throw new Stop("Tệp bị thiếu hoặc đã đổi. Kiểm tra kho và tải bù.");}
        if(!pdf&&Reader.Parse(Files.Read(file,Files.XmlMax)).Identity.Key!=row.Row.Key)throw new Stop("XML không khớp với hóa đơn.");
        Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
    }
}
