using Microsoft.Win32;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Collector;

internal partial class ApiCompanyDialog : Window
{
    readonly ApiCatalog catalog;
    readonly CompanyBook book;
    internal DateTime? ConnectedAt {get;private set;}
    readonly string? discovery;
    MailSource[] assigned=[];
    bool defaultLinks;

    internal bool ImportRequested=>WantImport.IsChecked==true;
    internal void SelectTab(int tab)=>ChangeTab(tab==1?MailTab:tab==2?ApiTab:GeneralTab,new());
    void ChangeTab(object sender,RoutedEventArgs e){
        foreach(var (b,page) in new[]{(GeneralTab,GeneralPage),(MailTab,MailPage),(ApiTab,ApiPage)}){
            bool current=b==sender;
            page.Visibility=current?Visibility.Visible:Visibility.Collapsed;
            b.Foreground=current?Brushes.Crimson:Brushes.SlateGray;
            b.FontWeight=current?FontWeights.Bold:FontWeights.Normal;
            b.BorderBrush=current?Brushes.Crimson:Brushes.Transparent;
        }
        ConfigScroll.ScrollToHome();
        if(sender==MailTab&&MailEditor.Visibility!=Visibility.Visible)ListSources();
    }
    void Discover(object sender,RoutedEventArgs e)=>Guard(()=>{
        var checkedIds=Inboxes.Children.OfType<CheckBox>().Where(c=>c.IsChecked==true).Select(c=>((MailSource)c.Tag).Id).ToHashSet();
        var found=MailSource.Find(discovery);
        var list=found.Concat(assigned.Where(b=>b.Server==null)).DistinctBy(x=>(x.Id,x.Account)).ToArray();
        Inboxes.Children.Clear();
        void Count()=>BoxCount.Text=$"Đã chọn {Inboxes.Children.OfType<CheckBox>().Count(c=>c.IsChecked==true)}/{list.Length} hộp thư";
        foreach(var box in list){
            bool live=found.Any(f=>f.Id==box.Id&&f.Account==box.Account);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
            info.Children.Add(new TextBlock{Text=box.Account,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});
            info.Children.Add(new TextBlock{Text=box.Protocol+" · "+Path.GetFileName(box.Profile)+" / INBOX"+(book.Shared(box.Id,SellerTax.Text)?" · Dùng chung":""),FontSize=12,Foreground=Brushes.SlateGray,TextTrimming=TextTrimming.CharacterEllipsis});
            var panel=new DockPanel();
            var status=new TextBlock{Text=live?"●  Đã tìm thấy":"●  Mất nguồn",Foreground=live?Brushes.SeaGreen:Brushes.Firebrick,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(status,Dock.Right);panel.Children.Add(status);
            var icon=new TextBlock{Text="✉",FontSize=20,Foreground=Brushes.RoyalBlue,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
            panel.Children.Add(icon);panel.Children.Add(info);
            var check=new CheckBox{Content=panel,Tag=box,IsChecked=checkedIds.Contains(box.Id)||editing?.Id==box.Id,IsEnabled=editing==null?!assigned.Any(x=>x.Id==box.Id):editing.Id==box.Id,ToolTip=box.Path,Padding=new Thickness(10,8,10,8),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center,MinHeight=59,Margin=new Thickness(12,0,0,0)};
            check.Click+=(_,_)=>Count();Inboxes.Children.Add(check);
        }
        if(list.Length==0)Inboxes.Children.Add(new TextBlock{Text="Chưa tìm thấy INBOX dạng mbox. Đồng bộ Thunderbird rồi chọn Tìm lại.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(16)});
        Count();
    });
    ApiCompany? selected;
    internal ApiCompany Company {get;private set;}=null!;
    internal SecureString? Password {get;private set;}
    internal ApiSettings Filters=>new(int.Parse((string)InvoiceType.SelectedValue),int.Parse((string)Adjustment.SelectedValue));
    internal DateOnly StartDate=>DateOnly.FromDateTime(From.SelectedDate!.Value);
    internal DateOnly EndDate=>DateOnly.FromDateTime(To.SelectedDate!.Value);

    internal ApiCompanyDialog(string home,ApiCompany? active,Scope? seed,DateTime? from,DateTime? to,ApiSettings? filters=null,string? discovery=null){
        this.discovery=discovery;book=new(home);
        InitializeComponent();InitSources();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-16);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height-16);
        SourceInitialized+=(_,_)=>{
            if(Owner is MainWindow w){
                var p=w.Surface.PointToScreen(new Point(0,0));
                var point=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(p);
                Top=point.Y;Left=point.X+w.Surface.ActualWidth-Width;Height=w.Surface.ActualHeight;
            }
        };
        Closing+=(_,e)=>{if(checking!=null){checking.Cancel();e.Cancel=true;}};
        catalog=new(home);
        SellerTax.TextChanged+=(_,_)=>PreviewFolder();
        Folder.TextChanged+=(_,_)=>PreviewFolder();
        Login.TextChanged+=(_,_)=>ShowSecretHint();
        Secret.PasswordChanged+=(_,_)=>ConnectedAt=null;
        Closed+=(_,_)=>{var last=ConnectedAt;Secret.Clear();ConnectedAt=last;};
        var all=book.All();
        SelectCompany.ItemsSource=all;
        var current=all.FirstOrDefault(c=>c.Tax==(active?.Tax??seed?.Tax));
        if(current!=null)SelectCompany.SelectedItem=current;
        else{
            Fill(null);
            if(seed!=null){
                CompanyName.Text=seed.Company;SellerTax.Text=Login.Text=seed.Tax;
            }
        }
        SelectTab(0);
        Loaded+=(_,_)=>{
            var slide=new TranslateTransform();
            ((FrameworkElement)Content).RenderTransform=slide;
            if(SystemParameters.ClientAreaAnimation)slide.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(Width,0,TimeSpan.FromMilliseconds(185)));
        };
        From.SelectedDate=from??new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
        To.SelectedDate=to??DateTime.Today;
        if(filters!=null){
            InvoiceType.SelectedValue=filters.InvoiceType.ToString();
            Adjustment.SelectedValue=filters.Adjustment.ToString();
        }
    }
    ApiCompany Input()=>new(CompanyName.Text.Trim(),SellerTax.Text.Trim(),Login.Text.Trim(),Folder.Text,DefaultNames.SelectedIndex==1);
    void PreviewFolder(){
        var c=Input();
        string incoming=Scope.ValidTax(c.Tax)?Path.Combine(c.Folder,"Mua-vao-"+c.Tax):"";
        MailHint.Text="Chỉ lưu XML khi MST người mua khớp "+c.Tax+". Các trường hợp chưa rõ được tách ra để kiểm tra.\n"+incoming;
        Destination.Text=c.Folder.Length>0&&Scope.ValidTax(c.Tax)?"Đầu vào  ·  "+incoming+"\nĐầu ra  ·  "+Path.Combine(c.Folder,"Viettel-"+c.Tax,Store.DirectoryName):
            "Chọn thư mục trước khi thu thập. Mỗi mã số thuế có một kho riêng.";
    }
    bool stored;
    void ShowSecretHint(){
        bool match=stored&&selected?.User==Login.Text.Trim();
        Hint.Text=match?"Mật khẩu đã lưu · Để trống để dùng lại":"Mật khẩu";
        Remember.IsChecked=match;
        ForgetButton.IsEnabled=stored;
        Secret.Clear();
    }
    void Fill(ApiCompany? item){
        selected=item;
        var plan=item==null?null:book.Plan(item);
        assigned=plan?.Boxes.Select(b=>b with{From=b.From??plan.Start,Follow=b.Follow??plan.Links,Scheduled=b.Scheduled??plan.Auto}).ToArray()??[];
        originals=assigned.ToArray();boundTax=null;pendingSecrets.Clear();CloseEditor();
        MailFrom.SelectedDate=plan?.Start??new DateTime(DateTime.Today.Year,1,1);
        defaultLinks=plan?.Links??CompanyBook.DefaultLinks;
        LinkMail.IsChecked=defaultLinks;AutoMail.IsChecked=plan?.Auto==true;
        Subtitle.Text=item?.ToString()??"Hồ sơ dùng chung cho hai chiều hóa đơn";
        stored=item!=null&&catalog.Has(item);
        CompanyName.Text=item?.Name??"";
        SellerTax.IsReadOnly=item!=null;
        SellerTax.Text=item?.Tax??"";
        Login.Text=item?.User??"";
        Folder.Text=item?.Folder??"";
        ShowSecretHint();PreviewFolder();
        EditorTitle.Text=item==null?"Thêm công ty":"Cấu hình công ty";
        DefaultNames.SelectedIndex=item?.OriginalNames==true?1:0;
        SellerTax.Background=item==null?Brushes.White:Brushes.WhiteSmoke;
        Notice.Text="";
    }
    void Switch(object sender,SelectionChangedEventArgs e){
        if(SelectCompany.SelectedItem is ApiCompany c)Guard(()=>Fill(c));
    }
    void Add(object sender,RoutedEventArgs e){
        SelectCompany.SelectedItem=null;Fill(null);CompanyName.Focus();
    }
    void PickFolder(object sender,RoutedEventArgs e){
        var picker=new OpenFolderDialog{Title="Thư mục cha để lưu kho API của công ty"};
        if(Directory.Exists(Folder.Text))picker.InitialDirectory=Folder.Text;
        if(picker.ShowDialog(this)==true)Folder.Text=picker.FolderName;
    }
    void Guard(Action act){
        Notice.Foreground=Brushes.Firebrick;
        try{act();}
        catch(Stop ex){Notice.Text=ex.Message;}
        catch(CryptographicException){Notice.Text="Windows không mở được mật khẩu. Nhập lại và lưu trên máy này.";}
        catch(Exception){Notice.Text="Không đọc hoặc ghi được hồ sơ. Kiểm tra thư mục và quyền truy cập.";}
    }
    void Forget(object sender,RoutedEventArgs e)=>Guard(()=>{
        if(selected==null)return;
        stored=false;ShowSecretHint();
        Notice.Foreground=Brushes.DarkGreen;Notice.Text="Chọn Lưu công ty để quên mật khẩu trên máy.";
    });
    CancellationTokenSource? checking;
    ViettelApiProbe? probe;
    void CancelEdit(object sender,RoutedEventArgs e){
        if(checking!=null)checking.Cancel();else Close();
    }
    void ExploreTrial(object sender,RoutedEventArgs e)=>Guard(()=>{
        if(probe!=null&&probe.CanOpen(probe.Folder))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(probe.Folder){UseShellExecute=true});
    });
    void CopyTraceClick(object sender,RoutedEventArgs e)=>ApiTraceClipboard.Copy(CopyTrace);
    async void Try(object sender,RoutedEventArgs e){
        if(checking!=null)return;
        ApiTraceClipboard.Bind(CopyTrace,null);
        bool connect=((Button)sender).Tag as string=="connect";
        using var cts=new CancellationTokenSource();
        try{
            var c=Input();
            if(!Scope.ValidTax(c.Tax)||From.SelectedDate==null||To.SelectedDate==null||StartDate>EndDate)
                throw new Stop("Kiểm tra mã số thuế và ngày lập.");
            var start=StartDate;var end=EndDate;var filters=Filters;
            using var typed=Secret.SecurePassword;
            using var secret=typed.Length>0?typed.Copy():Remember.IsChecked==true?catalog.Restore(c):throw new Stop("Nhập mật khẩu để kiểm tra.");
            checking=cts;Form.IsEnabled=SaveProfile.IsEnabled=false;
            TrialFolder.Visibility=Visibility.Collapsed;
            Notice.Foreground=Brushes.SteelBlue;Notice.Text="Đang xác thực…";
            probe=new ViettelApiProbe(c.Tax);
            var progress=new Progress<ApiProbeResult>(p=>{if(checking==cts)Notice.Text=p.Step;});
            var result=await Task.Run(()=>probe.TestAsync(c.User,secret,start,end,progress,cts.Token,connect,filters.InvoiceType,filters.Adjustment));
            ConnectedAt=result.Finished&&!result.Stopped?DateTime.Now:null;
            ApiTraceClipboard.Bind(CopyTrace,result);
            Notice.Foreground=result.Stopped||result.Missing>0||result.Skipped>0?Brushes.Firebrick:Brushes.DarkGreen;
            Notice.Text=result.Step+(connect||result.Source==null?"":" "+result.Coverage);
            TrialFolder.Visibility=!connect&&probe.CanOpen(probe.Folder)?Visibility.Visible:Visibility.Collapsed;
        }catch(Stop ex){Notice.Foreground=Brushes.Firebrick;Notice.Text=ex.Message;}
        catch(Exception){Notice.Foreground=Brushes.Firebrick;Notice.Text="Kiểm tra tài khoản và nhập lại mật khẩu.";}
        finally{checking=null;Form.IsEnabled=SaveProfile.IsEnabled=true;}
    }
    async void Save(object sender,RoutedEventArgs e){
        if(checking!=null||!Form.IsEnabled)return;
        Form.IsEnabled=SaveProfile.IsEnabled=false;
        Notice.Foreground=Brushes.SteelBlue;Notice.Text="Đang lưu…";
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if(!IsVisible)return;
        Guard(()=>{
            var c=Input();
            if(selected!=null&&c.Tax!=selected.Tax)throw new Stop("Không thể thay đổi MST của công ty.");
            if(MailEditor.Visibility==Visibility.Visible){ApplySource();if(MailEditor.Visibility==Visibility.Visible)return;}
            if(boundTax!=null&&boundTax!=c.Tax)throw new Stop("MST đã đổi. Hủy và thiết lập lại kết nối.");
            var plan=new MailPlan(c.Tax,c.Folder,new DateTime(DateTime.Today.Year,1,1),assigned,Links:defaultLinks);
            plan.Validate();
            if(selected!=null&&selected.Folder!=c.Folder&&MessageBox.Show(this,"Dùng thư mục mới cho cả hai sổ? Kho cũ được giữ nguyên.","Đổi thư mục",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            using var typed=Secret.SecurePassword;
            book.Save(c,plan,typed,Remember.IsChecked==true,selected);
            CommitSessions(c.Tax);
            if(Remember.IsChecked!=true&&typed.Length>0)Password=typed.Copy();
            Company=c;
            DialogResult=true;
        });
        Form.IsEnabled=SaveProfile.IsEnabled=true;
    }
}
