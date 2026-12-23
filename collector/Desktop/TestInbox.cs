using System.IO;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Collector;

public partial class MainWindow {
    async Task TestInbox(){
        if(!smoke||Discovery==null)throw new InvalidOperationException();
        var width=Width;var height=Height;
        var main=DB;
        var company=new ApiCompany("Công ty TNHH Dịch vụ Minh họa và Kiểm thử phần mềm kế toán nhiều chi nhánh","0000000042-001","",home);
        var book=new CompanyBook(home);
        using var blank=new SecureString();
        var empty=book.Plan(company);
        if(empty.Auto||!empty.Links||empty.Boxes.Length!=0)throw new Exception("new company defaults");
        var draft=new ApiCompanyDialog(home,null,null,null,null,discovery:Discovery);
        draft.BeginSource(null,true);
        if(draft.LinkMail.IsChecked!=true||draft.AutoMail.IsChecked!=false)throw new Exception("new IMAP link default");
        draft.LinkMail.IsChecked=false;
        draft.LocalChoice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(draft.LinkMail.IsChecked!=false)throw new Exception("changed method lost opt-out");
        draft.BeginSource(null,false);
        if(draft.LinkMail.IsChecked!=true||draft.AutoMail.IsChecked!=false)throw new Exception("new Thunderbird link default");
        draft.Close();
        byte[] mockLinkXml=[];
        for(int b=0;b<3;b++){
            var profile=Directory.CreateDirectory(Path.Combine(Discovery,"Profiles","Demo-"+(b+1))).FullName;
            var folder=Directory.CreateDirectory(Path.Combine(profile,"ImapMail")).FullName;
            File.WriteAllText(Path.Combine(profile,"prefs.js"),$$"""
                user_pref("mail.server.server1.type", "imap");
                user_pref("mail.server.server1.userName", "{{new[]{"ketoan","hoadon","admin"}[b]}}@demo.example");
                user_pref("mail.server.server1.directory-rel", "[ProfD]ImapMail");
                """);
            using var output=File.CreateText(Path.Combine(folder,"INBOX"));
            for(int i=1+b;i<=44;i+=3){
                string xml=$"<HDon><DLHDon><TTChung><KHMSHDon>1</KHMSHDon><KHHDon>C26TAA</KHHDon><SHDon>{i:00000000}</SHDon><NLap>2026-05-{(i+1)/2:00}</NLap><DVTTe>VND</DVTTe></TTChung>"+
                    $"<NDHDon><NBan><Ten>Công ty TNHH Mẫu {i}</Ten><MST>00000000{i:00}</MST></NBan><NMua><MST>{company.Tax}</MST></NMua>"+
                    $"<TToan><TgTCThue>{i*250000}</TgTCThue><TgTThue>{i*20000}</TgTThue><TgTTTBSo>{i*270000}</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>";
                if(i==43)mockLinkXml=Encoding.UTF8.GetBytes(xml);
                output.WriteLine("From - Fri May 22 10:12:00 2026\r\nFrom: test@example.test\r\nDate: Fri, 22 May 2026 10:12:00 +0700\r\n"+
                    $"Subject: {(i==39?"Invoice #10395":i==44?"Contract":"Invoice")}\r\nMessage-ID: <{i}@demo.example>\r\nMIME-Version: 1.0\r\nContent-Type: {(i==43?"text/plain":i is 39 or 44?"application/pdf":"application/xml")}\r\nContent-Transfer-Encoding: base64\r\n\r\n"+
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(i==43?"https://www.meinvoice.vn/tra-cuu?sc=DemoLookup":i is 39 or 44?"%PDF-1.6":xml))+"\r\n");
            }
        }
        var sources=MailSource.Find(Discovery);
        var autoPlan=empty with{Parent=Path.Combine(home,"mock-links"),Start=new DateTime(2026,1,1),Boxes=sources};
        int autoFetch=0;
        var followed=await Task.Run(()=>MailCollector.ScanAsync(autoPlan,Discovery,_=>{},default,(portal,_)=>{
            if(portal.Name!="MISA")throw new Exception("unexpected test link");
            autoFetch++;
            return Task.FromResult(mockLinkXml);
        }));
        if(autoFetch!=1||followed.DeferredCount!=0||followed.Added!=42)throw new Exception("new profile default link retrieval");
        var boxes=sources.Select(b=>b with{Follow=false}).ToArray();
        var plan=empty with{Start=new DateTime(2026,1,1),Boxes=boxes};
        book.Save(company,plan,blank,false,null);book.Select(company);
        if(new CompanyBook(home).Active()!=company||boxes.Length!=3)throw new Exception("email profile restart");
        var saved=new CompanyBook(home).Plan(company);
        if(!saved.Links||saved.Boxes.Any(b=>b.Follow!=false))throw new Exception("lost per-source opt-out");
        int requests=0;
        var r=await Task.Run(()=>MailCollector.ScanAsync(saved,Discovery,_=>{},default,(_,_)=>{
            requests++;throw new InvalidOperationException("offline");
        }));
        if(requests!=0)throw new Exception("overrode saved choice");
        await UseApi(company);await LoadAsync();Go(ViewId.Inbox);
        if(r.Added!=41||r.Ignored!=1||r.ReviewCount!=1||r.DeferredCount!=1||purchases.Count!=43||inbox.Table.Items.Count!=20||Runs.Items.Count!=1||apiCompany!=null||store!=null)
            throw new Exception($"email-only {r.Summary} · {purchases.Count} rows, {Runs.Items.Count} history");
        inbox.Deferred.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(inbox.VisibleRows.Count!=1||!inbox.VisibleRows[0].Row.WaitingLink||inbox.Value0.Text!="0"||inbox.Value1.Text!="0"||inbox.Value2.Text!="0")
            throw new Exception("waiting links or KPIs");
        inbox.All.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(inbox.Value0.Text!="41"||inbox.Value1.Text!="0"||inbox.Value2.Text!="41"||inbox.VisibleRows.Count!=41)
            throw new Exception("purchases only, file availability independent of approval");
        inbox.RestoreSelection([inbox.VisibleRows.First().Id,inbox.VisibleRows.Last().Id]);
        if(inbox.Scope.Count()!=2||inbox.Value0.Text!="41")throw new Exception("selection changed KPI");
        inbox.RestoreSelection([]);
        Go(ViewId.Review);
        if(inbox.VisibleRows.Count!=1||MissingButton.IsVisible)throw new Exception("mail review action");
        Go(ViewId.Inbox);inbox.Query.Text="Mẫu 41";
        Go(ViewId.Sales);Go(ViewId.Inbox);
        if(inbox.VisibleRows.Count!=1)throw new Exception("lost filter");
        inbox.Query.Clear();
        foreach(var (w,h,dpi) in new[]{(1366,768,1d),(1920,1080,1d),(1920,1080,1.25d),(1920,1080,1.5d),(1366,768,1.25d),(1366,768,1.5d)}){
            Width=w/dpi+ActualWidth-Surface.ActualWidth;Height=h/dpi+ActualHeight-Surface.ActualHeight;
            await Task.Delay(160);
            var size=new Size(w/dpi,h/dpi);
            Surface.Measure(size);Surface.Arrange(new Rect(size));Surface.UpdateLayout();
            if(!BuyScan.IsVisible||!inbox.Footer.IsVisible||inbox.Table.ActualHeight<80||inbox.Query.ActualWidth<35||
                inbox.Footer.TranslatePoint(new Point(0,inbox.Footer.ActualHeight),Surface).Y>size.Height+1)
                throw new Exception($"incoming layout {size} {inbox.Query.ActualWidth} {inbox.Table.ActualHeight}");
            void Capture(string name,FrameworkElement? child=null){
                Surface.UpdateLayout();
                var bmp=new RenderTargetBitmap(w,h,96*dpi,96*dpi,PixelFormats.Pbgra32);
                bmp.Render(Surface);
                if(child!=null){
                    var visual=new DrawingVisual();
                    using(var dc=visual.RenderOpen()){
                        if(name is "directory" or "sites"){
                            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(88,20,39,66)),null,new Rect(size));
                            dc.DrawRectangle(new VisualBrush(child),null,new Rect((size.Width-child.ActualWidth)/2,(size.Height-child.ActualHeight)/2,child.ActualWidth,child.ActualHeight));
                        }else dc.DrawRectangle(new VisualBrush(child),null,new Rect(size.Width-child.ActualWidth,0,child.ActualWidth,child.ActualHeight));
                    }
                    bmp.Render(visual);
                }
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using var file=File.Create(Path.Combine(home,$"{name}-{Math.Round(size.Width)}.png"));png.Save(file);
            }
            Capture("incoming");
            Detail(inbox,inbox.VisibleRows[19]);Step(Next,new());
            if(detailItem!=inbox.VisibleRows[20])throw new Exception("cross-page purchase");
            Capture("purchase");ClosePane(this,new());
            inbox.ReturnTo(inbox.VisibleRows[0],true);
            PreviewRepair(inbox,inbox.Scope.ToArray());Capture("repair");ClosePane(this,new());
            if(w==1366&&dpi==1){
                SupplierDirectory directory;
                using(var ledger=new IncomingLedger(saved))directory=ledger.DirectoryView();
                directory=directory with{Sites=[new("tracuu.example.test","hoadon@example.test",NewPortal.Label,0,1,new DateTime(2026,5,22),true,false),..directory.Sites]};
                var contacts=new SupplierDialog(saved,directory){Owner=this,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
                contacts.Show();await Task.Delay(180);contacts.UpdateLayout();
                if(contacts.Table.Items.Count!=41||contacts.Change.IsVisible)throw new Exception("sender directory");
                Capture("directory",(FrameworkElement)contacts.Content);
                contacts.Search.Text="mau 41";
                if(contacts.Table.Items.Count!=1)throw new Exception("supplier search");
                var contact=(SupplierContact)contacts.Table.Items[0];
                inbox.Set(purchases,r,saved,new(new(Seller:contact.Tax),contact.Sender,0,1,1,"Date",true,0,contact),false);
                if(inbox.VisibleRows.Count!=1||inbox.VisibleRows[0].Row.Data?.SellerTax!=contact.Tax)throw new Exception("directory exact pair");
                inbox.Set(purchases,r,saved,null,false);
                contacts.Search.Clear();
                contacts.Sites.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                contacts.UpdateLayout();
                if(contacts.Table.Items.Count!=2||!contacts.Change.IsEnabled)throw new Exception("portal list");
                contacts.Table.SelectedIndex=1;
                if(contacts.Change.IsEnabled)throw new Exception("built-in portal cannot be authorized as generic");
                contacts.Table.SelectedIndex=0;
                Capture("sites",(FrameworkElement)contacts.Content);
                contacts.Close();
            }
            var dialog=new ApiCompanyDialog(home,company,null,null,null,discovery:Discovery){Owner=this,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
            dialog.SelectTab(1);Dim(true);dialog.Show();await Task.Delay(290);dialog.UpdateLayout();
            if(!dialog.SaveProfile.IsVisible||dialog.Connections.Children.Count!=3||!dialog.SellerTax.IsReadOnly)throw new Exception("config form");
            dialog.BeginSource(null,true);
            dialog.Address.Text="ketoan@demo.example";dialog.HostName.Text="imap.demo.example";
            dialog.UpdateLayout();Capture("imap",(FrameworkElement)dialog.Content);
            if(dialog.Inboxes.Children.Count!=0||dialog.Service.SelectedIndex!=0||dialog.Port.Text!="993"||
               dialog.AutoMail.IsChecked!=false||dialog.LinkMail.IsChecked!=true)throw new Exception("IMAP defaults");
            dialog.MailPass.Password="test-session-42";
            dialog.HostName.Text="changed.demo.example";
            if(dialog.MailPass.Password.Length!=0)throw new Exception("host change retained secret");
            dialog.HostName.Text="imap.demo.example";
            dialog.MailPass.Password="test-session-43";dialog.KeepLogin.IsChecked=true;
            dialog.ApplyConnection.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            dialog.UpdateLayout();
            if(dialog.Connections.Children.Count!=4)throw new Exception("draft IMAP connection");
            Capture("email",(FrameworkElement)dialog.Content);
            dialog.FocusSource(boxes[0].Id);dialog.UpdateLayout();
            if(dialog.LinkMail.IsChecked!=false)throw new Exception("reopened opt-out");
            if(dialog.Inboxes.Children.Count!=3)throw new Exception("thunderbird discovery");
            Capture("thunderbird",(FrameworkElement)dialog.Content);
            dialog.Close();Dim(false);
            if(book.Plan(company).Boxes.Length!=3)throw new Exception("canceled IMAP draft was saved");
        }
        var remote=new MailSource("receipts@demo.example","","","IMAP"){Server=new("imap.demo.example",993,"user","INBOX",MailProvider.Private)};
        remote=remote with{Cipher=MailSecrets.Seal(company.Tax,remote,"demo-session-proof")};
        book.Save(company,plan with{Boxes=[remote]},blank,false,company);
        var persisted=new CompanyBook(home).Plan(company).Boxes.Single();
        if(MailSecrets.Get(company.Tax,persisted)!="demo-session-proof"||
            File.ReadAllText(Path.Combine(home,"companies-v1.json")).Contains("demo-session-proof"))
            throw new Exception("mail credential storage");
        book.Save(company,plan,blank,false,company);
        if(book.Access(company.Tax).Allowed!(persisted)||book.Plan(company).Boxes.Any(x=>x.Server!=null))
            throw new Exception("removed IMAP still enabled");
        var both=company with{User="demo-user"};
        using var secret=new SecureString();secret.AppendChar('a');
        book.Save(both,plan,secret,true,company);
        var path=Path.Combine(home,"ViettelApiCompanies",both.Tax+".json");
        var copy=File.ReadAllBytes(path);
        book.Save(both,plan with{Links=false,Boxes=MailSource.Find(Discovery)},blank,true,both);
        var legacyDialog=new ApiCompanyDialog(home,both,null,null,null,discovery:Discovery);
        legacyDialog.FocusSource(boxes[0].Id);
        if(legacyDialog.LinkMail.IsChecked!=false)throw new Exception("legacy links setting changed");
        legacyDialog.Close();
        book.Save(both,plan with{Links=true},blank,true,both);
        using var restored=new ApiCatalog(home).Restore(both);
        if(!copy.SequenceEqual(File.ReadAllBytes(path))||restored.Length!=1||!new CompanyBook(home).Plan(both).Links)
            throw new Exception("email save changed DPAPI");
        await UseApi(both);await LoadAsync();
        if(apiCompany!=both||DB.Root!=both.Root||history.Count!=1)throw new Exception("dual company");
        DAdjustment.SelectedIndex=2;Advanced.IsExpanded=true;
        DFrom.SelectedDate=plan.Start;Search.Text="ghi nhớ";
        await UseApi(both);await LoadAsync();RestoreSales();
        if(DAdjustment.SelectedIndex!=2||!Advanced.IsExpanded||DFrom.SelectedDate!=plan.Start||Search.Text!="ghi nhớ")
            throw new Exception("lost outbound options on email edit");
        DAdjustment.SelectedIndex=0;Advanced.IsExpanded=false;Search.Clear();
        LeaveApi();Go(ViewId.Sales);Width=width;Height=height;
        if(DB!=main||inbox.Table.Items.Count!=0||history.Count!=0)throw new Exception("company isolation");
    }
}
