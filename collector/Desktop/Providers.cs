using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace Collector;

public partial class MainWindow
{
    string Vendor=>ProviderBox.SelectedIndex==1?"VIETTEL":"MISA";
    bool LocalFiles=>ModeBox.SelectedIndex==1;
    bool selecting,ignorePrior;
    Scope? statementScope;
    Row[]? statement;
    void ChangeProvider(object sender,SelectionChangedEventArgs e){
        if(selecting)return;
        var oldName=Companies.Text;
        var candidates=profiles.Items.Where(x=>x.Provider==Vendor).ToList();
        var saved=candidates.FirstOrDefault(x=>x.Tax==Tax.Text)??candidates.FirstOrDefault();
        current=null;ClearStatement();
        if(saved!=null)SelectScope(saved);
        else{
            Companies.ItemsSource=candidates;Companies.Text=oldName;PortalBox.Clear();FormBox.Clear();Series.Text="Tất cả";
        }
        ListOnly.IsChecked=Force.IsChecked=false;ChangeMode(sender,e);
    }
    void ChangeMode(object sender,SelectionChangedEventArgs e){
        if(selecting)return;
        SetControls();
        vm.Message=LocalFiles?"Chọn bảng kê nếu có, sau đó nhập các tệp XML hoặc ZIP.":Vendor=="MISA"?
            "Mở MISA và đăng nhập trước khi bắt đầu.":"Nhập cổng doanh nghiệp Viettel đã xác minh rồi tự đăng nhập. Nên thử với một ngày.";
        LoadData();vm.Notify();
    }
    void SetControls(){
        bool vt=Vendor=="VIETTEL",file=LocalFiles;
        ProviderName.Text=vt?"Viettel S-Invoice":"MISA meInvoice";
        Hint.Text=file?"Bảng kê là tùy chọn. Có thể nhập nhiều tệp cùng lúc.":"Đăng nhập trực tiếp trong cửa sổ MISA của Collector.";
        void Show(UIElement ui,bool yes)=>ui.Visibility=yes?Visibility.Visible:Visibility.Collapsed;
        Show(PortalArea,vt&&!file);Show(Hint,!vt||file);
        foreach(var el in new UIElement[]{LoginButton,VerifyButton,StartButton,ListOnly,Force,ContinueButton})Show(el,!file);
        LoginButton.Content=vt?"Mở Viettel và đăng nhập":"Mở MISA và đăng nhập";
        Show(StatementButton,file);Show(ClearButton,file&&statement!=null);
        Show(ImportButton,file||!vt);
        ImportButton.Style=file?(Style)FindResource("Primary"):(Style)FindResource(typeof(Button));
        MissingButton.Content=file?"Bổ sung XML / ZIP":"Thử lại phần thiếu";
        MissingButton.Click-=Resume;MissingButton.Click-=ImportFiles;
        if(file)MissingButton.Click+=ImportFiles;else MissingButton.Click+=Resume;
    }
    void ClearStatement(){
        statement=null;statementScope=null;ignorePrior=false;
        StatementButton.Content="Bảng kê CSV / XLSX…";ClearButton.Visibility=Visibility.Collapsed;
    }
    void DropStatement(object sender,RoutedEventArgs e)=>Safe(()=>{
        ClearStatement();ignorePrior=true;vm.Message="Đã bỏ danh sách. Lần nhập tiếp theo chỉ đọc tệp.";
    });
    void MapStatement(object sender,RoutedEventArgs e)=>Safe(()=>{
        var scope=ReadScope();
        var pick=new OpenFileDialog{Filter="Bảng kê tĩnh|*.csv;*.xlsx"};
        if(pick.ShowDialog()!=true)return;
        var dialog=new Mapping(this,new Statements(pick.FileName),scope);
        if(dialog.ShowDialog()!=true)return;
        statement=dialog.Rows;statementScope=scope;ignorePrior=false;
        StatementButton.Content=$"Bảng kê · {statement.Length} khóa…";SetControls();
        vm.Message=$"Đã chọn {statement.Length} khóa. Nhập XML / ZIP để đối chiếu.";
    });
    void InspectRow(object sender,RoutedEventArgs e)=>Safe(()=>{
        if(Results.SelectedItem is not Entry entry||current==null)throw new Stop("Chọn một dòng để xem chi tiết.");
        var run=DB.Get(current);
        var candidates=entry.Status=="Xung đột"?DB.Conflicts(run,entry):[entry];
        var layout=new DockPanel{Margin=new Thickness(20)};
        var dialog=Views.Dialog(this,layout,"Chi tiết hóa đơn · "+entry.Number);
        var versions=new ComboBox{ItemsSource=candidates.Select((v,i)=>$"Bản {i+1}  ·  SHA-256  {v.Hash}").ToList()};
        var info=Views.Label("");
        var table=new DataGrid();
        Views.Top(layout,versions,info);
        layout.Children.Add(table);
        foreach(var (title,prop) in new[]{("Mã","Code"),("Hàng hóa, dịch vụ","Name"),("ĐVT","Unit"),("Số lượng","Quantity"),
            ("Đơn giá","Price"),("Thành tiền","Amount"),("Thuế","Tax"),("Tính chất","Nature")})Views.Column(table,title,prop);
        versions.SelectionChanged+=(_,_)=>{
            if(versions.SelectedIndex<0)return;
            var item=candidates[versions.SelectedIndex];var r=item.Row;
            table.ItemsSource=null;
            info.Text=$"{run.Scope.Label}  ·  {run.Scope.Channel}  ·  {r.Tax}  ·  Mẫu {r.Form}  ·  {r.Series}  ·  Số {item.Number}  ·  {item.Date}\n"+
                $"Thu thập  {entry.Status}  ·  Phát hành  {entry.Issue}  ·  CQT  {entry.TaxReply}\n{entry.Reason} {item.Related}";
            if(item.Path=="")return;
            try{
                var details=DB.Inspect(item);var a=item.Amounts!;
                info.Text+=$"\n{item.Type}  ·  Khách hàng  {details.Name}  ·  MST mua  {details.BuyerTax}\n"+
                    $"XML  {a.Currency}  ·  Trước thuế  {a.Net}  ·  GTGT  {a.Vat}  ·  Thanh toán  {a.Paid}  ·  {a.Lines} dòng";
                if(entry.Row.Listed is Money b)info.Text+=$"\nBảng kê  {b.Currency}  ·  Trước thuế  {b.Net}  ·  GTGT  {b.Vat}  ·  Thanh toán  {b.Paid}";
                info.Text+="\nNguồn nhận  "+string.Join("  /  ",DB.Origins(r.Tax,item.Hash));
                table.ItemsSource=details.Items;
            }catch(Exception ex){info.Text+="\n"+Workflow.Message(ex);}
        };
        versions.SelectedIndex=0;
        if(smoke)dialog.ContentRendered+=(_,_)=>dialog.Close();
        dialog.ShowDialog();
    });
}

