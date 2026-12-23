using System.Text.Json;
using System.Text.RegularExpressions;

namespace Collector;

public sealed partial class Store {
    // Provider, seller and immutable XML version partition sidecars. No change to XML package eligibility.
    static string SalesFolder(Run run)=>Path.Combine(run.Scope.Provider,run.Scope.Tax,"PDF-local");
    static bool MatchesSale(Entry e,string? text){
        if(!e.Verified||e.XmlDate is not {} day||!Scope.ValidTax(e.BuyerTax))return false;
        return InvoicePdf.Matches(text,JsonSerializer.Serialize(new[]{e.BuyerTax,e.Row.Tax,e.Row.Form,e.Row.Series,e.Number}),day);
    }
    internal string? SalePdf(Run run,Entry e){
        if(run.Scope.Mode=="Api")return ApiPdf(run,e.Row.Key);
        if(e.Row.Tax!=run.Scope.Tax||!e.Verified||!Regex.IsMatch(e.Hash,@"\A[A-F0-9]{64}\z"))return null;
        try{
            var folder=SalesFolder(run);
            if(!Directory.Exists(Full(folder)))return null;
            var candidates=Directory.EnumerateFiles(Full(folder),e.Hash+"-*.pdf").Take(2).ToArray();
            if(candidates.Length!=1)return null;
            var file=Path.GetFileName(candidates[0]);
            var path=Full(Path.Combine(folder,file));
            var bytes=Files.Read(path,InvoicePdf.Max);
            return file==e.Hash+"-"+Files.Sha(bytes)+".pdf"&&Intact(e.Path,e.Hash)&&MatchesSale(e,InvoicePdf.Text(bytes))?path:null;
        }catch(Exception ex) when(ex is Stop or IOException or UnauthorizedAccessException){return null;}
    }
    void SaveSalesPdfs(Run run,IEnumerable<byte[]> parts,CancellationToken ct=default){
        if(run.Scope.Mode=="Api")return;
        var candidates=parts.Where(Files.Pdf).DistinctBy(Files.Sha).Select(b=>(Data:b,Text:InvoicePdf.Text(b))).Where(p=>p.Text!=null).ToArray();
        if(candidates.Length==0)return;
        var entries=Check(run,auditRefresh:false,ct:ct).Where(x=>x.Verified).ToArray();
        foreach(var e in entries){
            ct.ThrowIfCancellationRequested();
            var matches=candidates.Where(p=>MatchesSale(e,p.Text)).ToArray();
            if(matches.Length!=1||entries.Count(other=>MatchesSale(other,matches[0].Text))!=1)continue;
            var bytes=matches[0].Data;
            var rel=Path.Combine(SalesFolder(run),e.Hash+"-"+Files.Sha(bytes)+".pdf");
            if(!File.Exists(Full(rel)))Files.Atomic(Full(rel),bytes);
        }
    }
}
