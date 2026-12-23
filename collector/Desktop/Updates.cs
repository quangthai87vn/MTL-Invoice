using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Collector;

public partial class MainWindow {
    const string UpdateHeading="Cập nhật phần mềm";
    readonly DispatcherTimer updateTimer=new(){Interval=TimeSpan.FromHours(6)};
    CancellationTokenSource? updateRequest;
    Mutex? installLock;
    VerifiedSetup? readyUpdate;
    string updateStatus="Chưa kiểm tra trong phiên này.";
    string? previousAttempt;
    bool installed,automatic,updateError,installNow;
    string UpdateRoot=>Path.Combine(home,"Updates");
    string OptOut=>Path.Combine(UpdateRoot,"disabled");
    string UpdateAttempt=>Path.Combine(UpdateRoot,"last-attempt.txt");

    static string? InstallFolder(){
        using var key=Registry.CurrentUser.OpenSubKey(ReleaseUpdate.InstallKey);
        return key?.GetValue("InstallLocation") as string;
    }

    void StartUpdates(){
        try{
            installed=ReleaseUpdate.Installed(InstallFolder());
            if(!installed)return;
            installLock=new Mutex(false,ReleaseUpdate.AppLock);
            Local.Private(UpdateRoot);
            automatic=!File.Exists(OptOut);
            if(Local.Safe(UpdateAttempt)&&File.Exists(UpdateAttempt)&&new FileInfo(UpdateAttempt).Length<64){
                previousAttempt=File.ReadAllText(UpdateAttempt);
                if(Version.TryParse(previousAttempt,out var attempted)&&attempted<=ReleaseUpdate.Current){
                    var applied=Path.Combine(UpdateRoot,$"MTL.Invoice.Collector-{attempted}-win-x64-Setup.exe");
                    if(Local.Safe(applied)&&File.Exists(applied))File.Delete(applied);
                    File.Delete(UpdateAttempt);
                    previousAttempt=null;
                }
            }
            updateTimer.Tick+=(_,_)=>{if(automatic)CheckVersion(false);};
            updateTimer.Start();
            if(automatic)CheckVersion(false);
        }catch(Exception){
            updateStatus="Không đọc được cấu hình cập nhật. Bạn vẫn có thể làm việc và kiểm tra thủ công.";
            updateError=true;
        }
    }

