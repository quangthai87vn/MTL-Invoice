using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Collector;

// View-only mapping. Never substitute file availability for a business status.
internal sealed partial class DisplayRow
{
    public int LineNumber {get;init;}
    public string InvoiceCode=>"#"+Source.Code;
    public string Published=>Source.PublicationDay!=null?IssueDay:Day=="—"?Day:Day+" · lập";
    public string NumberTip=>InvoiceCode+"\nNgày phát hành "+IssueDay+"\nNgày lập "+Day+"\n"+Badge.Tip;
    public string PersonText=>HasBuyerFields?E.Preview!.BuyerPerson:Source.Buyer;
    public string CompanyText=>HasBuyerFields?E.Preview!.BuyerCompany:"";
    bool HasBuyerFields=>E.Verified&&E.Preview is {} p&&(p.BuyerCompany!=""||p.BuyerPerson!="");
    public string BuyerLabel=>HasBuyerFields?"Họ tên:  ":"Người mua:  ";
    public string BuyerTip=>BuyerLabel+PersonText+"\nCông ty:  "+CompanyText+"\nMST:  "+CustomerTax;
    public Pair ListNet=>new(F(DisplayMoney?.Net),Right:true);
    public Pair ListVat=>new(F(DisplayMoney?.Vat),Right:true);
    public Pair ListPaid=>new(F(DisplayMoney?.Paid),Right:true,Strong:true);
    public string ListCurrency=>Or(DisplayMoney?.Currency,"—");
    public string InvoiceStatus=>StatusOf(Source);
    public static string StatusOf(CheckedRow row)
    {
        var entry=row.Entry;
        if(row.Facts.Portal?.Status is {Length:>0} live)return live;
        if(entry.Replaced)return "Bị thay thế";
        if(row.Row.Source!="api")return entry.Issue;
        // A source group alone does not prove issuance. Preserve uncertain and
        // non-original statuses, including related documents without a verified link.
        if(entry.Issue!="Nhóm gốc")return entry.Issue;
        if(entry.Reference!=null||row.Business!="")return Or(row.Business,"Chứng từ liên quan");
        return entry.Verified&&row.PublicationDay!=null?"Đã phát hành":"Chưa xác định";
    }
    public Pair InvoiceBadge {
        get {
            string label=InvoiceStatus;
            string tip=Source.Facts.Portal is {} p?"Viettel Web · "+FieldFact.Local(p.At):
                E.Replaced?"Tham chiếu XML thay thế đã khớp":
                R.Source=="api"?"API Viettel · "+R.Status+(E.Verified?" · Đã xác minh XML":""):"Trạng thái nguồn";
            string ink="#FFFFFF",fill=label switch{
                "Đã phát hành"=>"#3868CB",
                "Hóa đơn thay thế" or "Thay thế"=>"#B64907",
                "Xóa bỏ" or "Đã hủy" or "Đã huỷ" or "Bị hủy" or "Bị huỷ"=>"#B52240",
                _ when label.Contains("điều chỉnh",StringComparison.OrdinalIgnoreCase)=>"#704AB0",
                _=>""
            };
            if(fill==""){ink="#263750";fill="#E4E8EE";}
            return new(label,Ink:ink,Fill:fill,Strong:true,Full:label+"\n"+tip);
        }
    }
}

