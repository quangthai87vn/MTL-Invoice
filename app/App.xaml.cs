using System.Globalization;
using System.Text;
using System.Windows;

namespace MTLInvoice;

public partial class App : Application
{
    Mutex? _guard;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--check-edge"))
        {
            try
            {
                await using (var browser = new PortalBrowser()) await browser.CheckEdgeAsync(default);
                Shutdown(0);
            }
            catch (Exception) { Shutdown(1); }
            return;
        }
        _guard = new Mutex(true, @"Local\MTLInvoiceThundermail", out var first);
        if (!first)
        {
            MessageBox.Show("MTL Invoice đang chạy. Mở lại cửa sổ từ thanh tác vụ.", "MTL Invoice");
            Shutdown();
            return;
        }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _guard?.Dispose();
        base.OnExit(e);
    }
}
