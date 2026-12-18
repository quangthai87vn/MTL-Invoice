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
        try{
            var w=new MainWindow(smoke);MainWindow=w;
            w.Show();
        }catch(Exception ex){
            if(!smoke)MessageBox.Show(Workflow.Message(ex),"MTL Invoice Collector");
            Shutdown(3);
        }
    }
}