public partial class MainWindow
{
    bool portal,showSearch,searchPinned;
    bool RoomForSearch=>Surface.ActualWidth>=1720&&Surface.ActualHeight>=960;
    bool HasPortal=>report?.Run.Scope is {Provider:"VIETTEL",Mode:"Api" or "Web"};
    // Names correspond to the visible fields of the issued-invoices grid.
    // Widths are minima. On a narrow display the default view keeps the essentials.
    record IssuedField(DataGridColumn Column,int Width,int Priority);
    IssuedField[] issuedFields=[];
    HashSet<DataGridColumn>? customIssued;
    void InitIssued(){
        issuedFields=[
            new(IssuedIndex,46,2),new(IssuedActions,112,0),new(IssuedForm,102,4),
            new(IssuedNumber,153,0),new(IssuedBuyer,172,0),new(IssuedNet,131,3),
            new(IssuedVat,112,3),new(IssuedPaid,123,0),new(IssuedCurrency,82,7),
            new(IssuedConverted,135,9),new(IssuedDeclaration,131,8),new(IssuedSent,126,6),
            new(IssuedCode,110,5),new(IssuedReport,113,10),new(IssuedAgreement,154,11),
            new(IssuedStatus,155,0)
        ];
        IssuedBasis.ItemsSource=new[]{"Ngày phát hành","Ngày lập"};
    }
    void FitIssued()
    {
        double available=Results.ActualWidth-SystemParameters.VerticalScrollBarWidth-5;
        if(available<=0||issuedFields.Length==0)return;
        const int check=38;
        ColCheck.Width=check;
        var visible=customIssued??[];
        if(customIssued==null){
            double used=check;
            foreach(var group in issuedFields.GroupBy(f=>f.Priority).OrderBy(g=>g.Key)){
                var w=group.Sum(f=>f.Width);
                if(group.Key!=0&&used+w>available)continue;
                used+=w;
                foreach(var f in group)visible.Add(f.Column);
            }
        }
        var spare=Math.Max(0,available-check-issuedFields.Where(f=>visible.Contains(f.Column)).Sum(f=>f.Width));
        foreach(var f in issuedFields){
            var c=f.Column;
            c.Visibility=V(visible.Contains(c));
            if(!visible.Contains(c))continue;
            c.Width=c==IssuedBuyer?new DataGridLength(1,DataGridLengthUnitType.Star):
                new DataGridLength(f.Width+Math.Floor(spare*f.Width/5100));
        }
        IssuedBuyer.MinWidth=172;
        Results.FrozenColumnCount=customIssued!=null&&spare==0&&available>640?5:0;
        SyncPortal.Visibility=V(SyncTax.Visibility==Visibility.Visible&&available>=860);
        FieldInfo.Visibility=V(available>=1040);
        IssuedScroll.MaxHeight=Math.Clamp(Surface.ActualHeight-535,112,320);
        IssuedToggle.Visibility=V(!showSearch);
        IssuedPanel.Visibility=V(showSearch);
        // Keep the search form usable on short laptop screens.
        if(showSearch&&Nav.SelectedIndex==0&&Surface.ActualHeight<730)Stats.Visibility=Visibility.Collapsed;
        else if(Nav.SelectedIndex==0)Stats.Visibility=Visibility.Visible;
    }
    void IssuedColumnsMenu(){
        var menu=new ContextMenu{PlacementTarget=ColumnsButton,Placement=PlacementMode.Bottom};
        void Choice(string title,Action act){
            var m=new MenuItem{Header=title};m.Click+=(_,_)=>{act();FitIssued();};menu.Items.Add(m);
        }
        Choice("Tự động theo cửa sổ",()=>customIssued=null);
        Choice("Hiện đủ 16 cột",()=>customIssued=issuedFields.Select(f=>f.Column).ToHashSet());
        menu.Items.Add(new Separator());
        foreach(var field in issuedFields){
            var col=field.Column;
            var opt=new MenuItem{Header=col.Header,IsEnabled=field.Priority!=0,IsCheckable=true,
                IsChecked=col.Visibility==Visibility.Visible,StaysOpenOnClick=true};
            opt.Click+=(_,_)=>{
                customIssued??=issuedFields.Where(f=>f.Column.Visibility==Visibility.Visible).Select(f=>f.Column).ToHashSet();
                if(opt.IsChecked)customIssued.Add(col);else customIssued.Remove(col);
                FitIssued();
            };
            menu.Items.Add(opt);
        }
        menu.IsOpen=true;
    }
    void IssuedDetail(object sender,RoutedEventArgs e){
        if(sender is Button {DataContext:DisplayRow row}&&!vm.Busy)OpenDetail(row.Source);
    }
    void ToggleIssued(object sender,RoutedEventArgs e){
        searchPinned=true;showSearch=!showSearch;FitIssued();
        if(showSearch){IssuedScroll.ScrollToTop();IssuedQuery.Focus();}
    }

