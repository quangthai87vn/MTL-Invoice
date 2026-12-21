using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

// Only write protocol metadata. Never serialize request objects, headers, URLs or error messages.
internal sealed class ApiListTrace(bool confirm,ApiPeriod period,int month,int months,int page,int prior,
    int type,int group,bool allowPartial,string mode,bool control=false)
{
    static readonly string Revision=ReadRevision();
    static string ReadRevision(){
        var info=typeof(ApiListTrace).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion??"";
        var hash=Regex.Match(info,@"\+([a-fA-F0-9]{40})(?:\z|\.)");
        return hash.Success?hash.Groups[1].Value:"unknown";
    }
    readonly DateTimeOffset time=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));
    internal int Http;
    internal bool RetryAfter;
    internal string Shape="UNREAD";
    internal string Code="TRANSPORT";
    internal bool CanCheck,CanSplit,NoRecords;
    internal string Decision="STOP";
    internal static string DataShape(JsonElement root)=>
        root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("data",out var data)
            ?"DATA_"+data.ValueKind.ToString().ToUpperInvariant():"NO_DATA_FIELD";

    public override string ToString()=>FormattableString.Invariant(
        $"{time:yyyy-MM-dd HH:mm:ss.fff zzz} | API r5.4.1 | baseSHA={Revision} | {(control?"getListInvoiceDataControl":confirm?"getInvoicesAll":"getInvoices")} | {period.Start:yyyy-MM-dd}..{period.End:yyyy-MM-dd} | month={month}/{months} page={page} provisional={prior} invoiceType={type} adjustmentType={group} HTTP={Http} Retry-After={RetryAfter} data={Shape} class={Code} NoRecords={NoRecords} CanCheckList={CanCheck} CanSplitPeriod={CanSplit} AllowPartial={allowPartial} mode={mode} decision={Decision}");
}
