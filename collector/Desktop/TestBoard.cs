using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;

namespace Collector;
public partial class MainWindow
{
    // Exercised by --smoke only, against a new temporary store. Fixtures live in Checks.
    async Task TestSwitch(Scope scope,string sample){
        if(!smoke)throw new InvalidOperationException();
        var original=DB.Root;
        var oldId=current;
        var xml=XmlFolder();
        var prior=Directory.GetFiles(xml,"*.xml").ToDictionary(p=>p,p=>Files.Sha(File.ReadAllBytes(p)));
        var parent=Path.GetFullPath(Path.Combine(home,"Kho XML mới"));
        await Work(_=>SwitchStore(parent));
        var path=Path.Combine(parent,Store.DirectoryName);
        if(prior.Count!=7||DB.Root!=path||current!=null||report!=null||vm.PathLabel!=path||
            !XmlDestination.Text.Contains(path)||JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(Config))!.Parent!=parent)
            throw new Exception("Switch did not activate new store");
        var second=DB.Import(scope,[Path.Combine(sample,"02-bo-sung.zip")],null,false,default);
        await LoadAsync();
        var target=Path.Combine(path,scope.Provider,scope.Tax,"2026","05","XML");
        if(XmlFolder()!=target||Directory.GetFiles(target,"*.xml").Length!=3||DB.History().Count!=1||
            !Directory.Exists(DB.Full(DB.Bundles(second.Id).Single().Folder)))throw new Exception("XML destination");
        try{await SwitchStore(target);throw new Exception("Nested store accepted");}catch(Stop){}
        if(DB.Root!=path)throw new Exception("Lost store on error");
        await Work(_=>SwitchStore(original));
        if(current!=oldId||XmlFolder()!=xml||Directory.GetFiles(xml,"*.xml").Length!=7||
            prior.Any(kv=>Files.Sha(File.ReadAllBytes(kv.Key))!=kv.Value))throw new Exception("Changed original XML");
    }

    async Task TestBoard(string sample)
    {
        string dir=Path.Combine(sample,"board");
        if(!smoke||!File.Exists(Path.Combine(dir,"source.json")))return;
        var rows=JsonSerializer.Deserialize<Row[]>(File.ReadAllBytes(Path.Combine(dir,"source.json")))!;
        var scope=ReadScope() with {Mode="Web",From=rows.Min(x=>x.Date),To=rows.Max(x=>x.Date)};
        SelectScope(scope);
        var run=await Task.Run(()=>{
            var first=DB.Start(scope);DB.Expect(first.Id,rows);
            DB.Receive(first,Files.Read(Path.Combine(dir,"original.zip")),rows.ToDictionary(x=>x.Key));
            DB.State(first.Id,"Đã đối chiếu","",true);
            var second=DB.Start(scope);DB.Expect(second.Id,rows);
            DB.State(second.Id,"Đã đối chiếu","",true);
            Packages.Create(DB,second.Id);
            return second;
        });
        current=run.Id;await LoadAsync();vm.Message="";vm.Notify();
        void Assert(bool test,string key){if(!test)throw new InvalidOperationException(key);}
        Assert(size==20&&Results.Items.Count==20,"default 20");
        Assert(report!.Items.All(x=>!x.Facts.Incomplete),"four fields");
        foreach(var n in new[]{15,16,17,20}){SetFilter(n);Assert(filtered.Count>0,"status filter");}
        SetFilter(0);
        page=2;DrawPage();Assert(Results.Items.Count==20,"page 2");
        page=3;DrawPage();Assert(Results.Items.Count==14,"54 at 20");
        var snapshot=report!;
        ShowReport(snapshot with {Run=snapshot.Run with {Id="test-other"},Items=[..snapshot.Items,..snapshot.Items.Take(2)]});
        Assert(page==1&&Results.Items.Count==20,"scope reset");
        page=3;DrawPage();Assert(Results.Items.Count==16,"56 at 20");
        ShowReport(snapshot);
        SetFilter(1);Assert(page==1&&Results.Items.Count==4,"filtered 4");
        SetFilter(0);PageSize.SelectedIndex=0;Assert(ReadPagePreference()==0,"remember explicit 10");
        SwitchMode(AuditTab,new());
        Assert(report is {Verified:54,Related:4,Good:50,Review:4,Missing:0,Packed:50,Fresh:0,Explained:true},"counts");
        page=5;DrawPage();
        Results.SelectedIndex=7;
        var key=((DisplayRow)Results.SelectedItem).Source.Row.Key;
        SwitchMode(WebTab,new());
        Assert(page==5&&((DisplayRow)Results.SelectedItem).Source.Row.Key==key&&
            ((DisplayRow)Results.Items[0]).Source.Position==41&&((DisplayRow)Results.Items[9]).Source.Position==50,"page");
        page=6;DrawPage();
        Assert(Results.Items.Count==4&&((DisplayRow)Results.Items[3]).Source.Position==54,"last page");
        NoticeClick(this,new());Assert(filtered.Count==4&&filtered.All(x=>x.Review),"review");
        Search.Text="doi chieu";Assert(filtered.Count==4,"search");
        SetFilter(0);
        foreach(int i in new[]{1,2,3,0}){PageSize.SelectedIndex=i;Assert(Results.Items.Count==Math.Min(rows.Length,size),"paging");}
        DefaultSize(this,new());Assert(ReadPagePreference()==1&&size==20,"reset 20");
        page=3;DrawPage();Results.SelectedIndex=7;
        var checks=new List<string>();
        void Capture(string filename,FrameworkElement? element=null){
            element??=Surface;
            element.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var f=File.Create(Path.Combine(home,filename+".png"));png.Save(f);
        }
        foreach(var (px,py) in new[]{(1366,768),(1920,1080),(2048,1120)})
        foreach(double scale in new[]{1.0,1.25,1.5}){
            Width=px/scale;Height=py/scale;
            await Task.Delay(80);
            foreach(var mode in new[]{AuditTab,WebTab}){
                SwitchMode(mode,new());await Task.Delay(55);UpdateLayout();
                var bottom=Foot.TranslatePoint(new Point(0,Foot.ActualHeight),Surface).Y;
                var scroll=Scroller()?.ScrollableWidth??0;
                checks.Add($"{px}x{py} {scale} {mode.Name} {Surface.ActualWidth}x{Surface.ActualHeight} grid={Results.ActualHeight} foot={bottom} scroll={scroll}");
                File.WriteAllLines(Path.Combine(home,"layout.txt"),checks);
                Assert(Foot.IsVisible&&bottom<=Surface.ActualHeight+1&&Results.ActualHeight>=80&&NewRun.IsVisible&&scroll<2,"fit");
                Assert(ViewXml.IsVisible&&ViewXml.ActualWidth>=68&&SalesButton.IsVisible&&SalesButton.ActualWidth>=100&&Search.ActualWidth>=58,"XML and Excel toolbar fit");
                if(px==1366&&scale==1.0)Capture("normal-"+mode.Name);
                if(px==1366&&scale==1.5)Capture("small-"+mode.Name);
            }
        }
        Width=1584;Height=1160;await Task.Delay(160);
        SwitchMode(AuditTab,new());Capture("doi-chieu");
        SwitchMode(WebTab,new());Capture("viettel");
        OpenDetail(filtered[47]);Capture("chi-tiet");
        Step(Next,new());Assert(shown==filtered[48],"next");Step(Prev,new());ClosePane(this,new());
        Assert(((DisplayRow)Results.SelectedItem).Source.Row.Key==key,"restore");
        Search.Text="ban phim";Assert(filtered.Count==3,"search by product");
        Search.Text="not present 09127";Assert(filtered.Count==0&&SalesSnapshot().Count==0,"empty filter");
        SetFilter(0);
        Results.SelectedItems.Add(Results.Items[0]);page=3;DrawPage();
        Results.SelectedItems.Add(Results.Items[13]);SwitchMode(AuditTab,new());
        var selection=SalesSnapshot();
        Assert(selection.Count==54&&selection.SelectedCount==2&&Results.Items.Count==14,"cross-page selection");
        var dialog=new SalesDialog(DB,selection){Owner=this,ShowInTaskbar=false};
        dialog.Show();
        await dialog.LoadedPreview.Task;
        Assert(dialog.Plan is {Count:50,Lines:50,Excluded.Length:4}&&dialog.SaveButton.IsEnabled,"sales summary");
        dialog.RangeChoice.SelectedIndex=1;Assert(dialog.Plan?.Count==2,"selected only");
        dialog.RangeChoice.SelectedIndex=0;
        await Task.Delay(130);
        Capture("xuat-excel",dialog.DialogBody);
        await dialog.Run(Path.Combine(home,"smoke.xlsx"));
        Assert(File.Exists(Path.Combine(home,"smoke.xlsx"))&&dialog.OpenFolder.IsVisible,"saved WPF");
        dialog.Close();
    }
}
