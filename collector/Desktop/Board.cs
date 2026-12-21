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
    public Thickness Pad=>Fill=="Transparent"?new(0):new(6,3,6,3);
    public FontWeight Weight=>Strong?FontWeights.SemiBold:FontWeights.Normal;
    public double Size=>Fill=="Transparent"&&Full==null?14:12.5;
}
internal sealed class DisplayRow(CheckedRow item,bool web,bool issued,bool fileOnly)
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
    public Pair NumberCell=>new(item.Code+(web&&W?.Index!=null?"  #"+W.Index:""),R.Day+(E.XmlDate!=null&&E.XmlDate!=R.Date?"  ◷":""),"#155997",Strong:true,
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
    public Pair Total=>new(Amount(DisplayMoney),Or(DisplayMoney?.Currency,"—")+
        (R.Listed!=null&&E.Amounts==null?(R.Source=="viettel"?" · Theo Viettel":" · Bảng kê"):R.Listed!=null&&E.Amounts!=null&&Store.Compare(R.Listed,E.Amounts)!=""?(R.Source=="viettel"?" · Lệch Viettel":" · Lệch nguồn"):""),Strong:true,Right:true);
    public string Sent=>item.Facts.Sent.Label;
    public Pair State=>new(E.Issue,"Gửi CQT · "+Sent,"#1F5696",Strong:true,Full:E.Issue+"\n"+item.Facts.Sent.Info);
    public Pair WebState=>E.Issue switch {
        "Hóa đơn thay thế" or "Thay thế"=>new(E.Issue,"","#6941B4","#F1EDFF",true),
        "Bị thay thế" or "Chưa xác định"=>new(E.Issue,"","#52657E","#EEF2F7",true),
        _=>new(E.Issue,"","#225B9E","#EDF4FF",true)
    };
    static Pair StatusCell(FieldFact field){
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
    public string Clock=>Or(W?.Clock,"—");
    public string Form=>Or(W?.RawForm,R.Form);
    public string Date=>E.XmlDate?.ToString("dd/MM/yyyy")??"—";
    public string NetText=>Net.Main;
    public string VatText=>Vat.Main;
    public string Currency=>Or(SourceMoney?.Currency,"—");
    public string Ordinal=>W?.Index?.ToString()??"—";
    public string Report=>Or(W?.Report);
    public string Agreement=>Or(W?.Agreement);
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
        Range.Text=pageRange+(chosenKeys.Count==0?"":$" · Đã chọn {chosenKeys.Count}");
    }
    SalesSource SalesSnapshot()=>new(report??throw new Stop("Chọn lượt thu thập."),filtered,chosenKeys);
    void ExportSales(object sender,RoutedEventArgs e)=>Safe(()=>{
        var window=new SalesDialog(DB,SalesSnapshot()){Owner=this};
        window.ShowDialog();
    });
    string sort="";
    bool desc;
    readonly Dictionary<string,DataGridTextColumn> extras=new();
    static Visibility V(bool on)=>on?Visibility.Visible:Visibility.Collapsed;
    static SolidColorBrush ColorOf(string hex)=>(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    bool FileOnly=>report?.Run.Scope.Mode=="File"&&report.Items.All(x=>x.Row.Listed==null);
    static string Or(string? s,string fallback="Chưa xác định")=>DisplayRow.Or(s,fallback);
    void InitBoard(){
        Results.SizeChanged+=(_,_)=>FitColumns();
        changing=true;
        PageSize.ItemsSource=new[]{"10 dòng","20 dòng","50 dòng","100 dòng"};PageSize.SelectedIndex=ReadPagePreference();
        size=new[]{10,20,50,100}[PageSize.SelectedIndex];
        foreach(var (title,prop) in new[]{("Giờ phát hành","Clock"),("Mẫu","Form"),("Ngày lập XML","Date"),("Trước thuế","NetText"),("Tiền thuế","VatText"),("Loại tiền","Currency"),("STT nguồn","Ordinal"),("Báo cáo 04/SS","Report"),("Văn bản thỏa thuận","Agreement")}){
            var col=new DataGridTextColumn{Header=title,Binding=new System.Windows.Data.Binding(prop),Visibility=Visibility.Collapsed,Width=145,CanUserSort=false};
            extras.Add(title,col);Results.Columns.Add(col);
        }
        foreach(ListBoxItem li in Nav.Items)li.ToolTip=li.Content is string label?label:"Cần kiểm tra";
        changing=false;
    }
    void ResizeView(object sender,SizeChangedEventArgs e){
        if(Results==null)return;
        double width=Surface.ActualWidth;bool narrow=width<=1370,shorter=Surface.ActualHeight<815,tiny=Surface.ActualHeight<590;
        Rail.Width=new(narrow?66:width<1380?192:214);
        Brand.Visibility=NavTitle.Visibility=NavFoot.Visibility=V(!narrow);
        ReviewIcon.Visibility=LostIcon.Visibility=InZipIcon.Visibility=V(width>1060);
        TopBar.Height=tiny?36:shorter?46:58;
        Body.Margin=shorter?new Thickness(13,8,13,8):new Thickness(28,18,28,14);
        Metrics.Margin=new Thickness(4,tiny?3:shorter?8:16,4,tiny?3:shorter?8:16);
        GoodNote.Visibility=ReviewNote.Visibility=LostNote.Visibility=InZipNote.Visibility=V(!tiny);
        Stats.Margin=Heading.Margin=new Thickness(0,0,0,tiny?5:shorter?10:16);
        TitleText.FontSize=shorter?22:25;
        Tools.Margin=new Thickness(12,tiny?4:shorter?7:12,12,tiny?4:shorter?7:12);
        Foot.Margin=new Thickness(12,tiny?3:7,12,tiny?3:7);
        Ring.Width=Ring.Height=tiny?49:shorter?62:74;
        Rate.FontSize=tiny?11:13;
        FilterBox.Width=width<1080?155:190;
        Results.RowHeight=shorter?48:Surface.ActualWidth>1680?55:51;
        Results.ColumnHeaderHeight=tiny?30:38;
        UpdateColumns();SetRing();
    }
    void SetRing(){
        var a=report;
        bool known=a is {Known:true,Items.Count:>0,Inventory:false};
        double ratio=known?(double)a!.Verified/a.Items.Count:0;
        Rate.Text=known?(100*ratio).ToString("0.#",CultureInfo.GetCultureInfo("vi-VN"))+"%":"—";
        Track.Stroke=ColorOf(!known?"#E4EAF2":a!.Missing>0?"#ED6275":"#F3B64D");
        Arc.StrokeDashArray=new DoubleCollection{Math.PI*(Ring.Width-6)*ratio/6,100};
    }
    void UpdateIdentityHeading(){
        var scope=Nav.SelectedIndex==4?null:report?.Run.Scope;
        Company.Text=apiCompany?.Name??scope?.Company??Or(Companies.Text,"Chọn hồ sơ doanh nghiệp");
        Company.ToolTip=Company.Text;
        Seller.Text="MST  "+(apiCompany?.Tax??scope?.Tax??Tax.Text);
    }
    void ShowReport(Audit? a){
        if(report?.Run.Id!=a?.Run.Id)chosenKeys.Clear();
        SalesButton.IsEnabled=a!=null;
        if(report?.Run.Id!=a?.Run.Id){changing=true;FilterBox.SelectedIndex=0;changing=false;page=1;sort="";desc=false;Search.Clear();web=a?.Run.Scope is {Provider:"VIETTEL",Mode:"Web"};}
        report=a;
        var r=a?.Run;
        var s=r?.Scope;
        UpdateIdentityHeading();
        Period.Text=r==null?(apiCompany==null?"Chọn Thu thập mới để bắt đầu.":"API Viettel  ·  "+apiCompany.Root):$"{(s!.Mode=="Api"?s.Channel:s.Label)}  │  {a!.Basis} {s.From:dd/MM/yyyy} – {s.To:dd/MM/yyyy}  │  {Time(r.Started)}  ·  {r.State}";
        Period.ToolTip=Period.Text+(r==null?"":"\n"+r.Note);
        GoodLabel.Text=a is {Known:false}&&r?.State!="Đang chạy"?"XML đạt kiểm tra tệp":"XML đã xác minh";
        bool viet=s?.Provider=="VIETTEL";
        ReadTax.Visibility=V(viet);SyncTax.Visibility=V(viet&&s!.Mode=="Web"&&a!.Issued);
        FieldInfo.Visibility=V(viet&&s!.Mode!="Api");
        FieldInfo.Content="Thiếu trạng thái · "+(a?.Items.Count(x=>x.Facts.Incomplete)??0);
        GoodCount.Text=(a?.Verified??0).ToString();
        Denominator.Text=a is {Known:true}?" / "+a.Items.Count:"";
        GoodNote.Text=a==null?"Chưa có lượt chạy":$"{a.Verified-a.VerifiedNew} có sẵn · {a.VerifiedNew} tải mới";
        ReviewCount.Text=NavCount.Text=(a?.Review??0).ToString();
        ReviewLabel.Text=a?.Related>0&&a.Related==a.Review?"Chờ nghiệp vụ":"Cần kiểm tra";
        ReviewNote.Text=a?.Related>0?$"{a.Related} HĐ liên quan":"Xem nguyên nhân";
        LostCount.Text=a is {Known:true,Inventory:false}?a.Missing.ToString():"—";
        LostNote.Text=a?.Inventory==true?"Chỉ lập danh sách":"Theo danh sách nguồn";
        InZipCount.Text=a?.Bundle==null?"—":a.Packed+(a.Options.NewOnly?" / "+a.Eligible:a.Known?" / "+a.Items.Count:"");
        InZipNote.Text=a?.Errors.Length>0?"Gói lỗi":a?.Options.NewOnly==true?"Chỉ tệp mới":"Chưa xác nhận nhập";
        SetRing();
        bool api=s?.Mode=="Api";
        int pdfCount=api?a!.Items.Count(i=>i.HasPdf):0;
        bool ok=(!api||pdfCount==a!.Items.Count)&&a is {Known:true,ZipVerified:true}&&a.Good==a.Items.Count&&a.Eligible==a.Packed;
        bool info=a==null||!a.Known||a.Inventory||a.Items.Count==0;
        Notice.Background=ColorOf(info?"#F0F6FF":ok?"#EDF9F3":"#FFF9ED");
        Sign.Text=info?"\uE946":ok?"\uE73E":"\uE7BA";
        Summary.Foreground=Sign.Foreground=NoticeButton.Foreground=ColorOf(info?"#214E83":ok?"#11674F":"#784510");
        Summary.Text=a?.Summary??"Tự đăng nhập nhà cung cấp hoặc chọn tệp XML trên máy.";
        if(r?.State=="Đang chạy")Summary.Text="Đang thu thập · "+a!.Items.Count+" khóa nguồn ghi nhận. Đợi kiểm tra cuối kỳ.";
        if(api)Summary.Text=$"PDF {pdfCount}/{a!.Items.Count}  ·  "+Summary.Text;
        else if(a==null&&apiCompany!=null)Summary.Text="Chọn Thu thập API để tải XML và PDF cho công ty này.";
        Summary.ToolTip=Summary.Text;
        NoticeButton.Content=a?.Explained==true?$"Xem {a.Review} hóa đơn   →":a==null?"Cách đọc kết quả   →":"Đối chiếu chênh lệch   →";
        MissingButton.Visibility=V(a is {Known:true,Inventory:false,Missing:>0}||api&&pdfCount<a!.Items.Count);
        ContinueButton.Visibility=V(r is {State:"Gián đoạn",Scope.Mode:"Web" or "Api"}&&!r.Note.Contains("quyền"));
        OutsideButton.Content=$"Tệp ngoài danh sách ({a?.Outside.Count})";OutsideButton.Visibility=V(a?.Outside.Count>0);
        WebTab.Content=api?"Theo API Viettel":FileOnly?"Số tiền XML":s?.Provider=="VIETTEL"&&s.Mode=="Web"?"Theo Viettel":"Theo bảng kê";
        changing=true;
        var old=FilterBox.SelectedIndex;
        var choices=new[]{"Tất cả hóa đơn","Cần kiểm tra","Thiếu XML","XML đạt","Đã vào gói","Chưa vào gói","Thay thế / bị thay","Chưa rõ gửi CQT","Xung đột","Có sẵn","Tải mới","Lỗi gói / vắng","Cần tải lại","Thiếu trạng thái","Mã không khớp","CQT từ chối","Chờ phản hồi","CQT chấp nhận","Điều chỉnh","Chờ nghiệp vụ","Chưa gửi","Dữ liệu cũ"};
        if(api)choices=[..choices,"Thiếu PDF","Đủ XML và PDF"];
        FilterBox.ItemsSource=choices.Select((name,k)=>$"{name} ({a?.Items.Count(i=>Accept(i,k))??0})").ToArray();
        FilterBox.SelectedIndex=old<0||old>=choices.Length?0:old;
        changing=false;
        ApplyFilter();
    }
    static bool Accept(CheckedRow i,int k)=>k switch{
        1=>i.Review,2=>i.Missing,3=>i.Entry.Verified,4=>i.Packed,5=>!i.Packed,
        6=>i.Business.Contains("thay thế",StringComparison.OrdinalIgnoreCase),
        7=>i.Facts.Sent.Missing,8=>i.Entry.Status=="Xung đột",
        9=>i.Entry.Status=="Đã có",10=>i.Entry.Status=="Đã tải",11=>i.Entry.Ready&&!i.Packed&&i.Zip!="Ngoài phạm vi",
        12=>i.Entry.Status=="Thiếu"&&i.Review,13=>i.Facts.Incomplete,14=>i.Facts.Mismatch,15=>i.Facts.Sent.Value=="CQT từ chối",
        16=>i.Facts.Sent.Value.Contains("Chờ phản hồi"),17=>i.Facts.Sent.Value=="CQT chấp nhận",18=>i.Business=="Điều chỉnh",
        19=>i.Business!="",20=>i.Facts.Sent.Value=="Chưa gửi",21=>i.Facts.All.Any(f=>f.Stale),22=>!i.HasPdf,23=>i.HasPdf&&i.Entry.Verified,_=>true};
    void UpdateColumns(){
        bool slim=Surface.ActualWidth<1070;
        ColSee.Visibility=V(!web&&!slim);
        ColTotal.Visibility=ColXml.Visibility=ColPacked.Visibility=V(!web);
        ColState.Visibility=V(!web&&!slim);
        bool api=report?.Run.Scope.Mode=="Api";
        ColPdf.Visibility=V(api);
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
        var data=(report?.Items??[]).Where(i=>Accept(i,FilterBox.SelectedIndex)&&i.Matches(needle));
        object? Order(CheckedRow i)=>sort switch{
            "Customer"=>i.Buyer,"Total"=>i.Entry.Amounts?.Paid??i.Row.Listed?.Paid,"WebTotal"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Paid,
            "Net"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Net,"Vat"=>(FileOnly?i.Entry.Amounts:i.Row.Listed??i.Entry.Amounts)?.Vat,
            "State" or "WebState"=>i.Entry.Issue,"Xml" or "Both"=>i.Result,"Packed"=>i.Zip,"TaxState"=>i.Facts.Sent.Label,"TaxCode"=>i.Facts.Code.Label,"DeclaredState"=>i.Facts.Declared.Label,"PaperState"=>i.Facts.Converted.Label,_=>i.Position};
        filtered=(desc?data.OrderByDescending(Order):data.OrderBy(Order)).ToList();
        chosenKeys.IntersectWith(filtered.Select(i=>i.Row.Key));
        DrawPage();
    }
    void DrawPage(){
        UpdateColumns();
        int count=filtered.Count,pages=Math.Max(1,(count+size-1)/size);
        page=Math.Clamp(page,1,pages);
        int offset=(page-1)*size;
        var items=filtered.Skip(offset).Take(size).Select(i=>new DisplayRow(i,web,report?.Issued==true,FileOnly)).ToList();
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
            var b=new Button{Content=name,Style=(Style)FindResource("Quiet"),MinWidth=30,Height=32,IsEnabled=target>0&&target<=pages};
            if(active){b.Background=ColorOf("#FFF0F2");b.BorderBrush=ColorOf("#F3BFC6");b.Foreground=ColorOf("#C31835");}
            b.Click+=(_,_)=>{page=target;DrawPage();Scroller()?.ScrollToHome();};Pager.Children.Add(b);
        }
        Add("‹",page-1);
        int max=Surface.ActualWidth<1070?4:7,first=Math.Max(1,Math.Min(page-max/2,pages-max+1));
        for(int i=first;i<=Math.Min(pages,first+max-1);i++)Add(i.ToString(),i,i==page);
        Add("›",page+1);
        bool limited=FilterBox.SelectedIndex>0||Search.Text!="";
        ResetButton.Visibility=V(limited);RestoreOrder.Visibility=V(sort!="");
        ColumnsButton.Visibility=V(web);CaptionStrip.Visibility=V(web||limited||sort!=""||report?.Run.Scope.Provider=="VIETTEL");
        var forms=filtered.Select(x=>Or(x.Row.Web?.RawForm,x.Row.Form)).Distinct().Take(2).ToArray();
        var currencies=filtered.Select(x=>(FileOnly?x.Entry.Amounts:x.Row.Listed)?.Currency).Distinct().Take(2).ToArray();
        TableCaption.Text=(sort==""?"":"Đã sắp xếp  ·  ")+(web?(forms.Length==1?$"Mẫu {forms[0]}  ·  ":"")+
            (FileOnly?"Tiền XML":filtered.Any(i=>i.Row.Listed!=null)?"Tiền nguồn":"Chưa lưu tiền nguồn · dòng có nhãn XML dùng số từ tệp")+
            (currencies.Length==1&&currencies[0]?.Length>0?" ("+currencies[0]+")":""):"Đối chiếu XML")+$"  ·  {count} hóa đơn";
        TableCaption.ToolTip=TableCaption.Text;
    }
    ScrollViewer? Scroller()=>Results.Template?.FindName("DG_ScrollViewer",Results) as ScrollViewer;
    void SwitchMode(object sender,RoutedEventArgs e){
        var off=Scroller()?.VerticalOffset??0;web=sender==WebTab;DrawPage();Results.UpdateLayout();Scroller()?.ScrollToVerticalOffset(off);
    }
    void SetFilter(int n){
        changing=true;Search.Clear();FilterBox.SelectedIndex=n;changing=false;page=1;ApplyFilter();
    }
    void ClearSearch(object sender,RoutedEventArgs e)=>SetFilter(0);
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
