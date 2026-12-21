using System.Windows;
using System.Windows.Controls;

namespace Collector;

internal static class ApiTraceClipboard
{
    internal static void Bind(Button button,ApiProbeResult? result){
        button.Tag=result?.Diagnostics;
        button.Content="Sao chép chẩn đoán";
        button.Visibility=string.IsNullOrEmpty(result?.Diagnostics)?Visibility.Collapsed:Visibility.Visible;
    }
    internal static void Copy(Button button){
        if(button.Tag is not string {Length:>0} text)return;
        try{
            Clipboard.SetDataObject(text,true);
            button.Content="Đã sao chép chẩn đoán";
        }catch(System.Runtime.InteropServices.ExternalException){
            button.Content="Bảng tạm đang bận, thử lại";
        }
    }
}
