using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MTLInvoice;

namespace Collector;

internal partial class SupplierDialog : Window {
    readonly MailPlan plan;
    SupplierDirectory book;
    bool portals;
    internal SupplierContact? Contact {get;private set;}
    internal bool Rescan {get;private set;}

    internal SupplierDialog(MailPlan current,SupplierDirectory directory){
        plan=current;book=directory;
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-24);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-24);
        ShowTab(false);
    }
    void SwitchTab(object sender,RoutedEventArgs e)=>ShowTab(sender==Sites);
    void ShowTab(bool sites){
        portals=sites;
        ScopeLine.Text=$"MST {plan.Tax}   ·   {book.Suppliers.Select(x=>x.Tax).Distinct().Count()} nhà cung cấp   ·   "+
            $"{book.Suppliers.Select(x=>x.Sender).Distinct().Count()} địa chỉ gửi   ·   {book.Sites.Select(x=>x.Host).Distinct().Count()} tên miền";
        Emails.Content="Email nhà cung cấp   "+book.Suppliers.Length;
        Sites.Content="Cổng tra cứu   "+book.Sites.Length;
        foreach(var b in new[]{Emails,Sites}){
            bool active=(b==Sites)==sites;
            b.Foreground=active?Brushes.Crimson:Brushes.SlateGray;
            b.BorderBrush=active?Brushes.Crimson:Brushes.Transparent;
            b.FontWeight=active?FontWeights.Bold:FontWeights.Normal;
        }
        Go.Content=sites?"Quét lại":"Xem hóa đơn";
        Change.Visibility=sites?Visibility.Visible:Visibility.Collapsed;
        Info.Text=sites?
            "Kiểm tra email và tên miền với bên bán trước khi cho phép. Quyền chỉ áp dụng cho cặp này trong công ty hiện tại. Bật tải qua liên kết ở hộp thư rồi quét lại.":
            "Mỗi dòng ghép một email gửi với MST người bán từ XML khớp MST người mua. Một email có thể gửi thay nhiều nhà cung cấp. Chọn dòng để xem cả XML cần kiểm tra.";
        Table.ItemsSource=null;
        Table.Columns.Clear();
        void Column(string title,string property,int min,int star=0,string? format=null){
            Table.Columns.Add(new DataGridTextColumn{Header=title,Binding=new Binding(property){StringFormat=format},
                ElementStyle=(Style)FindResource("CellText"),MinWidth=min,
                Width=star>0?new DataGridLength(star,DataGridLengthUnitType.Star):new DataGridLength(min)});
        }
        if(sites){
            Column("Tên miền","Host",175,3);
            Column("Email gửi","Sender",190,4);
            Column("Nguồn","Source",105);
            Column("Truy cập","Status",135);
            Column("Chờ xử lý","Pending",95);
        }else{
            Column("Nhà cung cấp","Seller",180,4);
            Column("MST người bán","Tax",143);
            Column("Email gửi","Sender",190,3);
            Column("Nguồn","Sources",110,2);
        }
        Column("Số XML","Invoices",80);
        Column("Nhận gần nhất","Latest",135,0,"dd/MM/yyyy");
        Filter();
    }
    void FilterChanged(object sender,TextChangedEventArgs e)=>Filter();
    void Filter(){
        string q=Mail.Plain(Search.Text.Trim());
        Hint.Visibility=q==""?Visibility.Visible:Visibility.Collapsed;
        Table.ItemsSource=portals?
            book.Sites.Where(x=>Mail.Plain($"{x.Host} {x.Sender} {x.Source} {x.Status}").Contains(q)).ToArray():
            book.Suppliers.Where(x=>Mail.Plain($"{x.Seller} {x.Tax} {x.Sender} {x.Sources}").Contains(q)).ToArray();
        int count=Table.Items.Count;
        CountLine.Text=count+" kết quả";
        Empty.Text=count>0?"":q!=""?"Không tìm thấy kết quả.":portals?"Chưa phát hiện cổng tra cứu.":"Chưa có XML khớp MST kèm email người gửi. Hãy quét lại hộp thư.";
        if(count>0)Table.SelectedIndex=0;
        Buttons();
    }
    void Buttons(){
        var site=Table.SelectedItem as LookupSite;
        Change.IsEnabled=site is {Discovered:true,Sender.Length:>0};
        Change.Content=site?.Permitted==true?"Rút quyền":"Cho phép";
        Go.IsEnabled=portals?plan.Boxes.Any(b=>b.Enabled):Table.SelectedItem is SupplierContact;
    }
    void Selected(object sender,SelectionChangedEventArgs e)=>Buttons();
    void ChangePermission(object sender,RoutedEventArgs e){
        if(Table.SelectedItem is not LookupSite {Discovered:true,Sender.Length:>0} site)return;
        bool allow=!site.Permitted;
        var confirmation=allow?"Cho phép tải XML qua HTTPS từ cổng này khi nhận thư từ đúng địa chỉ bên dưới?":"Dừng tải tự động từ cổng này cho địa chỉ bên dưới? Các XML đã lưu vẫn được giữ.";
        if(MessageBox.Show(this,$"{confirmation}\n\nMST {plan.Tax}\n{site.Sender}\n{site.Host}", "Quyền truy cập cổng tra cứu",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{
            using var ledger=new IncomingLedger(plan);
            ledger.SetPermission(site.Key,allow);
            book=ledger.DirectoryView();
            ShowTab(true);
            Table.SelectedItem=book.Sites.FirstOrDefault(x=>x.Discovered&&x.Key==site.Key);
            if(Table.SelectedItem!=null)Table.ScrollIntoView(Table.SelectedItem);
            Info.Text=allow?$"Đã cho phép {site.Host} cho {site.Sender}. Chọn Quét lại để xử lý thư đang chờ trên các kết nối đã bật tải liên kết.":
                $"Đã rút quyền truy cập {site.Host} cho {site.Sender}. Các XML đã lưu vẫn được giữ.";
        }catch(Exception ex){
            MessageBox.Show(this,ex is Stop?ex.Message:"Không thể cập nhật quyền. Kiểm tra kho và thử lại sau khi kết thúc lượt quét.","Danh bạ");
        }
    }
    void OpenRow(object sender,MouseButtonEventArgs e){
        if(!portals&&e.OriginalSource is DependencyObject item&&ItemsControl.ContainerFromElement(Table,item) is DataGridRow)
            OpenSelection(sender,e);
    }
    void OpenSelection(object sender,RoutedEventArgs e){
        if(!Go.IsEnabled)return;
        Rescan=portals;
        Contact=Table.SelectedItem as SupplierContact;
        DialogResult=true;
    }
}
