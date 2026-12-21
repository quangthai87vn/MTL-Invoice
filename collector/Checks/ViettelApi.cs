using System.Net;
using System.Security;
using System.Text;
using System.Text.Json;
using Collector;

partial class Program
{
    const string PasswordMarker="TEST-NOT-REAL-PASSWORD-83",TokenMarker="TEST-NOT-REAL-TOKEN-49";
    static byte[] ProbePdf(){
        var text=new StringBuilder("%PDF-1.4\n");
        var offsets=new List<int>();
        foreach(string obj in new[]{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>"}){
            offsets.Add(text.Length);
            text.Append($"{offsets.Count} 0 obj\n{obj}\nendobj\n");
        }
        int offset=text.Length;
        text.Append("xref\n0 4\n0000000000 65535 f \n");
        foreach(int n in offsets)text.Append($"{n:D10} 00000 n \n");
        text.Append($"trailer\n<< /Root 1 0 R /Size 4 >>\nstartxref\n{offset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
    static Dictionary<string,object?> SampleItem(int n)=>new(){
        ["supplierTaxCode"]=Tax,["templateCode"]="1/001",["invoiceNo"]="1C26TAA"+R(n).Number,
        ["invoiceSeri"]="C26TAA",["invoiceNumber"]=R(n).Number,["buyerName"]="Người mua giả lập",["buyerTaxCode"]="0000000003",
        ["issueDate"]=new DateTimeOffset(2026,5,12,20,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds(),["total"]=108m,["currency"]="VND"
    };
    sealed class FakeViettel(int count,string scenario,CancellationTokenSource cancel):HttpMessageHandler
    {
        public int Calls,Login,List,XmlCount,PdfCount,Control;
        public List<(DateOnly Start,DateOnly End,int Page,bool Confirm)> Queries {get;}=[];
        public bool Closed;
        public string? Failed;
        protected override void Dispose(bool disposing){Closed=true;base.Dispose(disposing);}
        static HttpResponseMessage Reply(object obj,int code=200)=>new((HttpStatusCode)code){
            Content=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(obj))
        };
        void Require(bool ok,string why){if(!ok){Failed=why;throw new Exception(why);}}
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            const string server="https://api-vinvoice.viettel.vn";
            const string api=server+"/services/einvoiceapplication/api/InvoiceAPI/InvoiceUtilsWS/";
            Require(request.Method==HttpMethod.Post&&request.Content?.Headers.ContentType?.MediaType=="application/json","method");
            Require(request.Headers.Accept.Single().MediaType=="application/json","Accept JSON v2.55");
            var uri=request.RequestUri!.AbsoluteUri;
            using var body=JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(ct));
            var obj=body.RootElement;
            var names=obj.EnumerateObject().Select(p=>p.Name).Order().ToArray();
            var cookie=request.Headers.TryGetValues("Cookie",out var values)?string.Join("",values):"";
            Calls++;
            if(Calls==1){
                Login++;
                Require(uri==server+"/auth/login"&&cookie==""&&names.SequenceEqual(new[]{"password","username"})&&
                    obj.GetProperty("username").GetString()=="sim-user"&&obj.GetProperty("password").GetString()==PasswordMarker,"login");
                if(scenario=="timeout")throw new TaskCanceledException();
                if(scenario=="network")throw new HttpRequestException(PasswordMarker);
                if(scenario=="200error")return Reply(new{errorCode="DENIED",description=PasswordMarker,access_token=TokenMarker});
                if(scenario=="otp")return Reply(new{otpRequired=true,access_token=TokenMarker});
                if(scenario=="badtoken")return Reply(new{access_token="x; other=1"});
                if(scenario=="notoken")return Reply(new{success=true});
                if(scenario=="limited"){
                    var response=Reply(new{},429);response.Headers.RetryAfter=new(TimeSpan.FromSeconds(90));return response;
                }
                if(scenario=="redirect"){
                    var response=Reply(new{},302);response.Headers.Location=new Uri("https://example.invalid");return response;
                }
                if(scenario=="stream")return new(HttpStatusCode.OK){Content=new StreamContent(new MemoryStream(new byte[150000]))};
                if(scenario=="chunked")return new(HttpStatusCode.OK){Content=new UnknownLength()};
                if(int.TryParse(scenario,out int code))return Reply(new{error=PasswordMarker},code);
                return Reply(new{access_token=TokenMarker});
            }
            Require(cookie=="access_token="+TokenMarker&&!request.Headers.Contains("Authorization"),"cookie");
            bool mixedYear=scenario.StartsWith("yearAll");
            Dictionary<string,object?> AnnualItem(int n){
                var item=SampleItem(n);
                item["issueDate"]=YearDay(n).ToString("yyyy-MM-dd");
                item["state"]=1;
                item["adjustmentType"]=n is 43 or 55?"3":"1";
                if(n is 15 or 32 or >58){
                    item["invoiceNo"]="C26TAA";
                    item["invoiceNumber"]=-n;
                }
                return item;
            }
            if(mixedYear&&uri==api+"getListInvoiceDataControl"){
                Require(++Control==1&&names.SequenceEqual(new[]{"fromDate","supplierTaxCode","toDate"})&&
                    obj.GetProperty("supplierTaxCode").GetString()==Tax&&obj.GetProperty("fromDate").GetString()=="01/01/2026"&&
                    obj.GetProperty("toDate").GetString()=="21/12/2026","independent report scope");
                var controlRows=Enumerable.Range(1,61).Select(AnnualItem).ToArray();
                if(scenario=="yearAllChanged")controlRows[7]["total"]=999m;
                if(scenario=="yearAllDuplicate")controlRows[60]=AnnualItem(1);
                if(scenario=="yearAllForeign")controlRows[60]["supplierTaxCode"]="0000000002";
                if(scenario=="yearAllDenied")return Reply(new{errorCode="DENIED",description=PasswordMarker},403);
                if(scenario=="yearAllExtra"){controlRows[60]["invoiceNo"]="1C26TAA"+R(61).Number;controlRows[60]["invoiceNumber"]=R(61).Number;}
                return Reply(new{errorCode=(string?)null,totalRows=61,invoices=controlRows});
            }
            if(scenario.StartsWith("year")&&(uri==api+"getInvoices/"+Tax||uri==api+"getInvoicesAll/"+Tax)){
                List++;
                bool confirm=uri==api+"getInvoicesAll/"+Tax;
                var start=DateOnly.ParseExact(obj.GetProperty("startDate").GetString()!,"yyyy-MM-dd");
                var end=DateOnly.ParseExact(obj.GetProperty("endDate").GetString()!,"yyyy-MM-dd");
                int page=obj.GetProperty("pageNum").GetInt32();
                Require(start.Year==2026&&start.Month==end.Month&&start<=end&&end<=new DateOnly(2026,12,21)&&
                    obj.GetProperty("rowPerPage").GetInt32()==20&&page>=1&&XmlCount+PdfCount==0,"calendar scope");
                if(mixedYear)Require(!obj.TryGetProperty("adjustmentType",out _)&&!obj.TryGetProperty("invoiceType",out _),"no numeric sentinel on wire");
                Require(!confirm||obj.GetProperty("supplierTaxCode").GetString()==Tax&&(mixedYear||obj.GetProperty("adjustmentType").GetString()=="1")
                    &&!obj.GetProperty("getAll").GetBoolean(),"calendar confirmation");
                Queries.Add((start,end,page,confirm));
                if(mixedYear){
                    if(start.Month<=8&&scenario=="yearAllAmbiguous")return Reply(new{code=400,message="BAD_REQUEST",data=(string?)null},400);
                    if(start.Month<=8)return Reply(new{errorCode=(string?)null,code=400,message="NOT_FOUND_DATA",data="Không tìm thấy bản ghi"},400);
                    var monthly=Enumerable.Range(1,58).Where(n=>YearDay(n).Month==start.Month).Select(AnnualItem).ToArray();
                    return Reply(new{errorCode=(string?)null,totalRows=monthly.Length,invoices=monthly.Skip((page-1)*20).Take(20)});
                }
                bool whole=start.Day==1&&end.Day==31;
                if(start.Month==8&&scenario is not ("yearFixed" or "yearSwap" or "yearEmptyAugust")){
                    if(scenario=="yearPage"&&page==2)return Reply(new{code=400,message="BAD_REQUEST",data=(string?)null},400);
                    if(scenario=="yearDuration"&&whole)return Reply(new{code=400,message="DATE_RANGE_TOO_LONG"},400);
                    if(scenario=="yearClipped")return Reply(new{code=400,message="BAD_REQUEST",data=confirm?"Dữ liệu trả về QX":null},400);
                    if(confirm&&scenario=="year401")return Reply(new{data=TokenMarker},401);
                    if(confirm&&scenario=="year403")return Reply(new{data=PasswordMarker},403);
                    if(confirm&&scenario=="yearCaptcha")return Reply(new{code=400,message="BAD_REQUEST",data="Captcha "+PasswordMarker},400);
                    if(confirm&&scenario=="yearOpaque")return Reply(new{code=400,message="BAD_REQUEST",data="Dữ liệu trả về QX"},400);
                    if(confirm&&scenario=="yearOpaqueWait"){
                        var reply=Reply(new{code=400,message="BAD_REQUEST",data="Dữ liệu trả về QX"},400);
                        reply.Headers.RetryAfter=new(TimeSpan.FromSeconds(30));
                        return reply;
                    }
                    if(confirm&&scenario=="yearNested")return Reply(new{code=400,message="BAD_REQUEST",data=new{detail=TokenMarker}},400);
                    if(confirm&&scenario=="yearChallenge")return Reply(new{code=400,message="BAD_REQUEST",data="Dữ liệu trả về QX",otpRequired=true},400);
                    if(confirm&&scenario=="yearForbidden")return Reply(new{message="Không có quyền"},400);
                    if(confirm&&scenario=="yearBusy")return Reply(new{},429);
                    if(confirm&&scenario=="yearCancel"){cancel.Cancel();ct.ThrowIfCancellationRequested();}
                    if(confirm&&scenario=="yearWait"){
                        var reply=Reply(new{code=400,message="BAD_REQUEST",data=(string?)null},400);
                        reply.Headers.RetryAfter=new(TimeSpan.FromSeconds(90));
                        return reply;
                    }
                    if(scenario is not ("yearPage" or "yearDuration")&&(whole||scenario=="yearGap"||scenario=="yearHalf"&&start.Day==1))
                        return Reply(new{code=400,message="BAD_REQUEST",data=(string?)null},400);
                }
                if(scenario=="yearTail"&&start.Month<=8)
                    return Reply(new{code=400,message="INVOICE_NOT_FOUND",data="Không có hóa đơn"},400);
                Require(!confirm,"unexpected confirmation");
                var batch=Enumerable.Range(1,count).Where(n=>(scenario!="yearSwap"||n<=59)&&
                    (scenario!="yearEmptyAugust"||YearDay(n).Month!=8)&&YearDay(n)>=start&&YearDay(n)<=end).ToArray();
                var part=batch.Skip((page-1)*20).Take(20).Select(n=>{
                    var item=SampleItem(n);
                    item["issueDate"]=YearDay(n).ToString("yyyy-MM-dd");
                    if(scenario=="yearSeller"&&start.Month==7)item["supplierTaxCode"]="0000000002";
                    return item;
                }).ToArray();
                return Reply(new{errorCode=(string?)null,totalRow=batch.Length,invoices=part});
            }
            if(scenario.StartsWith("verify")&&uri==api+"getInvoicesAll/"+Tax){
                List++;
                int page=List-1;
                var fields=new List<string>{"supplierTaxCode","adjustmentType","getAll","rowPerPage","pageNum","startDate","endDate"};
                bool filter=scenario=="verifyFilter";
                if(filter)fields.Add("invoiceType");
                Require(names.SequenceEqual(fields.Order())&&obj.GetProperty("supplierTaxCode").GetString()==Tax&&
                    obj.GetProperty("getAll").ValueKind==JsonValueKind.False&&
                    obj.GetProperty("adjustmentType").GetString()==(filter?"11":"1")&&
                    (!filter||obj.GetProperty("invoiceType").GetString()=="1")&&
                    obj.GetProperty("startDate").GetString()=="2026-12-21"&&obj.GetProperty("endDate").GetString()=="2026-12-21"&&
                    obj.GetProperty("rowPerPage").GetInt32()==20&&obj.GetProperty("pageNum").GetInt32()==page,"§7.37 scope");
                if(scenario=="verifyRejected")return Reply(new{code=400,message="BAD_REQUEST",data=TokenMarker},400);
                if(scenario=="verifyDenied")return Reply(new{message=PasswordMarker},403);
                if(scenario=="verifyMalformed")return Reply(new{errorCode=(string?)null,invoices=Array.Empty<object>()});
                if(scenario=="verifyWarn")return Reply(new{errorCode=(string?)null,message="INVOICE_NOT_FOUND",totalRows=0,invoices=Array.Empty<object>()});
                if(scenario=="verifyConflict")return Reply(new{errorCode=(string?)null,totalRows=0,totalRow=1,invoices=Array.Empty<object>()});
                var matches=Enumerable.Range(1,count).Skip(20*(page-1)).Take(20).Select(SampleItem).ToArray();
                foreach(var item in matches){
                    item["issueDate"]=null;item["issueDateStr"]="2026-12-21T03:20:00Z";
                    item["adjustmentType"]=filter?"11":"1";item["invoiceType"]="1";item["state"]=1;
                }
                if(scenario=="verifyWrongTax"&&page==2)matches[0]["supplierTaxCode"]="0000000099";
                if(scenario=="verifyWrongGroup")matches[0]["adjustmentType"]="3";
                return Reply(new{errorCode=(string?)null,totalRows=count,invoices=matches});
            }
            if(uri==api+"getInvoices/"+Tax){
                List++;
                var expected=new List<string>{"endDate","pageNum","rowPerPage","startDate","templateCode"};
                if(scenario is "filters" or "verifyFilter"){
                    expected.AddRange(["invoiceType","adjustmentType"]);
                    Require(obj.GetProperty("invoiceType").GetString()=="1"&&obj.GetProperty("adjustmentType").GetString()=="11","filter strings");
                }
                bool multi=scenario.StartsWith("range");
                var month=multi?13-List:5;
                var start=multi?$"2026-{month:D2}-01":scenario=="oneDay"?"2026-12-18":"2026-05-01";
                var end=multi?(List==1?"2026-12-19":$"2026-{month:D2}-{DateTime.DaysInMonth(2026,month):D2}"):
                    scenario=="oneDay"?"2026-12-18":"2026-05-31";
                if(scenario.StartsWith("verify"))start=end="2026-12-21";
                int page=obj.GetProperty("pageNum").GetInt32();
                Require(Calls==List+1&&names.SequenceEqual(expected.Order())&&obj.GetProperty("templateCode").ValueKind==JsonValueKind.Null&&
                    obj.GetProperty("startDate").GetString()==start&&obj.GetProperty("endDate").GetString()==end&&
                    obj.GetProperty("rowPerPage").GetInt32()==20&&page==(multi?1:List),"list payload");
                if(scenario.StartsWith("verify")){
                    Require(List==1,"confirmation must not go back to primary");
                    if(scenario=="verifyGeneric")return Reply(new{code=400,message="BAD_REQUEST",data=(string?)null},400);
                    return Reply(new{code=400,message="INVOICE_NOT_FOUND",data="Hóa đơn không tồn tại"},400);
                }
                if(scenario=="rangeEmpty"||multi&&List>2)return Reply(new{errorCode=(string?)null,totalRow=0,invoices=(object?)null});
                if(multi&&scenario!="range400"){

                    if(List==2&&scenario=="rangeStop")return Reply(new{message="START_DATE_INVALID",data=TokenMarker},400);
                    if(List==2&&scenario=="rangeCancel"){cancel.Cancel();ct.ThrowIfCancellationRequested();}
                    var batch=Enumerable.Range(List==1?1:8,List==1?7:13).Select(SampleItem).ToArray();
                    foreach(var item in batch)item["issueDate"]=$"2026-{month:D2}-12";
                    if(List==2&&scenario=="rangeForeign")batch[^1]["supplierTaxCode"]="0000000099";
                    if(List==2&&scenario=="rangeRepeat"){
                        batch[0]=SampleItem(1);batch[0]["issueDate"]="2026-12-12";
                        batch[1]=SampleItem(2);batch[1]["total"]=999;
                    }
                    return Reply(new{errorCode=(string?)null,totalRow=List==1?7:13,invoices=batch});
                }
                switch(scenario){
                    case "primaryWarning":return Reply(new{errorCode=(string?)null,warning=new{message=PasswordMarker},totalRow=0,invoices=Array.Empty<object>()});
                    case "primaryWrongTotal":return Reply(new{errorCode=(string?)null,totalRows="garbage",invoices=Array.Empty<object>()});
                    case "primaryConflict":return Reply(new{errorCode=(string?)null,totalRow=0,totalRows=1,invoices=Array.Empty<object>()});
                    case "nestedSuccess":return Reply(new{errorCode=(string?)null,data=new{error=TokenMarker},totalRow=0,invoices=Array.Empty<object>()});
                    case "primaryWait":{
                        var reply=Reply(new{errorCode=(string?)null,totalRow=0,invoices=Array.Empty<object>()});
                        reply.Headers.RetryAfter=new(TimeSpan.FromSeconds(10));return reply;
                    }
                    case "mixedAccess400":return Reply(new{code=400,message="INVOICE_NOT_FOUND",data="Không có quyền tra cứu "+TokenMarker},400);
                    case "challenge400":return Reply(new{code=400,message="BAD_REQUEST",data="Không tìm thấy hóa đơn",otpRequired=true},400);
                    case "range400":return Reply(new{code=400,message="BAD_REQUEST",data="Khoảng thời gian không hợp lệ "+TokenMarker},400);
                    case "data400":return Reply(new{code=400,message="BAD_REQUEST",data="Không có quyền tra cứu "+TokenMarker},400);
                    case "json400":return Reply(new{code=400,message="JSON_PARSE_ERROR",data=PasswordMarker},400);
                    case "bom400":return new(HttpStatusCode.BadRequest){Content=new ByteArrayContent([0xef,0xbb,0xbf,..JsonSerializer.SerializeToUtf8Bytes(new{message="START_DATE_INVALID",data=PasswordMarker})])};
                    case "token400":return Reply(new{error="invalid_token",error_description="Access token expired "+TokenMarker},400);
                    case "envelope200":return Reply(new{code=400,errorCode=(string?)null,message="FROM_BIGGER_DAY_TO_DAY",data=TokenMarker,invoices=new[]{SampleItem(1)}});
                    case "field400":return Reply(new{fieldErrors=new[]{new{field="invoiceType",rejectedValue=TokenMarker,message=PasswordMarker}}},400);
                    case "ip400":return Reply(new{description="IP address not allowed "+TokenMarker},400);
                    case "access400":return Reply(new{description="Không có quyền tra cứu "+PasswordMarker},400);
                    case "other400":return Reply(new{errorCode=TokenMarker,message=PasswordMarker,invoices=new[]{SampleItem(1)}},400);
                    case "html400":return new(HttpStatusCode.BadRequest){Content=new StringContent("<html>"+TokenMarker+" startDate</html>",Encoding.UTF8,"text/html")};
                    case "invalid400":return new(HttpStatusCode.BadRequest){Content=new StringContent("{invalid " + PasswordMarker)};
                    case "large400":return new(HttpStatusCode.BadRequest){Content=new UnknownLength()};
                    case "empty400":return new(HttpStatusCode.BadRequest);
                    case "field422":return Reply(new{errors=new{pageNum=new[]{PasswordMarker}}},422);
                    case "date200":return Reply(new{errorCode="BAD_REQUEST",description="endDate "+TokenMarker});
                    case "oneDay":var item=SampleItem(1);item["issueDate"]="2026-12-18";
                        return Reply(new{errorCode=(string?)null,invoices=new[]{item},totalRow=1});
                }
                if(scenario=="listError")return Reply(new{errorCode="401",description=TokenMarker});
                if(scenario=="malformed")return Reply(new{errorCode=(string?)null,totalRow=3});
                var items=Enumerable.Range(1,count).Select(SampleItem).ToList();
                switch(scenario){
                    case "shortNo":items[0]["invoiceNo"]="C26TAA1";items[0]["state"]=1;break;
                    case "issuedLater":items[0]["issueDate"]="2026-06-01";break;
                    case "unavailable":items[0]["state"]=0;items[1]["state"]=1;break;
                    case "duplicate":items.Add(SampleItem(1));break;
                    case "conflict":items.Add(SampleItem(1));items.Last()["total"]=109;break;
                    case "reasons":
                        items[0].Remove("supplierTaxCode");
                        items[1].Remove("templateCode");
                        items[2]["templateCode"]="01GTKT0/001";
                        items[3]["invoiceNo"]="AA/20E0000001";
                        items[4]["invoiceSeri"]="C26TBB";
                        items[5]["invoiceNumber"]="00000082";
                        items[6]["state"]=2;
                        items.Add(SampleItem(8));
                        items.Add(SampleItem(9));items.Last()["total"]=120;
                        break;
                    case "wrongFilter":items[0]["adjustmentType"]="3";break;
                    case "thirteen":items[12].Remove("templateCode");break;
                    case "missing":items[0].Remove("supplierTaxCode");items[1].Remove("templateCode");items[2].Remove("invoiceNo");break;
                    case "foreign":items.Last()["supplierTaxCode"]="0000000001";break;
                    case "sparse":foreach(string k in new[]{"invoiceNumber","invoiceSeri","issueDate","buyerName","buyerTaxCode","currency","total"})items[0].Remove(k);break;
                }
                var part=items.Skip(scenario=="repeatPage"?0:(page-1)*20).Take(20).ToArray();
                if(scenario=="primaryPlural")return Reply(new{errorCode=(string?)null,description=(string?)null,totalRows=items.Count,invoices=part});
                if(scenario=="bothTotals")return Reply(new{errorCode=(string?)null,totalRow=items.Count,totalRows=items.Count.ToString(),invoices=part});
                if(scenario=="noTotal")return Reply(new{errorCode=(string?)null,invoices=part});
                if(scenario=="laterEmpty"&&page==2)return Reply(new{code=400,message="INVOICE_NOT_FOUND",data="Hóa đơn không tồn tại"},400);
                if(scenario=="truncated"&&page==2)part=[];
                return Reply(new{errorCode=(string?)null,description=(string?)null,totalRow=items.Count+(page==2&&scenario=="unstable"?1:0),invoices=part});
            }
            Require(uri==api+"getInvoiceRepresentationFile"&&names.SequenceEqual(new[]{"fileType","invoiceNo","supplierTaxCode","templateCode"})&&
                obj.GetProperty("supplierTaxCode").GetString()==Tax&&obj.GetProperty("templateCode").GetString()=="1/001","file payload");
            var no=obj.GetProperty("invoiceNo").GetString()!;
            int n=scenario=="shortNo"?1:int.Parse(no[7..]);
            Require(no==(scenario=="shortNo"?"C26TAA1":"1C26TAA"+R(n).Number)&&n<=count,"raw invoiceNo");
            var xmlRow=scenario switch{
                "yearGapFile"=>R(n) with{Date=new(2026,8,16)},
                _ when scenario.StartsWith("year")=>R(n) with{Date=YearDay(n)},
                _ when scenario.StartsWith("verify")=>R(n) with{Date=new(2026,12,21)},
                "oneDay"=>R(n) with{Date=new(2026,12,18)},
                "outside" when n==1=>R(n) with{Date=new(2026,4,30)},
                _ when scenario.StartsWith("range")=>R(n) with{Date=new(2026,n<=7?12:11,12)},
                _=>R(n)
            };
            bool pdf=obj.GetProperty("fileType").GetString()=="PDF";
            if(pdf)PdfCount++;else XmlCount++;
            Require(pdf||obj.GetProperty("fileType").GetString()=="ZIP","file type");
            if(scenario=="ok")Require(n==XmlCount&&pdf==(PdfCount==XmlCount),"order");
            if(scenario=="expired")return Reply(new{errorCode="INVALID_TOKEN",description=TokenMarker});
            if(scenario=="cancel"&&pdf){cancel.Cancel();ct.ThrowIfCancellationRequested();}
            if(scenario=="board"&&((pdf&&n is 3 or 33)||(!pdf&&n is 5 or 55)))return Reply(new{errorCode="NOT_FOUND",description=PasswordMarker});
            if(scenario=="partial"&&pdf&&n<=2)return Reply(new{errorCode="NOT_FOUND",description=PasswordMarker});
            if(scenario=="base64"&&!pdf)return Reply(new{errorCode=(string?)null,fileToBytes="%%BAD"});
            if(scenario=="wrongpdf"&&pdf)return Reply(new{errorCode=(string?)null,invoiceNo="1C26TAA99",fileToBytes=ProbePdf()});
            var relation=mixedYear&&n is 43 or 55?
                $"<TTHDLQuan><TCHDon>1</TCHDon><KHMSHDCLQuan>1</KHMSHDCLQuan><KHHDCLQuan>C26TAA</KHHDCLQuan><SHDCLQuan>{n-1}</SHDCLQuan><NLHDCLQuan>{YearDay(n-1):yyyy-MM-dd}</NLHDCLQuan></TTHDLQuan>":"";
            byte[] data=pdf?scenario=="fakepdf"?"%PDF-1.7\n<html>login</html>%%EOF"u8.ToArray():ProbePdf():scenario switch{
                "wrongtax"=>Zip(("x.xml",Xml(R(n) with{Tax="0000000002"}))),
                "wrongkey"=>Zip(("x.xml",Xml(R(n+1)))),
                "twoversions"=>Zip(("a.xml",Xml(R(n))),("b.xml",Xml(R(n),net:88))),
                "traversal"=>Zip(("../x.xml",Xml(R(n)))),
                "nested"=>Zip(("file.xml",Zip(("x.xml",Xml(R(n)))))),
                "dtd"=>Zip(("x.xml","<!DOCTYPE x [<!ENTITY x 't'>]><x/>"u8.ToArray())),
                _=>Zip(("display.xsl","mock"u8.ToArray()),("logo.png",[0,1,2]),("data/x.xml",Xml(xmlRow,extra:relation)))
            };
            return Reply(new{errorCode=(string?)null,description=(string?)null,fileName="../../elsewhere",url="https://example.invalid",
                fileToBytes=scenario=="array"?(object)data.Select(x=>(int)x).ToArray():Convert.ToBase64String(data)});
        }
    }

    sealed class UnknownLength:HttpContent
    {
        protected override bool TryComputeLength(out long length){length=0;return false;}
        protected override Task SerializeToStreamAsync(Stream stream,TransportContext? context)=>stream.WriteAsync(new byte[160000],0,160000);
        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken ct)=>Task.FromResult<Stream>(new MemoryStream(new byte[160000]));
    }
    sealed class Updates: IProgress<ApiProbeResult>
    {
        public List<ApiProbeResult> All {get;}=[];
        public void Report(ApiProbeResult x)=>All.Add(x);
    }

