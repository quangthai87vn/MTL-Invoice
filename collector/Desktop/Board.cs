using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using System.IO;
namespace Collector;

internal record Pair(string Main,string Sub="",string Ink="#18263C",string Fill="Transparent",bool Strong=false,bool Right=false,string? Full=null)
{
    public string Tip=>Full??(Main+(Sub==""?"":"\n"+Sub));
    public Visibility ShowSub=>Sub==""?Visibility.Collapsed:Visibility.Visible;
    public HorizontalAlignment Align=>Right?HorizontalAlignment.Right:HorizontalAlignment.Left;
    public Thickness Pad=>Fill=="Transparent"?new(0):new(8,5,8,5);
    public FontWeight Weight=>Strong?FontWeights.SemiBold:FontWeights.Normal;
    public double Size=>Fill=="Transparent"&&Full==null?14:12.5;
}
internal sealed partial class DisplayRow(CheckedRow item,bool web,bool issued,bool fileOnly)
{
    public CheckedRow Source=>item;
    Entry E=>item.Entry;
    Row R=>item.Row;
    WebFields? W=>R.Web;
    public static string F(decimal? d)=>d?.ToString("#,0.############################",CultureInfo.GetCultureInfo("vi-VN"))??"—";
    public static string Or(string? v,string other="Chưa xác định")=>string.IsNullOrWhiteSpace(v)?other:v;
    bool FallbackXml=>!fileOnly&&R.Source=="viettel"&&R.Listed==null&&E.Verified;
    public Money? SourceMoney=>fileOnly||FallbackXml?E.Amounts:R.Listed;
    public Money? DisplayMoney=>E.Amounts??R.Listed;
    public string SellerName {get;init;}="";
    public string CustomerTax=>Or(item.BuyerTax,"—");
    public string Channel {get;init;}="";
    public string Serial=>R.Form+" / "+R.Series;
    public string IssueDay=>Source.PublicationDay is {} d?(d.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture)+" "+MainWindow.PublishedClock(Source)).Trim():issued?R.Day:"—";
    public string PaidLabel=>Amount(DisplayMoney)+(DisplayMoney?.Currency is "VND" or null?"":" "+DisplayMoney.Currency);
    public string XMLName {get;init;}="XML";
    public string PDFName {get;init;}="PDF";
    public string XMLInfo=>E.Verified?"XML khớp hóa đơn":item.Result;
    public string PDFInfo=>item.HasPdf?"Đã lưu PDF":"Thiếu PDF";
    public string Day=>E.XmlDate?.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture)??R.Day;
    public string XMLColor=>E.Verified?"#246CDE":"#BCC6D4";
    public string PDFColor=>item.HasPdf?"#EE2945":"#BCC6D4";
    public Visibility PdfVisible=>R.Source=="api"?Visibility.Visible:Visibility.Collapsed;
    public Pair Badge{
        get{
            string t=E.Status=="Xung đột"?"Xung đột":item.Missing?"Thiếu XML":item.Review&&!E.ImportOnly?"Cần kiểm tra":
                !E.Verified?item.Result:R.Source=="api"&&!item.HasPdf?"Thiếu PDF":R.Source=="api"?"Đủ tệp":"Đủ XML";
            bool ok=t.StartsWith("Đủ"),red=t=="Xung đột";
            var relation=ok&&R.Source=="api"?(E.ImportOnly?"Thay thế":E.Replaced?"Bị thay thế":""):"";
            return new("•  "+t,relation,ok?"#007655":red?"#BA1C39":"#A65905",ok?"#E4F7F0":red?"#FFEDF0":"#FFF3DE",Full:relation!=""?t+" · "+relation:t+" "+E.Reason);
        }
    }
    public Pair NumberCell=>!web?new(E.Number,R.Series,Strong:true):new(item.Code+(web&&W?.Index!=null?"  #"+W.Index:""),R.Day+(E.XmlDate!=null&&E.XmlDate!=R.Date?"  ◷":""),"#155997",Strong:true,
        Full:item.Code+" · "+(issued?"Phát hành ":"Ngày lập ")+R.Day+" "+W?.Clock+" · Ngày lập XML "+E.XmlDate?.ToString("dd/MM/yyyy"));
    public Pair Customer {
        get {
            string name=web&&W?.Buyer.Length>0?W.Buyer:item.Buyer;
            string mst=web&&W?.BuyerTax.Length>0?W.BuyerTax:item.BuyerTax;
            return new(Or(name,E.Preview!=null?"Không ghi người mua":"Chưa đọc được"),
                mst!=""?"MST "+mst:E.Preview==null?"Nguồn không cung cấp MST":"Không có MST mua");
        }
    }
    static string Amount(Money? a)=>F(a?.Paid)+(a?.Paid!=null&&a.Currency=="VND"?" ₫":"");
    public Pair Total=>!web&&DisplayMoney?.Currency=="VND"?new(F(DisplayMoney.Paid),Strong:true,Right:true):new(Amount(DisplayMoney),Or(DisplayMoney?.Currency,"—")+
        (R.Listed!=null&&E.Amounts==null?(R.Source=="viettel"?" · Theo Viettel":" · Bảng kê"):R.Listed!=null&&E.Amounts!=null&&Store.Compare(R.Listed,E.Amounts)!=""?(R.Source=="viettel"?" · Lệch Viettel":" · Lệch nguồn"):""),Strong:true,Right:true);
    public string Sent=>item.Facts.Sent.Label;
    public Pair State=>new(InvoiceStatus,"Gửi CQT · "+Sent,"#1F5696",Strong:true,Full:InvoiceStatus+"\n"+item.Facts.Sent.Info);
    public Pair WebState=>InvoiceBadge;
    static Pair StatusCell(FieldFact field){
        if(field.Unavailable)return new("—",Ink:"#61738B",Full:field.Info+" Dùng Đồng bộ Web để đọc thêm.");
        if(field.Reason=="NO_MCCQT")return new("—",Ink:"#61738B",Full:"XML không có trường MCCQT.");
        string t=field.Label;
        bool error=t is "Mã không khớp" or "CQT từ chối" or "Lỗi gửi" or "Đọc lỗi" or "Mâu thuẫn";
        bool wait=field.Stale||t.Contains("Chờ")||field.Reason=="UNMAPPED";
        bool ok=!field.Missing&&t is "CQT chấp nhận" or "Có mã" or "Đã chuyển đổi" or "Đã đánh dấu" or "Đã gửi · Chưa rõ phản hồi";
        var display=t switch{
            "Đã gửi · Chưa rõ phản hồi"=>("Đã gửi","Chưa rõ phản hồi"),
            "Đã gửi · Chờ phản hồi"=>("Đã gửi","Chờ phản hồi"),
            "Chưa đọc được mã"=>("Chưa đọc","Mã CQT"),
            "Chưa đánh dấu"=>("Chưa đánh dấu",""),"CQT chấp nhận"=>("Chấp nhận",""),
            "Chưa đồng bộ"=>("Chưa đồng bộ",""),"Chưa chuyển đổi"=>("Chưa chuyển đổi",""),
            "Mã không khớp"=>("Mã không khớp","Cần kiểm tra"),_=>(t,"")};
        return new((error?"!  ":wait?"◷  ":ok?"✓  ":"–  ")+display.Item1,field.Stale?"Dữ liệu cũ":display.Item2,
            error?"#B51D37":wait?"#97500B":ok?"#087154":"#52657E",Full:field.Info);
    }
    public Pair TaxState=>StatusCell(item.Facts.Sent);
    public Pair TaxCode=>StatusCell(item.Facts.Code);
    public Pair DeclaredState=>StatusCell(item.Facts.Declared);
    public Pair PaperState=>StatusCell(item.Facts.Converted);
    public Pair Net=>new(F(SourceMoney?.Net),Right:true);
    public Pair Vat=>new(F(SourceMoney?.Vat),Right:true);
    public Pair WebTotal=>new(Amount(SourceMoney),(FallbackXml?"XML · ":"")+Or(SourceMoney?.Currency,"—"),Strong:true,Right:true);
    public Pair Packed=>new(item.Packed?"✓  "+item.Zip:item.Zip,"",item.Packed?"#067657":item.Zip=="Gói lỗi"?"#C31835":"#536982");
    public Pair Xml=>E.Verified?new("✓  Đã xác minh",item.Review?"Chờ nghiệp vụ":item.How,"#067657","#E4F6EE",true,false,E.Reason==""?"Đã xác minh":E.Reason):
        new(item.Result,item.Result=="Chỉ kiểm kê"?"Chưa tải":item.Review&&R.Hold!=""?E.Issue:item.How,
            item.Missing?"#BC1834":"#94500B",item.Missing?"#FFECEF":"#FFF3DF",true,false,E.Reason);
    public Pair Pdf=>item.HasPdf?new("Đã lưu",Ink:"#087451",Strong:true):new("Thiếu",Ink:"#AF391C",Strong:true);
    public Pair Both=>new(E.Verified?"Đạt  ›":item.Result+"  ›",item.Zip,Xml.Ink,Strong:true);
    public Pair See=>new("Xem  ›","","#225B9E",Strong:true);
    public string Clock=>Or(MainWindow.PublishedClock(Source),"—");
    public string Form=>Or(W?.RawForm,R.Form);
    public string Date=>E.XmlDate?.ToString("dd/MM/yyyy")??"—";
    public string NetText=>Net.Main;
    public string VatText=>Vat.Main;
    public string Currency=>Or(SourceMoney?.Currency,"—");
    public string Ordinal=>W?.Index?.ToString()??"—";
    public string Report=>Or(item.Facts.Portal?.Report??W?.Report,"—");
    public string Agreement=>Or(item.Facts.Portal?.Agreement??W?.Agreement,"—");
}
public partial class MainWindow
{
    Audit? report;
    bool web,changing;
    int page=1,size=20;
    List<CheckedRow> filtered=[];
    readonly HashSet<string> chosenKeys=[];
    bool redrawing;
    void TrackSalesSelection(object sender,SelectionChangedEventArgs e){
        if(redrawing||e.OriginalSource!=Results)return;
        foreach(var item in e.RemovedItems.OfType<DisplayRow>())chosenKeys.Remove(item.Source.Row.Key);
        foreach(var item in e.AddedItems.OfType<DisplayRow>())chosenKeys.Add(item.Source.Row.Key);
        ShowSelection();
    }
    string pageRange="";
    void ShowSelection(){
        SalesButton.ToolTip=$"Đã chọn {chosenKeys.Count} hóa đơn. Giữ Ctrl hoặc Shift để chọn nhiều dòng trên các trang.";
        SelectAllPage.IsChecked=Results.Items.Count>0&&Results.SelectedItems.Count==Results.Items.Count;
        Range.Text=pageRange+(chosenKeys.Count==0?"":$" · Đã chọn {chosenKeys.Count}");
    }
    SalesSource SalesSnapshot()=>new(report??throw new Stop("Chọn lượt thu thập."),filtered,chosenKeys);
    void ExportSales(object sender,RoutedEventArgs e)=>Safe(()=>{
        var window=new SalesDialog(DB,SalesSnapshot()){Owner=this};
        Dim(true);try{window.ShowDialog();}finally{Dim(false);}
    });
    string sort="";
    bool desc;
    readonly Dictionary<string,DataGridTextColumn> extras=new();
    static Visibility V(bool on)=>on?Visibility.Visible:Visibility.Collapsed;
    static SolidColorBrush ColorOf(string hex)=>(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    bool FileOnly=>report?.Run.Scope.Mode=="File"&&report.Items.All(x=>x.Row.Listed==null);
    static string Or(string? s,string fallback="Chưa xác định")=>DisplayRow.Or(s,fallback);
    void InitBoard(){
        InitIssued();
        Results.SizeChanged+=(_,_)=>FitColumns();
        changing=true;
        PageSize.ItemsSource=new[]{"10 / trang","20 / trang","50 / trang","100 / trang"};PageSize.SelectedIndex=ReadPagePreference();
        size=new[]{10,20,50,100}[PageSize.SelectedIndex];
        foreach(var (title,prop) in new[]{("Giờ phát hành","Clock"),("Mẫu","Form"),("Ngày lập XML","Date"),("Trước thuế","NetText"),("Tiền thuế","VatText"),("Loại tiền","Currency"),("STT nguồn","Ordinal"),("Báo cáo 04/SS","Report"),("Văn bản thỏa thuận","Agreement")}){
            var col=new DataGridTextColumn{Header=title,Binding=new System.Windows.Data.Binding(prop),Visibility=Visibility.Collapsed,Width=145,CanUserSort=false};
            extras.Add(title,col);Results.Columns.Add(col);
        }

        changing=false;
    }
    void ResizeView(object sender,SizeChangedEventArgs e){
        if(Results==null)return;
        double width=Surface.ActualWidth,h=Surface.ActualHeight;
        bool narrow=width<1130||h<620,tiny=h<590,shorter=h<=825;
        Rail.Width=new(narrow?74:width>1650?238:205);
        Brand.Visibility=NavTitle.Visibility=JobHead.Visibility=NavFoot.Visibility=V(!narrow);
        LogoBox.Width=narrow?30:46;LogoBox.Height=narrow?32:43;
        Scene.Visibility=V(!narrow&&h>=740);
        MailStatus.Visibility=V(width>=1100);
        Logo.Height=tiny?45:shorter?69:84;
        foreach(ListBoxItem item in Nav.Items)item.Height=item.Tag==null?60:tiny?32:shorter?39:44;
        Badge.Visibility=V(!narrow&&NavCount.Text!="0");
        FolderCaption.Visibility=SizeLabel.Visibility=V(width>1030);
        var edge=narrow?15:width<=1400?21:Math.Clamp(Math.Round(width*.020),21,39);
        var gap=tiny?6:shorter?14:20;
        TopBar.Height=tiny?48:shorter?65:72;
        TopBar.Padding=new Thickness(edge,0,edge-8,0);
        Body.Margin=new Thickness(edge,tiny?7:shorter?16:23,edge,tiny?6:shorter?18:24);
        Heading.Margin=Stats.Margin=new Thickness(0,0,0,gap);
        Heading.MinHeight=tiny?36:shorter?46:54;
        TitleText.FontSize=tiny?20:shorter?25:30;
        Stats.Height=tiny?56:shorter?84:96;
        Metrics.Margin=new Thickness(0,tiny?0:14,0,tiny?0:14);
        foreach(var icon in new[]{StatIcon0,StatIcon1,StatIcon2,StatIcon3})icon.Visibility=V(!narrow);
        Tools.Margin=new Thickness(16,tiny?4:12,16,tiny?4:12);
        Foot.Margin=new Thickness(18,tiny?3:9,18,tiny?3:9);
        Results.RowHeight=tiny?48:shorter?56:h>980?65:60;
        Results.ColumnHeaderHeight=tiny?31:42;
        RangeLabel.Visibility=V(width>=830);
        SearchFrame.Width=Math.Clamp(width-Rail.Width.Value-2*edge-(width>=830?450:320),90,width>1650?505:400);
        Hero.Height=tiny?0:h<700?68:shorter?113:137;
        DownloadSummary.Margin=new Thickness(narrow?12:24,tiny?8:22,narrow?12:24,tiny?8:22);
        Cards.Tag=width<950?1:width>1730?3:2;
        if(portal&&!searchPinned)showSearch=RoomForSearch;
        UpdateColumns();
    }
    void UpdateIdentityHeading(){
        var scope=Setup.Visibility==Visibility.Visible?null:report?.Run.Scope;
        Company.Text=activeCompany?.Name??scope?.Company??Or(Companies.Text,"Chọn hồ sơ doanh nghiệp");
        Company.ToolTip=Company.Text;
        Seller.Text="MST  "+(activeCompany?.Tax??scope?.Tax??Tax.Text);
    }
    void ShowReport(Audit? a){
        if(report?.Run.Id!=a?.Run.Id){chosenKeys.Clear();selectedExtras.Clear();foreach(var col in Results.Columns)col.SortDirection=null;}
        SalesButton.IsEnabled=a!=null;
        if(report?.Run.Id!=a?.Run.Id){changing=true;FilterBox.SelectedIndex=0;changing=false;page=1;sort="";desc=false;Search.Clear();web=false;expanded=false;LimitFrom.SelectedDate=LimitTo.SelectedDate=null;fromLimit=toLimit=null;}
        bool reset=report?.Run.Id!=a?.Run.Id;
        report=a;PopulateIssued(reset);
        if(portal&&reset&&a?.Run.Scope.Mode=="Api"){sort="PortalDay";desc=true;}
        if(!portal&&!web&&!expanded&&sort==""&&a?.Run.Scope.Mode=="Api"){
            sort="Day";desc=true;ColDay.SortDirection=ListSortDirection.Descending;
        }
        var r=a?.Run;
        var s=r?.Scope;
        UpdateIdentityHeading();
        bool api=s?.Mode=="Api",viet=s?.Provider=="VIETTEL";
        ServiceLabel.Text=activeCompany!=null?"Viettel S-Invoice":ProviderName.Text;
        bool saved=apiCompany!=null&&new ApiCatalog(home).Has(apiCompany);
        Dot.Fill=ColorOf(saved?"#08AB7D":"#ADB8C8");
        Service.ToolTip=saved?"Đã cấu hình · Chưa kiểm tra phiên đăng nhập":"Chưa ghi nhớ mật khẩu API";
        if(apiCompany!=null&&testedAccounts.TryGetValue((apiCompany.Tax,apiCompany.User),out var tested)){
            Dot.Fill=ColorOf("#08AB7D");Service.ToolTip=$"Thử kết nối thành công lúc {tested:HH:mm dd/MM/yyyy}";
            ServiceLabel.Text="Viettel · Đã thử "+tested.ToString("HH:mm");
        }
        Period.Text=r==null?(apiCompany==null?"Chọn công ty và nguồn để bắt đầu.":"Viettel S-Invoice · API"):s!.Label+" · "+(api?"API":s.Channel)+"  ·  Cập nhật lúc "+DateTimeOffset.Parse(r.Started).ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm, dd/MM/yyyy");
        bool partial=api&&ApiSettings.HasGaps(r?.State);
        if(api&&r?.State==ApiSettings.MatchedState)Period.Text="Đã đối soát hóa đơn có số · "+Period.Text;
        else if(partial)Period.Text="⚠  Chưa đủ kỳ · "+Period.Text;
        else if(api&&a?.Known!=true)Period.Text="⚠  Chưa xác nhận đủ danh sách · "+Period.Text;
        Period.ToolTip=r?.Note;
        RangeLabel.Text=s==null?"Kỳ hóa đơn":$"{s.From:dd/MM/yyyy} – {s.To:dd/MM/yyyy}";
        GoodLabel.Text=api?"Đủ XML và PDF":"XML đã xác minh";
        SyncCounts();
        Badge.Visibility=V(Brand.Visibility==Visibility.Visible&&NavCount.Text!="0");
        ReadTax.Visibility=V(viet);SyncTax.Visibility=V(viet&&(s!.Mode=="Web"&&a!.Issued||api&&a!.Items.Any(i=>i.PublicationDay!=null)));
        FieldInfo.Visibility=V(viet);
        FieldInfo.Content=api?"XML không có MCCQT · "+a!.Items.Count(i=>i.MissingXmlCode):"Thiếu trạng thái · "+(a?.Items.Count(x=>x.Facts.Incomplete)??0);
        Summary.Text=(api?$"PDF {a!.Items.Count(x=>x.HasPdf)}/{a.Items.Count} · ":"")+a?.Summary;
        ContinueButton.Visibility=V(r is {State:"Gián đoạn",Scope.Mode:"Web" or "Api"});
        if(apiCompany!=null)MissingButton.Content=partial?"Tra lại cả kỳ":"Tải phần thiếu";
        MissingButton.IsEnabled=partial||a?.Items.Any(x=>x.Missing||api&&!x.HasPdf||x.Entry.Status=="Thiếu")==true;
        OutsideButton.Content=$"Tệp ngoài danh sách ({a?.Outside.Count})";OutsideButton.Visibility=V(a?.Outside.Count>0);
        WebTab.Content=api?"Theo API Viettel":FileOnly?"Số tiền XML":s?.Provider=="VIETTEL"&&s.Mode=="Web"?"Theo Viettel":"Theo bảng kê";
        changing=true;
        var old=FilterBox.SelectedIndex;
        var choices=new[]{"Tất cả hóa đơn","Cần kiểm tra","Thiếu XML","XML đạt","Đã vào gói","Chưa vào gói","Thay thế / bị thay","Chưa rõ gửi CQT","Xung đột","Có sẵn","Tải mới","Lỗi gói / vắng","Cần tải lại","Thiếu trạng thái","Mã không khớp","CQT từ chối","Chờ phản hồi","CQT chấp nhận","Điều chỉnh","Chờ nghiệp vụ","Chưa gửi","Dữ liệu cũ"};
        if(api){
            choices[19]="Liên quan nghiệp vụ";
            choices=[..choices,"Thiếu PDF","Đủ XML và PDF","XML không có MCCQT"];
        }
        FilterBox.ItemsSource=choices.Select((name,k)=>$"{name} ({a?.Items.Count(i=>Accept(i,k))??0})").ToArray();
        FilterBox.SelectedIndex=old<0||old>=choices.Length?0:old;
        changing=false;
        ApplyFilter();
    }
    static bool RequiresAttention(CheckedRow i)=>i.NeedsAttention;
    void UpdateStatistics(){
        bool api=report?.Run.Scope.Mode=="Api";
        // Summarise all matching invoices, not just this page. The counters are
        // independent of completeness of the source period and of ZIP eligibility.
        var rows=HasPortal?filtered:report?.Items;
        bool subset=HasPortal&&(report?.Known!=true||filtered.Count!=report.Items.Count);
        CountLabel.Text=subset?"Số hóa đơn hiển thị":"Tổng hóa đơn";
        GrandLabel.Text=subset?"Tổng theo danh sách":"Tổng thanh toán";
        CountAll.Text=rows?.Count.ToString()??"—";
        GoodCount.Text=rows?.Count(i=>i.Entry.Verified&&(!api||i.HasPdf)).ToString()??"—";
        ReviewCount.Text=(rows?.Count(RequiresAttention)??0).ToString();
        CountAll.ToolTip=HasPortal?"Đếm tất cả các trang theo bộ lọc hiện tại.":null;
        var amounts=rows?.Select(i=>i.Entry.Amounts??i.Row.Listed).ToArray()??[];
        var currency=amounts.FirstOrDefault()?.Currency;
        bool single=amounts.Length>0&&!string.IsNullOrEmpty(currency)&&amounts.All(m=>m?.Paid!=null&&m.Currency==currency);
        Grand.Text="—";
        if(single){
            try{Grand.Text=DisplayRow.F(amounts.Sum(m=>m!.Paid))+" "+(currency=="VND"?"₫":currency);}
            catch(OverflowException){single=false;}
        }
        Grand.ToolTip=!single&&amounts.Length>0?"Không cộng khi khác tiền tệ, thiếu số tiền hoặc vượt giới hạn.":
            api?"Tổng thanh toán theo các dòng đang lọc trên mọi trang, gồm cả chứng từ thay thế và bị thay thế. Không dùng làm doanh thu.":null;
        ColTotal.Header=single&&currency=="VND"?"Tổng tiền (₫)":"Tổng tiền";
    }
    bool Accept(CheckedRow i,int k)=>k switch{
        1=>RequiresAttention(i),2=>i.Missing,3=>i.Entry.Verified,4=>i.Packed,5=>!i.Packed,
        6=>i.Business.Contains("thay thế",StringComparison.OrdinalIgnoreCase),
        7=>i.Facts.Sent.Missing,8=>i.Entry.Status=="Xung đột",
        9=>i.Entry.Status=="Đã có",10=>i.Entry.Status=="Đã tải",11=>i.Entry.Ready&&!i.Packed&&i.Zip!="Ngoài phạm vi",
        12=>i.Entry.Status=="Thiếu"&&i.Review,13=>i.Facts.Incomplete,14=>i.Facts.Mismatch,15=>i.Facts.Sent.Value=="CQT từ chối",
        16=>i.Facts.Sent.Value.Contains("Chờ phản hồi"),17=>i.Facts.Sent.Value=="CQT chấp nhận",18=>i.Business=="Điều chỉnh",
        19=>i.Business!="",20=>i.Facts.Sent.Value=="Chưa gửi",21=>i.Facts.All.Any(f=>f.Stale),22=>!i.HasPdf,23=>i.HasPdf&&i.Entry.Verified,24=>i.MissingXmlCode,_=>true};
    bool expanded;
    DateOnly? fromLimit,toLimit;
    void UpdateColumns(){
        if(issuedFields.Length==0)return;
        IssuedToggle.Visibility=V(portal&&!showSearch);
        Results.GridLinesVisibility=portal?DataGridGridLinesVisibility.All:DataGridGridLinesVisibility.Horizontal;
        Results.VerticalGridLinesBrush=ColorOf("#E3E7EF");
        Results.AlternationCount=portal?2:1;
        if(portal){
            foreach(var c in Results.Columns)
                if(c!=ColCheck&&!issuedFields.Any(f=>f.Column==c))c.Visibility=Visibility.Collapsed;
            ColCheck.Visibility=Visibility.Visible;
            FitColumns();return;
        }
        foreach(var f in issuedFields)f.Column.Visibility=Visibility.Collapsed;
        IssuedPanel.Visibility=SyncPortal.Visibility=Visibility.Collapsed;
        if(here==ViewId.Sales)Stats.Visibility=Visibility.Visible;
        FieldInfo.Visibility=V(report?.Run.Scope.Provider=="VIETTEL");
        Results.FrozenColumnCount=0;ColCheck.Width=51;
        ColBadge.Header=HasPortal?"Tình trạng tệp":"Trạng thái";
        bool slim=Surface.ActualWidth<1070;
        bool api=report?.Run.Scope.Mode=="Api",simple=!web&&!expanded;
        ColCheck.Visibility=ColDay.Visibility=ColFiles.Visibility=ColBadge.Visibility=ColArrow.Visibility=V(simple);
        ColSee.Visibility=ColState.Visibility=V(expanded&&!slim);
        ColTotal.Visibility=V(!web);
        ColXml.Visibility=ColPacked.Visibility=V(expanded);
        ColPdf.Visibility=V(!simple&&api);
        bool viet=report?.Run.Scope.Provider=="VIETTEL"&&!api;
        bool wide=Surface.ActualWidth>=1540;
        ColNet.Visibility=ColVat.Visibility=V(web&&(!viet||wide));
        ColWebTotal.Visibility=ColWebState.Visibility=V(web);
        ColBoth.Visibility=V(web&&(!viet||Surface.ActualWidth>=1850));
        ColTaxState.Visibility=ColTaxCode.Visibility=ColDeclaredState.Visibility=ColPaperState.Visibility=V(web&&viet);
        ColCustomer.Header=web?"Người mua":"Khách hàng";
        ColState.Header=api?"API · CQT":report?.Run.Scope.Provider=="VIETTEL"?"Viettel · CQT":"Nguồn · CQT";
        foreach(var (name,c) in extras)c.Visibility=V(web&&selectedExtras.Contains(c)&&(!(name is "Trước thuế" or "Tiền thuế")||viet&&!wide));
        FitColumns();
        foreach(var b in new[]{AuditTab,WebTab}){
            bool active=web==(b==WebTab);
            b.Background=active?Brushes.White:Brushes.Transparent;
            b.Foreground=ColorOf(active?"#C31835":"#536782");
        }
    }
    void FitColumns(){
        if(portal){FitIssued();return;}
        if(!expanded&&!web){
            foreach(var (c,w) in new (DataGridColumn,double)[]{(ColNumberCell,14),(ColDay,14),(ColCustomer,24),(ColTotal,16),(ColFiles,15),(ColBadge,15)})
                c.Width=new DataGridLength(w,DataGridLengthUnitType.Star);
            return;
        }
        var visible=Results.Columns.Where(c=>c.Visibility==Visibility.Visible&&!extras.Values.Contains(c)).ToArray();
        if(visible.Length==0||Results.ActualWidth<=1)return;
        int Weight(DataGridColumn c)=>c.SortMemberPath switch {
            "NumberCell"=>14,"Customer"=>web?16:21,"Net"=>12,"Vat"=>11,"WebTotal"=>13,
            "WebState"=>14,"TaxState"=>13,"TaxCode"=>12,"DeclaredState"=>13,"PaperState"=>13,"Pdf"=>10,"Both"=>13,"Total"=>15,"Xml"=>16,"Packed"=>13,"See"=>7,_=>16
        };
        double available=Results.ActualWidth-SystemParameters.VerticalScrollBarWidth-4;
        bool more=web&&selectedExtras.Count>0;
        var sum=visible.Sum(Weight);
        foreach(var c in visible){
            c.Width=!more&&c==ColCustomer?new DataGridLength(1,DataGridLengthUnitType.Star):
                new DataGridLength(Math.Max(40,Math.Floor((more?Math.Max(1100,available):available)*Weight(c)/sum)));
        }
    }
    HashSet<DataGridTextColumn> selectedExtras=[];
    void ColumnsClick(object sender,RoutedEventArgs e){
        if(portal){IssuedColumnsMenu();return;}
        var menu=new ContextMenu{PlacementTarget=ColumnsButton,Placement=PlacementMode.Bottom};
        foreach(var (label,col) in extras){
            var opt=new MenuItem{Header=label,IsCheckable=true,IsChecked=selectedExtras.Contains(col),StaysOpenOnClick=true};
            opt.Click+=(_,_)=>{if(!selectedExtras.Add(col))selectedExtras.Remove(col);UpdateColumns();};
            menu.Items.Add(opt);
        }
        menu.IsOpen=true;
    }
    void ApplyFilter(){
        if(changing||FilterBox==null||Results==null)return;
        string needle=CheckedRow.Norm(Search.Text);
        Placeholder.Visibility=V(Search.Text=="");
        bool InRange(CheckedRow row){
            if(fromLimit==null&&toLimit==null)return true;
            var day=HasPortal&&byPublication?row.PublicationDay:row.Entry.XmlDate??(row.Row.Date==default?(DateOnly?)null:row.Row.Date);
            if(day==null)return false;
            return (fromLimit==null||day>=fromLimit)&&(toLimit==null||day<=toLimit);
        }
        var data=(report?.Items??[]).Where(i=>(here!=ViewId.Review||RequiresAttention(i))&&Accept(i,FilterBox.SelectedIndex)&&InRange(i)&&criteria.Includes(i)&&
            (i.Matches(needle)||HasPortal&&(CheckedRow.Norm(DisplayRow.StatusOf(i)).Contains(needle)||
                CheckedRow.Norm(i.Entry.Preview?.BuyerPerson??"").Contains(needle))));
        object? Order(CheckedRow i)=>sort switch{
            "PortalDay"=>i.PublicationDay??i.Entry.XmlDate??i.Row.Date,
            "PortalState"=>DisplayRow.StatusOf(i),"PortalNumber"=>InvoiceOrder(i),"PortalForm"=>Model(i),
            "PortalReport"=>ReportLabel(i),"PortalAgreement"=>i.Facts.Portal?.Agreement??i.Row.Web?.Agreement,
            "ListNet"=>(i.Entry.Amounts??i.Row.Listed)?.Net,"ListVat"=>(i.Entry.Amounts??i.Row.Listed)?.Vat,
            "ListPaid"=>(i.Entry.Amounts??i.Row.Listed)?.Paid,"ListCurrency"=>(i.Entry.Amounts??i.Row.Listed)?.Currency,
            "Day"=>i.Entry.XmlDate??i.Row.Date,"NumberCell"=>i.Entry.Number.PadLeft(24,'0'),"Customer"=>i.Buyer,"Total"=>i.Entry.Amounts?.Paid??i.Row.Listed?.Paid,"WebTotal"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Paid,
            "Net"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Net,"Vat"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Vat,
            "State" or "WebState"=>DisplayRow.StatusOf(i),"Xml" or "Both"=>i.Result,"Packed"=>i.Zip,"TaxState"=>i.Facts.Sent.Label,"TaxCode"=>i.Facts.Code.Label,"DeclaredState"=>i.Facts.Declared.Label,"PaperState"=>i.Facts.Converted.Label,_=>i.Position};
        var ordered=desc?data.OrderByDescending(Order):data.OrderBy(Order);
        filtered=(sort=="PortalDay"?ordered.ThenByDescending(PublishedClock).ThenByDescending(InvoiceOrder):ordered).ToList();
        UpdateStatistics();
        chosenKeys.IntersectWith(filtered.Select(i=>i.Row.Key));
        DrawPage();
    }
    void DrawPage(){
        UpdateColumns();
        int count=filtered.Count,pages=Math.Max(1,(count+size-1)/size);
        page=Math.Clamp(page,1,pages);
        int offset=(page-1)*size;
        var items=filtered.Skip(offset).Take(size).Select((i,n)=>new DisplayRow(i,web||expanded,report?.Issued==true,FileOnly){LineNumber=offset+n+1}).ToList();
        redrawing=true;
        try{
            Results.ItemsSource=items;
            foreach(var item in items.Where(i=>chosenKeys.Contains(i.Source.Row.Key)))Results.SelectedItems.Add(item);
        }finally{redrawing=false;}
        EmptyText.Visibility=V(count==0);
        EmptyText.Text=report==null?"Kết quả sẽ hiển thị sau khi lập danh sách.":report.Items.Count==0?report.Summary:"Không có hóa đơn phù hợp.";
        pageRange=(count==0?"0":$"{offset+1}–{offset+items.Count}")+$" / {count} hóa đơn"+(report?.Items.Count>count?$" (lọc từ {report.Items.Count})":"");
        ShowSelection();
        Pager.Children.Clear();
        void Add(string name,int target,bool active=false){
            var b=new Button{Content=name,Style=(Style)FindResource("Quiet"),MinWidth=32,Height=32,Margin=new Thickness(2,0,2,0),IsEnabled=target>0&&target<=pages};
            if(active){b.Background=ColorOf("#FFF0F2");b.BorderBrush=ColorOf("#F3BFC6");b.Foreground=ColorOf("#C31835");}
            b.Click+=(_,_)=>{page=target;DrawPage();Scroller()?.ScrollToHome();};Pager.Children.Add(b);
        }
        Add("‹",page-1);
        int max=Surface.ActualWidth<1070?4:7,first=Math.Max(1,Math.Min(page-max/2,pages-max+1));
        for(int i=first;i<=Math.Min(pages,first+max-1);i++)Add(i.ToString(),i,i==page);
        Add("›",page+1);
        bool limited=criteria!=new IssuedFilter()||FilterBox.SelectedIndex>0||Search.Text!=""||fromLimit!=null||toLimit!=null;
        ResetButton.Visibility=V(limited);RestoreOrder.Visibility=V(sort!=""&&sort!="PortalDay");
        ColumnsButton.Visibility=V(portal||web);CaptionStrip.Visibility=V(portal||web||expanded||limited);
        if(report?.Run.Scope is {} period){
            RangeLabel.Text=$"{fromLimit??period.From:dd/MM/yyyy} – {toLimit??period.To:dd/MM/yyyy}";
            RangeButton.ToolTip=byPublication?"Lọc theo ngày phát hành":"Lọc theo ngày lập";
        }
        if(portal){
            TableCaption.Text="DANH SÁCH HÓA ĐƠN ĐÃ PHÁT HÀNH"+(limited?"  ·  Đang lọc":"");
            TableCaption.ToolTip="Dấu — là chưa có dữ liệu. Có thể đọc thêm qua Đồng bộ Web. Bấm tiêu đề để sắp xếp.";
            return;
        }
        var forms=filtered.Select(x=>Or(x.Row.Web?.RawForm,x.Row.Form)).Distinct().Take(2).ToArray();
        var currencies=filtered.Select(x=>(FileOnly?x.Entry.Amounts:x.Row.Listed)?.Currency).Distinct().Take(2).ToArray();
        TableCaption.Text=(sort==""?"":"Đã sắp xếp  ·  ")+(web?(forms.Length==1?$"Mẫu {forms[0]}  ·  ":"")+
            (FileOnly?"Tiền XML":filtered.Any(i=>i.Row.Listed!=null)?"Tiền nguồn":"Chưa lưu tiền nguồn · dòng có nhãn XML dùng số từ tệp")+
            (currencies.Length==1&&currencies[0]?.Length>0?" ("+currencies[0]+")":""):"Đối chiếu XML")+$"  ·  {count} hóa đơn";
        TableCaption.ToolTip=TableCaption.Text;
    }
    ScrollViewer? Scroller()=>Results.Template?.FindName("DG_ScrollViewer",Results) as ScrollViewer;
    void SwitchMode(object sender,RoutedEventArgs e){
        portal=false;
        var off=Scroller()?.VerticalOffset??0;web=sender==WebTab;expanded=sender==AuditTab;DrawPage();Results.UpdateLayout();Scroller()?.ScrollToVerticalOffset(off);
    }
    void SetFilter(int n){
        changing=true;Search.Clear();FilterBox.SelectedIndex=n;changing=false;page=1;ApplyFilter();
    }
    void ClearSearch(object sender,RoutedEventArgs e){
        ResetIssued();LimitFrom.SelectedDate=LimitTo.SelectedDate=null;fromLimit=toLimit=null;Choices.IsOpen=false;SetFilter(0);
    }
    void Metric(object sender,RoutedEventArgs e)=>SetFilter(int.Parse((string)((Button)sender).Tag));
    void FilterRows(object sender,SelectionChangedEventArgs e){if(!changing){page=1;ApplyFilter();}}
    void SearchChanged(object sender,TextChangedEventArgs e){if(!changing){page=1;ApplyFilter();}}
    void ChangeSize(object sender,SelectionChangedEventArgs e){
        if(changing||PageSize.SelectedIndex<0)return;
        size=new[]{10,20,50,100}[PageSize.SelectedIndex];page=1;SavePagePreference();DrawPage();
    }
    void ResetSort(object sender,RoutedEventArgs e){
        foreach(var col in Results.Columns)col.SortDirection=null;
        sort="";desc=false;page=1;ApplyFilter();
    }
    void OrderRows(object sender,DataGridSortingEventArgs e){
        e.Handled=true;
        desc=sort==e.Column.SortMemberPath&&!desc;sort=e.Column.SortMemberPath;
        foreach(var col in Results.Columns)col.SortDirection=null;
        e.Column.SortDirection=desc?ListSortDirection.Descending:ListSortDirection.Ascending;
        page=1;ApplyFilter();
    }
}
