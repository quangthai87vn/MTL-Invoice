using Microsoft.Playwright;
namespace Collector;

public record Options(bool ListOnly=false,bool Refresh=false,bool NewOnly=false);
public interface IPublisher:IAsyncDisposable
{
    string Company {get;}
    string Provider {get;}
    Task Guard(Scope s,bool choose=false);
    Task<List<string>> Sections(Scope s);
    Task Filter(Scope s,string section,bool switchSection,CancellationToken ct);
    Task<Sheet> ReadPage(Scope s,string source,int page,string last,CancellationToken ct);
    Task<bool> Next();
    Task<Arrival> Download(Scope s,Sheet page,Row[] selection,CancellationToken ct);
    void Bind(Store store,Run run){}
    void Committed(){}
}
public class Workflow(Store store,IPublisher portal,Action<string>? progress=null)
{
    public static string Message(Exception ex)=>ex switch {
        Stop=>ex.Message,OperationCanceledException=>"Đã dừng. Tiến độ đã lưu.",
        PlaywrightException=>"Trình duyệt gián đoạn hoặc giao diện đã đổi. Kiểm tra tab, đăng nhập và thử tiếp tục.",
        IOException=>"Không đọc hoặc ghi được tệp. Kiểm tra dung lượng và quyền truy cập kho.",
        UnauthorizedAccessException=>"Tài khoản Windows không có quyền sử dụng thư mục.",
        Microsoft.Data.Sqlite.SqliteException=>"SQLite gặp lỗi. Kiểm tra dung lượng và quyền ghi rồi mở lại kho.",
        _=>"Chưa thể hoàn tất. Kiểm tra định dạng, phạm vi và trạng thái kết nối."
    };
    public async Task<Run> Collect(Scope s,Options opt,string? previous,CancellationToken ct)
    {
        if(portal.Provider!=s.Provider || s.Mode!="Web")throw new Stop("Chọn đúng nhà cung cấp và mở lại phiên Web.");
        var run=store.Start(s);portal.Bind(store,run);
        try{
            var prior=previous==null?null:store.Get(previous);
            if(prior!=null && !prior.Scope.SamePeriod(s))throw new Stop("Chọn lại đúng hồ sơ và kỳ trước khi thử lại.");
            var sections=await portal.Sections(s);
            var note=portal.Provider=="VIETTEL"?"Phạm vi hóa đơn đã phát hành hiển thị cho đơn vị đang chọn.":sections.Contains("cash")?"Đã duyệt hóa đơn thường và máy tính tiền.":"Chỉ danh sách hiển thị. Không thấy mục HĐ từ máy tính tiền riêng.";
            var expected=new Dictionary<string,Row>();
            var layout=new Dictionary<(string,int),Sheet>();
            var pendingRefresh=new HashSet<string>();
            async Task Walk(int pass){
                var got=new HashSet<string>();int pages=0;
                foreach(var source in sections)
                {
                    await portal.Filter(s,source,sections.Count>1,ct);
                    int raw=0,index=0,total=-1;string last="";
                    var visited=new HashSet<string>();
                    do{
                        ct.ThrowIfCancellationRequested();
                        var page=await portal.ReadPage(s,source,++index,last,ct);
                        if(!visited.Add(page.Fingerprint) || (total!=-1&&total!=page.Total) || page.Raw==0&&page.Total!=0)
                            throw new Stop("Lặp trang, thay đổi tổng hoặc thiếu dòng.");
                        last=page.Fingerprint;total=page.Total;raw+=page.Raw;pages++;
                        if(raw>total || page.Rows.Any(r=>!got.Add(r.Key)))throw new Stop("Trùng khóa hoặc tổng số dòng không khớp.");
                        var pos=(source,index);
                        if(pass==0){
                            layout.Add(pos,page);
                            foreach(var row in page.Rows)expected.Add(row.Key,row);
                            store.Expect(run.Id,page.Rows);
                        }else if(!layout.TryGetValue(pos,out var old)||old.Fingerprint!=page.Fingerprint||old.Total!=page.Total||!old.Rows.SequenceEqual(page.Rows))
                            throw new Stop("Danh sách thay đổi trong kỳ. Tiếp tục để lập lại danh sách.");
                        string stage=pass switch {0=>"Lập danh sách",1=>"Đối chiếu và tải",_=>"Kiểm tra lại"};
                        progress?.Invoke($"{stage} · {(source=="cash"?"Máy tính tiền":"Hóa đơn")} · Trang {index} · {raw}/{total} dòng · {got.Count} khóa");
                        if(pass==1){
                            foreach(var g in page.Rows.GroupBy(x=>(x.Form,x.Series))){
                                var check=store.Check(run,g);
                                var rows=check.Where(e=>opt.Refresh || e.Status=="Thiếu").Select(e=>e.Row);
                                foreach(var chunk in rows.Chunk(page.Limit)){
                                    if(opt.Refresh)pendingRefresh.UnionWith(chunk.Select(r=>r.Key));
                                    await Batch(run,page,chunk,pendingRefresh,ct);
                                }
                            }
                        }
                        if(raw==total){
                            if(await portal.Next())throw new Stop("Còn trang sau tổng hiển thị. Cần đối soát lại.");
                            break;
                        }
                        if(!await portal.Next())throw new Stop("Thiếu nút trang tiếp theo.");
                    }while(true);
                }
                if(pass>0 && (pages!=layout.Count||!got.SetEquals(expected.Keys)))throw new Stop("Thiếu trang hoặc khóa thay đổi.");
            }
            await Walk(0);
            if(prior!=null && store.Rows(prior.Id).Any(r=>!expected.ContainsKey(r.Key)))
                throw new Stop("Danh sách mới thiếu khóa của lần trước. Kiểm tra phạm vi, bắt đầu lượt mới nếu thay đổi là đúng.");
            if(!opt.ListOnly)await Walk(1);
            await Walk(2);
            var checkedRows=store.Check(run);
            var count=checkedRows.Count(e=>e.Status=="Thiếu");
            if(!opt.ListOnly&&s.Provider=="VIETTEL")
                foreach(var row in checkedRows.Where(e=>e.Status=="Thiếu"))
                    store.Log(run.Id,row.Row.Key,"","Chưa nhận được XML từ Viettel · "+row.Issue+". Kiểm tra quyền tải hoặc bổ sung tệp.");
            var state=opt.ListOnly?"Đã lập danh sách":count>0?$"Thiếu {count} XML":"Đã đối chiếu";
            foreach(string k in pendingRefresh)store.Log(run.Id,k,"","Chưa kiểm tra lại được phiên bản.");
            if(pendingRefresh.Count!=0)state="Cần kiểm tra phiên bản";
            store.State(run.Id,state,note+" Đã so tổng dòng từng trang. "+expected.Count+" khóa trong bộ lọc.",pendingRefresh.Count==0);
            if(!opt.ListOnly)Packages.Create(store,run.Id,opt.NewOnly,ct);
            return store.Get(run.Id);
        }
        catch(Exception e){
            store.State(run.Id,"Gián đoạn",Message(e));
            throw;
        }
    }
    async Task Batch(Run run,Sheet page,Row[] rows,HashSet<string> refresh,CancellationToken ct)
    {
        for(int attempt=1;attempt<=3 && rows.Length>0;attempt++){
            if(attempt>1)await Task.Delay(TimeSpan.FromSeconds(1<<(attempt-1)),ct);
            ct.ThrowIfCancellationRequested();
            var id=store.Batch(run.Id,rows,attempt);
            progress?.Invoke($"Trang {page.Page} · {rows[0].Symbol} · Lô {id[..6]} · {rows.Length} hóa đơn · Lượt {attempt}/3");
            var selected=rows.ToDictionary(r=>r.Key);
            var received=new HashSet<string>();
            try{
                var a=await portal.Download(run.Scope,page,rows,ct);
                foreach(var r in rows.Where(r=>a.Failed.Contains(r.Number)))store.Log(run.Id,r.Key,"",run.Scope.Provider+" báo lỗi tải.",attempt);
                int before=store.Receipts(run.Id).Count;
                store.Receive(run,a.Bytes,selected,attempt);
                portal.Committed();
                var receipts=store.Receipts(run.Id);
                foreach(var item in receipts.Take(receipts.Count-before))
                    if(item.Key!=""){received.Add(item.Key);refresh.Remove(item.Key);}
            }catch(Transient){await portal.Guard(run.Scope);}
            catch{store.EndBatch(id,"Gián đoạn");throw;}
            rows=rows.Where(r=>!received.Contains(r.Key)).ToArray();
            store.EndBatch(id,rows.Length==0?"Đã nhận":$"Thiếu {rows.Length}");
            foreach(var r in rows)store.Log(run.Id,r.Key,"","Lô chưa trả XML trùng khớp.",attempt);
        }
    }
}
