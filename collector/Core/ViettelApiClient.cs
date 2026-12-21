using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

// Only messages produced here, never response text or exception details, reach the UI.
internal sealed class ApiProblem(string message,bool stop=false,bool skipPair=false):Exception(message)
{
    public bool ListRejected {get;init;}
    public bool CanCheckList {get;init;}
    public bool CanSplitPeriod {get;init;}
    // Only an explicit new run may leave the rejected month unqueried.
    public bool ManualOnly {get;init;}
    public string ListClass {get;init;}="";
    public bool Halt {get;}=stop;
    public bool SkipPair {get;}=skipPair;
}

internal sealed class ViettelApiClient : IDisposable
{
    const string Host="https://api-vinvoice.viettel.vn";
    const string Service="/services/einvoiceapplication/api/InvoiceAPI/InvoiceUtilsWS/";
    internal const int FirstPage=1, PageSize=20;
    readonly HttpClient http;
    string? token;

    internal ViettelApiClient(HttpMessageHandler? mock)
    {
        http=new HttpClient(mock??new SocketsHttpHandler {
            AllowAutoRedirect=false, UseCookies=false, ConnectTimeout=TimeSpan.FromSeconds(12),
            AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate|DecompressionMethods.Brotli,
            MaxResponseHeadersLength=32, ActivityHeadersPropagator=null
        }){Timeout=Timeout.InfiniteTimeSpan};
    }
    public void Dispose(){token=null;http.Dispose();}

    internal static string Field(JsonElement obj,string key)
    {
        if(obj.ValueKind!=JsonValueKind.Object||!obj.TryGetProperty(key,out var value))return "";
        return value.ValueKind switch{
            JsonValueKind.String=>value.GetString()!.Trim(),
            JsonValueKind.Number=>value.GetRawText(),
            JsonValueKind.True=>"true",
            _=>""
        };
    }

    internal async Task Login(string user,SecureString password,CancellationToken ct)
    {
        // Avoid a managed password string. Clear the transient JSON after the one POST.
        using var data=new MemoryStream(8192);
        var chars=new char[password.Length];
        var bstr=Marshal.SecureStringToBSTR(password);
        try{
            Marshal.Copy(bstr,chars,0,chars.Length);
            using(var json=new Utf8JsonWriter(data)){
                json.WriteStartObject();
                json.WriteString("username",user);
                json.WriteString("password",chars.AsSpan());
                json.WriteEndObject();
            }
        }finally{
            Array.Clear(chars);
            Marshal.ZeroFreeBSTR(bstr);
            password.Dispose();
        }
        try{
            using var result=await Post("/auth/login",new ByteArrayContent(data.GetBuffer(),0,(int)data.Length),true,128*1024,ct);
            var key=Field(result.RootElement,"access_token");
            if(!Regex.IsMatch(key,@"\A[A-Za-z0-9._~+/\-]{1,8192}={0,2}\z")||
                result.RootElement.GetProperty("access_token").ValueKind!=JsonValueKind.String)
                throw new ApiProblem("Xác thực chưa trả về access_token hợp lệ. Kiểm tra quyền Webservice và yêu cầu xác thực bổ sung.",true);
            token=key;
        }finally{CryptographicOperations.ZeroMemory(data.GetBuffer());}
    }

