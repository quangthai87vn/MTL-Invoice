using System.Collections.Concurrent;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.Identity.Client;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MTLInvoice;

namespace Collector;

internal enum MailProvider { Private, Google, Microsoft }
internal record ImapSettings(string Host,int Port,string User,string Folder,MailProvider Provider,string ClientId=""){
    internal static string Service(MailProvider p)=>p switch{
        MailProvider.Google=>"imap.gmail.com",MailProvider.Microsoft=>"outlook.office365.com",_=>""
    };
    internal void Validate(string address){
        if(!MailAddress.TryCreate(address,out var parsed)||parsed.Address!=address||string.IsNullOrWhiteSpace(User)||
            string.IsNullOrWhiteSpace(Folder)||new[]{User,Host,Folder,ClientId,address}.Any(s=>s.Any(char.IsControl))||
            Uri.CheckHostName(Host)==UriHostNameType.Unknown||Port is <1 or >65535||!Enum.IsDefined(Provider))
            throw new Stop("Kiểm tra email, tên đăng nhập, máy chủ, cổng và thư mục.");
        if(Provider!=MailProvider.Private){
            if(Host!=Service(Provider)||Port!=993)throw new Stop("OAuth chỉ dùng máy chủ chính thức, TLS 993.");
            if(string.IsNullOrWhiteSpace(ClientId))throw new Stop("Nhập Client ID của ứng dụng desktop đã đăng ký. Xem Hướng dẫn → Email.");
        }
    }
    internal SecureSocketOptions Security=>Port==143?SecureSocketOptions.StartTls:SecureSocketOptions.SslOnConnect;
    internal string Identity(string email)=>Mail.Hash(JsonSerializer.SerializeToUtf8Bytes(new[]{Host.ToLowerInvariant(),Port.ToString(),User,Folder,email,Provider.ToString(),ClientId}));
}
internal static class MailSecrets {
    static readonly ConcurrentDictionary<string,string> session=new();
    static string Key(string tax,MailSource b)=>"Collector/IMAP/v1/"+tax+"/"+b.Id;
    internal static void Set(string tax,MailSource b,string? value){
        if(string.IsNullOrEmpty(value))session.TryRemove(Key(tax,b),out _);
        else session[Key(tax,b)]=value;
    }
    internal static string Seal(string tax,MailSource b,string secret){
        byte[] raw=Encoding.UTF8.GetBytes(secret);
        try{return Convert.ToBase64String(ProtectedData.Protect(raw,Encoding.UTF8.GetBytes(Key(tax,b)),DataProtectionScope.CurrentUser));}
        finally{CryptographicOperations.ZeroMemory(raw);}
    }
    internal static string? Get(string tax,MailSource b){
        if(session.TryGetValue(Key(tax,b),out var val))return val;
        if(b.Cipher==null)return null;
        try{
            byte[] raw=ProtectedData.Unprotect(Convert.FromBase64String(b.Cipher),Encoding.UTF8.GetBytes(Key(tax,b)),DataProtectionScope.CurrentUser);
            try{return Encoding.UTF8.GetString(raw);}finally{CryptographicOperations.ZeroMemory(raw);}
        }catch(Exception ex) when(ex is CryptographicException or FormatException){return null;}
    }
}

