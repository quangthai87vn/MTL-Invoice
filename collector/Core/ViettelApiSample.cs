using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Collector.ViettelApiClient;

namespace Collector;

internal record ApiInvoice(Row Id,string InvoiceNo,string TemplateCode,DateOnly? Issued,
    string Buyer,string BuyerTax,decimal? Total,string Currency,decimal? Net,decimal? Vat,string Adjustment)
{
    public string? IssueTime {get;init;}
}

// Validate the entire list before saving any customer information.
internal sealed class ApiSample
{
    readonly Dictionary<string,ApiInvoice> unique=new();
    readonly HashSet<string> conflicts=[];
    int missing,invalid,repeated,unavailable,pages,received;
    long? expected;
    readonly HashSet<string> pageKeys=[];
    internal int Source {get;private set;}
    internal long? Total {get;private set;}=0;
    internal List<ApiInvoice> Items {get;private set;}=[];
    // Selection is narrowed later for 20-invoice trials and single-key repairs.
    internal int Skipped {get;private set;}
    readonly Dictionary<string,string> firstPosition=[];
    internal List<string> Issues {get;}=[];
    internal string Note {get;set;}="";
    internal List<ApiPeriod> Gaps {get;}=[];
    internal bool OnlyNoRecords {get;set;}=true;
    internal bool MatchedNumbered {get;set;}
    internal int ControlWithoutNumber {get;private set;}
    internal bool OnlyUnnumbered=>Skipped==Issues.Count&&Issues.All(i=>i.StartsWith("NEGATIVE_NUMBER_NO_SUFFIX ",StringComparison.Ordinal));
    internal bool Incomplete=>Gaps.Count!=0;
    internal void Unconfirmed(ApiPeriod period){
        // Queries run newest first. Merge adjacent failures for a readable history.
        if(Gaps.Count>0&&period.End.DayNumber+1==Gaps[^1].Start.DayNumber)
            Gaps[^1]=new(period.Start,Gaps[^1].End);
        else Gaps.Add(period);
    }

    internal static int MonthCount(DateOnly from,DateOnly to)=>(to.Year-from.Year)*12+to.Month-from.Month+1;
    internal static IEnumerable<(DateOnly Start,DateOnly End)> Months(DateOnly from,DateOnly to)
    {
        while(to>=from){
            var start=new DateOnly(to.Year,to.Month,1);
            yield return (start<from?from:start,to);
            if(start<=from)yield break;
            to=start.AddDays(-1);
        }
    }

    internal void Complete(int months)
    {
        Items=unique.Values.Where(i=>!conflicts.Contains(i.Id.Key)).ToList();
        Skipped=Source-Items.Count;
        if(Skipped!=Issues.Count)throw new ApiProblem("Số dòng loại không khớp danh sách.",true);
        Note=string.Join(" · ",new[]{
            Incomplete?"Chưa xác nhận (HTTP 400) · "+string.Join(", ",Gaps):"",
            $"Đã tra {months} tháng · {pages} trang · {Source} dòng",
            missing>0?$"{missing} dòng thiếu MST người bán":"",
            Issues.Any(i=>i.StartsWith("NEGATIVE_NUMBER_NO_SUFFIX "))?"Số âm, chỉ có ký hiệu nên không thể yêu cầu tệp":"",
            invalid>0?$"{invalid} dòng sai hoặc thiếu mẫu, ký hiệu, số hóa đơn":"",
            unavailable>0?$"{unavailable} hóa đơn chưa khả dụng (state khác 1)":"",
            repeated>0?$"{repeated} dòng trùng":"",
            Issues.Count>0?string.Join(" · ",Issues.GroupBy(i=>i.Split(' ')[0]).Select(g=>$"{g.Key} × {g.Count()}")):"",
            Issues.Count>0?Issues[0]:"",
            conflicts.Count>0?$"{conflicts.Count} khóa xung đột, loại cả nhóm":"",
        }.Where(s=>s!=""));
    }