    record IssuedFilter(string Number="",string Form="",string Series="",string State="",string Sent="",string Report=""){
        public bool Includes(CheckedRow i)=>
            (Number==""||CheckedRow.Norm(i.Code).Contains(Number)||CheckedRow.Norm(i.Entry.Number).Contains(Number))&&
            (Form==""||Model(i)==Form)&&(Series==""||i.Row.Series==Series)&&
            (State==""||DisplayRow.StatusOf(i)==State)&&(Sent==""||SentLabel(i)==Sent)&&
            (Report==""||ReportLabel(i)==Report);
    }
    static string SentLabel(CheckedRow i)=>i.Facts.Sent.Stale?"Dữ liệu cũ":i.Facts.Sent.Label;
    static string ReportLabel(CheckedRow i)=>Or(i.Facts.Portal?.Report??i.Row.Web?.Report,"Chưa có dữ liệu");
    static string Model(CheckedRow i)=>Or(i.Row.Web?.RawForm,i.Row.Form);
    IssuedFilter criteria=new();
    bool byPublication;
    static string Picked(ComboBox box)=>box.SelectedIndex<=0?"":(string)box.SelectedItem;
    void PopulateIssued(bool reset){
        if(reset){
            criteria=new();customIssued=null;IssuedQuery.Clear();QueryError.Text="";
            portal=HasPortal;
            byPublication=false;
            searchPinned=false;showSearch=portal&&RoomForSearch;
        }
        if(!HasPortal)return;
        var a=report!;
        IssuedSeller.Text=a.Run.Scope.Company+" (MST "+a.Run.Scope.Tax+")";
        void OptionsFor(ComboBox box,Func<CheckedRow,string> get){
            string prior=reset?"":Picked(box);
            var options=a.Items.Select(get).Where(t=>t!="").Distinct().Order().ToList();
            if(prior!=""&&!options.Contains(prior))options.Add(prior);
            options.Insert(0,"Tất cả");box.ItemsSource=options;box.SelectedIndex=Math.Max(0,options.IndexOf(prior));
        }
        OptionsFor(IssuedModel,Model);OptionsFor(IssuedSeries,i=>i.Row.Series);
        OptionsFor(IssuedState,DisplayRow.StatusOf);OptionsFor(IssuedTax,SentLabel);OptionsFor(Issued04,ReportLabel);
        if(reset)ResetIssued();
    }
    void ResetIssued(){
        criteria=new();IssuedQuery.Clear();QueryError.Text="";
        foreach(var box in new[]{IssuedModel,IssuedSeries,IssuedState,IssuedTax,Issued04})
            if(box.Items.Count>0)box.SelectedIndex=0;
        byPublication=HasPortal&&report!.Items.Any(i=>i.PublicationDay!=null);
        IssuedBasis.SelectedIndex=byPublication?0:1;
        IssuedFrom.SelectedDate=report?.Run.Scope.From.ToDateTime(TimeOnly.MinValue);
        IssuedTo.SelectedDate=report?.Run.Scope.To.ToDateTime(TimeOnly.MinValue);
    }
    void IssuedQueryKey(object sender,System.Windows.Input.KeyEventArgs e){
        if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;SearchIssued(sender,e);}
    }
    void SearchIssued(object sender,RoutedEventArgs e){
        if(IssuedFrom.SelectedDate>IssuedTo.SelectedDate){QueryError.Text="Từ ngày phải trước hoặc bằng đến ngày.";return;}
        QueryError.Text="";
        criteria=new(CheckedRow.Norm(IssuedQuery.Text),Picked(IssuedModel),Picked(IssuedSeries),
            Picked(IssuedState),Picked(IssuedTax),Picked(Issued04));
        byPublication=IssuedBasis.SelectedIndex==0;
        LimitFrom.SelectedDate=IssuedFrom.SelectedDate;LimitTo.SelectedDate=IssuedTo.SelectedDate;
        if(Surface.ActualHeight<730){showSearch=false;searchPinned=true;}
        ApplyLimits(sender,e);
    }
    internal static string PublishedClock(CheckedRow i)=>Or(i.Facts.Portal?.Clock,
        i.Row.Source=="api"?i.Row.Web?.IssueTime??"":i.Row.Web?.Clock??"");
    static string InvoiceOrder(CheckedRow i)=>i.Row.Number.TrimStart('0').PadLeft(24,'0');
    void PortalMode(object sender,RoutedEventArgs e){
        portal=true;expanded=web=false;
        if(!searchPinned)showSearch=RoomForSearch;
        desc=report?.Run.Scope.Mode=="Api";sort=desc?"PortalDay":"";page=1;
        foreach(var c in Results.Columns)c.SortDirection=null;
        ApplyFilter();
    }
}
