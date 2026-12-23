using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MTLInvoice;

namespace Collector;

internal record MailRow(PurchaseView Row){
    public DateTime Date=>Row.Date;
    public string Day=>Date==DateTime.MinValue?"—":Date.ToString("dd/MM/yyyy");
    public string DayHint=>Row.File==null?"Ngày thư":"";
    public string Number=>Row.Data?.Number??"—";
    public string Series=>Row.Data?.Series??"";
    public string Supplier=>Row.Data?.Seller is {Length:>0} name?name:Row.WaitingLink?"Tra cứu hóa đơn · "+Receipt:Row.File==null?"Thư cần kiểm tra":"XML cần đối chiếu";
    public string Tax=>!Row.Approved?Why:"MST "+Row.Data!.SellerTax;
    public decimal? Total=>Row.Data?.Total;
    public string Amount=>Total is {} value?value.ToString("#,##0.##"):"—";
    public string Via=>string.Join(" + ",Row.Origins.Select(o=>o.Method).Distinct());
    public string Receipt=>Row.Origins[0].Source;
    public string Account=>Receipt+" · "+Row.Origins[0].Account+(Row.Origins.Length>1?" +"+(Row.Origins.Length-1):"");
    public string Status=>Row.WaitingLink?"↗  Chờ tải":Row.Approved?"✓  Đã lưu":"⚠  Cần kiểm tra";
    public string Why=>Row.WaitingLink?"Chưa tải XML · Chưa kiểm tra MST người mua.":Row.Approved?"Đúng MST và khớp SHA-256. Chưa xác minh chữ ký.":Row.Reason;
    public string Tip=>Supplier+"\n"+string.Join("\n",Row.Origins.Select(o=>o.Method+" · "+o.Source+" · "+o.Account).Distinct())+"\n"+Why;
    public string Tint=>Row.WaitingLink?"#EAF3FF":Row.Approved?"#E3F7F0":"#FFF4DE";
    public string Ink=>Row.WaitingLink?"#2059AB":Row.Approved?"#007755":"#994900";
    public Visibility HasFile=>Row.File!=null&&Row.Data!=null?Visibility.Visible:Visibility.Collapsed;
}

internal partial class InboxView : UserControl {
    internal record Choice(string Id,string Label){ public override string ToString()=>Label; }
    internal record State(InvoiceFilter Filter,string Quick,int Segment,int Page,int Size,string Sort,bool Desc,int Method,SupplierContact? Contact=null);
    internal Action? ConfigureAction,FilterAction,LeaveAction,ResultsAction,DirectoryAction;
    internal Action<PurchaseView,bool>? DetailAction;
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
    internal State Snapshot()=>new(Filter,Query.Text,segment,page,SizeBox.SelectedIndex,sort,desc,Method.SelectedIndex,contact);
    internal void Set(List<PurchaseView> rows,MailRun? run,MailPlan? plan,State? state,bool past){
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
        Value0.Text=(run?.Read??0).ToString("N0");
        Value0.ToolTip=run?.Summary??"Chưa quét";
        changing=false;Draw();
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
        int saved=selected.Count(r=>r.Approved);
        int waiting=selected.Count(r=>r.WaitingLink),review=selected.Count(r=>r.NeedsReview);
        Value1.Text=saved.ToString("N0");
        Value2.Text=review.ToString("N0");
        Value3.Text=selected.Where(r=>r.Approved).Sum(r=>r.Data!.Total??0).ToString("#,##0.##")+" ₫";
        All.Content="Tất cả   "+selected.Length;Stored.Content="Đã lưu   "+saved;Problems.Content="Cần kiểm tra   "+review;
        Deferred.Content="Chờ tải   "+waiting;
        foreach(var b in new[]{All,Stored,Problems,Deferred}){
            bool on=Segments.Children.IndexOf(b)==segment;
            b.Foreground=on?Brushes.Crimson:Brushes.SlateGray;
            b.BorderBrush=on?Brushes.Crimson:Brushes.Transparent;b.BorderThickness=new Thickness(0,0,0,2);
            b.FontWeight=on?FontWeights.Bold:FontWeights.Normal;
        }
        var data=selected.Where(r=>reviewing?r.NeedsReview:segment switch{1=>r.Approved,2=>r.NeedsReview,3=>r.WaitingLink,_=>true}).Select(r=>new MailRow(r));
        object OrderBy(MailRow r)=>sort switch{"Number"=>r.Number,"Total"=>r.Total??decimal.MinValue,_=>r.Date};
        VisibleRows=(desc?data.OrderByDescending(OrderBy):data.OrderBy(OrderBy)).ThenByDescending(r=>r.Number).ToList();
        foreach(var col in Table.Columns)col.SortDirection=col.SortMemberPath==sort?desc?ListSortDirection.Descending:ListSortDirection.Ascending:null;
        int n=VisibleRows.Count,size=sizes[SizeBox.SelectedIndex],last=Math.Max(1,(n+size-1)/size);
        page=Math.Clamp(page,1,last);
        Table.ItemsSource=VisibleRows.Skip((page-1)*size).Take(size).ToArray();
        if(Table.Items.Count>0)Table.ScrollIntoView(Table.Items[0]);
        Counter.Text=n==0?"0 kết quả":$"{(page-1)*size+1}–{Math.Min(n,page*size)} trong {n} kết quả";
        Empty.Text=n!=0?"":all.Count>0?"Không có kết quả phù hợp với bộ lọc.":reviewing?"Không có mục cần kiểm tra.":"Chưa có dữ liệu. Chọn Cấu hình email để gắn INBOX hoặc nhập từ MTL Invoice 1.5.";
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
    void Fit(object sender,SizeChangedEventArgs e){
        if(Table.Columns.Count==7){
            double extra=Math.Max(0,ActualWidth-22-94-105-175-110-126-142-86);
            double[] minimum=[94,105,175,110,126,142,86];
            double[] shares=[.07,.09,.44,.10,.19,.09,.02];
            for(int i=0;i<minimum.Length;i++)Table.Columns[i].Width=minimum[i]+Math.Floor(shares[i]*extra);
        }
        bool small=ActualWidth<920,shorter=ActualHeight<520;
        Strip.Height=shorter?60:ActualHeight<680?76:89;
        Strip.Padding=new Thickness(0,shorter?5:12,0,shorter?5:12);
        foreach(var symbol in new[]{Symbol0,Symbol1,Symbol2,Symbol3})symbol.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        Strip.Margin=new Thickness(0,0,0,shorter?7:ActualHeight<680?14:20);
        Method.Width=small?133:143;Account.Width=small?125:182;Range.MinWidth=small?112:184;Range.MaxWidth=small?145:232;
        Tabs.Height=shorter?37:46;Toolbar.Padding=new Thickness(14,shorter?3:9,14,shorter?3:9);
        Table.RowHeight=shorter?46:ActualHeight<680?52:59;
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
        if(sender is DataGridRow {Item:MailRow item}&&!e.Handled)DetailAction?.Invoke(item.Row,false);
    }
    void Press(object sender,KeyEventArgs e){
        if(e.Key==Key.Enter&&Table.SelectedItem is MailRow item){e.Handled=true;DetailAction?.Invoke(item.Row,false);}
    }
    void OpenFile(object sender,RoutedEventArgs e){if(sender is Button {DataContext:MailRow item})DetailAction?.Invoke(item.Row,true);}
}