    static DateOnly? Issue(JsonElement item)
    {
        var raw=Field(item,"issueDate");
        if(long.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out long millis)){
            try{return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(millis).ToOffset(TimeSpan.FromHours(7)).DateTime);}
            catch(ArgumentOutOfRangeException){return null;}
        }
        foreach(string value in new[]{raw,Field(item,"issueDateStr")}){
            if(DateOnly.TryParseExact(value.Split('T',' ')[0],["yyyy-MM-dd","dd/MM/yyyy"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var d))return d;
        }
        return null;
    }

    // Preserve the source time in Viet Nam. Do not use the XML signing time.
    internal static string? ReadIssueTime(JsonElement item,DateOnly? day)
    {
        if(day==null)return null;
        var raw=Field(item,"issueDate");
        if(long.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out long millis)){
            try{
                var t=DateTimeOffset.FromUnixTimeMilliseconds(millis).ToOffset(TimeSpan.FromHours(7));
                if(DateOnly.FromDateTime(t.DateTime)==day&&t.TimeOfDay!=TimeSpan.Zero)
                    return t.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            }catch(ArgumentOutOfRangeException){return null;}
        }
        foreach(var value in new[]{raw,Field(item,"issueDateStr")}){
            if(Regex.IsMatch(value,@"T\d\d:\d\d:\d\d(?:\.\d+)?(?:Z|[+-]\d\d:\d\d)$")&&
                DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out var iso)){
                var local=iso.ToOffset(TimeSpan.FromHours(7));
                if(DateOnly.FromDateTime(local.DateTime)==day&&local.TimeOfDay!=TimeSpan.Zero)
                    return local.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            }
            if(DateTime.TryParseExact(value,["yyyy-MM-dd HH:mm:ss","dd/MM/yyyy HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss"],
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var dt)&&DateOnly.FromDateTime(dt)==day&&dt.TimeOfDay!=TimeSpan.Zero)
                return dt.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
        }
        return null;
    }

    static ApiInvoice? Read(JsonElement item,string tax,out string reason)
    {
        reason="SELLER";
        if(Field(item,"supplierTaxCode")!=tax)return null;
        var code=Field(item,"templateCode");
        var no=Field(item,"invoiceNo");
        var m=Regex.Match(code,@"\A([0-9]{1,3})(?:/[0-9]{1,12})?\z");
        reason=code==""?"MISSING_TEMPLATE":!m.Success?"TEMPLATE_FORMAT":no==""?"MISSING_INVOICE_NO":"INVOICE_NO_FORMAT";
        if(m.Success&&no.Length>0&&no==Field(item,"invoiceSeri")&&Regex.IsMatch(Field(item,"invoiceNumber"),@"\A-[0-9]+\z")){
            reason="NEGATIVE_NUMBER_NO_SUFFIX";return null;
        }
        if(!m.Success||!Regex.IsMatch(no,@"\A[a-zA-Z0-9]{7,35}\z"))return null;
        var form=m.Groups[1].Value;
        string series=Field(item,"invoiceSeri").ToUpperInvariant(),num=Field(item,"invoiceNumber");
        string StripForm(string value)=>Regex.IsMatch(value,"^"+form+@"[CK][0-9]{2}[A-Z0-9]{3}$")?value[form.Length..]:value;
        series=StripForm(series);
        if(series==""){
            var joined=Regex.Match(no.ToUpperInvariant(),@"\A(?:"+form+@")?([CK][0-9]{2}[A-Z0-9]{3})([0-9]{1,24})\z");
            reason="SERIES_MISSING_OR_AMBIGUOUS";
            if(!joined.Success)return null;
            series=joined.Groups[1].Value;
        }
        // Never split off a variable-length suffix by guessing how many digits belong to the series.
        var prefix=no.StartsWith(series,StringComparison.OrdinalIgnoreCase)?series:form+series;
        reason="SERIES_PREFIX_MISMATCH";
        if(!no.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return null;
        var digits=no[prefix.Length..];
        reason="INVOICE_NUMBER_MISMATCH";
        if(num!=""&&num.TrimStart('0')!=digits.TrimStart('0'))return null;
        var issued=Issue(item);
        var id=new Row(tax,form,series,digits,issued??default);
        reason="INVALID_ROW_KEY";
        if(!id.Valid)return null;
        string Display(string key,int max){
            var s=Field(item,key);
            return s.Length<=max&&!s.Any(char.IsControl)?s:"";
        }
        var currency=Display("currency",3).ToUpperInvariant();
        decimal? Amount(string key)=>decimal.TryParse(Field(item,key),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?value:null;
        return new(id,no,code,issued,Display("buyerName",400),Display("buyerTaxCode",32),Amount("total"),
            Regex.IsMatch(currency,"^[A-Z]{3}$")?currency:"",Amount("totalBeforeTax"),Amount("taxAmount"),Display("adjustmentType",2)){IssueTime=ReadIssueTime(item,issued)};
    }

    static bool GroupMatches(string value,int group)=>group==0
        ? value is "1" or "3" or "5" or "7" or "9" or "11"
        : value==group.ToString(CultureInfo.InvariantCulture);

    internal static void CheckConfirmation(JsonElement root,string tax,int invoiceType,int adjustment)
    {
        // §7.37 returns totalRows, while §7.7 uses totalRow. Require a
        // definite total and a consistent filter before accepting an alternative list.
        if(Field(root,"message").ToUpperInvariant() is not ("" or "OK" or "SUCCESS" or "THÀNH CÔNG")||
            Field(root,"status") is not ("" or "200")||Field(root,"code") is not ("" or "200" or "OK" or "SUCCESS"))
            throw new ApiProblem("Phản hồi đối chiếu có cảnh báo. Chưa xác nhận được kỳ.",true);
        var totalRaw=Field(root,"totalRows");
        if(!int.TryParse(totalRaw,NumberStyles.None,CultureInfo.InvariantCulture,out var total)||
            (root.TryGetProperty("totalRow",out _)&&Field(root,"totalRow")!=totalRaw)||
            !root.TryGetProperty("invoices",out var items)||
            !(items.ValueKind==JsonValueKind.Array||items.ValueKind==JsonValueKind.Null&&total==0))
            throw new ApiProblem("Thiếu tổng hoặc danh sách đối chiếu. Chưa xác nhận được kỳ.",true);
        if(items.ValueKind==JsonValueKind.Null)return;
        foreach(var row in items.EnumerateArray()){
            if(Field(row,"supplierTaxCode")!=tax)
                throw new ApiProblem("MST người bán trong danh sách đối chiếu không khớp.",true);
            if(!GroupMatches(Field(row,"adjustmentType"),adjustment)||
               invoiceType!=0&&Field(row,"invoiceType")!=invoiceType.ToString(CultureInfo.InvariantCulture))
                throw new ApiProblem("Không xác nhận được loại hoặc nhóm hóa đơn khi đối chiếu. Chưa tải tệp.",true);
        }
    }

    // Compare eligible keys only. A successful control report does not turn a rejected
    // monthly request into an empty list or certify rows without an invoice number.
    internal string Reconcile(JsonElement root,string tax,ApiPeriod period,CancellationToken ct){
        CheckConfirmation(root,tax,0,0);
        if(Field(root,"supplierTaxCode") is {Length:>0} seller&&seller!=tax)
            throw new ApiProblem("MST của báo cáo đối soát khác hồ sơ.");
        var rows=root.GetProperty("invoices");
        if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()!=int.Parse(Field(root,"totalRows"),CultureInfo.InvariantCulture))
            throw new ApiProblem("Tổng dòng đối soát không khớp.");
        var found=new HashSet<string>();
        var selected=Items.ToDictionary(i=>i.Id.Key);
        int negative=0,other=0,different=0;
        foreach(var row in rows.EnumerateArray()){
            ct.ThrowIfCancellationRequested();
            var item=Read(row,tax,out var reason);
            if(reason=="NEGATIVE_NUMBER_NO_SUFFIX"&&Field(row,"state") is "0" or "1"){negative++;continue;}
            if(item?.Issued is not {} issued||!period.Contains(issued)||Field(row,"state")!="1"||!found.Add(item.Id.Key)){
                other++;continue;
            }
            if(selected.TryGetValue(item.Id.Key,out var listed)&&
               (listed.TemplateCode!=item.TemplateCode||listed.Adjustment!=item.Adjustment||
                listed.Issued!=issued||listed.Total==null||listed.Total!=item.Total||
                listed.Currency==""||listed.Currency!=item.Currency))different++;
        }
        int common=found.Count(selected.ContainsKey);
        ControlWithoutNumber=negative;
        MatchedNumbered=Incomplete&&OnlyNoRecords&&OnlyUnnumbered&&other==0&&different==0&&
            negative>=Skipped&&common>0&&common==selected.Count&&common==found.Count;
        return $"Đối soát riêng toàn kỳ · {rows.GetArrayLength()} dòng · {common}/{selected.Count} khóa trùng với lượt tải"+
            $" · {found.Count-common} khóa khác cần tra · {negative} dòng số âm · {other} dòng khác cần kiểm tra"+(different>0?$" · {different} dòng lệch thông tin":"");
    }

    internal bool AddPage(JsonElement root,string tax,int page,ApiPeriod? period=null,bool confirm=false,int invoiceType=0,int adjustment=1)
    {
        // A missing list with no explicit zero is a protocol error, not proof of an empty month.
        var seller=Field(root,"supplierTaxCode");
        if(seller!=""&&seller!=tax)throw new ApiProblem("MST người bán trong phản hồi khác hồ sơ.",true);
        void CheckFilter(JsonElement node){
            if(invoiceType!=0&&Field(node,"invoiceType") is {Length:>0} kind&&kind!=invoiceType.ToString(CultureInfo.InvariantCulture)||
                Field(node,"adjustmentType") is {Length:>0} group&&!GroupMatches(group,adjustment))
                throw new ApiProblem("Loại hoặc nhóm hóa đơn khác bộ lọc. Chưa tải tệp.",true);
        }
        CheckFilter(root);
        // §7.7 documents totalRow. The live service also emits totalRows for getInvoices.
        // Check every supplied count before choosing an alias. §7.37 still requires totalRows.
        long? Count(string name){
            if(!root.TryGetProperty(name,out var field))return null;
            if(field.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)||
                !long.TryParse(Field(root,name),NumberStyles.None,CultureInfo.InvariantCulture,out long value))
                throw new ApiProblem("Tổng số dòng không hợp lệ.",true);
            return value;
        }
        var singular=Count("totalRow");
        var plural=Count("totalRows");
        if(confirm&&plural==null||singular!=null&&plural!=null&&singular!=plural)
            throw new ApiProblem("Thiếu tổng đối chiếu hoặc hai tổng dòng không khớp.",true);
        long? total=singular??plural;
        if(page==FirstPage){
            received=0;expected=total;pageKeys.Clear();
            if(total>long.MaxValue-Total)throw new ApiProblem("Tổng số dòng quá lớn.",true);
            Total+=total;
        }
        if(total!=expected)throw new ApiProblem("Tổng số dòng thay đổi giữa các trang. Vui lòng tra lại.",true);
        pages++;
        if(!root.TryGetProperty("invoices",out var rows)||rows.ValueKind!=JsonValueKind.Array){
            if(total==0&&rows.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)return false;
            throw new ApiProblem("Thiếu danh sách invoices hoặc sai định dạng.",true);
        }
        int source=rows.GetArrayLength();
        if(source>PageSize)throw new ApiProblem("Số dòng trả về vượt kích thước trang.",true);
        received=checked(received+source);
        if(total<received||source==0&&(total>received||page==FirstPage&&total==null))
            throw new ApiProblem("Số dòng trên các trang không khớp tổng API. Chưa xác nhận được kỳ.",true);
        Source=checked(Source+source);
        var current=new HashSet<string>();
        int position=0;
        foreach(var row in rows.EnumerateArray()){
            position++;
            string At()=> $"{period} · trang {page} · dòng {position}";
            if(row.ValueKind!=JsonValueKind.Object)throw new ApiProblem("Dòng danh sách không đúng định dạng.",true);
            CheckFilter(row);
            seller=Field(row,"supplierTaxCode");
            if(seller!=""&&seller!=tax)throw new ApiProblem("MST người bán trong danh sách khác hồ sơ. Đã dừng trước khi tải.",true);
            string key=Field(row,"templateCode")+"|"+Field(row,"invoiceNo");
            if(seller==""){missing++;Issues.Add("MISSING_SELLER · "+At());continue;}
            if(Read(row,tax,out var reason) is not { } item){
                invalid++;
                Issues.Add(reason+" · "+At());
                continue;
            }
            if(pageKeys.Contains(key))throw new ApiProblem("Viettel trả trùng hóa đơn giữa các trang. Hãy tra lại kỳ.",true);
            current.Add(key);
            if(row.TryGetProperty("state",out var state)&&state.ValueKind!=JsonValueKind.Null&&Field(row,"state")!="1"){
                unavailable++;Issues.Add("STATE_UNAVAILABLE · "+At());continue;
            }
            if(unique.TryAdd(item.Id.Key,item)){firstPosition[item.Id.Key]=At();continue;}
            var first=unique[item.Id.Key];
            if(conflicts.Contains(item.Id.Key)||first with {InvoiceNo=item.InvoiceNo,IssueTime=item.IssueTime,Id=first.Id with{Number=item.Id.Number}}!=item){
                if(conflicts.Add(item.Id.Key))Issues.Add("CONFLICT · "+firstPosition[item.Id.Key]);
                Issues.Add("CONFLICT · "+At());
            }else{
                repeated++;Issues.Add("DUPLICATE · "+At());
            }
        }
        pageKeys.UnionWith(current);
        bool more=expected.HasValue ? received<expected : source>=PageSize;
        if(more && current.Count==0)throw new ApiProblem("Không có khóa để kiểm tra phân trang. Chưa tải tệp.",true);
        return more;
    }
}
