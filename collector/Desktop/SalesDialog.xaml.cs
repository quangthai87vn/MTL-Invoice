using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Collector;

public partial class SalesDialog : Window
{
    readonly Store db;
    readonly SalesSource source;
    SalesPreview? preview;
    internal SalesPlan? Plan {get; private set;}
    internal TaskCompletionSource LoadedPreview {get;} = new(TaskCreationOptions.RunContinuationsAsynchronously);
    CancellationTokenSource? active;
    bool refreshing, closing;
    string? output;

    public SalesDialog(Store db,SalesSource source)
    {
        InitializeComponent();
        this.db=db;
        this.source=source;
        var s=source.Run.Scope;
        CompanyName.Text=$"{s.Company}   ·   MST {s.Tax}";
        PeriodLabel.Text=$"{s.Label}   ·   {s.Channel}   ·   {source.Basis} {s.From:dd/MM/yyyy} – {s.To:dd/MM/yyyy}";
        ScopeLabel.Text=$"Mẫu số {(s.Form==""?"tất cả":s.Form)}   ·   Ký hiệu {(s.Series==""?"tất cả":s.Series)}   ·   Lượt {source.Run.Id[..8]}";
        RangeChoice.Items.Add($"Tất cả kết quả đã lọc ({source.Count})");
        if(source.SelectedCount>0)RangeChoice.Items.Add($"Chỉ hóa đơn đã chọn ({source.SelectedCount})");
        RangeChoice.SelectedIndex=0;
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-36);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-36);
    }
    async void LoadPreview(object sender,RoutedEventArgs e)
    {
        try { await Run(null); }
        finally { LoadedPreview.TrySetResult(); }
    }
    void ChangeRange(object sender,SelectionChangedEventArgs e)=>RefreshChoices();
    void ChangeMoney(object sender,SelectionChangedEventArgs e)
    {
        if(!refreshing && preview!=null && CurrencyChoice.SelectedItem is SalesCurrency c)
            Display(preview.Choose(RangeChoice.SelectedIndex==1,c.Code));
    }
    void RefreshChoices(string? preferred=null)
    {
        if(preview==null)return;
        var first=preview.Choose(RangeChoice.SelectedIndex==1);
        refreshing=true;
        CurrencyChoice.ItemsSource=first.Choices;
        CurrencyChoice.SelectedItem=first.Choices.FirstOrDefault(c=>c.Code==preferred)??first.Choices.FirstOrDefault();
        refreshing=false;
        Display(CurrencyChoice.SelectedItem is SalesCurrency money && money.Code!=first.Currency
            ? preview.Choose(RangeChoice.SelectedIndex==1,money.Code):first);
    }
    void Display(SalesPlan p)
    {
        Plan=p;
        Summary.Text=$"Sẽ xuất {p.Count}/{p.SourceCount} hóa đơn · {p.Excluded.Length} chưa đưa vào báo cáo";
        Counts.Text=$"{p.SourceCount} dòng nguồn   ·   {p.Lines} dòng hàng   ·   {p.Currency}";
        Net.Text=DisplayRow.F(p.Net);Vat.Text=DisplayRow.F(p.Vat);Total.Text=DisplayRow.F(p.Paid);
        Reasons.Header=$"Xem {p.Excluded.Length} hóa đơn chưa đưa vào báo cáo";
        Reasons.Visibility=p.Excluded.Length==0?Visibility.Collapsed:Visibility.Visible;
        Issues.ItemsSource=p.Excluded;
        Notice.Text=p.SourceCount==0?"Bộ lọc không có kết quả. Hãy đổi bộ lọc rồi thử lại.":
            p.Count==0?"Không có hóa đơn đủ điều kiện. Xem lý do ở danh sách trên.":
            p.Choices.Length>1?"Mỗi tệp chỉ chứa một loại tiền. Hãy chọn lần lượt để xuất riêng.":"";
        SaveButton.IsEnabled=p.Count>0 && active==null;
        SaveButton.ToolTip=p.SuggestedName;
        Stage.Text=p.Count>0?"Đã kiểm tra XML và SHA-256":"Chưa thể xuất";
    }
    async void Confirm(object sender,RoutedEventArgs e)
    {
        if(output!=null){OpenOutput(sender,e);return;}
        if(Plan is not {Count:>0} || active!=null)return;
        var save=new SaveFileDialog{Title=Title,Filter="Excel (*.xlsx)|*.xlsx",DefaultExt=".xlsx",AddExtension=true,
            OverwritePrompt=false,FileName=Plan.SuggestedName};
        if(save.ShowDialog(this)==true)await Run(save.FileName);
    }
    internal async Task Run(string? target)
    {
        if(active!=null || output!=null)return;
        using var request=new CancellationTokenSource();
        active=request;
        var ct=request.Token;
        ChoicesPanel.IsEnabled=SaveButton.IsEnabled=false;
        Progress.Visibility=Visibility.Visible;
        Progress.Value=0;
        Progress.IsIndeterminate=true;
        Stage.Text=target==null?"Đang xác minh XML…":"Đang kiểm tra lại dữ liệu…";
        var progress=new Progress<int>(value=>{
            if(active!=request)return;
            Progress.IsIndeterminate=value==100;
            Progress.Value=value;
            if(value==100 && target!=null)Stage.Text="Đang ghi và kiểm tra hai trang tính…";
        });
        try
        {
            if(target==null)
            {
                preview=await Task.Run(()=>source.Inspect(db,ct,progress),ct);
                RefreshChoices();
            }
            else
            {
                var p=Plan!;
                output=await Task.Run(()=>p.Save(db,target,ct,progress),ct);
                Summary.Text=$"Đã xuất {p.Count} hóa đơn · {p.Lines} dòng hàng";
                Notice.Text=output;
                Stage.Text="Đã lưu và kiểm tra tệp";
                Cancel.Content="Đóng";
                OpenFolder.Visibility=Visibility.Visible;
                SaveButton.Content="Mở file";
                SaveButton.ToolTip=output;
                closing=false;
            }
        }
        catch(SalesChanged ex)
        {
            preview=ex.Refreshed;
            RefreshChoices(Plan?.Currency);
            Notice.Text=ex.Message;
            Reasons.IsExpanded=true;
        }
        catch(OperationCanceledException){Stage.Text="Đã hủy";}
        catch(Exception ex)
        {
            Stage.Text="Không thể hoàn tất";
            if(preview==null)Summary.Text="Không thể xem trước";
            Notice.Text=ex is Stop?ex.Message:ex is IOException or UnauthorizedAccessException?
                "Không đọc hoặc lưu được tệp. Kiểm tra quyền ghi, dung lượng và ứng dụng đang mở tệp.":
                "Không tạo được báo cáo. "+ex.Message;
        }
        finally
        {
            active=null;
            Progress.Visibility=Visibility.Collapsed;
            ChoicesPanel.IsEnabled=output==null && preview!=null;
            SaveButton.IsEnabled=Plan is {Count:>0};
            if(closing)Close();
        }
    }
    void CancelClick(object sender,RoutedEventArgs e)=>Close();
    void ClosingDialog(object? sender,CancelEventArgs e)
    {
        if(active==null)return;
        e.Cancel=true;
        closing=true;
        active.Cancel();
        Stage.Text="Đang hủy…";
    }
    void OpenOutput(object sender,RoutedEventArgs e)
    {
        if(output==null)return;
        try { Process.Start(new ProcessStartInfo(sender==OpenFolder?Path.GetDirectoryName(output)!:output){UseShellExecute=true}); }
        catch(Exception){Notice.Text="Không mở được ứng dụng mặc định. Tệp đã lưu tại "+output;}
    }
}
