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

    async Task TestIssuedBoard(){
        if(!smoke||report==null||!portal)throw new Exception("Viettel issued data");
        legacyBoard=true;BookVisibility();
        var w=Width;var h=Height;searchPinned=true;
        PageSize.SelectedIndex=1;page=2;DrawPage();
        var values=Results.Items.OfType<DisplayRow>().ToArray();
        if(values[0].LineNumber!=21||values[0].Source.Row.Number!="36"||
           values.Single(x=>x.Source.Row.Number=="25").InvoiceStatus!="Bị thay thế"||
           values.Single(x=>x.Source.Row.Number=="27").InvoiceStatus!="Hóa đơn thay thế"||
           values.Single(x=>x.Source.Row.Number=="32") is not {InvoiceStatus:"Đã phát hành",CompanyText:"",Published:"15/01/2026 14:32:15",TaxState.Main:"—"})
            throw new Exception("issued status, numbering and time");
        foreach(var (width,height) in new[]{(2740,1230),(1366,768),(910,512)}){
            Width=width+ActualWidth-Surface.ActualWidth;Height=height+ActualHeight-Surface.ActualHeight;
            showSearch=width>2000;
            await Task.Delay(110);
            Surface.Measure(new Size(width,height));Surface.Arrange(new Rect(0,0,width,height));UpdateColumns();Surface.UpdateLayout();
            if(IssuedStatus.Visibility!=Visibility.Visible||Results.ActualHeight<85||Scroller()?.ScrollableWidth>2||
                width>2000&&issuedFields.Any(f=>f.Column.Visibility!=Visibility.Visible))
                throw new Exception($"issued layout {width} {Results.ActualHeight} {Scroller()?.ScrollableWidth}");
            if(width>2000){Scroller()?.ScrollToVerticalOffset(4);Surface.UpdateLayout();}
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(Surface);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var f=File.Create(Path.Combine(home,$"issued-{width}.png"));encoder.Save(f);Scroller()?.ScrollToHome();
        }
        Width=w;Height=h;await Task.Delay(100);
        customIssued=issuedFields.Select(f=>f.Column).ToHashSet();FitIssued();UpdateLayout();
        if(issuedFields.Any(f=>f.Column.Visibility!=Visibility.Visible))throw new Exception("16 issued fields");
        customIssued=null;FitIssued();
        IssuedState.SelectedItem="Bị thay thế";IssuedSeries.SelectedItem="C26TAA";IssuedModel.SelectedItem="1/001";
        IssuedFrom.SelectedDate=new DateTime(2026,1,15);SearchIssued(this,new());
        if(filtered.Count!=1||filtered[0].Row.Number!="25"||SalesSnapshot().Count!=1)throw new Exception("status filter");
        IssuedBasis.SelectedIndex=1;SearchIssued(this,new());if(filtered.Count!=0)throw new Exception("XML basis");
        ClearSearch(this,new());IssuedQuery.Text="#C26TAA32";SearchIssued(this,new());
        if(filtered.Count!=1||filtered[0].Row.Number!="32")throw new Exception("number filter");
        ClearSearch(this,new());
        if(filtered.Count!=56||CountAll.Text!="56")throw new Exception("clear search");
        IssuedTax.SelectedItem="CQT chấp nhận";SearchIssued(this,new());
        if(filtered.Count!=55)throw new Exception("unknown CQT treated as sent");
        ClearSearch(this,new());searchPinned=false;
    }

    async Task CaptureLedger(ApiCompany profile,System.Security.SecureString secret){
        var output=Environment.GetEnvironmentVariable("MTL_VISUAL_DIR");
        var fixture=Environment.GetEnvironmentVariable("MTL_VISUAL_FIXTURE");
        if(!smoke||string.IsNullOrEmpty(output)||string.IsNullOrEmpty(fixture))return;
        var temp=new DirectoryInfo(fixture);
        if(!string.Equals(temp.Parent?.FullName,Path.TrimEndingDirectorySeparator(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase)||!temp.Name.StartsWith("collector-r5-"))
            throw new InvalidOperationException("Use isolated smoke fixture");
        var company=profile with{Name="Công ty TNHH Kiểm thử Collector",Folder=Path.Combine(fixture,"ledger"),User="sim-user"};
        var catalog=new ApiCatalog(home);
        catalog.Save(company,secret,true,false);
        catalog.Save(company with{Tax="0000000003",Name="Công ty thử nghiệm C"},secret,false,true);
        await UseApi(company);
        // The simulation also includes a later, confirmed empty day.
        current=DB.ApiHistoryCounts().Single(x=>x.Value is {Xml:54,Pdf:54,Complete:52}).Key;
        await LoadAsync();
        if(report?.Items.Count!=56||ReviewCount.Text!="4"||GoodCount.Text!="52")throw new Exception("visual fixture metrics");
        vm.Message="";vm.Notify();
        Go(ViewId.Review);
        if(filtered.Count!=4)throw new Exception("missing items");
        Go(ViewId.Sales);
        var oldWidth=Width;var oldHeight=Height;
        foreach(var (w,h,dpi) in new[]{(1366,768,1d),(1440,900,1d),(1920,1080,1d),(1920,1080,1.25d),(1920,1080,1.5d),(1366,768,1.25d),(1366,768,1.5d)}){
            var dir=Directory.CreateDirectory(Path.Combine(output,"wpf-"+Math.Round(w/dpi))).FullName;
            async Task Capture(string name,FrameworkElement? child=null){
                await Task.Delay(245);Surface.UpdateLayout();
                var size=new Size(w/dpi,h/dpi);
                Surface.Measure(size);
                Surface.Arrange(new Rect(size));
                Surface.UpdateLayout();
                var bmp=new RenderTargetBitmap(w,h,96*dpi,96*dpi,PixelFormats.Pbgra32);
                bmp.Render(Surface);
                if(child!=null){
                    child.UpdateLayout();
                    var visual=new System.Windows.Media.DrawingVisual();
                    using(var d=visual.RenderOpen()){
                        var rect=new Rect((size.Width-child.ActualWidth)/2,(size.Height-child.ActualHeight)/2,child.ActualWidth,child.ActualHeight);
                        d.DrawRectangle(new System.Windows.Media.VisualBrush(child),null,rect);
                    }
                    bmp.Render(visual);
                }
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using var f=File.Create(Path.Combine(dir,name+".png"));png.Save(f);
            }
            Width=w/dpi+ActualWidth-Surface.ActualWidth;Height=h/dpi+ActualHeight-Surface.ActualHeight;
            await Task.Delay(175);
            Go(ViewId.Sales);BackToBook(this,new());
            await Capture("compact-sales");
            if(showSearch||!SellHost.IsVisible||outbox.Value0.Text!="56"||outbox.Value1.Text!="52"||outbox.Value2.Text!="4")
                throw new Exception("compact totals or second search");
            Detail(outbox,outbox.VisibleRows[0]);await Capture("compact-detail");ClosePane(this,new());
            legacyBoard=true;BookVisibility();SwitchMode(this,new());page=1;DrawPage();Scroller()?.ScrollToTop();
            if(!Service.IsVisible||!RangeButton.IsVisible||!RangeLabel.IsVisible)throw new Exception("status / date range hidden");
            await Capture("ledger");
            Go(ViewId.Download);await Capture("download");
            if(!DownloadButton.IsVisible||!Configure.IsVisible||Setup.IsVisible||!Advanced.IsVisible||
                !Naming0.IsVisible||!Naming1.IsVisible||!PreviewXML.IsVisible||!PreviewPDF.IsVisible||
                DownloadCompany.Text!=company.Name||DownloadTax.Text!="MST  "+company.Tax||
                CopyPath.Text!=company.Exports||StartCaption.Text!="Tải hóa đơn"||DownloadView.ScrollableWidth>0)
                throw new Exception($"API download layout {w} / {dpi}");
            if(w==1366){
                var priorFrom=DFrom.SelectedDate;var priorTo=DTo.SelectedDate;
                var testDay=new DateOnly(2026,5,21);
                DFrom.SelectedDate=DTo.SelectedDate=testDay.ToDateTime(TimeOnly.MinValue);
                ProgressScreen(company.ToString());
                var failure=new ApiProbeResult("Đã xác thực · getInvoices · HTTP 400 · Chưa xác nhận được kỳ.","",null,null,0,"",[],0,true,true){ListRejected=true};
                FinishMeter(failure,failure.Step,new(),testDay,testDay,false);
                await Capture("rejected");
                if(!RetryDay.IsVisible||suggestedDay!=new DateOnly(2026,5,12)||ShowLedger.IsVisible)throw new Exception($"historical hint {RetryDay.IsVisible} {suggestedDay} {ShowLedger.IsVisible}");
                RetryDayClick(this,new());
                if(DFrom.SelectedDate!=DTo.SelectedDate||DTo.SelectedDate!=new DateTime(2026,5,12)||vm.Busy)throw new Exception("choose historical day");
                DFrom.SelectedDate=DTo.SelectedDate=testDay.ToDateTime(TimeOnly.MinValue);
                ProgressScreen(company.ToString());
                var empty=new ApiProbeResult("Không có hóa đơn theo bộ lọc từ 21/05/2026 đến 21/05/2026. Chưa kiểm tra được quyền tải tệp.","",0,0,0,"Đã đối chiếu 1 kỳ qua getInvoicesAll sau HTTP 400",[],0,true,false);
                FinishMeter(empty,empty.Step,new(),testDay,testDay,false);
                await Capture("empty");
                if(!RetryDay.IsVisible||MeterTitle.Text!="Kỳ không có hóa đơn")throw new Exception("confirmed empty");
                CloseMeter(this,new());
                ProgressScreen(company.ToString());
                var rows=Enumerable.Range(1,59).Select(i=>new ApiProbeRow("","","","","","","Có sẵn","Có sẵn",XmlPath:"xml",PdfPath:"pdf")).ToArray();
                var partial=new ApiProbeResult("Đã xử lý các khoảng có danh sách. Cần đối chiếu phần còn lại trước khi tính đủ kỳ.","",59,null,0,
                    "Chưa xác nhận (HTTP 400) · 01/08/2026 – 31/08/2026 · Đã tra 12 tháng · 6 trang · 59 dòng · Chia nhỏ 1 tháng",rows,0,true,false){
                    Diagnostics="API r5.4.1 · simulation",Unconfirmed=[new(new(2026,8,1),new(2026,8,31))],RunId=current};
                FinishMeter(partial,partial.Step,new(1,3),new(2026,1,1),new(2026,12,21),false);
                await Capture("annual");
                if(!ShowLedger.IsVisible||!RetryDay.IsVisible||Percent.Text.Contains('%')||!MeterTitle.Text.Contains("Chưa đủ kỳ"))
                    throw new Exception("annual partial state");
                RetryDayClick(this,new());
                if(DFrom.SelectedDate!=new DateTime(2026,8,1)||DTo.SelectedDate!=new DateTime(2026,8,31)||vm.Busy||
                    (string)DInvoiceType.SelectedValue!="1"||(string)DAdjustment.SelectedValue!="3")throw new Exception("choose rejected period");
                ProgressScreen(company.ToString());
                var trace="API r5.4.1 · simulation";
                var gap=partial.Unconfirmed.Single();
                var opaque=failure with{Step="Đã xác thực · getInvoices HTTP 400 · LIST_CHECK/DATA_NULL · Đối chiếu getInvoicesAll · 01/08/2026 – 31/08/2026 · Tháng 5/12 · Trang 1 · Đã đọc 58 dòng · HTTP 400 · OPAQUE_DATA/DATA_STRING · Chưa xác định được nguyên nhân.",
                    OptionalGap=gap,FailedPeriod=gap,Diagnostics=trace};
                var first=new DateOnly(2026,1,1);var last=new DateOnly(2026,12,21);
                FinishMeter(opaque,opaque.Step,new(),first,last,false);
                OfferOtherMonths(new(apiCompany!,company,first,last,new(),true,gap));
                await Capture("opaque");
                if(!OtherMonths.IsVisible||!CopyTrace.IsVisible||!Equals(CopyTrace.Tag,trace)||ShowLedger.IsVisible)throw new Exception("offer and trace before history");
                OtherMonths.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                await Capture("confirm");
                if(!ConfirmMonths.IsVisible||!ConfirmGap.IsVisible||ContinueLogin.IsVisible||OtherMonths.IsVisible||!remainingPlan!.Refresh||vm.Busy)
                    throw new Exception("offer saved profile confirmation");
                CloseMeter(this,new());
                ProgressScreen(company.ToString());
                string reason="MISSING_TEMPLATE · 01/05/2026 – 31/05/2026 · trang 1 · dòng 13";
                var rejected=new ApiProbeResult("Đã đủ cặp cho các hóa đơn được chọn. Có dòng nguồn bị loại, cần đối chiếu.","",13,13,1,
                    "Đã tra 1 tháng · 1 trang · 13 dòng · 1 dòng sai hoặc thiếu mẫu, ký hiệu, số hóa đơn · MISSING_TEMPLATE × 1 · "+reason+" · Bản xuất · 0 mới · 24 có sẵn",rows.Take(12).ToArray(),0,true,false){
                    Issues=[reason],Diagnostics=trace,RunId=current};
                FinishMeter(rejected,rejected.Step,new(),testDay,testDay,false);
                await Capture("thirteen");
                if(Percent.Text.Contains('%')||!MeterCounts.Text.Contains("12/13 dòng hợp lệ · 12/12 đủ cặp · 1 cần đối chiếu")||
                    !IssueList.IsVisible||!IssueText.Text.Contains("dòng 13")||OtherMonths.IsVisible)throw new Exception("coverage");
                CloseMeter(this,new());
                ProgressScreen(company.ToString());
                var reconciled=partial with{Step="Đã đối soát hóa đơn có số với báo cáo toàn kỳ của Viettel.",Source=58,
                    Skipped=2,Rows=rows.Take(56).ToArray(),MatchedNumbered=true,OnlyUnnumbered=true,ControlWithoutNumber=5,
                    Issues=["NEGATIVE_NUMBER_NO_SUFFIX · trang 1 · dòng 8","NEGATIVE_NUMBER_NO_SUFFIX · trang 2 · dòng 3"]};
                FinishMeter(reconciled,reconciled.Step,new(0,0),new(2026,1,1),new(2026,12,21),false);
                await Capture("numbered");
                if(!MeterTitle.Text.Contains("56 cặp")||MeterTitle.Text.Contains("Chưa đủ")||RetryDay.IsVisible||
                    !IssueList.IsVisible||IssueText.Text.Contains("NEGATIVE_")||!MeterCounts.Text.Contains("5 dòng chưa có số")||
                    Percent.Text!="56/56"||Bar.Foreground.ToString()!="#FF078463")throw new Exception("numbered coverage and neutral exclusions");
                CloseMeter(this,new());
                DInvoiceType.SelectedIndex=DAdjustment.SelectedIndex=0;
                DFrom.SelectedDate=priorFrom;DTo.SelectedDate=priorTo;
            }
            if(dpi>1)continue;
            ProgressScreen(company.ToString());
            var items=Enumerable.Range(1,56).Select(i=>new ApiProbeRow("","","","","","",i<=28?"Mở XML":"Chờ",i<=28?"Mở PDF":"Chờ",XmlPath:i<=28?"xml":null,PdfPath:i<=28?"pdf":null)).ToArray();
            DisplayProgress(new("Hóa đơn 29/56 · XML","",56,56,0,"",items,56,false,false));
            await Capture("progress");CloseMeter(this,new());
            Go(ViewId.Companies);await Capture("companies");
            Go(ViewId.Review);await Capture("issues");
            Go(ViewId.History);await Capture("history");
            Go(ViewId.Packages);await Capture("packages");
            Go(ViewId.Sales);OpenDetail(filtered[1]);await Capture("detail");ClosePane(this,new());
            Results.UnselectAll();Dim(true);
            var dialog=new SalesDialog(DB,SalesSnapshot()){Owner=this,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
            dialog.Show();await dialog.LoadedPreview.Task;
            if(dialog.Plan?.Count!=54)throw new Exception("sales visual 54");
            await Capture("excel",(FrameworkElement)dialog.Content);
            dialog.Close();Dim(false);
        }
        Width=oldWidth;Height=oldHeight;
    }

    async Task TestBoard(string sample)
    {
        legacyBoard=true;BookVisibility();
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
