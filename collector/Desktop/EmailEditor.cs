using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Collector;

internal partial class ApiCompanyDialog {
    MailSource? editing;
    readonly Dictionary<string,string?> pendingSecrets=[];
    readonly HashSet<string> verified=[];
    MailSource[] originals=[],groups=[];
    string? draftSecret,boundTax;
    bool remote,loading;
    void InitSources(){
        Closed+=(_,_)=>{MailPass.Clear();pendingSecrets.Clear();draftSecret=null;};
        foreach(var field in new[]{Address,HostName,Port,UserName,ClientId,SellerTax})
            field.TextChanged+=(_,_)=>InvalidateLogin();
        MailPass.PasswordChanged+=(_,_)=>{draftSecret=null;ProbeStatus.Text="";};
        MailFolder.SelectionChanged+=(_,_)=>ProbeStatus.Text="";
        MailFrom.SelectedDateChanged+=(_,_)=>ProbeStatus.Text="";
    }
    void InvalidateLogin(){
        SecurityMode.Text=Port.Text=="143"?"STARTTLS":"TLS trực tiếp";
        if(loading)return;
        MailPass.Clear();draftSecret=null;
        ProbeStatus.Text="";
        MailFolder.ItemsSource=new[]{"INBOX"};MailFolder.SelectedIndex=0;
        PassLabel.Text="Mật khẩu hoặc mật khẩu ứng dụng";
    }
    void ServiceChanged(object sender,SelectionChangedEventArgs e){
        if(Service.SelectedIndex<0)return;
        bool custom=Service.SelectedIndex==0;
        PrivateLogin.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
        OAuthLogin.Visibility=custom?Visibility.Collapsed:Visibility.Visible;
        HostName.IsReadOnly=Port.IsReadOnly=!custom;
        HostName.Text=ImapSettings.Service((MailProvider)Service.SelectedIndex);
        ClientId.Clear();Port.Text="993";
        AuthType.Text=custom?"Mật khẩu":"OAuth 2.0 · XOAUTH2";InvalidateLogin();
    }
    internal void FocusSource(string id){
        var source=assigned.FirstOrDefault(x=>x.Id==id);
        if(source!=null)BeginSource(source,source.Server!=null);
    }
    internal void ListSources(){
        Connections.Children.Clear();
        IReadOnlyList<MailRun> runs=[];
        if(selected!=null){
            var plan=book.Plan(selected);
            if(Directory.Exists(plan.Root)){
                try{
                    plan.Validate();
                    string path=Path.Combine(plan.Root,"incoming-v1.json");
                    if(Local.Safe(path)&&File.Exists(path)){
                        using var data=JsonDocument.Parse(File.ReadAllBytes(path));
                        if(data.RootElement.GetProperty("Tax").GetString()==plan.Tax)
                            runs=data.RootElement.GetProperty("History").Deserialize<List<MailRun>>()??[];
                    }
                }
                catch(Exception){Notice.Text="Chưa đọc được lịch sử kết nối.";}
            }
        }
        if(assigned.Length==0)Connections.Children.Add(new TextBlock{Text="Chưa có kết nối. Chọn Thêm hộp thư để bắt đầu.",Margin=new Thickness(0,12,0,18),Foreground=Brushes.SlateGray});
        foreach(var b in assigned){
            var panel=new StackPanel();
            var last=MailCollector.Last(runs,b);
            var lastSuccess=runs.SelectMany(r=>r.Results).FirstOrDefault(r=>r.Id==b.Id&&r.Success!=null)?.Success;
            var name=b.Method+"  ·  "+(b.Server?.Folder??(Path.GetFileName(b.Profile)+" / INBOX"));
            string state=!b.Enabled?"Tạm dừng":verified.Contains(b.Id)?"Kết nối thành công":last?.Status??
                (originals.Contains(b)?"Đã lưu cấu hình":"Chưa lưu");
            if(book.Shared(b.Id,SellerTax.Text))name+="  ·  Dùng chung";
            panel.Children.Add(new TextBlock{Text=b.Account,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(new TextBlock{Text=name+"  ·  "+state,TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new Thickness(0,4,0,3),
                Foreground=last?.Error==true?Brushes.Firebrick:b.Enabled?Brushes.Teal:Brushes.SlateGray});
            panel.Children.Add(new TextBlock{Text="Quét thành công gần nhất  ·  "+(lastSuccess?.ToString("dd/MM/yyyy HH:mm")??"Chưa có"),FontSize=12,Foreground=Brushes.SlateGray});
            var actions=new WrapPanel{Margin=new Thickness(0,10,0,0)};
            void AddAction(string label,Action action){
                var button=new Button{Content=label,Padding=new Thickness(10,5,10,5),FontSize=12};
                button.Click+=(_,_)=>Guard(action);actions.Children.Add(button);
            }
            void Replace(MailSource? next){
                assigned=assigned.Where(x=>x.Id!=b.Id).ToArray();
                if(next!=null)assigned=[..assigned,next];
                ListSources();
            }
            AddAction("Sửa",()=>BeginSource(b,b.Server!=null));
            AddAction(b.Enabled?"Tạm dừng":"Bật lại",()=>Replace(b with{Enabled=!b.Enabled}));
            if(b.Server!=null)AddAction("Quên đăng nhập",()=>{
                pendingSecrets[b.Id]=null;verified.Remove(b.Id);
                Replace(b with{Cipher=null,Revision=Guid.NewGuid().ToString("N")});
            });
            AddAction("Gỡ",()=>{
                if(MessageBox.Show(this,"Ngừng quét và xóa thông tin đăng nhập khi lưu? XML và lịch sử được giữ lại.",b.Label,MessageBoxButton.YesNo)==MessageBoxResult.Yes){
                    pendingSecrets[b.Id]=null;verified.Remove(b.Id);Replace(null);
                }
            });
            panel.Children.Add(actions);
            Connections.Children.Add(new Border{BorderBrush=ColorBrush("#DCE5F1"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),
                Child=panel,Padding=new Thickness(14),Margin=new Thickness(0,0,0,10)});
        }
        ConfigScroll.ScrollToTop();
    }
    static SolidColorBrush ColorBrush(string color)=>new((Color)ColorConverter.ConvertFromString(color));
    void NewConnection(object sender,RoutedEventArgs e)=>Guard(()=>BeginSource(null,true));
    void ChooseRemote(object sender,RoutedEventArgs e)=>Guard(()=>SwitchMethod(true));
    void ChooseLocal(object sender,RoutedEventArgs e)=>Guard(()=>SwitchMethod(false));
    void SwitchMethod(bool imap){
        if(editing!=null||remote==imap)return;
        var follow=LinkMail.IsChecked;
        BeginSource(null,imap);
        LinkMail.IsChecked=follow;
    }
    void Abandon(object sender,RoutedEventArgs e){CloseEditor();ListSources();}
    void CloseEditor(){
        MailPass.Clear();draftSecret=null;editing=null;
        MailList.Visibility=Visibility.Visible;MailEditor.Visibility=Visibility.Collapsed;
        Inboxes.Children.Clear();Notice.Text="";
    }
    internal void BeginSource(MailSource? b,bool imap){
        loading=true;
        try{
            editing=b;remote=imap;draftSecret=null;MailPass.Clear();Notice.Text="";
            MailList.Visibility=Visibility.Collapsed;MailEditor.Visibility=Visibility.Visible;
            MailTitle.Text=b==null?"Thêm hộp thư":"Sửa kết nối";
            RemoteForm.Visibility=imap?Visibility.Visible:Visibility.Collapsed;
            LocalForm.Visibility=imap?Visibility.Collapsed:Visibility.Visible;
            RemoteChoice.IsEnabled=b==null||imap;LocalChoice.IsEnabled=b==null||!imap;
            foreach(var button in new[]{RemoteChoice,LocalChoice}){
                bool active=(button==RemoteChoice)==imap;
                button.Foreground=active?Brushes.Crimson:Brushes.SlateGray;
                button.Background=ColorBrush(active?"#FFF3F6":"#FFFFFF");
                button.BorderBrush=ColorBrush(active?"#E51F45":"#DCE5F1");
            }
            var s=b?.Server;
            Service.SelectedIndex=(int)(s?.Provider??MailProvider.Private);
            HostName.Text=s?.Host??"";Port.Text=(s?.Port??993).ToString();
            Address.Text=b?.Account??"";UserName.Text=s?.User??"";ClientId.Text=s?.ClientId??"";
            KeepLogin.IsChecked=b?.Cipher!=null;
            PassLabel.Text=Saved(b)==null?"Mật khẩu hoặc mật khẩu ứng dụng":"Đã có mật khẩu · Để trống để dùng lại";
            ProbeStatus.Text="";
            MailFolder.ItemsSource=new[]{s?.Folder??"INBOX"};MailFolder.SelectedIndex=0;
            MailFolder.IsEnabled=imap;
            MailFrom.SelectedDate=b?.From??new DateTime(DateTime.Today.Year,1,1);
            LinkMail.IsChecked=b?.Follow??defaultLinks;AutoMail.IsChecked=b?.Scheduled==true;TurnOn.IsChecked=b?.Enabled??true;
            groups=assigned.Where(x=>x.Id!=b?.Id).DistinctBy(x=>x.MailboxId).ToArray();
            JoinBox.ItemsSource=new[]{"Báo cáo riêng"}.Concat(groups.Select(g=>g.Label)).ToArray();
            JoinBox.SelectedIndex=Array.FindIndex(groups,x=>x.MailboxId==b?.MailboxId)+1;
            Inboxes.Children.Clear();
            if(!imap)Discover(this,new());
            ConfigScroll.ScrollToTop();
        }finally{loading=false;}
    }
    string? Saved(MailSource? box)=>box?.Server==null?null:
        pendingSecrets.TryGetValue(box.Id,out var secret)?secret:MailSecrets.Get(SellerTax.Text.Trim(),box);
    MailSource Draft(){
        if(!Scope.ValidTax(SellerTax.Text.Trim()))throw new Stop("Nhập MST trong Thông tin chung trước khi kiểm tra.");
        var email=Address.Text.Trim();
        var settings=new ImapSettings(HostName.Text.Trim().ToLowerInvariant(),int.TryParse(Port.Text,out var port)?port:0,
            string.IsNullOrWhiteSpace(UserName.Text)?email:UserName.Text.Trim(),MailFolder.SelectedItem as string??"INBOX",
            (MailProvider)Service.SelectedIndex,ClientId.Text.Trim());
        settings.Validate(email);
        return new MailSource(email,"","","IMAP"){Server=settings,From=MailFrom.SelectedDate};
    }
    string? Credential(MailSource b){
        if(b.Server!.Provider==MailProvider.Private&&MailPass.Password.Length!=0)return MailPass.Password;
        if(draftSecret!=null)return draftSecret;
        if(editing?.Server is {} old&&editing.Account==b.Account&&old with{Folder=b.Server.Folder}==b.Server)return Saved(editing);
        return null;
    }
    void CheckLogin(object sender,RoutedEventArgs e)=>ProbeMail(false,false);
    void SignIn(object sender,RoutedEventArgs e)=>ProbeMail(true,false);
    void PreviewMail(object sender,RoutedEventArgs e)=>ProbeMail(false,true);
    async void ProbeMail(bool login,bool preview){
        if(checking!=null)return;
        using var cts=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        try{
            var b=Draft();var c=Input();
            if(MailFrom.SelectedDate==null)throw new Stop("Chọn ngày nhận thư.");
            var plan=new MailPlan(c.Tax,c.Folder,MailFrom.SelectedDate.Value,[b]);
            checking=cts;Form.IsEnabled=SaveProfile.IsEnabled=false;
            Notice.Foreground=Brushes.SteelBlue;Notice.Text=login?"Đăng nhập qua trình duyệt…":"Đang mở thư mục chỉ đọc…";
            var result=await new ImapMailSource(new(c.Tax)).Probe(plan,b,Credential(b),login,preview,cts.Token);
            draftSecret=result.Secret;
            MailFolder.ItemsSource=result.Folders;MailFolder.SelectedItem=b.Server!.Folder;
            ProbeStatus.Text=result.Status;Notice.Text="";
            if(book.Shared(b.Id,c.Tax))ProbeStatus.Text+=" · Dùng chung với công ty khác";
        }catch(Exception ex){
            ProbeStatus.Text="";Notice.Foreground=Brushes.Firebrick;
            Notice.Text=cts.IsCancellationRequested?"Đã hủy kiểm tra.":MailAccess.Failure(ex).Reason;
        }finally{checking=null;Form.IsEnabled=SaveProfile.IsEnabled=true;}
    }
    void ApplyBox(object sender,RoutedEventArgs e)=>Guard(ApplySource);
    void ApplySource(){
        string tax=SellerTax.Text.Trim();
        if(boundTax!=null&&boundTax!=tax)throw new Stop("MST đã đổi. Hủy rồi mở lại hồ sơ.");
        if(!Scope.ValidTax(tax)||MailFrom.SelectedDate==null)throw new Stop("Kiểm tra MST và ngày bắt đầu.");
        var choices=remote?new[]{Draft()}:Inboxes.Children.OfType<CheckBox>().Where(x=>x.IsChecked==true).Select(x=>(MailSource)x.Tag).ToArray();
        if(choices.Length==0)throw new Stop("Chọn INBOX cần đọc.");
        var rest=assigned.Where(b=>b.Id!=editing?.Id).ToList();
        if(rest.Any(b=>choices.Any(c=>c.Id==b.Id)))throw new Stop("Kết nối đã có trong danh sách.");
        string? join=JoinBox.SelectedIndex>0?groups[JoinBox.SelectedIndex-1].MailboxId:null;
        if(join!=null&&join!=editing?.MailboxId&&MessageBox.Show(this,"Gộp các nguồn này vào cùng một báo cáo hộp thư?","Xác nhận cùng hộp thư",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        foreach(var b in choices){
            var next=b with{Enabled=TurnOn.IsChecked==true,From=MailFrom.SelectedDate,Follow=LinkMail.IsChecked==true,
                Scheduled=AutoMail.IsChecked==true,Joined=join,Revision=Guid.NewGuid().ToString("N")};
            if(remote){
                var secret=Credential(b);
                if(string.IsNullOrEmpty(secret)&&next.Enabled)throw new Stop("Nhập mật khẩu hoặc đăng nhập OAuth cho kết nối này.");
                bool keep=KeepLogin.IsChecked==true&&secret!=null;
                next=next with{Cipher=keep?MailSecrets.Seal(tax,b,secret!):null};
                pendingSecrets[b.Id]=keep?null:secret;
                if(ProbeStatus.Text.Length>0)verified.Add(b.Id);else verified.Remove(b.Id);
                boundTax=tax;
            }
            rest.Add(next);
        }
        assigned=rest.OrderByDescending(x=>x.Server!=null).ToArray();CloseEditor();ListSources();
    }
    void CommitSessions(string tax){
        foreach(var old in originals.Where(x=>assigned.All(b=>b.Id!=x.Id)))MailSecrets.Set(tax,old,null);
        foreach(var b in assigned)if(pendingSecrets.TryGetValue(b.Id,out var secret))MailSecrets.Set(tax,b,secret);
    }
}
