using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Collector;

public partial class MainWindow
{
    CheckedRow? shown;

    IInputElement? previous;
    void Pane(string title,string sub,CheckedRow? item=null){
        if(!Overlay.IsVisible)previous=Keyboard.FocusedElement;
        detailView=null;detailItem=null;
        shown=item;
        Shell.IsEnabled=false;Overlay.Visibility=Visibility.Visible;Shell.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=5};Fade(Overlay);
        SheetTitle.Text=title;SheetSub.Text=sub;SheetSub.ToolTip=sub;
        Contents.Children.Clear();Slide.ScrollToTop();CloseSheet.Focus();
        int idx=item==null?-1:filtered.IndexOf(item);
        Prev.Visibility=Next.Visibility=V(idx>=0);
        Prev.IsEnabled=idx>0;Next.IsEnabled=idx>=0&&idx<filtered.Count-1;
        Position.Text=idx>=0?$"{idx+1} / {filtered.Count}":"Esc để đóng";
    }
    void ClosePane(object sender,RoutedEventArgs e){
        Overlay.Visibility=Visibility.Collapsed;Shell.IsEnabled=true;Shell.Effect=null;
        if(detailView is {} view&&detailItem is {} current){
            view.ReturnTo(current,true);detailItem=null;detailView=null;
        }else if(shown!=null){
            var row=Results.Items.OfType<DisplayRow>().FirstOrDefault(x=>x.Source.Row.Key==shown.Row.Key);
            if(row!=null){Results.SelectedItem=row;Results.ScrollIntoView(row);Results.Focus();Results.UpdateLayout();
                (Results.ItemContainerGenerator.ContainerFromItem(row) as DataGridRow)?.Focus();}
        }else previous?.Focus();
        shown=null;
    }
    void Step(object sender,RoutedEventArgs e){
        if(detailView is {} view&&detailItem is {} current){
            int at=view.VisibleRows.IndexOf(current)+(sender==Next?1:-1);
            if(at>=0&&at<view.VisibleRows.Count){
                var row=view.VisibleRows[at];view.ReturnTo(row,false);Detail(view,row);
            }
            return;
        }
        if(shown==null)return;
        int index=filtered.IndexOf(shown)+(sender==Next?1:-1);
        if(index<0||index>=filtered.Count)return;
        page=index/size+1;DrawPage();OpenDetail(filtered[index]);
    }
    void Backdrop(object sender,MouseButtonEventArgs e){if(e.OriginalSource==Overlay)ClosePane(this,e);}
    void Keys(object sender,KeyEventArgs e){
        if(Meter.IsVisible||Shade.IsVisible)return;
        if(e.Key==Key.OemQuestion&&inbox.IsVisible&&!inbox.Query.IsKeyboardFocusWithin&&!Overlay.IsVisible){inbox.Query.Focus();e.Handled=true;return;}
        if(e.Key==Key.OemQuestion&&Search.IsVisible&&!Search.IsKeyboardFocusWithin&&!Overlay.IsVisible){Search.Focus();e.Handled=true;return;}
        if(e.Key==Key.Escape&&Overlay.IsVisible){ClosePane(this,e);e.Handled=true;}
        else if(e.Key==Key.Enter&&Results.IsKeyboardFocusWithin&&Results.SelectedItem is DisplayRow row){OpenDetail(row.Source);e.Handled=true;}
        else if(e.Key==Key.F1&&!vm.Busy){HelpClick(this,e);e.Handled=true;}
    }
    void RowClick(object sender,MouseButtonEventArgs e){
        for(var o=e.OriginalSource as DependencyObject;o is Visual&&o!=sender;o=VisualTreeHelper.GetParent(o))
            if(o is System.Windows.Controls.Primitives.ButtonBase)return;
        if((Keyboard.Modifiers & (ModifierKeys.Control|ModifierKeys.Shift))!=0)return;
        if(sender is DataGridRow {Item:DisplayRow row}&&!vm.Busy){
            chosenKeys.Clear();
            chosenKeys.Add(row.Source.Row.Key);
            Results.SelectedItem=row;
            ShowSelection();
            OpenDetail(row.Source);
        }
    }
    TextBlock Label(string s,bool bold=false)=>new(){Text=s,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,Foreground=ColorOf(bold?"#18263C":"#536981"),FontSize=13.5};
    void Group(string heading){
        var t=Label(heading,true);t.FontSize=16;t.Margin=new Thickness(0,17,0,6);Contents.Children.Add(t);
    }
    void Note(string text,bool warn=false){
        var t=Label(text);t.LineHeight=21;t.Foreground=ColorOf(warn?"#824608":"#22558C");
        Contents.Children.Add(new Border{Child=t,Background=ColorOf(warn?"#FFF6E7":"#EEF5FF"),CornerRadius=new(8),
            Padding=new(14,10,14,10),Margin=new(0,3,0,7)});
    }
    void Line(string name,string? value){
        var g=new Grid{Margin=new(0,7,0,7)};
        g.ColumnDefinitions.Add(new(){Width=new(161)});g.ColumnDefinitions.Add(new());
        g.Children.Add(Label(name));var t=Label(Or(value,"—"),true);t.TextAlignment=TextAlignment.Right;Grid.SetColumn(t,1);g.Children.Add(t);
        Contents.Children.Add(new Border{BorderThickness=new(0,0,0,1),BorderBrush=ColorOf("#EDF1F6"),Child=g});
    }
    void ActionButton(string title,Action action){
        var b=new Button{Content=title,Margin=new(0,6,0,3),HorizontalContentAlignment=HorizontalAlignment.Left};
        b.Click+=(_,_)=>{ClosePane(this,new());Safe(action);};Contents.Children.Add(b);
    }
    void FilterAction(string label,int k)=>ActionButton(label,()=>SetFilter(k));
    void OpenDetail(CheckedRow item){
        if(report==null)return;
        var e=item.Entry;var r=item.Row;var w=r.Web;var s=report.Run.Scope;
        Pane("Hóa đơn "+e.Number,r.Series+" · "+(e.XmlDate?.ToString("dd/MM/yyyy")??r.Day),item);
        var card=new DisplayRow(item,false,report.Issued,FileOnly){
            SellerName=s.Company,Channel=s.Channel,
            XMLName=DB.CopyName(report.Run,item,false)??(e.Path==""?"XML":Path.GetFileName(e.Path)),
            PDFName=DB.CopyName(report.Run,item,true)??"PDF"
        };
        Contents.Children.Add(new ContentControl{Content=card,ContentTemplate=(DataTemplate)FindResource("InvoiceSummary")});
        Group("Hàng hóa và tiền thuế");
        if(e.Preview!=null)Products(e.Preview);
        string why=e.Ready?(item.Packed?"Đúng khóa và SHA-256. Đã đọc lại tệp trong ZIP.":
            item.Zip=="Ngoài phạm vi"?"XML có sẵn. Gói chỉ tệp mới không bao gồm số này.":"XML đã xác minh. Kiểm tra phạm vi và tạo lại ZIP nếu cần."):
            item.Result=="Chỉ kiểm kê"?"Chỉ kiểm kê danh sách, chưa yêu cầu tải XML.":
            item.Missing?"Chưa nhận được XML đúng khóa. Kiểm tra phiên và thử tải phần thiếu.":
            e.Issue.Contains("thay thế",StringComparison.OrdinalIgnoreCase)?e.Issue+". Giữ cả hai chứng từ. Kiểm tra tham chiếu trước khi nhập. "+e.Reason:
            e.Reason+" Đối chiếu với bản phát hành và giữ nguyên bản gốc.";
        if(s.Mode=="Api"&&(!item.HasPdf||!e.Verified))ActionButton("Tải phần thiếu",()=>Retry(item));
        if(e.ImportOnly)why="Đã xác minh XML thay thế và tìm thấy hóa đơn gốc. Tệp được lưu riêng, chờ kiểm tra trước khi nhập ZIP.";
        Note(why,item.Review&&!e.ImportOnly||item.Missing);
        Line("Tệp XML",item.XmlState);
        if(!e.ImportOnly&&item.Entry.Verified&&item.Entry.Ready==false)Note("Tệp đúng khóa, SHA-256 khớp. Chờ xử lý nghiệp vụ trước khi nhập.");
        if(item.Business!="")Line(s.Mode=="Api"?"Nghiệp vụ":"Chờ nghiệp vụ",item.Business);
        if(s.Provider=="VIETTEL")TaxDetails(item);
        if(s.Mode=="Api"||item.HasPdf){
            var run=report.Run;
            Line("PDF",item.HasPdf?"Đã lưu · Khớp SHA-256":"Chưa tải hoặc tệp không còn nguyên vẹn");
            if(item.HasPdf)ActionButton("Mở PDF",()=>{
                string path=DB.SalePdf(run,e)??throw new Stop("PDF đã thay đổi. Tải lại tệp trước khi mở.");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});
            });
            if(item.HasPdf)Line("Đường dẫn PDF",DB.SalePdf(run,e));
        }
        else if(item.Missing||item.Review&&e.Status=="Thiếu")ActionButton(s.Mode=="File"?"Bổ sung tệp XML / ZIP":"Thử tải lại riêng hóa đơn này",()=>Retry(item));
        Group("Nhận diện hóa đơn");
        Line("Người mua",item.Buyer);Line("MST người mua",Or(item.BuyerTax,e.Preview!=null?"Không có MST mua":"Chưa có thông tin"));
        Line("Đơn vị bán",s.Company);Line("MST người bán",r.Tax);
        Line("Mẫu · Mã nguồn",w==null?"Chưa lưu chuỗi gốc":w.RawForm+" · "+w.RawId);
        Line("Khóa theo nguồn",r.Form+" · "+r.Series+" · "+r.Number);
        Line("Mẫu · Ký hiệu · Số XML",e.XmlDate==null?"":r.Form+" · "+r.Series+" · "+e.XmlNumber);
        if(s.Mode=="Api")Line("Phát hành (VN)",card.IssueDay);
        else Line(report.Basis+" (VN)",r.Day+" "+w?.Clock);Line("Ngày lập XML",e.XmlDate?.ToString("dd/MM/yyyy"));
        if(e.XmlDate!=null&&e.XmlDate!=r.Date)Note("Ngày lập khác ngày nguồn. Kỳ này lọc theo "+report.Basis.ToLower()+".");
        Group("Đối chiếu số tiền");
        var a=e.Amounts;var b=r.Listed;
        void Values(params string[] cells){
            var grid=new Grid{Margin=new(0,6,0,6)};
            foreach(var (value,j) in cells.Select((v,j)=>(v,j))){
                grid.ColumnDefinitions.Add(new(){Width=new(j==0?1:1.2,GridUnitType.Star)});
                var label=Label(value,j==2);Grid.SetColumn(label,j);label.FontSize=13;
                label.TextAlignment=j==0?TextAlignment.Left:TextAlignment.Right;grid.Children.Add(label);
            }
            Contents.Children.Add(grid);
        }
        Values("Khoản mục",s.Mode=="Api"?"Viettel API":s.Provider=="VIETTEL"&&s.Mode=="Web"?"Viettel":"Bảng kê","XML","XML − nguồn");
        void Sum(string name,Func<Money,decimal?> f)=>Values(name,DisplayRow.F(b==null?null:f(b)),DisplayRow.F(a==null?null:f(a)),DisplayRow.F(item.Delta(f)));
        Sum("Trước thuế",m=>m.Net);Sum("Thuế GTGT",m=>m.Vat);Sum("Tổng tiền",m=>m.Paid);
        Values("Loại tiền",Or(b?.Currency,"—"),Or(a?.Currency,"—"),"");
        if(b==null||b.Currency==""||b.Currency!=a?.Currency)Note("Chưa thể so tiền khi thiếu dữ liệu nguồn hoặc hai loại tiền khác nhau.");
        Group("Trạng thái nghiệp vụ");
        Line("Hóa đơn",card.InvoiceStatus);
        if(item.Facts.Portal is {} portalInfo)Line("Đồng bộ Web",FieldFact.Local(portalInfo.At));
        if(card.InvoiceStatus!=e.Issue)Line("Trạng thái nguồn ban đầu",e.Issue);
        Line("Trước thuế",card.ListNet.Main);Line("Tiền thuế",card.ListVat.Main);
        Line("Loại XML",e.Type);Line("Tham chiếu XML",e.Related);
        if(report.RelatedTo(item) is CheckedRow prior)
            Line("Tham chiếu đến",prior.Code+" · "+DisplayRow.StatusOf(prior)+" · "+prior.Entry.XmlDate?.ToString("dd/MM/yyyy"));
        foreach(var source in report.Items.Where(x=>x.Entry.Reference?.Key==item.Row.Key&&report.RelatedTo(x)==item))
            Line("Được tham chiếu bởi",source.Code+" · "+DisplayRow.StatusOf(source));
        if(r.Ref!="")Line("Tham chiếu nguồn",r.Ref);
        Line("Phản hồi CQT",e.TaxReply);
        Line("Báo cáo 04SS",card.Report);Line("Văn bản thỏa thuận",card.Agreement);
        if(e.Status=="Xung đột"){
            foreach(var ver in DB.Conflicts(report.Run,e)){
                Line("Phiên bản",ver.Hash);
                ActionButton("Xem bản "+ver.Short,()=>OpenVersion(item,ver));
            }
        }
        int tech=Contents.Children.Count;
        Group("Tệp XML và gói nhập");
        Line("Nguồn nhận",item.Origin);Line("Nhận lần đầu",Time(item.Received));Line("Kiểm tra kho",Time(report.CheckedAt));
        Line("SHA-256",e.Hash);Line("Đường dẫn XML",e.Path==""?"":Path.Combine(DB.Root,e.Path));
        if(e.Preview!=null)ActionButton("Mở thư mục XML gốc",()=>Explore(Path.GetDirectoryName(DB.Full(e.Path))!));
        Line("Gói ZIP",item.Part==""?item.Zip:item.Part);Line("Lần tạo gói",Time(report.Bundle?.Time??""));
        Line("Nhập MTL Invoice","Chưa xác nhận");Line("Nhật ký lượt tải",item.Attempts);
        Note("Kiểm tra cấu trúc và mã băm không xác nhận chữ ký số hay kết quả của cơ quan thuế.");
        Fold(tech,"Thông tin kỹ thuật và lịch sử");
    }
    void Products(Preview p){
        Product("Hàng hóa · thuế","SL","Đơn giá","Thành tiền");
        foreach(var row in p.Items)Product(row.Name+" · "+row.Unit+" · "+row.Tax,DisplayRow.F(row.Quantity),DisplayRow.F(row.Price),DisplayRow.F(row.Amount));
    }
    async void OpenVersion(CheckedRow item,Entry version){
        vm.Busy=true;vm.Notify();
        try{
            var detail=await Task.Run(()=>DB.Inspect(version));
            Pane("Phiên bản "+item.Code,version.Short);
            Line("SHA-256",version.Hash);Line("XML",version.Path);Line("Khách hàng",detail.Name);Line("Tổng tiền",version.Total+" "+version.Currency);
            Products(detail);
        }catch(Exception ex){vm.Message=Workflow.Message(ex);}
        finally{vm.Busy=false;vm.Notify();if(closing)Close();}
    }
    void NoticeClick(object sender,RoutedEventArgs e){
        if(report?.Explained==true)SetFilter(1);
        else if(report==null)HelpClick(sender,e);else OpenBundles(sender,e);
    }
    void OpenBundles(object sender,RoutedEventArgs e){
        if(report is not Audit a){Go(ViewId.Packages);return;}
        Pane("Đối chiếu chênh lệch",a.Run.Scope.Label+" · "+Time(a.Run.Started));
        Note(a.Summary,!a.ZipVerified);
        Line("Dòng nguồn",a.Raw?.ToString()??"Chưa lưu số dòng web");
        Line("Khóa trong bộ lọc",a.Items.Count.ToString());
        Line("Chưa rõ khóa",a.Known||a.Unknown>0?a.Unknown.ToString():"Chưa xác định");
        Line("Lần nhận tệp",a.Received.ToString());Line("Số lô đã thử",a.Tries.ToString());
        Line("Nhận trùng",a.Repeated.ToString());Line("Xung đột",a.Items.Count(i=>i.Entry.Status=="Xung đột").ToString());
        Line("Chờ nghiệp vụ",a.Related.ToString());
        Line("XML đạt / Xem / Thiếu",$"{a.Verified} / {a.Review} / {(a.Inventory||!a.Known?"—":a.Missing.ToString())}");
        if(a.Outside.Count>0)ActionButton($"Ngoài danh sách và tệp kèm ({a.Outside.Count})",()=>ShowOutside(this,new()));
        Line("Phạm vi ZIP",a.Options.NewOnly?"Chỉ tệp mới":"Toàn kỳ");
        Line("Trong ZIP / đủ điều kiện",$"{a.Packed} / {a.Eligible}");
        Line("Thời điểm đóng gói",Time(a.Bundle?.Time??""));
        Line("Thư mục",a.Bundle?.Folder);Line("Nhập MTL Invoice","Chưa xác nhận");
        foreach(string error in a.Errors)Note(error,true);
        if(a.Errors.Length>0)Note("Các thành viên khớp riêng lẻ không xác nhận tính toàn vẹn của cả gói. Tạo lại gói từ kho.",true);
        FilterAction($"Đã vào gói ({a.Packed})",4);FilterAction($"Chưa vào gói ({a.Items.Count-a.Packed})",5);
        int attention=a.Items.Count(RequiresAttention);
        if(attention>0)FilterAction($"Xem {attention} hóa đơn cần kiểm tra",1);
        if(a.Items.Any(i=>i.Entry.ImportOnly))FilterAction("Xem hóa đơn thay thế và bị thay thế",6);
        if(a.Items.Any(x=>Accept(x,11)))FilterAction("XML đạt nhưng thiếu trong gói",11);
        if(a.Bundle!=null)ActionButton("Mở thư mục gói",()=>Explore(DB.Full(a.Bundle.Folder)));
        if(a.Good>0&&!a.Inventory){
            ActionButton("Tạo lại gói · Toàn kỳ",()=>Repack(false,new()));
            if(a.Fresh>0)ActionButton($"Tạo lại gói · Chỉ {a.Fresh} tệp mới",()=>Repack(true,new()));
        }
        ActionButton("Kiểm tra ZIP theo bảng kê…",()=>VerifyPackage(this,new()));
        ActionButton("Xuất báo cáo toàn kỳ…",()=>Export(false));
        Group("Bằng chứng nguồn");
        Note(a.Run.Note);Line("Bộ lọc",a.Run.Scope+" · Mẫu "+Or(a.Run.Scope.Form,"Tất cả"));
        if(a.Pages.Count==0)Note("Lượt cũ hoặc tệp cục bộ không có chữ ký từng trang. Chưa kiểm tra lại trên web.");
        foreach(var p in a.Pages.Where(x=>x.Pass==0))Line($"Trang {p.Page} · {p.Section}",$"{p.Raw} dòng · {p.Keys} khóa · {p.Sort}\n{p.Digest}");
    }
    void ShowOutside(object sender,RoutedEventArgs e){
        if(report==null)return;
        Pane("Tệp ngoài danh sách",report.Run.Scope.Label+" · Tách khỏi khóa nguồn");
        foreach(var x in report.Outside)Line(Store.IsExtra(x)?"Tệp kèm":"Không ghép được",x.Reason+"\n"+x.Hash);
    }
    void HelpClick(object sender,RoutedEventArgs e){
        Pane("Cách đọc kết quả","Mở một dòng bằng chuột hoặc Enter. Nhấn Esc để quay lại.");
        ActionButton("Cập nhật phần mềm",ShowUpdates);
        var guide=Path.Combine(AppContext.BaseDirectory,"VAN-HANH.html");
        if(File.Exists(guide)){
            ActionButton("Mở hướng dẫn vận hành",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(guide){UseShellExecute=true}));
            Note("Xem cách nhận thư, duyệt cổng tra cứu, tải bù, xuất Excel và chuyển máy. Tài liệu mở trong trình duyệt và đọc được khi ngoại tuyến.");
        }
        if(IsIncoming){
            Group("Hóa đơn đầu vào");
            Note("Kiểm tra MST người mua và ngày nhận thư trước khi quét. Thư đã quét tính theo lượt. Đã lưu và tổng tiền tính trên các hóa đơn đủ điều kiện theo bộ lọc, qua mọi trang.");
            Group("Danh bạ");
            Note("Mỗi email có thể gửi cho nhiều người bán. Mở Danh bạ ở sổ đầu vào, chọn đúng email và MST rồi bấm Xem hóa đơn. Ở Cổng tra cứu, chỉ cho phép tên miền đã xác minh với bên bán.");
            Group("Chờ tải và cần kiểm tra");
            Note("Với liên kết đang chờ, kiểm tra Tải XML và PDF qua liên kết của hộp thư rồi quét lại. Mở từng dòng cần kiểm tra để xem nguồn nhận và lý do. Các dòng này chưa được cộng vào Excel.");
            Group("Xuất Excel");
            Note("Muốn xuất kỳ đang xem, chọn Theo bộ lọc. Tổng hợp toàn kho bao gồm cả các hóa đơn đủ điều kiện ngoài kỳ lọc. Không cộng lại các báo cáo hộp thư vì một XML có thể đến nhiều nơi.");
            return;
        }
        Group("Đã xác minh XML");Note("Đọc lại XML, đối chiếu khóa người bán, mẫu, ký hiệu, số, phạm vi và SHA-256. Có sẵn hoặc tải mới là nguồn nhận. Chưa xác nhận chữ ký số.");
        Group("Cần kiểm tra");Note("Tải bù các tệp thiếu. Dùng bộ lọc Thay thế / bị thay để rà soát cả hai phía, kể cả khi đủ XML và PDF. Tổng theo danh sách có thể gồm cả hai bản.",true);
        Group("Thiếu XML");Note("Chỉ tính khi đã có danh sách và kết thúc lượt tải. Tệp ngoài danh sách không bù cho khóa thiếu.");
        Group("Theo Viettel");Note("Dấu — là thiếu bằng chứng. Khoản tiền có nhãn XML lấy từ tệp đã kiểm tra. Dấu ◷ cho biết ngày lập khác ngày phát hành. Hóa đơn cũ có thể chưa lưu tiền nguồn.");
        Group("Gói ZIP");Note("Đã vào gói khi tìm được thành viên khớp khóa và SHA-256. Cần kiểm tra cả gói trước khi sử dụng. Chưa có xác nhận nhập từ MTL Invoice.");
    }
    void CsvMenu(object sender,RoutedEventArgs e){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        foreach(bool part in new[]{true,false}){
            var choice=new MenuItem{Header=part?"CSV theo bộ lọc":"Báo cáo đối chiếu toàn kỳ",IsEnabled=report!=null};
            choice.Click+=(_,_)=>Export(part);menu.Items.Add(choice);
        }
        if(report?.Run.Scope.Provider=="VIETTEL"){
            var diag=new MenuItem{Header="Chẩn đoán trạng thái · Đã che khóa"};
            diag.Click+=(_,_)=>Export(false,true);menu.Items.Add(diag);
        }
        menu.IsOpen=true;
    }
    async void Export(bool part,bool diagnostics=false){
        if(report is not Audit a)return;
        var pick=new SaveFileDialog{Filter="CSV|*.csv",FileName=diagnostics?$"Trang-thai-{DateTime.Now:yyyyMMdd-HHmmss}.csv":$"MTL-{a.Run.Scope.Tax}-{(part?"Loc":"ToanKy")}-{DateTime.Now:yyyyMMdd-HHmmss}.csv"};
        if(pick.ShowDialog()!=true)return;
        string file=pick.FileName;
        if(File.Exists(file)){vm.Message="Chọn tên mới để bảo toàn tệp đã có.";vm.Notify();return;}
        var chosen=part?filtered.ToList():null;
        await Work(async ct=>{await Task.Run(()=>{if(diagnostics)a.Diagnostics(file);else a.Export(file,chosen);});return "Đã xuất "+Path.GetFileName(file);});
    }
}