internal record Grant(string Token,string Cache);
internal interface IMailOAuth {
    Task<Grant> Authorize(ImapSettings settings,string? cache,bool interactive,CancellationToken ct);
}
internal sealed class MailOAuth : IMailOAuth {
    public async Task<Grant> Authorize(ImapSettings s,string? cache,bool interactive,CancellationToken ct){
        if(!interactive&&string.IsNullOrEmpty(cache))throw new Stop("Mở Cấu hình email và đăng nhập lại.");
        if(s.Provider==MailProvider.Google){
            // No default FileDataStore. Only the caller can retain the resulting token.
            using var flow=new PkceGoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer{
                ClientSecrets=new ClientSecrets{ClientId=s.ClientId,ClientSecret=Environment.GetEnvironmentVariable("MTL_GOOGLE_DESKTOP_SECRET")??""},
                Scopes=["https://mail.google.com/"],DataStore=null
            });
            var credential=interactive?await new AuthorizationCodeInstalledApp(flow,new LocalServerCodeReceiver()).AuthorizeAsync(s.User,ct)
                :new UserCredential(flow,s.User,JsonSerializer.Deserialize<TokenResponse>(cache!)!);
            var token=await credential.GetAccessTokenForRequestAsync(null,ct);
            return new(token,JsonSerializer.Serialize(credential.Token));
        }
        if(s.Provider!=MailProvider.Microsoft)throw new Stop("Chọn nhà cung cấp OAuth.");
        var app=PublicClientApplicationBuilder.Create(s.ClientId).WithRedirectUri("http://localhost")
            .WithAuthority("https://login.microsoftonline.com/common").Build();
        var data=interactive?null:Convert.FromBase64String(cache!);
        app.UserTokenCache.SetBeforeAccess(args=>{if(data!=null)args.TokenCache.DeserializeMsalV3(data);});
        app.UserTokenCache.SetAfterAccess(args=>{if(args.HasStateChanged)data=args.TokenCache.SerializeMsalV3();});
        string[] scopes=["https://outlook.office.com/IMAP.AccessAsUser.All"];
        var result=interactive?await app.AcquireTokenInteractive(scopes).WithLoginHint(s.User).WithUseEmbeddedWebView(false).ExecuteAsync(ct)
            :await app.AcquireTokenSilent(scopes,(await app.GetAccountsAsync()).Single()).ExecuteAsync(ct);
        return new(result.AccessToken,Convert.ToBase64String(data!));
    }
}
internal sealed record MailAccess(string Tax,Action<MailSource,string>? Persist=null,IMailOAuth? OAuth=null,Func<ImapClient>? Factory=null,Func<MailSource,bool>? Allowed=null){
    internal async Task<(string? Token,string Secret)> Resolve(MailSource box,string? secret,bool login,CancellationToken ct){
        var s=box.Server!;
        s.Validate(box.Account);
        string? token=null;
        if(s.Provider!=MailProvider.Private){
            try{
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(login?180:40));
                var grant=await (OAuth??new MailOAuth()).Authorize(s,secret,login,limit.Token);
                if(string.IsNullOrEmpty(grant.Token)||string.IsNullOrEmpty(grant.Cache))throw new InvalidDataException();
                if(!login&&grant.Cache!=secret)Persist?.Invoke(box,grant.Cache);
                token=grant.Token;secret=grant.Cache;
            }catch(HttpRequestException){throw;}
            catch(Exception) when(!ct.IsCancellationRequested){throw new Stop("Cần đăng nhập lại OAuth. Kiểm tra Client ID, quyền IMAP và sự đồng ý của quản trị viên.");}
        }
        if(string.IsNullOrEmpty(secret))throw new Stop("Mở Cấu hình email để nhập lại mật khẩu.");
        return (token,secret);
    }
    internal async Task<(IMailFolder Folder,string Secret)> Open(ImapClient client,MailSource box,string? input,bool login,CancellationToken ct){
        var s=box.Server!;
        var (token,secret)=await Resolve(box,input,login,ct);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        var t=timeout.Token;
        client.Timeout=30000;
        await client.ConnectAsync(s.Host,s.Port,s.Security,t);
        if(!client.IsSecure)throw new Stop("Máy chủ chưa bật TLS.");
        if(token!=null)await client.AuthenticateAsync(new SaslMechanismOAuth2(s.User,token),t);
        else await client.AuthenticateAsync(s.User,secret,t);
        var folder=s.Folder=="INBOX"?client.Inbox:await client.GetFolderAsync(s.Folder,t);
        await folder.OpenAsync(FolderAccess.ReadOnly,t);
        if(folder.Access!=FolderAccess.ReadOnly||folder.UidValidity==0)throw new Stop("Thư mục không hỗ trợ mở chỉ đọc hoặc thiếu UIDVALIDITY.");
        return (folder,secret);
    }
    internal static (string Reason,bool Block) Failure(Exception ex)=>ex switch{
        SslHandshakeException or System.Security.Authentication.AuthenticationException=>("Không xác minh được chứng chỉ TLS. Kiểm tra tên máy chủ và chuỗi tin cậy.",true),
        NotSupportedException=>("Máy chủ không hỗ trợ TLS hoặc cách xác thực đã chọn.",true),
        MailKit.Security.AuthenticationException or ServiceNotAuthenticatedException=>("Đăng nhập thất bại. Kiểm tra mật khẩu ứng dụng hoặc cấp lại quyền IMAP.",true),
        FolderNotFoundException or ImapCommandException=>("Không có quyền mở hoặc đọc thư mục. Chọn lại thư mục.",true),
        Stop stop=>(stop.Message,true),
        MailKit.ProtocolException or IOException or System.Net.Sockets.SocketException or HttpRequestException or OperationCanceledException or ServiceNotConnectedException=>("Mất kết nối hoặc quá thời gian chờ. Thử lại nguồn này.",false),
        _=>("Không đọc được nguồn. Kiểm tra cấu hình và quyền truy cập.",true)
    };
    internal static async Task Close(ImapClient c){
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try{if(c.IsConnected)await c.DisconnectAsync(true,stop.Token);}catch(Exception){}
    }
}
