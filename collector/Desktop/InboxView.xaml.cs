using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MTLInvoice;

namespace Collector;

internal sealed class MailRow {
    readonly PurchaseView? purchase;
    public PurchaseView Row=>purchase??throw new InvalidOperationException();
    public CheckedRow? Sale {get;}
    readonly DisplayRow? output;
    public FileState Files {get;}
    public MailRow(PurchaseView row){purchase=row;Files=row.State;}
    readonly bool localFile;
    public MailRow(CheckedRow sale,bool fromFile=false){
        localFile=fromFile;
        Sale=sale;
        output=new(sale,false,false,false);
        bool api=sale.Row.Source=="api";
        bool xml=sale.Entry.Verified,pdf=sale.HasPdf;
        Files=new(xml,pdf,api&&!xml&&sale.Entry.Status!="Xung đột",api&&!pdf,
            !xml?"Thiếu XML":pdf?"Đủ tệp":"Thiếu PDF",
            !api&&!pdf?"Dùng đúng nguồn Web hoặc tệp ban đầu để bổ sung PDF.":!xml?sale.Entry.Reason:!pdf?"Tải lại PDF từ Viettel.":"Đã kiểm tra tệp.",sale.Review);
    }
    public string Id=>Sale?.Row.Key??purchase?.File?.Hash??"";
    public bool Invoice=>Id!="";
    public bool Review=>Sale?.NeedsAttention??(Row.NeedsReview||Row.WaitingLink||Files.Review);
    public bool Marked {get;set;}
    public DateTime Date=>Sale is {} s?s.Entry.XmlDate?.ToDateTime(TimeOnly.MinValue)??DateTime.MinValue:Row.Date;
    public string Day=>Date==DateTime.MinValue?"—":Date.ToString("dd/MM/yyyy");
    public string DayHint=>!Invoice?"Ngày thư":Review?"Cần kiểm tra":"";
    public string Number=>Sale?.Entry.Number??purchase?.Data?.Number??"—";
    public string Series=>Sale?.Row.Series??purchase?.Data?.Series??"";
    public string Supplier=>output is {} d?DisplayRow.Or(d.CompanyText,DisplayRow.Or(d.PersonText,"—")):
        Row.Data?.Seller is {Length:>0} name?name:Row.WaitingLink?"Tra cứu hóa đơn · "+Receipt:Row.File==null?"Thư cần kiểm tra":"XML cần đối chiếu";
    public string Tax=>Sale is {} s?s.BuyerTax==""?"":"MST "+s.BuyerTax:Row.Data==null?Why:"MST "+Row.Data.SellerTax;
    public decimal? Total=>output?.DisplayMoney?.Paid??purchase?.Data?.Total;
    public string Net=>DisplayRow.F(output?.DisplayMoney?.Net??purchase?.Data?.Net);
    public string Vat=>DisplayRow.F(output?.DisplayMoney?.Vat??purchase?.Data?.Vat);
    public string Currency=>output?.DisplayMoney?.Currency??purchase?.Currency??"";
    public string Amount=>DisplayRow.F(Total)+(Currency is "VND" or ""?"":" "+Currency);
    public string Via=>Sale!=null?localFile?"Tệp":Sale.Row.Source switch{"api"=>"Viettel API","viettel" or "misa" or "normal" or "cash"=>"Web",_=>"Tệp"}:
        string.Join(" + ",Row.Origins.Select(o=>o.Method).Distinct());
    public string Receipt=>output?.InvoiceStatus??Row.Origins[0].Source;
    public string Account=>Receipt;
    public string Mailbox=>purchase?.Origins.FirstOrDefault()?.Account.Split('·')[0].Trim()??"";
    public string Received=>purchase?.Origins.FirstOrDefault()?.Received.ToString("dd/MM/yyyy")??"";
    public string Issued=>output?.Published??"";
    public string Status=>Invoice?Files.Label:Row.WaitingLink?"Chờ tải":"Cần kiểm tra";
    public string Why=>Invoice?Files.Reason+(purchase?.Reason is {Length:>0} note?" · "+note:""):Row.Reason;
    public string Tip=>Supplier+"\n"+Via+" · "+Receipt+"\n"+Why;
    public string Tint=>Files.Pair?"#E3F7F0":Files.Review?"#FFEDEF":"#FFF4DE";
    public string Ink=>Files.Pair?"#007755":Files.Review?"#AD2142":"#994900";
    public string XMLHint=>Files.Xml?"Mở XML trên máy":Files.GetXml?"Tải bù XML":"XML · "+Why;
    public string PDFHint=>Files.Pdf?"Mở PDF trên máy":Files.GetPdf?"Tải bù PDF":"PDF · "+Why;
    public Visibility XMLReady=>Files.Xml?Visibility.Visible:Visibility.Collapsed;
    public Visibility PDFReady=>Files.Pdf?Visibility.Visible:Visibility.Collapsed;
    public Visibility XMLMissing=>Files.Xml?Visibility.Collapsed:Visibility.Visible;
    public Visibility PDFMissing=>Files.Pdf?Visibility.Collapsed:Visibility.Visible;
}
internal partial class InboxView : UserControl {
    internal record Choice(string Id,string Label){ public override string ToString()=>Label; }
    internal record State(InvoiceFilter Filter,string Quick,int Segment,int Page,int Size,string Sort,bool Desc,int Method,SupplierContact? Contact=null,double Scroll=0);
    internal Action<MailRow,string>? FileAction;
    internal Action<MailRow>? InspectAction;
    internal Action? Updated,AuditAction,ResetAction;
    internal Func<CheckedRow,bool>? Additional;
    internal string OtherFilters="";
    readonly HashSet<string> chosen=[];
    internal IEnumerable<MailRow> Scope=>VisibleRows.Where(x=>x.Invoice&&(chosen.Count==0||chosen.Contains(x.Id)));
    internal IEnumerable<string> Selection=>chosen;
    internal string? Preference;
    List<CheckedRow>? sales;
    string? scope;
    bool fromFile;
    internal void Sales(List<CheckedRow> rows,string key,State? restore,bool local){
        fromFile=local;
        bool reset=key!=scope;
        var current=reset?restore:Snapshot();
        scope=key;sales=rows;
        SetupButton.Visibility=DirectoryButton.Visibility=Account.Visibility=Visibility.Collapsed;
        AuditButton.Visibility=Visibility.Visible;
        Placeholder.Text="Tìm số hóa đơn, khách hàng, MST, hàng hóa…";
        Table.Columns[3].Header="Khách hàng";
        changing=true;
        Method.ItemsSource=new[]{"Mọi nguồn","Viettel API","Web","Tệp"};
        Set([],null,null,current,false,reset);
    }
    public void ReturnTo(MailRow item,bool focus){
        int i=VisibleRows.IndexOf(item);
        if(i<0)return;
        page=i/sizes[SizeBox.SelectedIndex]+1;
        RenderPage();
        Table.SelectedItem=item;Table.ScrollIntoView(item);Table.UpdateLayout();
        if(focus)(Table.ItemContainerGenerator.ContainerFromItem(item) as DataGridRow)?.Focus();
    }
    ScrollViewer? Scroll=>Table.Template?.FindName("DG_ScrollViewer",Table) as ScrollViewer;
    double restoreScroll;
    void Reconcile(object sender,RoutedEventArgs e)=>AuditAction?.Invoke();
    void Reset(object sender,RoutedEventArgs e){
        changing=true;Filter=new();Query.Clear();Account.SelectedIndex=Method.SelectedIndex=segment=0;
        ResetAction?.Invoke();changing=false;Draw(true);
    }
    void Columns(object sender,RoutedEventArgs e){
        var menu=new ContextMenu{PlacementTarget=(Button)sender};
        foreach(int i in sales==null?new[]{5,9,10,11,12}:new[]{5,8,9,10}){
            var col=Table.Columns[i];
            var item=new MenuItem{Header=col.Header,IsCheckable=true,IsChecked=col.Visibility==Visibility.Visible,StaysOpenOnClick=true};
            item.Click+=(_,_)=>{
                col.Visibility=item.IsChecked?Visibility.Visible:Visibility.Collapsed;
                if(Preference!=null)try{Local.Atomic(Preference,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(Table.Columns.Select(x=>x.Visibility==Visibility.Visible).ToArray()));}
                catch(Exception){FilterInfo.Text="Không ghi được tùy chọn cột.";FilterInfo.Visibility=Visibility.Visible;}
                FitColumns();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    void RestoreColumns(){
        bool[]? settings=null;
        try{if(Preference!=null&&Local.Safe(Preference)&&System.IO.File.Exists(Preference))
            settings=System.Text.Json.JsonSerializer.Deserialize<bool[]>(System.IO.File.ReadAllBytes(Preference));}catch(Exception){}
        foreach(int i in new[]{5,8,9,10,11,12})Table.Columns[i].Visibility=(settings?.Length==Table.Columns.Count?settings[i]:i==5)?Visibility.Visible:Visibility.Collapsed;
        FitColumns();
    }
    void Tick(object sender,RoutedEventArgs e){
        if(sender is CheckBox {DataContext:MailRow r} b)Mark(r,b.IsChecked==true);
        Updated?.Invoke();PageTick();
    }
    void Mark(MailRow r,bool on){
        if(!r.Invoice)return;
        r.Marked=on;
        if(on)chosen.Add(r.Id);else chosen.Remove(r.Id);
    }
    internal void RestoreSelection(IEnumerable<string> ids){
        var marked=ids.ToHashSet();
        foreach(var row in VisibleRows)Mark(row,marked.Contains(row.Id));
        Table.Items.Refresh();PageTick();Updated?.Invoke();
    }
    void TickPage(object sender,RoutedEventArgs e){
        foreach(MailRow r in Table.Items)Mark(r,SelectPage.IsChecked==true);
        Table.Items.Refresh();PageTick();Updated?.Invoke();
    }
    void PageTick()=>SelectPage.IsChecked=Table.Items.OfType<MailRow>().Any(x=>x.Invoice)&&Table.Items.OfType<MailRow>().Where(x=>x.Invoice).All(x=>x.Marked);
    internal Action? ConfigureAction,FilterAction,LeaveAction,ResultsAction,DirectoryAction;
    internal InvoiceFilter Filter=new();
    List<PurchaseView> all=[];
    internal List<MailRow> VisibleRows=[];
    internal bool reviewing;
    int segment,page=1;
    string sort="Date";
    bool desc=true,changing=true;
    SupplierContact? contact;
    readonly int[] sizes=[10,20,50,100];
    internal InboxView(){
        InitializeComponent();
        Method.ItemsSource=new[]{"Cách đọc","IMAP","Thunderbird","Nhập cũ"};Method.SelectedIndex=0;
        SizeBox.ItemsSource=sizes.Select(n=>n+" / trang").ToArray();SizeBox.SelectedIndex=1;
        changing=false;
    }
    internal State Snapshot()=>new(Filter,Query.Text,segment,page,SizeBox.SelectedIndex,sort,desc,Method.SelectedIndex,contact,Scroll?.VerticalOffset??0);
    internal void Set(List<PurchaseView> rows,MailRun? run,MailPlan? plan,State? state,bool past,bool reset=true){
        if(reset)chosen.Clear();restoreScroll=state?.Scroll??0;RestoreColumns();
        changing=true;all=rows;contact=state?.Contact;
        var labels=rows.SelectMany(r=>r.Origins).Where(o=>o.Box!="").Select(o=>new Choice(o.Box,o.Account));
        Account.ItemsSource=new[]{new Choice("","Tất cả hộp thư")}.Concat((plan?.Boxes??[]).Select(b=>new Choice(b.MailboxId,b.Label)).Concat(labels).DistinctBy(c=>c.Id)).ToArray();
        Method.SelectedIndex=state?.Method??0;SourceResults.Visibility=run?.Results.Count>0?Visibility.Visible:Visibility.Collapsed;
        Filter=state?.Filter??new();Query.Text=state?.Quick??"";
        Account.SelectedValue=Filter.Account;
        if(Account.SelectedIndex<0){Account.SelectedIndex=0;Filter=Filter with{Account=""};}
        segment=state?.Segment??0;page=state?.Page??1;SizeBox.SelectedIndex=state?.Size??1;
        sort=state?.Sort??"Date";desc=state?.Desc??true;
        AllRuns.Visibility=past?Visibility.Visible:Visibility.Collapsed;
        SourceResults.ToolTip=run?.Summary;
        Value0.ToolTip=run?.Summary??"Chưa quét";
        changing=false;Draw();
    }
    internal void RefreshMode(bool review){
        if(reviewing==review)return;
        reviewing=review;
        Draw();
    }
    internal void Draw(bool reset=false){
        if(changing)return;
        if(reset)page=1;
        Placeholder.Visibility=Query.Text==""?Visibility.Visible:Visibility.Collapsed;
        Range.Content=Filter.From==null&&Filter.To==null?"▣   Tất cả ngày   ⌄":$"{Filter.From:dd/MM/yyyy} – {Filter.To:dd/MM/yyyy}";
        Strip.Visibility=Segments.Visibility=reviewing?Visibility.Collapsed:Visibility.Visible;
        if(contact!=null&&(contact.Sender!=Query.Text||contact.Tax!=Filter.Seller))contact=null;
        var selected=all.Where(r=>{
            var subset=Method.SelectedIndex>0?r.Origins.Where(o=>o.Method==Method.SelectedItem as string).ToArray():r.Origins;
            if(contact!=null){
                if(r.Data?.SellerTax!=contact.Tax)return false;
                subset=subset.Where(o=>o.Sender==contact.Sender).ToArray();
            }
            return subset.Length>0&&(r with{Origins=subset}).Matches(Filter,Query.Text.Trim());
        }).ToArray();
        var source=sales==null?selected.Select(x=>new MailRow(x)).ToArray():
            sales.Where(i=>Additional?.Invoke(i)!=false).Select(i=>new MailRow(i,fromFile)).Where(x=>
                (Method.SelectedIndex<=0||x.Via==Method.SelectedItem as string)&&
                (Filter.From==null||x.Date>=Filter.From)&&(Filter.To==null||x.Date<=Filter.To)&&
                (x.Sale!.Matches(CheckedRow.Norm(Query.Text))||CheckedRow.Norm(x.Receipt+" "+x.Supplier).Contains(CheckedRow.Norm(Query.Text)))).ToArray();
        int count=source.Count(x=>x.Invoice),pairs=source.Count(x=>x.Files.Pair),waiting=selected.Count(r=>r.WaitingLink);
        All.Content="Tất cả hóa đơn  "+count;Stored.Content="Đủ tệp  "+pairs;Missing.Content="Thiếu tệp  "+(count-pairs);
        Problems.Content="Cần kiểm tra  "+source.Count(x=>x.Review);
        Deferred.Content="Chờ tải  "+waiting;
        Deferred.Visibility=waiting==0?Visibility.Collapsed:Visibility.Visible;
        if(segment==4&&waiting==0)segment=3;
        var hints=string.Join(" · ",new[]{Filter.Source,Filter.Seller,Filter.Buyer,Filter.Product,Filter.Series,Filter.Number,Filter.Tax,
            Filter.Minimum?.ToString(),Filter.Maximum?.ToString(),OtherFilters}.Where(x=>!string.IsNullOrWhiteSpace(x)));
        FilterInfo.Text=hints;FilterInfo.Visibility=hints.Length>0?Visibility.Visible:Visibility.Collapsed;
        ClearFilters.Visibility=hints!=""||Filter!=new InvoiceFilter()||Query.Text!=""||Method.SelectedIndex>0?Visibility.Visible:Visibility.Collapsed;
        foreach(var b in new[]{All,Stored,Missing,Problems,Deferred}){
            bool on=Segments.Children.IndexOf(b)==segment;
            b.Foreground=on?Brushes.Crimson:Brushes.SlateGray;
            b.BorderBrush=on?Brushes.Crimson:Brushes.Transparent;b.BorderThickness=new Thickness(0,0,0,2);
            b.FontWeight=on?FontWeights.Bold:FontWeights.Normal;
        }
        var data=source.Where(x=>reviewing?x.Review&&!x.Row.WaitingLink:segment switch{
            1=>x.Files.Pair,2=>x.Invoice&&!x.Files.Pair,3=>x.Review,4=>!x.Invoice&&x.Row.WaitingLink,_=>x.Invoice});
        object OrderBy(MailRow r)=>sort switch{"Number"=>r.Number,"Total"=>r.Total??decimal.MinValue,_=>r.Date};
        VisibleRows=(desc?data.OrderByDescending(OrderBy):data.OrderBy(OrderBy)).ThenByDescending(r=>r.Number).ToList();
        chosen.IntersectWith(VisibleRows.Select(x=>x.Id));
        foreach(var row in VisibleRows)row.Marked=chosen.Contains(row.Id);
        var invoices=VisibleRows.Where(x=>x.Invoice).ToArray();
        Value0.Text=invoices.Length.ToString();Value1.Text=invoices.Count(x=>x.Files.Pair).ToString();
        Value2.Text=invoices.Count(x=>!x.Files.Pair).ToString();
        var sums=invoices.Where(x=>x.Sale!=null||x.Row.Approved).ToArray();
        var units=sums.Select(x=>x.Currency).Distinct().ToArray();
        Value3.Text=units.Length>1?"Nhiều loại tiền":sums.Any(x=>x.Total==null||x.Currency=="")?"Chưa đủ dữ liệu":
            DisplayRow.F(sums.Sum(x=>x.Total??0))+" "+(units.FirstOrDefault() is null or "VND"?"₫":units[0]);
        Value3.ToolTip=sales==null?"Chỉ cộng hóa đơn đủ điều kiện Excel, độc lập với PDF.":"Tổng danh sách theo bộ lọc, có thể gồm hóa đơn bị thay thế.";
        Updated?.Invoke();
        RenderPage();
    }
    void RenderPage(){
        foreach(var col in Table.Columns)col.SortDirection=col.SortMemberPath==sort?desc?ListSortDirection.Descending:ListSortDirection.Ascending:null;
        int n=VisibleRows.Count,size=sizes[SizeBox.SelectedIndex],last=Math.Max(1,(n+size-1)/size);
        page=Math.Clamp(page,1,last);
        Table.ItemsSource=VisibleRows.Skip((page-1)*size).Take(size).ToArray();
        PageTick();
        if(Table.Items.Count>0)Table.ScrollIntoView(Table.Items[0]);
        if(restoreScroll>0){var y=restoreScroll;var prior=scope;Dispatcher.InvokeAsync(()=>{if(prior==scope)Scroll?.ScrollToVerticalOffset(y);});restoreScroll=0;}
        Counter.Text=n==0?"0 kết quả":$"{(page-1)*size+1}–{Math.Min(n,page*size)} trong {n} kết quả";
        Empty.Text=n!=0?"":sales!=null&&sales.Count==0?"Chưa có hóa đơn đầu ra. Chọn Tải hóa đơn.":sales!=null||all.Count>0?"Không có kết quả phù hợp với bộ lọc.":reviewing?"Không có mục cần kiểm tra.":"Chưa có dữ liệu. Chọn Cấu hình email để gắn INBOX hoặc nhập từ MTL Invoice 1.5.";
        Back.IsEnabled=page>1;Forward.IsEnabled=page<last;
        Pages.Children.Clear();
        int start=Math.Max(1,Math.Min(page-2,last-4));
        foreach(int i in Enumerable.Range(start,Math.Min(5,last))){
            var button=new Button{Content=i,Padding=new Thickness(9,4,9,4),FontSize=12,Margin=new Thickness(1,0,1,0),
                BorderBrush=i==page?Brushes.LightPink:Brushes.Transparent,Background=i==page?Brushes.LavenderBlush:Brushes.White,
                Foreground=i==page?Brushes.Crimson:Brushes.SlateGray};
            button.Click+=(_,_)=>{page=i;Draw();};Pages.Children.Add(button);
        }
    }
    void FitColumns(){
        if(Table.Columns.Count<13)return;
        double w=ActualWidth;
        double[] widths=w<925?[33,87,90,125,105,90,125,111]:[42,102,114,165,133,118,155,114];
        double room=w-25-widths.Where((_,i)=>Table.Columns[i].Visibility==Visibility.Visible).Sum()
            -Table.Columns.Skip(8).Where(c=>c.Visibility==Visibility.Visible).Sum(c=>c.Width.Value);
        double[] share=[0,.08,.1,.48,.14,.1,.1,0];
        for(int i=0;i<8;i++){
            var c=Table.Columns[i];c.MinWidth=widths[i];c.Width=widths[i]+Math.Floor(share[i]*Math.Max(room,0));
        }
    }
    void Fit(object sender,SizeChangedEventArgs e){
        FitColumns();
        bool small=ActualWidth<920,shorter=ActualHeight<520;
        Strip.Height=shorter?60:ActualHeight<680?76:89;
        Strip.Padding=new Thickness(0,shorter?5:12,0,shorter?5:12);
        foreach(var symbol in new[]{Symbol0,Symbol1,Symbol2,Symbol3})symbol.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        Strip.Margin=new Thickness(0,0,0,shorter?7:ActualHeight<680?14:20);
        Account.Visibility=sales!=null||ActualWidth<972?Visibility.Collapsed:Visibility.Visible;
        Method.Width=small?133:143;Account.Width=small?125:182;Range.MinWidth=small?112:184;Range.MaxWidth=small?145:232;
        Tabs.Height=shorter?37:46;Toolbar.Padding=new Thickness(14,shorter?3:9,14,shorter?3:9);
        Table.RowHeight=shorter?52:ActualHeight<680?52:59;
        Table.ColumnHeaderHeight=shorter?31:41;
        Footer.Padding=new Thickness(14,shorter?2:7,14,shorter?2:7);
    }
    void ShowDirectory(object sender,RoutedEventArgs e)=>DirectoryAction?.Invoke();
    void ShowResults(object sender,RoutedEventArgs e)=>ResultsAction?.Invoke();
    void Configure(object sender,RoutedEventArgs e)=>ConfigureAction?.Invoke();
    void Filters(object sender,RoutedEventArgs e)=>FilterAction?.Invoke();
    void LeaveRun(object sender,RoutedEventArgs e)=>LeaveAction?.Invoke();
    void Changed(object sender,RoutedEventArgs e){
        if(changing)return;
        Filter=Filter with{Account=Account.SelectedValue as string??""};Draw(true);
    }
    void SelectSegment(object sender,RoutedEventArgs e){segment=Segments.Children.IndexOf((Button)sender);Draw(true);}
    void Turn(object sender,RoutedEventArgs e){page+=sender==Back?-1:1;Draw();}
    void Order(object sender,DataGridSortingEventArgs e){
        e.Handled=true;desc=e.Column.SortMemberPath!=sort||!desc;sort=e.Column.SortMemberPath;Draw(true);
    }
    void Inspect(object sender,MouseButtonEventArgs e){
        for(var o=e.OriginalSource as DependencyObject;o is Visual&&o!=sender;o=VisualTreeHelper.GetParent(o))
            if(o is System.Windows.Controls.Primitives.ButtonBase)return;
        if(sender is DataGridRow {Item:MailRow item}&&!e.Handled)InspectAction?.Invoke(item);
    }
    void Press(object sender,KeyEventArgs e){
        if(e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase)return;
        if(e.Key==Key.Enter&&Table.SelectedItem is MailRow item){e.Handled=true;InspectAction?.Invoke(item);}
    }
    void OpenFile(object sender,RoutedEventArgs e){
        e.Handled=true;
        if(sender is Button {DataContext:MailRow item} b)FileAction?.Invoke(item,(string)b.Tag);
    }
}