static class Views
{
    public static Window Dialog(Window owner,UIElement content,string title)=>new(){
        Owner=owner,Title=title,Width=Math.Min(1060,SystemParameters.WorkArea.Width-30),Height=Math.Min(730,SystemParameters.WorkArea.Height-30),
        Content=content,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=owner.FontFamily,FontSize=14,
        Foreground=owner.Foreground,Background=Brushes.White,Language=owner.Language};
    public static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,8,8)};
    public static void Top(DockPanel layout,params UIElement[] elements){
        foreach(var el in elements){DockPanel.SetDock(el,Dock.Top);layout.Children.Add(el);}
    }
    public static void Column(DataGrid grid,string title,string path)=>grid.Columns.Add(new DataGridTextColumn{
        Header=title,Binding=new Binding(path){Mode=BindingMode.OneWay},MinWidth=95,MaxWidth=440,Width=DataGridLength.Auto});
}

sealed class Mapping
{
    public Row[] Rows {get;private set;}=[];
    readonly Window dialog;
    public bool? ShowDialog()=>dialog.ShowDialog();
    public Mapping(Window owner,Statements file,Scope scope,bool smoke=false)
    {
        var layout=new DockPanel{Margin=new Thickness(20)};
        dialog=Views.Dialog(owner,new ScrollViewer{Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},"Ánh xạ bảng kê · "+scope.Tax);
        var heads=new ComboBox{Width=86};
        var sheets=new ComboBox{ItemsSource=file.Sheets,Width=170};
        var format=new ComboBox{ItemsSource=new[]{"1,234.56","1.234,56"},SelectedIndex=0,Width=132};
        var opts=new WrapPanel();
        foreach(var (name,control) in new[]{("Trang tính",sheets),("Dòng tiêu đề",heads),("Số tiền",format)}){
            opts.Children.Add(Views.Label(name));control.Margin=new Thickness(0,0,22,0);opts.Children.Add(control);
        }
        var preview=new DataGrid{Height=168,Margin=new Thickness(0,12,0,6)};
        var selectors=new UniformGrid{Columns=4};
        var inputs=Statements.Fields.Select((title,i)=>{
            var col=new StackPanel{Margin=new Thickness(0,0,12,0)};
            var box=new ComboBox();col.Children.Add(Views.Label(title+(i<5?" *":"")));col.Children.Add(box);selectors.Children.Add(col);
            return box;
        }).ToList();
        var error=Views.Label("");error.Foreground=Brushes.Firebrick;
        var confirm=new Button{Content="Dùng bảng kê",Style=(Style)owner.FindResource("Primary"),HorizontalAlignment=HorizontalAlignment.Right};
        Views.Top(layout,opts,preview,Views.Label("Chọn từng cột theo bản xem trước. Năm cột có dấu * là bắt buộc. Giữ MST và số hóa đơn ở dạng văn bản."),selectors,error,confirm);
        List<string[]> values=[];
        void Reset(){
            confirm.IsEnabled=false;error.Text="";preview.ItemsSource=null;preview.Columns.Clear();
            int h=heads.SelectedIndex;if(h<0||h>=values.Count)return;
            var header=values[h];
            int n=values.Max(x=>x.Length);
            var labels=Enumerable.Range(0,n).Select(i=>$"{i+1} · {header.ElementAtOrDefault(i)}").ToList();
            for(int i=0;i<n;i++)Views.Column(preview,labels[i],"["+i+"]");
            preview.ItemsSource=values.Skip(h+1).Take(6).Select(v=>Enumerable.Range(0,n).Select(i=>v.ElementAtOrDefault(i)??"").ToArray()).ToArray();
            var guessed=Statements.Guess(header);
            labels.Insert(0,"Bỏ qua");
            for(int i=0;i<inputs.Count;i++){inputs[i].ItemsSource=labels;inputs[i].SelectedIndex=guessed[i]+1;}
            confirm.IsEnabled=true;
        }
        sheets.SelectionChanged+=(_,_)=>{
            heads.ItemsSource=null;values=[];Reset();
            try{
                values=file.Values(sheets.SelectedIndex);
                heads.ItemsSource=Enumerable.Range(1,values.Count).ToList();heads.SelectedIndex=0;
            }catch(Exception ex){error.Text=Workflow.Message(ex);}
        };
        heads.SelectionChanged+=(_,_)=>Reset();
        confirm.Click+=(_,_)=>{
            try{
                Rows=Statements.Map(scope,values,heads.SelectedIndex,inputs.Select(c=>c.SelectedIndex-1).ToArray(),format.SelectedIndex==1);
                dialog.DialogResult=true;
            }catch(Exception ex){error.Text=Workflow.Message(ex);}
        };
        sheets.SelectedIndex=0;
        if(smoke)dialog.ContentRendered+=(_,_)=>{
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(dialog.IsVisible)dialog.Close();
        };
    }
}