    // Viettel v2.55 §7.7. These are invoice creation dates, not issueStartDate/issueEndDate.
    internal Task<JsonDocument> List(string tax,DateOnly from,DateOnly to,int page,int invoiceType,int adjustment,CancellationToken ct,bool confirm=false,ApiListTrace? trace=null)
    {
        if(!Scope.ValidTax(tax))throw new ApiProblem("MST người bán không hợp lệ.",true);
        if(page<FirstPage||from>to||invoiceType is <0 or >6||adjustment is not (0 or 1 or 3 or 5 or 7 or 9 or 11))
            throw new ApiProblem("Bộ lọc tra cứu không hợp lệ.",true);
        var input=new Dictionary<string,object?>{
            ["startDate"]=from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            ["endDate"]=to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            ["rowPerPage"]=PageSize,["pageNum"]=page,["templateCode"]=null
        };
        if(invoiceType!=0)input["invoiceType"]=invoiceType.ToString(CultureInfo.InvariantCulture);
        // §7.37 would return *all* adjustment groups if the field were omitted.
        if(confirm){
            input.Remove("templateCode");
            input["supplierTaxCode"]=tax;
            input["getAll"]=false;
        }
        if(adjustment!=0&&(confirm||adjustment!=1))input["adjustmentType"]=adjustment.ToString(CultureInfo.InvariantCulture);
        return Post(Service+(confirm?"getInvoicesAll/":"getInvoices/")+tax,JsonBody(input),false,(confirm?8:2)*Files.MiB,ct,trace);
    }

