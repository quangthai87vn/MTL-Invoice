using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Collector;

public partial class MainWindow {
    readonly InboxView outbox=new();
    readonly Dictionary<string,InboxView.State> salesViews=[];
    readonly Dictionary<string,IssuedFilter> compactFilters=[];
    string bookKey="";
    bool legacyBoard;
    bool UsingCompact=>here==ViewId.Sales&&!legacyBoard;
    string ViewPath(string tax,string side)=>Path.Combine(home,"columns-"+Files.Sha(System.Text.Encoding.UTF8.GetBytes(tax+"|"+side))+".json");
    InboxView? detailView;
    MailRow? detailItem;
    void InitBooks(){
        SellHost.Content=outbox;
        outbox.FilterAction=SaleFilters;
        outbox.AuditAction=()=>{
            legacyBoard=true;
            if(HasPortal)PortalMode(this,new());
            BookVisibility();
        };
        outbox.ResetAction=()=>{compactFilters.Remove(bookKey);outbox.OtherFilters="";};
        foreach(var view in new[]{inbox,outbox}){
            var button=view==inbox?RepairBuy:RepairSell;
            view.Updated=()=>{
                int n=view.Scope.Sum(x=>x.Files.Count);
                button.Content=$"↻  Tải bù ({n})";
                button.ToolTip=n==0?"Xem tình trạng và kiểm kê tệp":"Xem trước phạm vi và nguyên nhân";
                button.IsEnabled=view.Scope.Any();
            };
            view.InspectAction=r=>Safe(()=>Detail(view,r));
            view.FileAction=(r,format)=>Safe(()=>FileClick(view,r,format));
        }
    }
    void UpdateSellBook(){
        if(outbox.Updated==null)return;
        var tax=report?.Run.Scope.Tax??activeCompany?.Tax??"";
        var key=tax+"|"+report?.Run.Id;
        if(key!=bookKey){
            if(bookKey!=""&&bookKey!="|")salesViews[bookKey]=outbox.Snapshot();
            bookKey=key;
        }
        var f=compactFilters.GetValueOrDefault(key)??new();
        outbox.OtherFilters=string.Join(" · ",new[]{f.Number,f.Form,f.Series,f.State,f.Sent,f.Report}.Where(x=>x!=""));
        outbox.Additional=i=>(compactFilters.GetValueOrDefault(bookKey)?.Includes(i)??true);
        outbox.Preference=ViewPath(tax,"out");
        outbox.AuditButton.Content=HasPortal?"Đối soát Viettel  ›":"Đối chiếu XML  ›";
        outbox.Sales(report?.Items??[],key,salesViews.GetValueOrDefault(key),report?.Run.Scope.Mode=="File");
    }
    void BookVisibility(){
        SellHost.Visibility=RepairSell.Visibility=V(UsingCompact);
        RepairBuy.Visibility=V(here==ViewId.Inbox);
        CompactBack.Visibility=Stats.Visibility=V(here==ViewId.Sales&&legacyBoard);
        TablePanel.Visibility=V(here==ViewId.Sales&&legacyBoard||here==ViewId.Review&&!buyReview);
    }
    void BackToBook(object sender,RoutedEventArgs e){legacyBoard=false;BookVisibility();}
    void SaleFilters(){
        var f=compactFilters.GetValueOrDefault(bookKey)??new();
        Pane("Bộ lọc đầu ra","Lọc trên toàn bộ lượt thu thập");
        var from=new DatePicker{SelectedDate=outbox.Filter.From};var to=new DatePicker{SelectedDate=outbox.Filter.To};
        void Put(string s,Control control){
            var title=Label(s,true);title.Margin=new(0,9,0,4);Contents.Children.Add(title);Contents.Children.Add(control);
        }
        Put("Ngày lập từ",from);Put("Đến ngày",to);
        var num=new TextBox{Text=f.Number};Put("Số hóa đơn",num);
        ComboBox Pick(string title,Func<CheckedRow,string> selector,string value){
            var box=new ComboBox{ItemsSource=new[]{"Tất cả"}.Concat((report?.Items??[]).Select(selector).Where(t=>t!="").Distinct().Order()).ToArray()};
            box.SelectedItem=value==""?"Tất cả":value;Put(title,box);return box;
        }
        var model=Pick("Mẫu",Model,f.Form);var series=Pick("Ký hiệu",i=>i.Row.Series,f.Series);
        var state=Pick("Trạng thái hóa đơn",DisplayRow.StatusOf,f.State);
        var sent=Pick("Gửi CQT",SentLabel,f.Sent);var other=Pick("Báo cáo 04SS",ReportLabel,f.Report);
        ActionButton("Áp dụng",()=>{
            if(from.SelectedDate>to.SelectedDate)throw new Stop("Kiểm tra khoảng ngày lập.");
            outbox.Filter=new(from.SelectedDate,to.SelectedDate);
            compactFilters[bookKey]=new(CheckedRow.Norm(num.Text),Picked(model),Picked(series),Picked(state),Picked(sent),Picked(other));
            UpdateSellBook();outbox.Draw(true);
        });
        if(HasPortal)ActionButton("Lọc theo ngày phát hành trong Đối soát Viettel",()=>{
            outbox.AuditAction!();showSearch=true;searchPinned=true;FitIssued();
        });
    }
    void Detail(InboxView view,MailRow row){
        if(!view.VisibleRows.Contains(row))return;
        if(row.Sale is {} sale)OpenDetail(sale);else ShowPurchase(row.Row,false);
        detailView=view;detailItem=row;
        int i=view.VisibleRows.IndexOf(row);
        Prev.Visibility=Next.Visibility=Visibility.Visible;
        Prev.IsEnabled=i>0;Next.IsEnabled=i+1<view.VisibleRows.Count;
        Position.Text=$"{i+1} / {view.VisibleRows.Count}";
    }
    void FileClick(InboxView view,MailRow row,string format){
        if(!view.VisibleRows.Contains(row)||vm.Busy)return;
        bool pdf=format=="PDF";
        if(!(pdf?row.Files.Pdf:row.Files.Xml)){
            if(pdf?row.Files.GetPdf:row.Files.GetXml)PreviewRepair(view,[row],format);
            else Detail(view,row);
            return;
        }
        if(row.Sale is {} sale)ShowFile(sale,pdf);
        else if(incoming is {} plan){
            using var db=new IncomingLedger(plan);
            var path=db.VerifiedPath(row.Id,pdf);
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }
    }
    void RepairClick(object sender,RoutedEventArgs e){
        var view=sender==RepairBuy?inbox:outbox;
        PreviewRepair(view,view.Scope.ToArray());
    }
    void PreviewRepair(InboxView view,MailRow[] rows,string? format=null){
        if(vm.Busy||rows.Length==0)return;
        var plan=incoming;var run=report?.Run;
        var targets=rows.Where(x=>x.Files.Count>0).Select(x=>x.Id).ToHashSet();
        int xml=rows.Count(x=>x.Files.GetXml),pdf=rows.Count(x=>x.Files.GetPdf);
        Pane("Tải bù tệp thiếu",(view==inbox?"Đầu vào":"Đầu ra")+" · "+Company.Text);
        Line("Phạm vi",format=="KHO"?"Toàn bộ kho mua vào":format!=null?"Một hóa đơn":view.Selection.Any()?"Các dòng đã chọn":"Bộ lọc trên mọi trang");
        Line("Hóa đơn",rows.Length.ToString());
        Line("XML có nguồn",xml.ToString());Line("PDF có nguồn",pdf.ToString());
        Line("Chưa có nguồn",rows.Count(x=>!x.Files.Pair&&x.Files.Count==0&&!x.Files.Review).ToString());
        Line("Cần đối chiếu",rows.Count(x=>x.Review).ToString());
        foreach(var group in rows.Where(x=>!x.Files.Pair).GroupBy(x=>x.Files.Reason))
            Note(group.Count()+" · "+group.Key);
        if(view==inbox&&plan!=null){
            Note("Đọc lại đúng thư của công ty. Giữ nguyên mốc quét và chỉ nhận tệp khớp với XML đã ghi nhận.");
            var local=rows.Where(x=>x.Files.Count>0&&x.Row.Origins.Any(o=>plan.Boxes.Any(b=>
                b.Enabled&&b.Server==null&&b.Id==(o.ConnectionId??o.Box)))).Select(x=>x.Id).ToHashSet();
            if(local.Count>0)ActionButton("Kiểm kê tệp đính kèm · Không dùng mạng",()=>RepairMail(plan,local,true));
            if(pastMail==null&&purchases.Any(x=>x.State.Count>0)&&rows.Length!=purchases.Count(x=>x.File!=null))
                ActionButton("Xem trước kiểm kê toàn kho",()=>PreviewRepair(view,purchases.Where(x=>x.File!=null).Select(x=>new MailRow(x)).ToArray(),"KHO"));
        }
        if(targets.Count==0){Note("Không có tệp có thể tải bù tự động.");return;}
        ActionButton($"Tiếp tục · Tải bù {xml+pdf} tệp",()=>{
            if(view==inbox&&plan!=null)RepairMail(plan,targets,false);
            else if(run!=null&&report?.Run==run&&run.Scope.Mode=="Api"&&apiCompany?.Tax==run.Scope.Tax)RunApi(true,repairKeys:targets);
        });
    }
    async void RepairMail(MailPlan plan,HashSet<string> ids,bool local){
        if(!ReferenceEquals(plan,incoming)||vm.Busy||mailWorking)return;
        var previousState=inbox.Snapshot();
        var selection=inbox.Selection.ToArray();
        mailWorking=true;schedule.Stop();
        try{
            await Work(async ct=>{
                var access=new CompanyBook(home).Access(plan.Tax);
                var progress=new Progress<string>(s=>{if(cancel?.Token==ct&&ReferenceEquals(plan,incoming)){vm.Message=s;vm.Notify();}});
                var result=await Task.Run(()=>MailRepair.Run(plan,ids,access,((IProgress<string>)progress).Report,ct,Discovery,local));
                if(!ReferenceEquals(plan,incoming))return "";
                await ReadInbox(previousState);
                if(!ReferenceEquals(plan,incoming))return "";
                inbox.RestoreSelection(selection);
                var reasons=purchases.Where(x=>x.File!=null&&ids.Contains(x.File.Hash)&&!x.State.Pair)
                    .GroupBy(x=>x.State.Reason).Select(g=>g.Count()+" "+g.Key);
                return result.State+" · "+result.Summary+" · "+string.Join(" · ",reasons);
            });
        }finally{mailWorking=false;if(!closing&&!smoke)schedule.Start();}
    }
    void Fold(int start,string title){
        var panel=new StackPanel();
        while(Contents.Children.Count>start){
            var element=Contents.Children[start];Contents.Children.RemoveAt(start);panel.Children.Add(element);
        }
        Contents.Children.Add(new Expander{Header=title,Content=panel,Margin=new Thickness(0,12,0,8)});
    }
    void Product(string name,string quantity,string price,string amount){
        var grid=new Grid{Margin=new(0,5,0,5)};
        int i=0;
        foreach(var value in new[]{name,quantity,price,amount}){
            grid.ColumnDefinitions.Add(new(){Width=new(i==0?1.85:i==1?.65:1.14,GridUnitType.Star)});
            var t=Label(value,i==3);t.FontSize=12.5;t.TextAlignment=i==0?TextAlignment.Left:TextAlignment.Right;
            Grid.SetColumn(t,i++);grid.Children.Add(t);
        }
        Contents.Children.Add(grid);
    }
}