    static async Task LedgerChecks(string root){
        var company=new ApiCompany("Công ty TNHH Kiểm thử Collector",Tax,"sim-user",Directory.CreateDirectory(Path.Combine(root,"ledger")).FullName);
        using var cancel=new CancellationTokenSource();
        SecureString Secret(){
            var value=new SecureString();
            foreach(var ch in PasswordMarker)value.AppendChar(ch);
            return value;
        }
        foreach(int n in new[]{0,1,20,21,56}){
            var mock=new FakeViettel(n,"cached",cancel);
            var trial=await new ViettelApiProbe(Tax,root,mock).TestAsync(company.User,Secret(),S.From,S.To,null,default,false);
            Check(trial.Pairs==Math.Min(n,20)&&trial.Attempts==2*trial.Pairs&&trial.Skipped==0,"trial "+n);
        }
        var review=company with{Folder=Directory.CreateDirectory(Path.Combine(root,"review")).FullName};
        using(var audit=review.Open()){
            async Task<ApiProbeResult> Review()=>await new ViettelApiProbe(Tax,root,new FakeViettel(13,"thirteen",cancel))
                .CollectAsync(review,audit,Secret(),S.From,S.To,new(),false,null,default);
            Check(await Review() is {Pairs:12,NewFiles:24,Reused:0},"first 12 selected");
            var again=await Review();
            Check(again is {Pairs:12,Skipped:1,Source:13,NewFiles:0,Reused:24,Attempts:0}&&
                again.Coverage=="12/13 dòng hợp lệ · 12/12 đủ cặp · 1 cần đối chiếu"&&again.Issues.Single().Contains("MISSING_TEMPLATE")&&
                again.Note.Contains("Bản xuất · 0 mới · 24 có sẵn")&&Directory.GetFiles(review.Exports,"*",SearchOption.AllDirectories).Length==24&&
                !audit.Get(again.RunId!).Complete&&audit.Bundles(again.RunId!).Single().State=="Gói chưa đủ","cached coverage "+again.Note);
        }
        Console.WriteLine("PASS 12/13 selected, 12/12 pairs, 1 located rejection, 24 cached, no new copies, incomplete ZIP");
        var connect=new FakeViettel(56,"cached",cancel);
        var check=await new ViettelApiProbe(Tax,root,connect).TestAsync(company.User,Secret(),S.From,S.To,null,default,true);
        Check(check.Source==20&&connect.List==1&&check.Attempts==0&&!Directory.Exists(company.Root),"connect only");
        async Task<ApiProbeResult> Download(Store db,string scenario,string? retry=null,string? key=null,bool original=false){
            var fake=new FakeViettel(56,scenario,cancel);
            return await new ViettelApiProbe(Tax,root,fake).CollectAsync(company with{OriginalNames=original},db,Secret(),S.From,S.To,new(),false,null,default,retry,key);
        }
        using(var db=company.Open()){
            var result=await Download(db,"board");
            Check(result is {Pairs:52,Xml:54,Pdf:54,Stopped:false},"52/56 "+result.Step);
            var run=db.History().Single();
            var report=db.AuditRun(run);
            var on=new DateOnly(2026,5,21);
            Check(db.LastApiDay(Tax,new(),on,on)==new DateOnly(2026,5,12)&&
                db.LastApiDay(Tax,new(1,1),on,on)==null&&db.LastApiDay(Tax,new(),on.AddMonths(1),on.AddMonths(1))==null&&
                db.LastApiDay("0000000099",new(),on,on)==null&&db.LastApiDay(Tax,new(),on.AddDays(-9),on.AddDays(-9))==null,"date hint isolation");
            var plan=new SalesSource(report,report.Items,[]).Inspect(db).Choose();
            Check(plan.Count==54&&report.Items.Count(r=>r.HasPdf&&r.Entry.Verified)==52&&report.Items.Skip(40).Count()==16,"Excel without PDFs");
            var copy=db.ExportCopies(company,run.Id,default);
            Check(copy is {Written:0,Existing:108,Errors:0},"copies "+copy);
            var path=Directory.GetFiles(company.Exports,"*00000001.xml",SearchOption.AllDirectories).Single();
            Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(result.Rows[0].XmlPath!)),"same bytes");
            File.WriteAllText(path,"unrelated user file");
            copy=db.ExportCopies(company,run.Id,default);
            Check(copy is {Written:2,Versions:1,Errors:0}&&File.ReadAllText(path)=="unrelated user file","collision pair "+copy);
        }
        using(var db=company.Open()){
            var day=new DateOnly(2026,12,21);
            var history=db.History().Count;
            var blocked=new FakeViettel(0,"verifyRejected",cancel);
            var refused=await new ViettelApiProbe(Tax,root,blocked).CollectAsync(company,db,Secret(),day,day,new(),false,null,default);
            Check(refused is {RunId:null,Source:null,Stopped:true,ListRejected:true}&&blocked.List==2&&db.History().Count==history,"refusal leaves archive alone");
            var zero=new FakeViettel(0,"verifyEmpty",cancel);
            var none=await new ViettelApiProbe(Tax,root,zero).CollectAsync(company,db,Secret(),day,day,new(),false,null,default);
            Check(none is {RunId:not null,Source:0,Attempts:0,Stopped:false}&&db.Rows(none.RunId).Count==0&&
                db.History().Count==history+1&&db.Get(none.RunId).Note.Contains("getInvoicesAll"),"confirmed zero history");
        }
        var repair=company with{Folder=Directory.CreateDirectory(Path.Combine(root,"repair")).FullName};
        using(var db=repair.Open()){
            company=repair;
            var initial=await Download(db,"board");
            var single=await Download(db,"cached",initial.RunId,R(3).Key);
            Check(single is {Pairs:1,Attempts:1,Skipped:0}&&single.Rows.Single().Xml=="Có sẵn"&&single.Rows[0].Pdf=="Mở PDF","single PDF "+single.Step);
            var rest=await Download(db,"cached",initial.RunId);
            Check(rest is {Pairs:56,Attempts:3}&&db.History().Count==1&&db.AuditRun(db.Get(initial.RunId!)).Packed==56,"remaining "+rest.Step);
            var named=await Download(db,"cached",original:true);
            Check(named.Attempts==0&&Directory.GetFiles(repair.Exports,"x.xml",SearchOption.AllDirectories).Length==1&&named.Note.Contains("tên thay thế"),"original name "+named.Note);
        }
        Console.WriteLine("PASS connection + trial 0/1/20/21/56, 52 pairs, 54 Excel, 16 last page, 108 copies, collisions, retry PDF then 3 missing, original names");
    }
    static async Task AllGroupsChecks(string root){
        var company=new ApiCompany("Mô phỏng nhiều nhóm",Tax,"sim-user",Directory.CreateDirectory(Path.Combine(root,"allGroups")).FullName);
        using var db=company.Open();
        foreach(var mode in new[]{"yearAll","yearAllForeign","yearAllDenied","yearAllExtra","yearAllAmbiguous","yearAllChanged","yearAllDuplicate"}){
            using var cancel=new CancellationTokenSource();
            using var password=new SecureString();
            foreach(char ch in PasswordMarker)password.AppendChar(ch);
            var fake=new FakeViettel(61,mode,cancel);
            var result=await new ViettelApiProbe(Tax,root,fake).CollectAsync(company,db,password,new(2026,1,1),new(2026,12,21),
                new(0,0),false,null,cancel.Token);
            Check(fake.Failed==null&&fake.Closed&&fake.Login==1&&fake.Control==1&&fake.List==25,mode+" "+fake.Failed+" "+result.Step);
            Check(result is {Stopped:false,Source:58,Skipped:2,Pairs:56,Total:null}&&
                result.Issues.Count(i=>i.StartsWith("NEGATIVE_NUMBER_NO_SUFFIX"))==2&&
                result.Unconfirmed.SequenceEqual(new[]{new ApiPeriod(new(2026,1,1),new(2026,8,31))})&&
                !db.Get(result.RunId!).Complete&&db.Rows(result.RunId!).Count(r=>r.Status=="Hóa đơn thay thế")==2&&
                result.Attempts==(mode=="yearAll"?112:0)&&!result.Note.Contains(PasswordMarker),mode+" archive and cache");
            if(mode=="yearAll"){
                var audit=db.AuditRun(db.Get(result.RunId!));
                Check(audit.Items.Count(x=>x.Entry.ImportOnly)==2&&audit.Items.Count(x=>x.Entry.Replaced)==2&&
                    audit.Items.All(x=>!x.NeedsAttention&&x.Facts.Sent.Unavailable&&x.MissingXmlCode)&&
                    audit.Packed==54&&audit.ZipVerified,"verified related XML must stay outside import ZIP without download error");
                var replacement=audit.Items.First(x=>x.Entry.ImportOnly);
                Check((replacement with{HasPdf=false}).NeedsAttention&&
                    (replacement with{Entry=replacement.Entry with{ImportOnly=false}}).NeedsAttention,"real errors on replacement remain visible");
            }
            Check(result.MatchedNumbered==(mode=="yearAll")&&result.DownloadMatched==result.MatchedNumbered&&
                (db.Get(result.RunId!).State==ApiSettings.MatchedState)==result.MatchedNumbered&&
                result.Diagnostics.Contains("NoRecords=True")==(mode!="yearAllAmbiguous"),mode+" no false full-period claim");
            Check(result.Diagnostics.Contains("getListInvoiceDataControl")&&!result.Diagnostics.Contains(Tax)&&
                (mode switch{
                    "yearAll"=>result.Note.Contains("56/56 khóa")&&result.Note.Contains("5 dòng số âm"),
                    "yearAllExtra"=>result.Note.Contains("1 khóa khác cần tra"),
                    "yearAllAmbiguous" or "yearAllChanged" or "yearAllDuplicate"=>result.Diagnostics.Contains("COMPARE_ONLY"),
                    _=>result.Diagnostics.Contains("CONTROL_UNAVAILABLE")&&!result.Note.Contains("56/56 khóa")
                }),mode+" reconciliation");
        }
        Console.WriteLine("PASS numbered reconciliation, ambiguous 400, changed total, duplicate report, linked replacement and original, absent API fields");
        Console.WriteLine("PASS all groups, 58 source rows, 2 negative numbers, 56 pairs, 2 replacements, 61 control rows, extra key, seller mismatch, denial and reuse");
    }

    // Four recent months supply 58 records before the first request for August.
    static DateOnly YearDay(int n)=>new(2026,n switch{<=11=>12,<=24=>11,<=46=>10,<=58=>9,<=80=>8,_=>7},n==80?16:n==79?17:12);
    static async Task AnnualChecks(string root){
        var company=new ApiCompany("Kỳ mô phỏng",Tax,"sim-user",Directory.CreateDirectory(Path.Combine(root,"annual")).FullName);
        using var db=company.Open();
        async Task<ApiProbeResult> Read(string mode,string? retry=null,bool august=false,string? key=null,ApiPeriod? gap=null){
            using var cancel=new CancellationTokenSource();
            var fake=new FakeViettel(81,mode,cancel);
            using var password=new SecureString();
            foreach(char ch in PasswordMarker)password.AppendChar(ch);
            var probe=new ViettelApiProbe(Tax,root,fake);
            var result=await probe.CollectAsync(company,db,password,mode=="yearClipped"?new(2026,8,2):august?new(2026,8,1):new(2026,1,1),
                august?new(2026,8,31):new(2026,12,21),new(),false,null,cancel.Token,retry,key,leaveUnconfirmed:gap);
            Check(fake.Failed==null&&fake.Closed&&fake.Login==1&&fake.List==fake.Queries.Count&&fake.List<=30,mode+" "+fake.Failed+" "+result.Step);
            var trace=result.Diagnostics;
            Check(trace.Split(Environment.NewLine,StringSplitOptions.RemoveEmptyEntries).Length==fake.List&&
                new[]{"+07:00","API r5.4.1","baseSHA=","invoiceType=0","adjustmentType=1","HTTP=","Retry-After=","data=","class=","CanCheckList=","CanSplitPeriod=","AllowPartial=","mode=","decision="}.All(trace.Contains)&&
                !new[]{Tax,TokenMarker,PasswordMarker,"sim-user","QX","Người mua","Cookie",company.Folder}.Any(trace.Contains),"redacted list trace "+mode);
            var primary=fake.Queries.Where(q=>!q.Confirm&&q.Page==1).ToArray();
            if(gap!=null){
                Check(fake.Queries.All(q=>q.Start.Month!=8)&&primary.Select(q=>q.Start.Month)
                    .SequenceEqual(Enumerable.Range(1,12).Reverse().Where(x=>x!=8)),"exact coverage outside manual gap");
            }else if(!result.Stopped){
                Check(primary.Select(q=>q.Start.Month).Distinct().SequenceEqual(Enumerable.Range(1,12).Reverse()),"scan past 400");
                Check(primary.Count(q=>q.Start.Month==8)==(mode is "yearFixed" or "yearEmptyAugust"?1:3),"bounded split");
                if(mode is not ("yearFixed" or "yearEmptyAugust"))Check(primary.Any(q=>q.Start.Day==17&&q.End.Day==31)&&primary.Any(q=>q.End.Day==16),"inclusive halves");
                if(mode=="yearTail")Check(primary.Length==14,"no repeated splits");
            }
            return result;
        }
        var refused=await Read("yearOpaque");
        var augustGap=new ApiPeriod(new(2026,8,1),new(2026,8,31));
        Check(refused is {Stopped:true,Attempts:0,Source:null,RunId:null}&&refused.OptionalGap==augustGap&&
            refused.Step.Contains("58 dòng")&&refused.Step.Contains("LIST_CHECK/DATA_NULL")&&refused.Step.Contains("OPAQUE_DATA/DATA_STRING")&&!refused.Step.Contains("QX")&&
            db.History().Count==0,"unclassified second 400 must stop and offer an explicit fresh run");
        Check(refused.Diagnostics.Contains("month=5/12 page=1 provisional=58")&&refused.Diagnostics.Contains("decision=CHECK_LIST")&&
            refused.Diagnostics.Contains("decision=STOP_OFFER_OTHER_MONTHS")&&!refused.Diagnostics.Contains("baseSHA=unknown"),"diagnose pre-history");
        Check((await Read("yearOpaque",august:true)).OptionalGap==null,"one month cannot offer itself as a gap");
        foreach(string mode in new[]{"yearClipped","year401","year403","yearCaptcha","yearBusy","yearWait","yearForbidden","yearCancel","yearPage","yearSeller","yearChallenge","yearOpaqueWait","yearNested"}){
            var bad=await Read(mode);
            if(mode=="yearNested")Check(bad.Step.Contains("DATA_OBJECT")&&!bad.Step.Contains(TokenMarker),"no nested content");
            if(mode=="yearOpaqueWait")Check(bad.Step.Contains("RETRY_AFTER"),"retry header takes priority");
            Check(bad is {Stopped:true,Attempts:0,RunId:null,Source:null,OptionalGap:null}&&db.History().Count==0,mode+" must stop before downloading");
        }
        Check(await Read("yearGap",august:true) is {Stopped:true,Source:null,RunId:null,ListRejected:true,Unconfirmed.Length:1}
            &&db.History().Count==0,"unverified August must not create empty run");
        var partial=await Read("yearGap");
        var old=db.History().Single();
        Check(partial is {Stopped:false,Source:59,Total:null,Pairs:59,Attempts:118,Unconfirmed.Length:1}&&
            partial.Unconfirmed[0]==new ApiPeriod(new(2026,8,1),new(2026,8,31))&&old.State==ApiSettings.PartialState&&
            !old.Complete&&!db.AuditRun(old).Known&&old.Note.Contains("01/08/2026")&&db.Bundles(old.Id).Single().State=="Gói chưa đủ",
            "retain July and Sep-Dec, mark gap "+partial.Step+" "+partial.Note);
        var package=db.Full(db.Bundles(old.Id).Single().Folder);
        var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(Path.Combine(package,"manifest.json")))!;
        Check(!manifest.ListVerified&&manifest.Status=="Gói chưa đủ"&&manifest.Note.Contains("01/08/2026")&&Packages.Verify(package)==59,"partial manifest");
        var canceled=await Read("yearCancel",old.Id,key:db.Rows(old.Id).First().Key);
        Check(canceled.Stopped&&canceled.Diagnostics.Contains("decision=CANCEL")&&db.Get(old.Id)==old,"repair cancellation");
        var swapped=await Read("yearSwap",old.Id,key:db.Rows(old.Id).First(r=>r.Date.Month==12).Key);
        Check(swapped is {Stopped:true,Attempts:0,Source:59}&&swapped.Step.Contains("Tra lại cả kỳ")&&db.Get(old.Id)==old,
            "same row count with July replaced by August must not certify a partial run");
        var fixedRun=await Read("yearFixed",old.Id);
        Check(fixedRun is {Pairs:81,Total:81,Attempts:44,Unconfirmed.Length:0}&&fixedRun.RunId!=old.Id&&
            db.Get(old.Id)==old&&db.AuditRun(db.Get(fixedRun.RunId!)) is {Known:true,Packed:81,ZipVerified:true},
            "fresh list, reuse 59 pairs, add 22 "+fixedRun.Step);
        var half=await Read("yearHalf");
        Check(half is {Pairs:60,Total:null,Attempts:0}&&half.Unconfirmed.Single()==new ApiPeriod(new(2026,8,1),new(2026,8,16)),"half confirmed");
        foreach(var mode in new[]{"yearSplit","yearDuration"}){
            var split=await Read(mode);
            Check(split is {Pairs:81,Source:81,Total:81,Attempts:0,Unconfirmed.Length:0}&&db.Get(split.RunId!).Complete,"split with pagination "+mode);
        }
        var tail=await Read("yearTail");
        Check(tail is {Pairs:58,Attempts:0}&&tail.Unconfirmed.Single()==new ApiPeriod(new(2026,1,1),new(2026,8,31)),"consecutive gaps");
        var manual=await Read("yearOpaque",gap:augustGap);
        Check(manual is {Stopped:false,Source:59,Total:null,Pairs:59,Attempts:0,OptionalGap:null}&&
            manual.Unconfirmed.SequenceEqual(new[]{augustGap})&&db.Get(manual.RunId!) is {Complete:false,State:ApiSettings.PartialState}
            &&db.Bundles(manual.RunId!).Single().State=="Gói chưa đủ","manual gap must never certify a full year");
        var snapshot=db.Get(manual.RunId!);
        var one=await Read("yearEmptyAugust",manual.RunId,key:db.Rows(manual.RunId!).First().Key);
        Check(one is {Stopped:false,Pairs:1,Skipped:0,StillPartial:true,Total:null}&&one.Unconfirmed.SequenceEqual(new[]{augustGap})&&db.Get(manual.RunId!)==snapshot&&
            !db.AuditRun(db.Get(manual.RunId!)).Known,"one repaired pair must not erase the original gap");
        var recovered=await Read("yearFixed",manual.RunId);
        Check(recovered is {Source:81,Pairs:81,Unconfirmed.Length:0}&&recovered.RunId!=manual.RunId&&
            db.Get(recovered.RunId!).Complete&&!db.Get(manual.RunId!).Complete,"fresh verification after manual gap");
        var side=company with{Folder=Directory.CreateDirectory(Path.Combine(root,"xml-dates")).FullName};
        using(var archive=side.Open()){
            async Task<ApiProbeResult> FileDay(bool fillCache){
                using var cts=new CancellationTokenSource();
                var fake=new FakeViettel(1,"yearGapFile",cts);
                using var secret=new SecureString();
                foreach(var c in PasswordMarker)secret.AppendChar(c);
                var result=await new ViettelApiProbe(Tax,root,fake).CollectAsync(side,archive,secret,
                    new(2026,1,1),new(2026,12,21),new(),false,null,cts.Token,leaveUnconfirmed:fillCache?null:augustGap);
                Check(fake.Failed==null&&result.RunId!=null,result.Step);
                return result;
            }
            var fresh=await FileDay(false);
            Check(fresh is {Xml:0,Pdf:0,Attempts:1}&&fresh.Rows.Single().Reason.Contains("chưa xác nhận"),"exclude fresh XML by creation day");
            var valid=await FileDay(true);
            Check(valid.Pairs==1,"XML day differs from issue date outside the skipped run");
            var cached=await FileDay(false);
            Check(cached is {Xml:0,Pdf:0,Attempts:0}&&cached.Rows.Single().Reason.Contains("có sẵn")&&
                new[]{fresh,cached}.All(x=>archive.Check(archive.Get(x.RunId!)).All(e=>!e.Ready)&&
                    archive.Bundles(x.RunId!).Count==0&&archive.ExportCopies(side,x.RunId!,default) is {Written:0,Existing:0}),"exclude cached XML by creation day");
        }
        Console.WriteLine("PASS yearOpaque stop before history, consent skips August only, no masked warnings, no secrets, UTC+7 by page, partial manifest, canceled repair and fresh/cached XML dates");
        Console.WriteLine("PASS annual API 58 before August, continue July, 59 partial pairs, retry 22 only, 81 verified, split pages, 8-month gap");
        Console.WriteLine("PASS annual API stops for permissions, 429, Retry-After, cancellation, seller and later page errors");
    }
    static async Task ArchiveChecks(string root){
        var company=new ApiCompany("Demo A",Tax,"sim-user",root);
        var other=company with {Name="Demo B",Tax="0000000002"};
        company.Prepare();
        try{using var wrong=new Store(company.Parent);throw new Exception("API folder used as Web");}catch(Stop){}
        using var db=company.Open();
        using var db2=other.Open();
        Check(db.Root!=db2.Root&&db.Root==company.Root,"separate stores");
        async Task<ApiProbeResult> Load(string scenario="cached",bool refresh=false){
            using var cancel=new CancellationTokenSource();
            var fake=new FakeViettel(56,scenario,cancel);
            var probe=new ViettelApiProbe(Tax,root,fake);
            using var secret=new SecureString();
            foreach(char c in PasswordMarker)secret.AppendChar(c);
            var result=await probe.CollectAsync(company,db,secret,S.From,S.To,new(),refresh,null,cancel.Token);
            Check(fake.Failed==null&&fake.Closed,"archive request "+fake.Failed);
            return result;
        }
        var first=await Load("ok");
        Check(first is {Stopped:false,Pairs:56,Attempts:112}&&first.Rows.All(r=>r.XmlPath!.StartsWith(db.Root)&&r.PdfPath!.StartsWith(db.Root)),"pairs "+first.Step);
        var report=db.AuditRun(db.History().First());
        Check(report.Known&&report.Items.Count==56&&report.Items.All(x=>x.HasPdf)&&report.Verified==56&&report.Packed==56&&report.ZipVerified,
            $"board {report.Verified} packed {report.Packed} {report.Items.First().Entry.Reason} "+string.Join(" ",report.Errors));
        Check((await Load()) is {Pairs:56,Attempts:0},"cache reuse");
        var alt=company with{Folder=Directory.CreateDirectory(Path.Combine(root,"second")).FullName};
        using(var next=alt.Open()){
            Check(next.History().Count==0&&db.History().Count==2,"folder isolation");
            using var cancel=new CancellationTokenSource();
            using var secret=new SecureString();
            foreach(char c in PasswordMarker)secret.AppendChar(c);
            var fake=new FakeViettel(237,"ok",cancel);
            var result=await new ViettelApiProbe(Tax,root,fake).CollectAsync(alt,next,secret,S.From,S.To,new(),false,null,cancel.Token);
            Check(result is {Pairs:237,Attempts:474,Stopped:false}&&fake.List==12&&fake.Failed==null,"large API batch "+result.Step);
            var run=next.History().Single();
            var folder=next.Full(next.Bundles(run.Id).Single().Folder);
            Check(Directory.GetFiles(folder,"*.zip").Length==2&&Packages.Verify(folder)==237&&db.History().Count==2,"split API packages");
            Check(result.Rows.All(x=>x.XmlPath!.StartsWith(alt.Root)&&x.PdfPath!.StartsWith(alt.Root)),"new folder");
        }
        using(var reopened=alt.Open()){
            var history=reopened.History().Single();
            var restored=reopened.AuditRun(history);
            Check(restored is {Known:true,Packed:237,ZipVerified:true}&&restored.Items.All(x=>x.HasPdf),"reopen 237");
            var plan=new SalesSource(restored,restored.Items,[]).Inspect(reopened).Choose();
            Check(plan.Count==237&&plan.Paid==237*108,"sales from API "+plan.Count+" "+plan.Excluded.FirstOrDefault());
            string path=plan.Save(reopened,Path.Combine(root,"sales-api.xlsx"));
            Check(File.Exists(path)&&Cell(Header(path),"E7").Value==Tax,"API sales workbook");
            Console.WriteLine("PASS API to sales Excel 237 rows, amount, seller");
            Console.WriteLine("PASS API 237 pairs, 12 pages, 474 files in a new folder, 2 ZIPs, verified after reopening");
        }
        File.WriteAllBytes(first.Rows.Last().PdfPath!,[0]);
        Check(!db.AuditRun(report.Run).Items.Last().HasPdf,"damaged PDF");
        Check((await Load()) is {Pairs:56,Attempts:1},"repair PDF");
        Check((await Load("cancel",true)) is {Stopped:true}&&!db.History().First().Complete,"partial run");
        Check((await Load("partial",true)) is {Missing:2}&&db.AuditRun(db.History().First()).Items.Count(r=>r.HasPdf)==54,"partial PDF report");
        int runs=db.History().Count;
        Check((await Load("foreign")) is {Stopped:true,Attempts:0}&&db.History().Count==runs&&db2.History().Count==0,"isolation");
        Console.WriteLine("PASS archive 56 pairs, board, ZIP, cached rerun, repair PDF, cancellation, partial, two companies");
    }

    static async Task ProbeChecks(string root){
        if(Directory.Exists(root)||!Path.IsPathFullyQualified(root))throw new Exception("Use a fresh absolute temporary path.");
        Directory.CreateDirectory(root);
        var profile=Path.Combine(root,"profiles.json");
        File.WriteAllText(profile,"test-profile");
        using var store=new Store(root);
        await using var browser=await Sim("direct");
        await browser.Page.EvaluateAsync("""
            ()=>{
                document.querySelector('body > span').innerText='Tổng số: 20';
                const old=show;
                show=n=>{ old(n);list.innerHTML=table(Array.from({length:10},(_,i)=>10*n+i+1)); };
                show(0);
            }
            """);
        var scope=Viet with{Mode="Web"};
        var web=new Workflow(store,browser);
        await browser.Guard(scope,true);
        var before=await web.Collect(scope,new(ListOnly:true),null,default);
        Check(store.Rows(before.Id).Count==20,"web before API");
        var marker=Files.Sha(File.ReadAllBytes(profile));
        var history=store.History().Select(x=>x.Id).ToArray();
        var page=browser.Page;
        var url=page.Url;
        static string Snapshot(string path){
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }
        var snapshots=Directory.GetFiles(store.Root,"*",SearchOption.AllDirectories)
            .Where(x=>!x.EndsWith(".lock")&&!x.EndsWith("-shm")).ToDictionary(x=>x,Snapshot);

        async Task<ApiProbeResult> Run(int n,string mode){
            using var cancel=new CancellationTokenSource();
            var fake=new FakeViettel(n,mode,cancel);
            var probe=new ViettelApiProbe(Tax,root,fake);
            var updates=new Updates();
            using var secret=new SecureString();
            foreach(char c in PasswordMarker)secret.AppendChar(c);
            var (from,to)=mode switch{
                _ when mode.StartsWith("range")=>(new DateOnly(2026,1,1),new DateOnly(2026,12,19)),
                _ when mode.StartsWith("verify")=>(new DateOnly(2026,12,21),new DateOnly(2026,12,21)),
                "oneDay"=>(new DateOnly(2026,12,18),new DateOnly(2026,12,18)),
                _=>(S.From,S.To)
            };
            bool filter=mode is "filters" or "verifyFilter";
            var result=await probe.RunAsync("sim-user",secret,from,to,updates,cancel.Token,filter?1:0,filter?11:1);
            if(mode.StartsWith("verify"))Check(fake.List==2+(n>20?1:0)&&fake.Failed==null,mode+" "+fake.Failed+" "+result.Step);
            if(mode.EndsWith("400")||mode is "field422" or "date200" or "envelope200")
                Check(fake.Calls==2&&fake.List==1&&result is {Stopped:true,Attempts:0,Source:null,Rows.Length:0}
                    &&!Directory.EnumerateFiles(probe.Folder,"*",SearchOption.AllDirectories).Any(),mode+" list stop");
            int windows=mode switch{"rangeEmpty" or "rangeOK" or "rangeRepeat"=>12,"rangeForeign" or "rangeStop" or "rangeCancel"=>2,_=>1};
            if(mode.StartsWith("range"))Check(fake.List==windows,mode+" wrong monthly count "+result.Step);
            Check(fake.Failed==null&&fake.Closed&&fake.Login==1&&fake.Calls==1+fake.List+fake.XmlCount+fake.PdfCount&&
                updates.All.Last().Finished&&result.Finished&&result.Folder==probe.Folder,mode+" contract "+fake.Failed);
            var text=JsonSerializer.Serialize(updates.All);
            Check(!text.Contains(PasswordMarker)&&!text.Contains(TokenMarker),"redaction "+mode);
            Check(!Directory.EnumerateFiles(probe.Folder,"*.part",SearchOption.AllDirectories).Any(),"part cleanup");
            if(mode=="ok"){
                int size=n;
                Check(fake.Calls==size*2+1+Math.Max(1,(n+19)/20)&&fake.XmlCount==size&&fake.PdfCount==size&&result.Pairs==size&&result.Source==n&&
                    result.Skipped==n-size&&!result.Stopped,"counts "+n+" "+result.Step);
                for(int i=0;i<size;i++){
                    var r=result.Rows[i];
                    Check(r.Issued=="13/05/2026"&&r.Reason.Contains("12/05/2026")&&r.Amount=="108 VND","issue and XML dates");
                    Check(probe.CanOpen(r.XmlPath!)&&probe.CanOpen(r.PdfPath!)&&
                        File.ReadAllBytes(r.XmlPath!).SequenceEqual(Xml(R(i+1)))&&File.ReadAllBytes(r.PdfPath!).SequenceEqual(ProbePdf())&&
                        Path.GetFileNameWithoutExtension(r.XmlPath)==Path.GetFileNameWithoutExtension(r.PdfPath),"original files "+i);
                }
                Check(!probe.CanOpen(profile)&&probe.CanOpen(probe.Folder),"folder confinement");
            }
            if(mode is "wrongtax" or "wrongkey" or "twoversions")Check(fake.PdfCount==0&&result.Pairs==0,"no unsafe pair");
            return result;
        }
        foreach(int n in new[]{20,0,7,26,56}){
            var r=await Run(n,"ok");
            if(n==0)Check(r.Step.Contains("Chưa kiểm tra được quyền tải"),"empty period");
        }
        foreach(var (name,term) in new[]{("range400","01/12/2026 – 19/12/2026"),("field400","invoiceType"),("ip400","IP"),("access400","quyền tra cứu"),
            ("data400","quyền tra cứu"),("json400","JSON_PARSE_ERROR"),("bom400","START_DATE_INVALID"),("token400","phiên API"),("envelope200","FROM_BIGGER_DAY_TO_DAY"),
            ("other400","Chưa xác định"),("html400","Chưa xác định"),("invalid400","Chưa xác định"),("large400","Chưa xác định"),
            ("empty400","Chưa xác định"),("field422","pageNum"),("date200","endDate")}){
            var result=await Run(1,name);
            Check(result.Step.Contains("Đã xác thực · getInvoices")&&result.Step.Contains(term)&&
                (!name.EndsWith("400")||result.Step.Contains("HTTP 400"))&&
                (name!="range400"||result.Step.Contains("khoảng ngày"))&&
                (name!="field422"||result.Step.Contains("HTTP 422")),name+" "+result.Step);
        }
        foreach(var name in new[]{"verifyEmpty","verifyGeneric"}){
            var empty=await Run(0,name);
            Check(empty is {Source:0,Total:0,Attempts:0,Stopped:false}&&empty.Note.Contains("getInvoicesAll"),"confirmed empty "+name);
        }
        Check(await Run(21,"verifyPaged") is {Pairs:21,Attempts:42,Stopped:false},"confirmed 21");
        Check(await Run(1,"verifyFilter") is {Pairs:1,Stopped:false},"confirmed filters");
        foreach(var name in new[]{"verifyWrongGroup","verifyWrongTax","verifyDenied","verifyRejected","verifyMalformed","verifyConflict","verifyWarn"}){
            var invalid=await Run(name=="verifyWrongTax"?21:1,name);
            Check(invalid is {Source:null,Attempts:0,Stopped:true,Rows.Length:0},name);
        }
        Check(await Run(21,"laterEmpty") is {Source:null,Attempts:0,Stopped:true,ListRejected:true},"no mixing pages");
        Check((await Run(1,"mixedAccess400")).Step.Contains("quyền"),"mixed error stops");
        Check((await Run(1,"challenge400")).ListRejected,"challenge stops");
        Console.WriteLine("PASS §7.37 same-day check after HTTP 400, no-match, pagination, filters, wrong seller/group, ambiguous, malformed or denied response");
        Check(await Run(1,"oneDay") is {Stopped:false,Pairs:1,Attempts:2},"single day request");
        Check(await Run(1,"filters") is {Pairs:1},"type and adjustment");
        var shortNo=await Run(1,"shortNo");
        Check(shortNo is {Pairs:1,Attempts:2}&&shortNo.Rows[0].Number=="C26TAA1","minimal invoiceNo with padded XML number");
        var timed=JsonSerializer.SerializeToElement(SampleItem(1));
        Check(ApiSample.ReadIssueTime(timed,new(2026,5,13))=="03:00:00"&&
            ApiSample.ReadIssueTime(JsonSerializer.SerializeToElement(new {issueDateStr="2026-12-21T03:20:00Z"}),new(2026,12,21))=="10:20:00"&&
            ApiSample.ReadIssueTime(JsonSerializer.SerializeToElement(new {issueDate="2026-12-21"}),new(2026,12,21))==null,
            "VN time or absent, never infer from date");
        Console.WriteLine("PASS issue clock Vietnam offset, UTC string, missing time");
        var periods=ApiSample.Months(new(2023,12,30),new(2024,3,2)).ToArray();
        Check(periods.Length==4&&periods[0].End==new DateOnly(2024,3,2)&&periods[^1].Start==new DateOnly(2023,12,30)&&
            periods[1].End==new DateOnly(2024,2,29)&&periods.Zip(periods.Skip(1)).All(p=>p.Second.End.AddDays(1)==p.First.Start),"calendar edges");
        var range=await Run(20,"rangeOK");
        Check(range is {Pairs:20,Source:20,Attempts:40,Total:20}&&range.Note.Contains("12 tháng"),"monthly coverage "+range.Step);
        Check(await Run(0,"rangeEmpty") is {Source:0,Stopped:false,Attempts:0},"12 empty months");
        Check(await Run(20,"rangeRepeat") is {Source:20,Pairs:17,Skipped:3},"duplicate/conflict across months");
        foreach(string mode in new[]{"rangeForeign","rangeStop","rangeCancel"})
            Check(await Run(20,mode) is {Stopped:true,Attempts:0,Rows.Length:0},mode);
        Check((await Run(20,"rangeStop")).Step.Contains("START_DATE_INVALID"),"second month rejection");
        Console.WriteLine("PASS v2.55 Accept, date/type/state filters, 353 days split 7+13, 12 empty months, leap day, conflicts, second-month halt, HTTP 400/422/200 redaction, single-day XML + PDF");
        foreach(var bad in new[]{"truncated","repeatPage","unstable"})
            Check(await Run(36,bad) is {Stopped:true,Attempts:0,Rows.Length:0},bad);
        Check(await Run(11,"primaryPlural") is {Pairs:11,Total:11,Stopped:false},"getInvoices returns totalRows, 11 rows");
        Check(await Run(0,"primaryPlural") is {Source:0,Total:0,Stopped:false},"getInvoices plural, explicit zero");
        Check(await Run(21,"primaryPlural") is {Pairs:21,Total:21,Stopped:false},"getInvoices plural pagination");
        Check(await Run(7,"bothTotals") is {Pairs:7,Total:7,Stopped:false},"equal totals");
        Console.WriteLine("PASS getInvoices totalRow or totalRows, primary 11, zero and 21 over two pages, both consistent");
        Check(await Run(40,"noTotal") is {Pairs:40,Total:null},"unknown total with empty last page");
        await AnnualChecks(root);
        await AllGroupsChecks(root);
        await ArchiveChecks(root);
        await LedgerChecks(root);
        var partial=await Run(20,"partial");
        Check(partial is {Pairs:18,Xml:20,Pdf:18,Missing:2}&&partial.Summary.Contains("2 thiếu PDF"),"18/20");
        Console.WriteLine("PASS API 20, 0, 7, 26, 56 multi-page, short invoiceNo, exact bytes, 18/20 partial, original dates, branch");
        var outside=await Run(2,"outside");
        Check(outside is {Pairs:1,Attempts:3}&&outside.Rows[0] is {HasXml:false,HasPdf:false}&&outside.Rows[0].Reason.Contains("ngoài kỳ"),"NLap outside period");
        Check(await Run(1,"issuedLater") is {Pairs:1},"issued later, NLap in period");
        Check(await Run(2,"unavailable") is {Pairs:1,Skipped:1,Attempts:2},"state=1 only if supplied");
        Check(await Run(3,"duplicate") is {Pairs:3,Skipped:1},"duplicate");
        Check(await Run(3,"conflict") is {Pairs:2,Skipped:2},"conflict");
        var reasons=await Run(10,"reasons");
        Check(reasons is {Source:12,Skipped:10,Pairs:2}&&reasons.Issues.Length==10&&
            new[]{"MISSING_SELLER","MISSING_TEMPLATE","TEMPLATE_FORMAT","INVOICE_NO_FORMAT","SERIES_PREFIX_MISMATCH",
               "INVOICE_NUMBER_MISMATCH","STATE_UNAVAILABLE","DUPLICATE","CONFLICT"}.All(code=>reasons.Issues.Any(i=>i.StartsWith(code)))&&
            reasons.Issues.All(i=>i.Contains("trang 1 · dòng ")),"classify every rejected row "+reasons.Note);
        foreach(string mode in new[]{"primaryWarning","primaryWrongTotal","primaryConflict","nestedSuccess","primaryWait","wrongFilter"})
            Check(await Run(1,mode) is {Stopped:true,Attempts:0,OptionalGap:null,Source:null},mode);
        Console.WriteLine("PASS separate row reasons, AA/20E held, leading zeros preserved, wrong totals, filters and nested warnings blocked");
        var twelve=await Run(13,"thirteen");
        Check(twelve is {Source:13,Pairs:12,Skipped:1}&&twelve.Note.Contains("MISSING_TEMPLATE")&&
            twelve.Note.Contains("trang 1 · dòng 13"),"13 source rows, 12 pairs, locate rejection without buyer data");
        Check(await Run(4,"missing") is {Pairs:1,Skipped:3},"missing");
        Check(await Run(21,"foreign") is {Stopped:true,Attempts:0,Rows.Length:0},"foreign");
        Check((await Run(1,"sparse")).Rows[0] is {Amount:"—",Issued:"—",HasXml:true,HasPdf:true},"sparse");
        Check((await Run(1,"array")).Pairs==1,"array");
        Console.WriteLine("PASS API duplicate, conflict, sparse fields, same company, branch mismatch after row 20, byte arrays");
        foreach(var (scenario,term) in new[]{("200error","xác thực"),("otp","bổ sung"),("badtoken","access_token"),("notoken","access_token"),
            ("401","401"),("403","403"),("limited","90"),("redirect","chuyển hướng"),("500","500"),("network","kết nối"),
            ("timeout","thời gian"),("listError","Phiên"),("malformed","invoices"),("expired","Phiên"),
            ("stream","dung lượng"),("chunked","dung lượng"),("wrongtax","MST")}){
            var r=await Run(1,scenario);
            Check(r.Stopped&&r.Step.Contains(term)&&r.Pairs==0,scenario+" "+r.Step);
        }
        Console.WriteLine("PASS API HTTP 200 error, 401/403/429/500, OTP, redirect, timeout, network, token, body limits, no raw errors");
        foreach(var mode in new[]{"wrongkey","twoversions","traversal","nested","dtd","fakepdf","base64","wrongpdf"}){
            var r=await Run(1,mode);
            Check(r.Pairs==0&&r.Rows[0].Reason.Length>0&&!r.Stopped,mode+" "+r.Step);
            if(mode is "fakepdf" or "wrongpdf")Check(r.Xml==1&&r.Pdf==0,"only XML");
            if(mode is "base64" or "traversal" or "nested" or "dtd")Check(r.Xml==0&&r.Pdf==1,"only PDF");
        }
        var free=Files.FreeSpace;
        try{Files.FreeSpace=_=>0;Check((await Run(1,"disk")).Step.Contains("dung lượng"),"space");}
        finally{Files.FreeSpace=free;}
        Check(await Run(3,"cancel") is {Stopped:true,Xml:1,Pdf:0,Attempts:2},"cancel between formats");
        Console.WriteLine("PASS API wrong XML, conflicting versions, ZIP paths/nesting, DTD, Base64, fake PDF, disk full, cancel");
        Check(marker==Files.Sha(File.ReadAllBytes(profile))&&snapshots.All(x=>Snapshot(x.Key)==x.Value)
            &&store.History().Select(x=>x.Id).SequenceEqual(history),"profile and store unchanged");
        foreach(var f in Directory.EnumerateFiles(Path.Combine(root,"ApiTests"),"*",SearchOption.AllDirectories)){
            var content=Encoding.UTF8.GetString(File.ReadAllBytes(f));
            Check(!content.Contains(PasswordMarker)&&!content.Contains(TokenMarker)&&Path.GetExtension(f) is ".pdf" or ".xml","no secrets");
        }
        Check(browser.Page==page&&page.Url==url&&!page.IsClosed,"same web session");
        await browser.Guard(scope,true);
        var after=await web.Collect(scope,new(),null,default);
        Check(store.Check(after).Count(x=>x.Ready&&x.Status=="Đã tải")==20&&Packages.Verify(Folder(store,after))==20,
            "Web still downloads all 20 despite overlapping API keys");
        Check(store.Rows(before.Id).Select(x=>x.Key).SequenceEqual(store.Rows(after.Id).Select(x=>x.Key)),"web after API");
        Console.WriteLine("PASS API Web 20/20 before/after, independent XML and ZIP, unchanged browser, history, profile, store, no persisted secrets");
    }
}