    // §7.13 is an independent, unpaged reconciliation report. It never supplies download keys.
    const string ControlPath=Service+"getListInvoiceDataControl";
    internal Task<JsonDocument> Control(string tax,ApiPeriod period,CancellationToken ct,ApiListTrace trace)=>
        Post(ControlPath,JsonBody(new{
            supplierTaxCode=tax,fromDate=period.Start.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture),
            toDate=period.End.ToString("dd/MM/yyyy",CultureInfo.InvariantCulture)
        }),false,8*Files.MiB,ct,trace);

    static ByteArrayContent JsonBody(object value)=>new(JsonSerializer.SerializeToUtf8Bytes(value));

    internal async Task<byte[]> Download(ApiInvoice invoice,bool pdf,CancellationToken ct,Action<string>? fileName=null)
    {
        using var result=await Post(Service+"getInvoiceRepresentationFile",JsonBody(new{
            supplierTaxCode=invoice.Id.Tax,invoiceNo=invoice.InvoiceNo,templateCode=invoice.TemplateCode,fileType=pdf?"PDF":"ZIP"
        }),false,44*Files.MiB,ct);
        var root=result.RootElement;
        var tax=Field(root,"supplierTaxCode");
        if(tax!=""&&tax!=invoice.Id.Tax)throw new ApiProblem("MST trên phản hồi tệp khác hồ sơ. Đã dừng.",true);
        foreach(var (key,expected) in new[]{("invoiceNo",invoice.InvoiceNo),("templateCode",invoice.TemplateCode),("fileType",pdf?"PDF":"ZIP")})
        {
            string got=Field(root,key);
            if(got!=""&&!StringComparer.OrdinalIgnoreCase.Equals(got,expected))
                throw new ApiProblem("Thông tin tệp trả về khác yêu cầu. Không công nhận cặp.",skipPair:true);
        }
        if(root.TryGetProperty("fileName",out var name)&&name.ValueKind==JsonValueKind.String)fileName?.Invoke(name.GetString()??"");
        if(!root.TryGetProperty("fileToBytes",out var bytes))throw new ApiProblem("Thiếu fileToBytes trong phản hồi.");
        if(bytes.ValueKind==JsonValueKind.String){
            var encoded=bytes.GetString()!;
            if(encoded.Length is 0 or > (Files.Max+2)/3*4)throw new ApiProblem("Base64 trống hoặc vượt giới hạn.");
            byte[] data;
            try{data=Convert.FromBase64String(encoded);}
            catch(FormatException){throw new ApiProblem("Dữ liệu Base64 không hợp lệ.");}
            if(data.Length is 0 or > Files.Max)throw new ApiProblem("Tệp trống hoặc vượt 32 MiB.");
            return data;
        }
        if(bytes.ValueKind==JsonValueKind.Array && bytes.GetArrayLength() is >0 and <=Files.Max){
            var data=new byte[bytes.GetArrayLength()];
            int i=0;
            foreach(var b in bytes.EnumerateArray()){
                if((i&4095)==0)ct.ThrowIfCancellationRequested();
                if(b.ValueKind!=JsonValueKind.Number||!b.TryGetInt32(out int n)||n is <-128 or >255)
                    throw new ApiProblem("Mảng byte không hợp lệ.");
                data[i++]=unchecked((byte)n);
            }
            return data;
        }
        throw new ApiProblem("fileToBytes rỗng, sai kiểu hoặc quá lớn.");
    }

    static string Retry(HttpResponseMessage response)
    {
        var retry=response.Headers.RetryAfter;
        if(retry?.Delta is TimeSpan delay)return $"Thử lại sau {Math.Ceiling(delay.TotalSeconds)} giây.";
        if(retry?.Date is DateTimeOffset date)return $"Thử lại sau {date.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm:ss} (giờ Việt Nam).";
        return "Chờ trước khi thử lại.";
    }
    const int MaxErrorBytes=64*1024;
    const string UnknownListError="Chưa xác định được nguyên nhân. Chưa thể kết luận kỳ trống. Kiểm tra ngày lập và bộ lọc hoặc nhờ Viettel tra theo giờ thử.";

    // Inspect diagnostic fields only. Never echo even a short code or a quoted field value.
    static string ListHint(JsonElement root)=>ListHint(root,out _,out _,out _);
    static string ListHint(JsonElement root,out bool check,out bool tooLong,out bool manual)
    {
        check=tooLong=manual=false;
        var signals=new List<string>();
        void Inspect(JsonElement node,int depth){
            if(depth>5||signals.Count>=32)return;
            if(node.ValueKind==JsonValueKind.String){
                var value=node.GetString()!;
                if(value.Length is >0 and <=2048)signals.Add(CheckedRow.Norm(value));
            }else if(node.ValueKind==JsonValueKind.Array){
                foreach(var item in node.EnumerateArray().Take(12))Inspect(item,depth+1);
            }else if(node.ValueKind==JsonValueKind.Object){
                foreach(var p in node.EnumerateObject()){
                    switch(p.Name.ToLowerInvariant()){
                        case "errorcode":case "code":case "error":case "errors":case "message":
                        case "data":case "error_description":case "errordescription":case "errormessage":
                        case "description":case "detail":case "title":case "reason":case "field":
                        case "fielderrors":case "violations":case "propertypath":case "defaultmessage":
                            Inspect(p.Value,depth+1);break;
                        case "startdate":case "enddate":case "invoicetype":case "templatecode":
                        case "suppliertaxcode":case "pagenum":case "rowperpage":case "invoiceseri":
                            if(depth>0&&signals.Count<32)signals.Add(p.Name.ToLowerInvariant());
                            break;
                    }
                }
            }
        }
        Inspect(root,0);
        bool Has(params string[] words)=>signals.Any(s=>words.Any(w=>s.Contains(w,StringComparison.Ordinal)));
        // Only literal keys from the contract are surfaced, never external message text.
        if(Has("frombiggerdaytoday"))return "FROM_BIGGER_DAY_TO_DAY · Viettel báo ngày bắt đầu sau ngày kết thúc.";
        if(Has("startdateinvalid"))return "START_DATE_INVALID · Kiểm tra ngày lập bắt đầu.";
        if(Has("enddateinvalid"))return "END_DATE_INVALID · Kiểm tra ngày lập kết thúc.";
        if(Has("jsonparseerror"))return "JSON_PARSE_ERROR · Viettel không đọc được JSON. Kiểm tra định dạng yêu cầu.";
        if(Has("invoiceserialnotfound"))return "INVOICE_SERIAL_NOT_FOUND · Kiểm tra mẫu và ký hiệu hóa đơn.";
        if(Has("adjustmenttype","trangthaidieuchinh"))return "Kiểm tra trạng thái điều chỉnh (adjustmentType) trong bộ lọc.";
        if(Has("invoicetype","loaihoadon"))return "Kiểm tra loại hóa đơn (invoiceType). Chọn đúng loại theo mẫu đã phát hành.";
        if(Has("webservice","chuakichhoatapi","khongduoctruycap","quyentruycap","quyensudung","notauthorized","notallowedapi","apiaccessdenied"))
            return "Kiểm tra quyền tra cứu getInvoices của tài khoản và đơn vị trên Webservice.";
        if(Has("toomanyrequests","ratelimit","quanhieuyeucau"))return "Có dấu hiệu giới hạn tần suất. Chờ trước khi thử lại.";
        if(Has("otp","captcha","twofactor","mfa","yeucauotp"))
            return "Viettel yêu cầu xác thực bổ sung. Đã dừng, không tự thử lại.";
        if(Has("invalidtoken","tokeninvalid","tokenexpired","expiredtoken","unauthorized","hethien","phienhet","dangnhaplai","invalidgrant","sessionexpired"))
            return "Kiểm tra phiên API. Hãy đăng nhập lại khi được phép.";
        if(Has("ipaddress","diachiip","ipnotallowed","ipwhitelist","invalidip","ipblocked"))
            return "Phản hồi đề cập đến IP. Nhờ Viettel kiểm tra IP được phép sử dụng Webservice.";
        if(Has("forbidden","permission","accessdenied","khongcoquyen","chuacapquyen","chuaduocphanquyen","khongduocphep"))
            return "Kiểm tra quyền tra cứu getInvoices của tài khoản với MST người bán trên Webservice.";
        if(Has("suppliertaxcode","masothue","invalidtaxcode","mstsai"))
            return "Kiểm tra MST người bán (supplierTaxCode), mã chi nhánh và đơn vị của tài khoản.";
        // Restrict automatic splitting to unambiguous duration codes.
        // A date mentioned in an unrelated rejection is not evidence of a limit.
        static bool Limit(string s)=>s is "periodtoolong" or "daterangetoolong" or "daterangeexceeded" or "maximumdaysexceeded" or "exceedmonthlimit";
        bool envelope=root.ValueKind==JsonValueKind.Object&&
            (Field(root,"code") is "" or "400" or "BAD_REQUEST")&&
            (Field(root,"status") is "" or "400" or "BAD_REQUEST")&&
            root.EnumerateObject().All(p=>(p.Name is "code" or "message" or "data" or "description" or "errorCode" or "timestamp" or "status" or "path")
                &&(p.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null or JsonValueKind.Number)
                &&(p.Value.ValueKind!=JsonValueKind.String||p.Value.GetString()!.Length<=2048)
                &&(p.Value.ValueKind!=JsonValueKind.Number||p.Name is "status" or "code" or "timestamp"));
        if(envelope&&signals.Any(Limit)&&signals.All(s=>s is "" or "badrequest" or "400"||Limit(s))){
            tooLong=true;
            return "Viettel báo khoảng ngày quá dài. Hãy thu hẹp kỳ tra cứu.";
        }
        if(Has("timemaximumday","betweenmonth","exceedmonth","monthlimit","vuotqua","khongduocqua","toida","khongqua","quathoigian")&&
            Has("thang","ngay","month","day"))return "Phản hồi đề cập đến giới hạn thời gian. Thử một ngày lập có hóa đơn.";
        if(Has("daterange","rangeofdate","timeinterval","timerange","periodtoolong","khoangthoigian","khoangngay","khoangtimkiem","thoigiantracuu",
            "thoigiantimkiem","songay","ngaybatdau","ngayketthuc","tungay","denngay","startdate","enddate",
            "dateformat","invaliddate","maximumdays","exceeddays","dinhdangngay"))
            return "Phản hồi đề cập đến khoảng ngày (startDate, endDate). Kiểm tra ngày và giới hạn kỳ tra cứu với Viettel.";
        var fields=new[]{"templateCode","invoiceSeri","pageNum","rowPerPage"}
            .Where(f=>Has(f.ToLowerInvariant())).ToArray();
        if(fields.Length>0)return "Viettel đề cập đến "+string.Join(", ",fields)+". Đối chiếu yêu cầu tham số getInvoices với Viettel.";
        if(root.ValueKind==JsonValueKind.Object){
            // Other operations in v2.55 show code/message/data. §7.7 does not
            // specify that any HTTP 400 is an empty page. Only a successful,
            // separately validated list can establish that for the selected period.
            var keys=new[]{"errorCode","message","description","data"}.Select(k=>CheckedRow.Norm(Field(root,k))).ToArray();
            static bool NoMatch(string x)=>x is "invoicenotfound" or "invocienotfound" or "notfounddata" or "datanotfound"
                or "nodata" or "nodatafound" or "noinvoicefound" or "invoicenotexist" or "khongtimthayhoadon"
                or "hoadonkhongtontai" or "khongtimthaybanghi" or "khongcodulieu" or "khongcohoadon"
                or "khongtimthaydulieu" or "khongcodulieuthoaman" or "khongcohoadonthoamandieukien"
                or "khongtimthayhoadontheodieukientracuu" or "khongtimthayhoadonthoamandieukien"
                or "khongcodulieutheodieukientimkiem" or "khongtimthayhoadontheodieukientimkiem"
                or "khongtontaihoadon" or "khongcodulieutracuu" or "khongtimthayketqua";
            bool noMatch=keys.Any(NoMatch);
            bool data=root.TryGetProperty("data",out var body);
            bool generic=data&&body.ValueKind is JsonValueKind.Null or JsonValueKind.String;
            check=envelope&&(noMatch||generic)&&keys.All(x=>x is "" or "400" or "badrequest" or "notfound"||NoMatch(x));
            if(noMatch)return "Viettel báo không tìm thấy hóa đơn. Chưa xác nhận đủ kỳ.";
            if(data){
                // No automatic retry for an unrecognised data field. Never print its contents.
                // Exclude nested objects, warning flags, and non-generic application codes.
                manual=!check&&envelope&&body.ValueKind==JsonValueKind.String&&
                    (body.GetString()!.Length is >0 and <=2048)&&
                    (Field(root,"code") is "400" or "BAD_REQUEST")&&
                    (keys[1] is "" or "badrequest" or "400")&&keys[0]==""&&keys[2]==""&&
                    !body.GetString()!.Any(c=>char.IsControl(c)||c is '{' or '}' or '[' or ']' or '<' or '>')&&
                    !Has("warning","canhbao","loiquyen","error","expired","hetphien","giandoan","challenge","block","deny","reject","requestlimit","tamdung","saimst","khonghople","hethan","loiboloc","saithongtin","retryafter","otp","captcha","mfa",
                        "denied","unauthor","forbid","blocked","authentic","token","login","session",
                        "quyen","truycap","dangnhap","xacminh","xacthuc","toomany","limit","quota","tansuat",
                        "retry","thulai","401","403","429","ipaddress","timeout","security","challenge",
                        "validate","invalid","denial","access","restricted","banned","lock","expired","matkhau",
                        "password","suspended","gioihan","hanmuc","vuotnguong","taikhoan","bikhoa","lanthu");
                return "Viettel từ chối truy vấn. "+UnknownListError;
            }
            if(root.TryGetProperty("errorCode",out _))return "JSON có trường errorCode. "+UnknownListError;
            return "Phản hồi JSON. "+UnknownListError;
        }
        return UnknownListError;
    }

    static async Task<(string Hint,bool Check,bool TooLong,bool Manual,string Shape)> RejectionHint(HttpContent content,CancellationToken ct,ApiListTrace? trace=null)
    {
        const string tooLarge="Phản hồi vượt 64 KiB. "+UnknownListError;
        if(content.Headers.ContentLength>MaxErrorBytes)return (tooLarge,false,false,false,"LARGE");
        if(content.Headers.ContentType?.MediaType=="text/html")return ("Phản hồi HTML. "+UnknownListError,false,false,false,"HTML");
        try{
            await using var stream=await content.ReadAsStreamAsync(ct);
            var buffer=new byte[MaxErrorBytes+1];
            int size=await stream.ReadAtLeastAsync(buffer,buffer.Length,throwOnEndOfStream:false,cancellationToken:ct);
            if(size==0)return ("Phản hồi trống. "+UnknownListError,false,false,false,"EMPTY");
            if(size>MaxErrorBytes)return (tooLarge,false,false,false,"LARGE");
            int skip=buffer.AsSpan(0,size).StartsWith(System.Text.Encoding.UTF8.Preamble)?3:0;
            using var json=JsonDocument.Parse(buffer.AsMemory(skip,size-skip),new JsonDocumentOptions{MaxDepth=12,AllowDuplicateProperties=false});
            var hint=ListHint(json.RootElement,out bool check,out bool tooLong,out bool manual);
            // Only the exact, otherwise clean no-records envelope can be corroborated by §7.13.
            var root=json.RootElement;
            if(trace!=null&&check&&root.ValueKind==JsonValueKind.Object)
                trace.NoRecords=root.EnumerateObject().Count()==4&&Field(root,"code")=="400"&&
                    root.TryGetProperty("errorCode",out var ec)&&ec.ValueKind==JsonValueKind.Null&&
                    CheckedRow.Norm(Field(root,"message"))=="notfounddata"&&
                    CheckedRow.Norm(Field(root,"data"))=="khongtimthaybanghi";
            return (hint,check,tooLong,manual,ApiListTrace.DataShape(root));
        }
        catch(JsonException){return ("Phản hồi không đúng định dạng JSON. "+UnknownListError,false,false,false,"INVALID_JSON");}
        catch(Exception ex) when(ex is IOException or HttpRequestException or InvalidOperationException or ArgumentException){
            return (UnknownListError,false,false,false,"UNREADABLE");
        }
    }

    static void Validate(JsonElement root,bool login,bool list)
    {
        if(root.ValueKind!=JsonValueKind.Object)throw new ApiProblem("Sai cấu trúc JSON.");
        string code=Field(root,"errorCode"),desc=Field(root,"description");
        string flag=(code+" "+desc+" "+Field(root,"error")+" "+Field(root,"message")).ToUpperInvariant();
        if(new[]{"otpRequired","requireOtp","captchaRequired","requireCaptcha","mfaRequired","otp","captcha","challenge"}.Any(k=>Field(root,k) is not ("" or "0" or "false"))
            ||Regex.IsMatch(flag,"OTP|CAPTCHA|TWO.FACTOR|MFA"))throw new ApiProblem("Viettel yêu cầu xác thực bổ sung. Đã dừng, không tự thử lại.",true);
        if(code=="429"||flag.Contains("TOO MANY REQUESTS"))throw new ApiProblem("Viettel giới hạn tần suất (429). Chờ trước khi thử lại.",true);
        if(code=="403"||Regex.IsMatch(flag,"FORBIDDEN|PERMISSION|ACCESS.DENIED|KHÔNG CÓ QUYỀN"))
            throw new ApiProblem("Viettel từ chối quyền. Kiểm tra quyền Webservice, MST và IP được phép.",true);
        if(code=="401"||Regex.IsMatch(flag,"EXPIRED|INVALID.TOKEN|TOKEN.INVALID|UNAUTHORIZED|HẾT PHIÊN|HẾT HẠN|SESSION.TIMEOUT|ĐĂNG NHẬP LẠI"))
            throw new ApiProblem(login?"Xác thực bị từ chối. Kiểm tra tài khoản và quyền Webservice.":"Phiên API đã hết hạn hoặc bị từ chối. Hãy đăng nhập lại.",true);
        if(list&&int.TryParse(Field(root,"code"),out var businessCode)&&businessCode>=400)
            throw new ApiProblem("Viettel từ chối tra cứu. "+ListHint(root),true);
        if(!login&&!root.TryGetProperty("errorCode",out _))
            throw new ApiProblem(list?"Phản hồi thiếu errorCode. "+ListHint(root):"Phản hồi thiếu errorCode.");
        bool invalid=root.TryGetProperty("errorCode",out var ec)&&ec.ValueKind is not (JsonValueKind.Number or JsonValueKind.String or JsonValueKind.Null);
        if(invalid||root.TryGetProperty("error",out var error)&&error.ValueKind is JsonValueKind.Object or JsonValueKind.Array||
           root.TryGetProperty("description",out var description)&&description.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)||
           code.ToUpperInvariant() is not ("" or "0" or "200" or "OK" or "SUCCESS")||
           desc.ToUpperInvariant() is not ("" or "THÀNH CÔNG" or "SUCCESS" or "OK")||
           Field(root,"error") is not ("" or "0" or "false")||
           root.TryGetProperty("success",out var success)&&success.ValueKind!=JsonValueKind.True&&
           !Field(root,"success").Equals("true",StringComparison.OrdinalIgnoreCase))
            throw new ApiProblem(login?"Không xác thực được. Kiểm tra tài khoản, quyền Webservice và IP được phép.":
                list?"Viettel báo lỗi nghiệp vụ. "+ListHint(root):
                "Viettel báo lỗi nghiệp vụ. Kiểm tra quyền và khả năng cung cấp dữ liệu của hóa đơn.",login);
        if(list){
            // A 200 with an unfamiliar warning must never be accepted as an empty page.
            foreach(var p in root.EnumerateObject()){
                if(p.Value.ValueKind==JsonValueKind.Null)continue;
                var key=p.Name.ToLowerInvariant();
                if(key is "message" or "code" or "status"){
                    if(p.Value.ValueKind is JsonValueKind.Number or JsonValueKind.String &&
                       Field(root,p.Name).ToUpperInvariant() is "OK" or "SUCCESS" or "THÀNH CÔNG" or "200" or "")continue;
                }else if(key is "data" or "errors" or "warning" or "warnings" or "alert" or "detail" or "violations" or "fielderrors" or "errormessage" or "error_description" or "errordescription"
                    or "otp" or "captcha" or "challenge" or "otprequired" or "requireotp" or "captcharequired" or "requirecaptcha" or "mfarequired"){
                    if(p.Value.ValueKind==JsonValueKind.False||p.Value.ValueKind==JsonValueKind.String&&Field(root,p.Name)==""||
                        p.Value.ValueKind==JsonValueKind.Array&&p.Value.GetArrayLength()==0)continue;
                }else continue;
                throw new ApiProblem("Phản hồi danh sách có cảnh báo hoặc dữ liệu bất thường. Chưa xác nhận được kỳ.",true);
            }
        }
    }

    async Task<JsonDocument> Post(string path,ByteArrayContent body,bool login,int limit,CancellationToken ct,ApiListTrace? trace=null)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Host+path){Content=body};
        request.Headers.Accept.ParseAdd("application/json");
        request.Content.Headers.ContentType=new("application/json");
        if(!login){
            if(token==null)throw new ApiProblem("Chưa có phiên API.",true);
            request.Headers.Add("Cookie","access_token="+token);
        }
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(75));
        try{
            ct.ThrowIfCancellationRequested();
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            var status=(int)response.StatusCode;
            bool wait=response.Headers.Contains("Retry-After");
            if(trace!=null){
                trace.Http=status;trace.RetryAfter=wait;
                trace.Code=wait?"RETRY_AFTER":response.IsSuccessStatusCode?"INVALID_RESPONSE":"HTTP_"+status;
                if((wait||!response.IsSuccessStatusCode)&&status is not (400 or 422)){
                    // Observe only the bounded envelope, never dispatch a retry from these statuses.
                    try{trace.Shape=(await RejectionHint(response.Content,timeout.Token)).Shape;}
                    catch(OperationCanceledException) when(!ct.IsCancellationRequested){trace.Shape="TIMEOUT";}
                    ct.ThrowIfCancellationRequested();
                }
            }
            if(status==429)throw new ApiProblem("HTTP 429 · Đã dừng vì giới hạn tần suất. "+Retry(response),true);
            if(status==401)throw new ApiProblem(login?"HTTP 401 · Kiểm tra tài khoản và quyền Webservice.":"HTTP 401 · Phiên hết hạn hoặc bị từ chối. Hãy đăng nhập lại.",true);
            if(status==403)throw new ApiProblem("HTTP 403 · Kiểm tra quyền Webservice, MST và IP được phép.",true);
            if(status is >=300 and <400)throw new ApiProblem("Viettel chuyển hướng. Đã dừng để bảo vệ phiên API.",true);
            bool primary=path.StartsWith(Service+"getInvoices/",StringComparison.Ordinal);
            bool list=primary||path.StartsWith(Service+"getInvoicesAll/",StringComparison.Ordinal);
            if(list&&status is 400 or 422){
                string hint;
                bool check=false,tooLong=false,manual=false;
                string shape="TIMEOUT";
                try{(hint,check,tooLong,manual,shape)=await RejectionHint(response.Content,timeout.Token,trace);}
                catch(OperationCanceledException) when(!ct.IsCancellationRequested){hint=UnknownListError;}
                ct.ThrowIfCancellationRequested();
                if(trace!=null)trace.Shape=shape;
                bool allow=status==400&&!wait;
                string reason=wait?"RETRY_AFTER":status==422?"INVALID_422":tooLong?"RANGE":
                    check?"LIST_CHECK":manual?"OPAQUE_DATA":"STOP_UNCLASSIFIED_OR_DENIED";
                string waitNote=wait?" Tạm dừng theo Retry-After.":"";
                if(trace!=null)trace.Code=reason;
                string tag=reason+"/"+shape;
                string stamp=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm:ss zzz",CultureInfo.InvariantCulture);
                throw new ApiProblem($"HTTP {status} · {tag} · {stamp} · "+hint+waitNote,true){
                    ListClass=tag,
                    ListRejected=true,CanCheckList=allow&&primary&&check,
                    ManualOnly=allow&&!primary&&manual,
                    CanSplitPeriod=allow&&(tooLong||!primary&&check)
                };
            }
            if(wait)throw new ApiProblem($"HTTP {status} · Dừng theo Retry-After. "+Retry(response),true);
            if(!response.IsSuccessStatusCode)throw new ApiProblem($"HTTP {status} · "+(status>=500?"Máy chủ Viettel gặp lỗi.":"Yêu cầu bị từ chối. Kiểm tra kỳ và quyền API."),login);
            if(response.Content.Headers.ContentType?.MediaType=="text/html")throw new ApiProblem("Viettel trả trang HTML. Kiểm tra phiên và quyền API.",true);
            if(response.Content.Headers.ContentLength>limit)throw new ApiProblem("Phản hồi vượt giới hạn dung lượng.");
            await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
            using var data=new MemoryStream();
            var buffer=new byte[65536];
            try{
                int n;
                while((n=await stream.ReadAsync(buffer,timeout.Token))>0){
                    if(data.Length+n>limit)throw new ApiProblem("Phản hồi vượt giới hạn dung lượng.");
                    data.Write(buffer,0,n);
                }
                var document=JsonDocument.Parse(data.GetBuffer().AsMemory(0,(int)data.Length),
                    new JsonDocumentOptions{MaxDepth=24,AllowDuplicateProperties=false});
                try{
                    if(trace!=null)trace.Shape=ApiListTrace.DataShape(document.RootElement);
                    Validate(document.RootElement,login,list||path==ControlPath);
                    if(trace!=null)trace.Code="INCONSISTENT_LIST";
                    return document;
                }
                catch{document.Dispose();throw;}
            }finally{if(login)CryptographicOperations.ZeroMemory(buffer);}
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){throw new ApiProblem("Hết thời gian chờ API.");}
        catch(JsonException){throw new ApiProblem("Phản hồi JSON không hợp lệ hoặc trùng trường.");}
        catch(HttpRequestException ex) when(ex.HttpRequestError==HttpRequestError.SecureConnectionError){
            throw new ApiProblem("Không xác minh được kết nối TLS với Viettel. Đã dừng.",true);
        }
        catch(Exception ex) when(ex is HttpRequestException or IOException){
            throw new ApiProblem("Mất kết nối hoặc không đọc được phản hồi Viettel.");
        }
    }
}