    void UpdateClick(object sender,RoutedEventArgs e)=>ShowUpdates();
    void ShowUpdates(){
        Pane(UpdateHeading,"MTL Invoice Collector C5 · Windows x64");
        Line("Phiên bản hiện tại",ReleaseUpdate.Current.ToString());
        Line("Nguồn","GitHub · quangthai87vn/MTL-Invoice");
        Note(updateStatus,updateError);
        if(installed){
            var toggle=new CheckBox{Content="Tự động kiểm tra và cài đặt khi đóng ứng dụng",IsChecked=automatic,
                Margin=new Thickness(0,12,0,8),FontSize=13};
            toggle.Click+=(_,_)=>{
                try{
                    Local.Private(UpdateRoot);
                    if(!Local.Safe(OptOut))throw new IOException();
                    if(toggle.IsChecked==true)File.Delete(OptOut);
                    else Local.Atomic(OptOut,[]);
                    automatic=toggle.IsChecked==true;
                    if(!automatic){
                        updateRequest?.Cancel();
                        readyUpdate=null;
                        UpdateBadge.Visibility=Visibility.Collapsed;
                        updateStatus="Đã tắt cập nhật tự động.";
                        updateError=false;
                    }else CheckVersion(false);
                }catch(Exception){
                    updateStatus="Không lưu được tùy chọn. Kiểm tra quyền ghi thư mục cấu hình.";
                    updateError=true;
                }
                ShowUpdates();
            };
            Contents.Children.Add(toggle);
            Note("Kiểm tra khi mở và mỗi 6 giờ. Bản mới được tải trong nền. Collector chỉ cài sau khi bạn đóng phần mềm và lượt thu thập đã kết thúc.");
            if(readyUpdate is {} ready){
                ActionButton($"Đóng và cài bản {ready.Release.Version}",()=>{
                    if(vm.Busy||mailWorking||readyUpdate!=ready){
                        MessageBox.Show(this,"Hãy đợi tác vụ đang chạy kết thúc rồi chọn lại.",UpdateHeading);
                        return;
                    }
                    installNow=true;
                    Close();
                });
            }
        }else Note("Bản chạy từ ZIP chỉ kiểm tra theo yêu cầu. Để tự cập nhật, hãy cài bản Setup.");
        if(updateRequest==null)ActionButton(installed?"Kiểm tra và tải bản mới":"Kiểm tra phiên bản",()=>{
            CheckVersion(true);ShowUpdates();
        });
        ActionButton("Xem các bản phát hành trên GitHub",()=>Process.Start(new ProcessStartInfo(ReleaseUpdate.Page){UseShellExecute=true}));
    }
    void RefreshUpdatePane(){
        if(Overlay.IsVisible&&SheetTitle.Text==UpdateHeading)ShowUpdates();
    }
    async void CheckVersion(bool manual){
        if(smoke||updateRequest!=null||closing||(!manual&&!automatic))return;
        using var request=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        updateRequest=request;
        updateError=false;
        updateStatus="Đang kiểm tra bản phát hành trên GitHub…";
        try{
            var service=new ReleaseUpdate(UpdateRoot);
            var release=await service.Latest(ReleaseUpdate.Current,request.Token);
            request.Token.ThrowIfCancellationRequested();
            if(release==null){
                readyUpdate=null;
                updateStatus=$"Bạn đang dùng bản mới nhất · {DateTime.Now:HH:mm dd/MM/yyyy}.";
            }else if(!installed){
                updateStatus=$"Đã có phiên bản {release.Version}. Mở GitHub để tải bộ cài hoặc ZIP.";
            }else if(!manual&&previousAttempt==release.Version.ToString()){
                updateError=true;
                updateStatus="Lần cài trước chưa hoàn tất. Đóng các cửa sổ Collector khác và bấm kiểm tra để thử lại.";
            }else{
                if(readyUpdate?.Release.Version!=release.Version)readyUpdate=null;
                updateStatus=$"Đang tải và xác minh bản {release.Version}…";
                RefreshUpdatePane();
                var setup=await Task.Run(()=>service.Stage(release,request.Token),request.Token);
                request.Token.ThrowIfCancellationRequested();
                readyUpdate=setup;
                updateStatus=$"Đã xác minh bản {release.Version}. "+(automatic?
                    "Bản mới sẽ được cài khi bạn đóng Collector. Mở lại sau khi cài xong.":
                    "Chọn Đóng và cài để cập nhật.");
            }
        }catch(Exception ex){
            if(!request.IsCancellationRequested||automatic||manual){
                updateError=true;
                updateStatus=ex switch{
                    HttpRequestException or OperationCanceledException=>"Chưa tải được bản mới. Kiểm tra mạng hoặc thử lại sau.",
                    InvalidDataException or System.Security.Cryptography.CryptographicException=>
                        "Không xác minh được bộ cài hoặc chữ ký phát hành. Đã dừng cập nhật.",
                    _=>"Không thể kiểm tra cập nhật. Kiểm tra dung lượng đĩa và quyền ghi hoặc thử lại sau."
                };
                if(ex is InvalidDataException or System.Security.Cryptography.CryptographicException)readyUpdate=null;
            }
        }finally{
            updateRequest=null;
            if(IsLoaded&&!closing){
                UpdateBadge.Visibility=readyUpdate==null?Visibility.Collapsed:Visibility.Visible;
                UpdateBadge.Content="Cập nhật "+readyUpdate?.Release.Version;
                RefreshUpdatePane();
            }
        }
    }
    void FinishUpdates(object? sender,EventArgs e){
        try{
            if(readyUpdate==null||(!installNow&&(!automatic||File.Exists(OptOut))))return;
            var dir=InstallFolder();
            if(!ReleaseUpdate.Installed(dir))return;
            Local.Atomic(UpdateAttempt,System.Text.Encoding.ASCII.GetBytes(readyUpdate.Release.Version.ToString()));
            ReleaseUpdate.Install(readyUpdate,dir!);
        }catch(Exception){
            MessageBox.Show("Không thể chạy bộ cài đã xác minh. Mở lại Collector để kiểm tra cập nhật.",UpdateHeading);
        }finally{installLock?.Dispose();}
    }
}
