using System.IO;
using System.Windows;
using System.Globalization;

namespace Collector;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("vi-VN");
        if(e.Args is ["--install-browser"]){
            Shutdown(Microsoft.Playwright.Program.Main(["install","chromium","--no-shell"]));return;
        }
        if(e.Args is ["--verify",var folder]){
            try{Packages.Verify(folder);Shutdown(0);}catch{Shutdown(2);}
            return;
        }
        bool smoke=e.Args is ["--smoke"];
        if(!smoke&&Mutex.TryOpenExisting(@"Local\MTL-Collector-C84D469B-Setup",out var setup)){
            setup.Dispose();
            MessageBox.Show("Collector đang cài đặt. Hãy mở lại sau khi hoàn tất.","MTL Invoice Collector");
            Shutdown(0);return;
        }
        try{
            var w=new MainWindow(smoke);MainWindow=w;
            w.Show();
        }catch(Exception ex){
            if(!smoke)MessageBox.Show(Workflow.Message(ex),"MTL Invoice Collector");
            Shutdown(3);
        }
    }
}
