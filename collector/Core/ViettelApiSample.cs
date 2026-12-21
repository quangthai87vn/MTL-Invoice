using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Collector.ViettelApiClient;

namespace Collector;

internal record ApiInvoice(Row Id,string InvoiceNo,string TemplateCode,DateOnly? Issued,
    string Buyer,string BuyerTax,decimal? Total,string Currency,decimal? Net,decimal? Vat,string Adjustment);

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
    internal int Skipped=>Source-Items.Count;
    internal string Note {get;set;}="";
    internal List<ApiPeriod> Gaps {get;}=[];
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
        Note=string.Join(" · ",new[]{
            Incomplete?"Chưa xác nhận (HTTP 400) · "+string.Join(", ",Gaps):"",
            $"Đã tra {months} tháng · {pages} trang · {Source} dòng",
            missing>0?$"{missing} dòng thiếu MST người bán":"",
            invalid>0?$"{invalid} dòng sai hoặc thiếu mẫu, ký hiệu, số hóa đơn":"",
            unavailable>0?$"{unavailable} hóa đơn chưa khả dụng (state khác 1)":"",
            repeated>0?$"{repeated} dòng trùng":"",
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

    static ApiInvoice? Read(JsonElement item,string tax)
    {
        if(Field(item,"supplierTaxCode")!=tax)return null;
        var code=Field(item,"templateCode");
        var no=Field(item,"invoiceNo");
        var m=Regex.Match(code,@"\A([0-9]{1,3})(?:/[0-9]{1,12})?\z");
        if(!m.Success||!Regex.IsMatch(no,@"\A[a-zA-Z0-9]{7,35}\z"))return null;
        var form=m.Groups[1].Value;
        string series=Field(item,"invoiceSeri").ToUpperInvariant(),num=Field(item,"invoiceNumber");
        string StripForm(string value)=>Regex.IsMatch(value,"^"+form+@"[CK][0-9]{2}[A-Z0-9]{3}$")?value[form.Length..]:value;
        series=StripForm(series);
        if(series==""){
            var joined=Regex.Match(no.ToUpperInvariant(),@"\A(?:"+form+@")?([CK][0-9]{2}[A-Z0-9]{3})([0-9]{1,24})\z");
            if(!joined.Success)return null;
            series=joined.Groups[1].Value;
        }
        // Never split off a variable-length suffix by guessing how many digits belong to the series.
        var prefix=no.StartsWith(series,StringComparison.OrdinalIgnoreCase)?series:form+series;
        if(!no.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return null;
        var digits=no[prefix.Length..];
        if(num!=""&&num.TrimStart('0')!=digits.TrimStart('0'))return null;
        var issued=Issue(item);
        var id=new Row(tax,form,series,digits,issued??default);
        if(!id.Valid)return null;
        string Display(string key,int max){
            var s=Field(item,key);
            return s.Length<=max&&!s.Any(char.IsControl)?s:"";
        }
        var currency=Display("currency",3).ToUpperInvariant();
        decimal? Amount(string key)=>decimal.TryParse(Field(item,key),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?value:null;
        return new(id,no,code,issued,Display("buyerName",400),Display("buyerTaxCode",32),Amount("total"),
            Regex.IsMatch(currency,"^[A-Z]{3}$")?currency:"",Amount("totalBeforeTax"),Amount("taxAmount"),Display("adjustmentType",2));
    }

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
            if(Field(row,"adjustmentType")!=adjustment.ToString(CultureInfo.InvariantCulture)||
               invoiceType!=0&&Field(row,"invoiceType")!=invoiceType.ToString(CultureInfo.InvariantCulture))
                throw new ApiProblem("Không xác nhận được loại hoặc nhóm hóa đơn khi đối chiếu. Chưa tải tệp.",true);
        }
    }

    internal bool AddPage(JsonElement root,string tax,int page)
    {
        // A missing list with no explicit zero is a protocol error, not proof of an empty month.
        var seller=Field(root,"supplierTaxCode");
        if(seller!=""&&seller!=tax)throw new ApiProblem("MST người bán trong phản hồi khác hồ sơ.",true);
        string rawTotal=Field(root,"totalRow");
        if(rawTotal=="")rawTotal=Field(root,"totalRows");
        long? total=long.TryParse(rawTotal,NumberStyles.None,CultureInfo.InvariantCulture,out var count)?count:null;
        if(rawTotal!="" && total==null)throw new ApiProblem("Tổng số dòng không hợp lệ.",true);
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
        received=checked(received+source);
        if(total<received||source==0&&(total>received||page==FirstPage&&total==null))
            throw new ApiProblem("Số dòng trên các trang không khớp tổng API. Chưa xác nhận được kỳ.",true);
        Source=checked(Source+source);
        var current=new HashSet<string>();
        foreach(var row in rows.EnumerateArray()){
            seller=Field(row,"supplierTaxCode");
            if(seller!=""&&seller!=tax)throw new ApiProblem("MST người bán trong danh sách khác hồ sơ. Đã dừng trước khi tải.",true);
            string key=Field(row,"templateCode")+"|"+Field(row,"invoiceNo");
            if(key!="|" && pageKeys.Contains(key))throw new ApiProblem("Viettel trả trùng hóa đơn giữa các trang. Hãy tra lại kỳ.",true);
            if(key!="|")current.Add(key);
            if(seller==""){missing++;continue;}
            if(Read(row,tax) is not { } item){invalid++;continue;}
            if(row.TryGetProperty("state",out var state)&&state.ValueKind!=JsonValueKind.Null&&Field(row,"state")!="1"){
                unavailable++;continue;
            }
            if(unique.TryAdd(item.Id.Key,item))continue;
            var first=unique[item.Id.Key];
            if(first with {InvoiceNo=item.InvoiceNo,Id=first.Id with{Number=item.Id.Number}}!=item)
                conflicts.Add(item.Id.Key);
            else repeated++;
        }
        pageKeys.UnionWith(current);
        bool more=expected.HasValue ? received<expected : source>=PageSize;
        if(more && current.Count==0)throw new ApiProblem("Không có khóa để kiểm tra phân trang. Chưa tải tệp.",true);
        return more;
    }
}
