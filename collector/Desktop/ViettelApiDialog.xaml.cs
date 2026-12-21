using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Collector;

public partial class MainWindow
{
    void OpenViettelApi(object sender,RoutedEventArgs e)
    {
        if(vm.Busy||Vendor!="VIETTEL"||smoke)return;
        string company=Companies.Text.Trim(),seller=Tax.Text.Trim();
        if(company.Length is <2 or >180||!Scope.ValidTax(seller)){
            vm.Message="Chọn công ty và nhập MST người bán 10 số, có thể kèm -xxx.";
            vm.Notify();
            return;
        }
        // No ReadScope, Remember, Work, browser setup, or history refresh.
        var dialog=new ViettelApiDialog(company,seller,From.SelectedDate,To.SelectedDate){Owner=this};
        dialog.ShowDialog();
    }
}

internal partial class ViettelApiDialog : Window
{
    readonly string tax;
    ViettelApiProbe probe;
    CancellationTokenSource? current;
    bool closing,used;
    static readonly Brush Danger=new SolidColorBrush(Color.FromRgb(170,43,37));
    static readonly Brush Ok=new SolidColorBrush(Color.FromRgb(14,106,77));

    internal ViettelApiDialog(string company,string tax,DateTime? from,DateTime? to)
    {
        InitializeComponent();
        this.tax=tax;
        probe=new(tax);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-12);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-12);
        SellerLabel.Text=$"{company}  ·  MST {tax}";
        LoginName.Text=tax;
        StartDay.SelectedDate=from;
        EndDay.SelectedDate=to;
        Location.Text="Nơi lưu dự kiến  ·  "+probe.Folder;
        Body.SizeChanged+=(_,_)=>PanelBody.Height=Math.Max(546,Body.ActualHeight-32);
    }

    void CopyTraceClick(object sender,RoutedEventArgs e)=>ApiTraceClipboard.Copy(CopyTrace);
    internal void Display(ApiProbeResult result)
    {
        if(result.Finished)ApiTraceClipboard.Bind(CopyTrace,result);
        Status.Text=result.Step;
        Status.Foreground=result.Stopped?Danger:result.Finished&&result.Missing==0&&result.Skipped==0?Ok:(Brush)FindResource("Ink");
        Bar.IsIndeterminate=!result.Finished&&result.Source==null;
        Bar.Maximum=Math.Max(1,result.Rows.Length*2);
        Bar.Value=result.Finished&&!result.Stopped?Bar.Maximum:result.Attempts;
        Counts.Text=result.Counts;
        Summary.Text=result.Rows.Length==0?"":result.Summary;
        Summary.Foreground=result.Missing>0?Danger:Ok;
        Skipped.Visibility=result.Note==""?Visibility.Collapsed:Visibility.Visible;
        Skipped.Text=result.Note;
        Empty.Visibility=result.Rows.Length==0?Visibility.Visible:Visibility.Collapsed;
        Empty.Text=!result.Finished?"Đang chờ danh sách từ Viettel…":
            result.Source==null?"Chưa nhận được danh sách. Chưa tải XML hoặc PDF.":
            result.Source==0?"Không có hóa đơn trong kỳ theo bộ lọc.":"Không có dòng đủ điều kiện hiển thị.";
        Results.ItemsSource=result.Rows;
        if(!result.Finished&&result.Rows.FirstOrDefault(x=>x.Xml=="Đang tải"||x.Pdf=="Đang tải") is {} active)
            Results.ScrollIntoView(active);
        Location.Text="Nơi lưu  ·  "+result.Folder;
    }

    void OneDay(object sender,RoutedEventArgs e)
    {
        if(current!=null)return;
        if(EndDay.SelectedDate is DateTime last)StartDay.SelectedDate=last;
        else EndDay.IsDropDownOpen=true;
    }

    async void Run(object sender,RoutedEventArgs e)
    {
        if(current!=null)return;
        ApiTraceClipboard.Bind(CopyTrace,null);
        using var secret=Secret.SecurePassword;
        Secret.Clear();
        string user=LoginName.Text.Trim();
        if(user==""||secret.Length==0||StartDay.SelectedDate is not DateTime from||
            EndDay.SelectedDate is not DateTime to||from.Date>to.Date||
            !int.TryParse(InvoiceType.SelectedValue as string,out int invoiceType)||
            !int.TryParse(Adjustment.SelectedValue as string,out int adjustment)){
            Status.Text="Nhập tài khoản, mật khẩu và khoảng ngày hợp lệ.";
            Status.Foreground=Danger;
            return;
        }
        using var cancel=new CancellationTokenSource();
        current=cancel;
        Inputs.IsEnabled=RunButton.IsEnabled=FolderButton.IsEnabled=Results.IsEnabled=false;
        CancelButton.IsEnabled=true;
        try{
            if(used)probe=new(tax);
            used=true;
            var progress=new Progress<ApiProbeResult>(r=>{if(current==cancel&&!cancel.IsCancellationRequested)Display(r);});
            var result=await Task.Run(()=>probe.RunAsync(user,secret,DateOnly.FromDateTime(from),DateOnly.FromDateTime(to),progress,cancel.Token,invoiceType,adjustment));
            Display(result);
        }
        catch(Exception){
            Status.Text="Không thể hoàn tất kiểm tra API. Kiểm tra tài khoản, kỳ và quyền dùng thư mục lưu.";
            Status.Foreground=Danger;
        }
        finally{
            current=null;
            Bar.IsIndeterminate=CancelButton.IsEnabled=false;
            Inputs.IsEnabled=RunButton.IsEnabled=Results.IsEnabled=true;
            FolderButton.IsEnabled=probe.CanOpen(probe.Folder);
            if(closing)Close();
        }
    }

    void OpenPath(string path)
    {
        if(current!=null)return;
        try{
            if(probe.CanOpen(path)){
                Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
                return;
            }
        }catch(Exception){}
        Status.Foreground=Danger;
        Status.Text="Không mở được kết quả. Kiểm tra tệp còn nguyên vẹn và ứng dụng đọc tệp.";
    }
    void OpenFolder(object sender,RoutedEventArgs e)=>OpenPath(probe.Folder);
    void OpenFile(object sender,RoutedEventArgs e){if(sender is Button {Tag:string path})OpenPath(path);}
    void CancelRun(object sender,RoutedEventArgs e)
    {
        CancelButton.IsEnabled=false;
        Status.Text="Đang hủy và dọn tệp tạm…";
        current?.Cancel();
    }
    void CloseDialog(object sender,RoutedEventArgs e)=>Close();
    void ClosingDialog(object? sender,CancelEventArgs e)
    {
        Secret.Clear();
        if(current==null)return;
        closing=true;
        e.Cancel=true;
        CancelRun(this,new RoutedEventArgs());
    }
}
