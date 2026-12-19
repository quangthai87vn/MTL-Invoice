using System.Text.Json;
namespace Collector;

public record Counts(int? Expected,int New,int Existing,int Missing,int Outside,int Conflict,int Review,int Repeated,int Extras);
public record Comparison(string Currency,string Field,int Compared,decimal Statement,decimal Xml,int Changed);
public sealed partial class Store
{
    public Counts CountRun(Run run,List<Entry> entries){
        var sources=Receipts(run.Id);
        bool Outside(Receipt r)=>r.Key=="" && r.Reason.StartsWith("Không khớp danh sách");
        return new(run.Complete?entries.Count:null,entries.Count(e=>e.Status=="Đã tải"),entries.Count(e=>e.Status=="Đã có"),
            run.State=="Đã lập danh sách"?0:entries.Count(e=>e.Status=="Thiếu"&&e.Hash==""),sources.Count(Outside),entries.Count(e=>e.Status=="Xung đột"),
            entries.Count(e=>e.Status=="Cần kiểm tra"||e.Status=="Thiếu"&&e.Hash!="")+sources.Count(r=>r.Key==""&&!Outside(r)&&!IsExtra(r)),
            sources.Count(r=>r.Reason=="Trùng SHA-256"),sources.Count(r=>IsExtra(r)&&r.Reason!="Gói gốc có tệp kèm"));
    }
    public Dictionary<string,Counts> Snapshots()=>Query("SELECT run,selection FROM batches WHERE state='SUMMARY'",
        r=>(Run:r.GetString(0),Counts:JsonSerializer.Deserialize<Counts>(r.GetString(1))!)).ToDictionary(r=>r.Run,r=>r.Counts);
    void Snapshot(string id)
    {
        var run=Get(id);
        Exec("INSERT OR REPLACE INTO batches VALUES($0,$1,$2,0,'SUMMARY')",id,"summary-"+id,Json(CountRun(run,Check(run))));
    }
    // Compare like-for-like fields only. Missing values, mixed currencies and conflicts never count as zero.
    public static List<Comparison> Totals(IEnumerable<Entry> rows){
        var result=new List<Comparison>();
        foreach(var group in rows.Where(e=>e.Amounts!=null&&e.Currency!=""&&e.Row.Listed?.Currency==e.Currency).GroupBy(e=>e.Currency)){
            void Add(string label,Func<Money,decimal?> read){
                var pairs=group.Select(e=>(a:read(e.Row.Listed!),b:read(e.Amounts!))).Where(p=>p.a!=null&&p.b!=null).ToList();
                if(pairs.Count>0)result.Add(new(group.Key,label,pairs.Count,pairs.Sum(p=>p.a!.Value),pairs.Sum(p=>p.b!.Value),pairs.Count(p=>p.a!=p.b)));
            }
            Add("Trước thuế",m=>m.Net);Add("GTGT",m=>m.Vat);Add("Thanh toán",m=>m.Paid);
        }
        return result;
    }
}
