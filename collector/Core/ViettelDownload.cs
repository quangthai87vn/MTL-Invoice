using Microsoft.Playwright;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace Collector;

public sealed partial class Viettel
{
    // Issued invoices have a separate seller block. During this dialog the list
    // may be aria-hidden, so the ordinary page guard is only valid before/after.
    static object IssuedIdentity(Scope s,Row row)=>new{
        tax=s.Tax,company=s.Company,form=row.Form,series=row.Series,number=row.Number
    };
    async Task<string> IssuedState(object identity){
        var state=await Read<string>("issuedDetail",true,identity);
        return state switch {
            "stop"=>throw new Stop("Viettel yêu cầu xác thực hoặc hạn chế truy cập. Kiểm tra lại phiên đăng nhập."),
            "supplier"=>throw new Stop("Nhà cung cấp phía sau chi tiết Viettel đã thay đổi hoặc không khớp hồ sơ."),
            "seller"=>throw new Stop("Tên hoặc MST bên bán trong chi tiết Viettel không khớp hồ sơ. Đã dừng tải."),
            "key"=>throw new Stop("Mẫu số, ký hiệu, số hóa đơn hoặc ngày lập trong chi tiết Viettel không hợp lệ hoặc sai dòng."),
            "ambiguous"=>throw new Stop("Có nhiều cửa sổ hoặc bản thể hiện. Đóng chi tiết và kiểm tra lại danh sách Viettel."),
            _=>state
        };
    }
    async Task WaitIssued(object identity,bool needXml,CancellationToken ct){
        string state="";
        for(int i=0;i<(testing?30:80);i++){
            await Task.Delay(testing?20:250,ct);
            state=await IssuedState(identity);
            if(state=="ready"&&(!needXml||await Has("issuedXml",true,identity)))return;
        }
        throw new Stop(state switch {
            "missingSeller"=>"Chưa đọc được duy nhất tên và MST tại mục Đơn vị bán hàng trong chi tiết Viettel.",
            "missingKey"=>"Chưa đọc đủ ký hiệu, số hóa đơn và ngày lập trong chi tiết Viettel.",
            "ready"=>"Không xác định được duy nhất nút Tải XML trong chi tiết Viettel.",
            _=>"Viettel chưa hiển thị đầy đủ chi tiết. Đóng cửa sổ chi tiết rồi nhấn Tiếp tục."
        });
    }
    async Task ReturnToList(Scope s,object identity,CancellationToken ct){
        // Some versions close the dialog automatically on download.
        var state=await IssuedState(identity);
        if(state=="ready")await Click("issuedClose",true,identity);
        else if(state!="closed")throw new Stop("Chi tiết Viettel thay đổi khi đang đọc. Kiểm tra lại hóa đơn.");
        for(int i=0;i<(testing?32:100);i++){
            await Task.Delay(testing?20:200,ct);
            if(await Read<bool>("listRestored")){await VerifyRange(s);return;}
        }
        await Guard(s);
        throw new Stop("Danh sách chưa hiện lại sau khi xem chi tiết. Đóng chi tiết và nhấn Tiếp tục.");
    }
    async Task<Arrival> DownloadIssued(Scope s,Sheet page,Row row,Item item,CancellationToken ct){
        var identity=IssuedIdentity(s,row);
        ct.ThrowIfCancellationRequested();
        if(!row.Publication||!s.Includes(row)||await Read<bool>("dialog")||!await Click("detail",arg:item.key,optional:true))
            throw new Stop("Chưa xác định duy nhất nút xem chi tiết trên dòng hóa đơn đã phát hành.");
        await WaitIssued(identity,true,ct);
        var channel=Channel.CreateBounded<IDownload>(10);
        downloads=channel;
        ct.ThrowIfCancellationRequested();
        await Click("issuedXml",true,identity);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(testing?2:65));
        byte[]? pdf=null,bytes=null;
        try{
            while(bytes==null){
                var next=channel.Reader.ReadAsync(limit.Token).AsTask();
                while(!next.IsCompleted){
                    if(await Task.WhenAny(next,Task.Delay(testing?30:500,limit.Token))==next)break;
                    limit.Token.ThrowIfCancellationRequested();
                    await IssuedState(identity);
                }
                var path=await (await next).PathAsync().WaitAsync(limit.Token);
                if(path==null)break;
                var data=Files.Read(path);
                if(Files.Pdf(data))pdf=data;else bytes=data;
            }
        }catch(Exception e)when(!ct.IsCancellationRequested&&e is OperationCanceledException or PlaywrightException){
            // Only retry a failed transfer after restoring and checking the same page.
        }
        downloads=null;
        await ReturnToList(s,identity,ct);
        var after=await Parse(s,ct:ct);
        if(after.Signature!=page.Fingerprint||after.Table.total!=page.Total||after.Table.start!=page.Start)
            throw new Stop("Danh sách Viettel thay đổi sau khi tải. Kiểm tra lại phạm vi.");
        if(pdf!=null)db.Hold(run,pdf,"PDF đính kèm");
        if(bytes==null)throw new Transient();
        return new(bytes,[]);
    }
    async Task Choose(Scope s,Parsed data,Row[] rows,bool panel)
    {
        if(rows.Length>data.Table.limit)throw new Stop("Lô vượt giới hạn hiện tại của Viettel.");
        if(data.Table.list.Any(i=>i.@checked)){
            if(data.Table.list.Count(i=>i.@checked)!=data.Map.Values.Count(v=>v.item.@checked))throw new Stop("Đang chọn dòng ngoài phạm vi.");
            foreach(var v in data.Map.Values.Where(v=>v.item.@checked))await Click("box",panel,v.item.key);
        }
        if(await Read<int>("chosen",panel)>0)throw new Stop("Còn đánh dấu ngoài trang. Bỏ chọn trước khi tiếp tục.");
        foreach(var row in rows){
            if(!data.Map.TryGetValue(row.Key,out var match)||match.row.Date!=row.Date||!match.item.box)
                throw new Stop("Không xác nhận được dòng trong bảng tải Viettel.");
            await Click("box",panel,match.item.key);
        }
        var b=await Parse(s,panel);
        int selected=await Read<int>("chosen",panel);
        if(b.Signature!=data.Signature||b.Table.total!=data.Table.total||
            b.Table.list.Count(i=>i.@checked)!=rows.Length || selected!=rows.Length ||
            !rows.Select(r=>r.Key).ToHashSet().SetEquals(b.Map.Values.Where(v=>v.item.@checked).Select(v=>v.row.Key)))
            throw new Stop("Số dòng hoặc danh sách đã chọn khác lô Viettel.");
    }
    async Task<string> FileType(bool panel,bool zip)
    {
        if(!await Has("field",panel,"file"))return "";
        var picked=zip?"ZIP":"XML";
        await Set("file",picked,panel);
        if(!(await Filters(panel))["file"].Equals(picked,StringComparison.OrdinalIgnoreCase))throw new Stop("Không xác minh loại tệp XML/ZIP.");
        return picked;
    }
    async Task<bool> Panel(Scope s,Parsed data,Row[] rows,CancellationToken ct)
    {
        bool detail=rows.Length==1 && await Has("detail",arg:data.Map[rows[0].Key].item.key);
        if(!detail && await Read<bool>("compact"))throw new Stop("Chưa xác định duy nhất nút xem chi tiết. Mở chi tiết và bổ sung XML từ máy.");
        if(!detail && await Read<bool>("selectionAction")&&rows.All(r=>data.Map[r.Key].item.box)){
            var type=await FileType(false,false);
            await Choose(s,data,rows,false);
            if(type!=""&&(await Filters())["file"].ToUpperInvariant()!=type)throw new Stop("Loại tệp đã bị thay đổi.");
            if(type==""&&!await ExplicitXml(false))throw new Stop("Nút tải chưa xác định XML. Chọn loại tệp XML hoặc dùng Tệp trên máy.");
            return false;
        }
        var row=rows.Single();
        if(detail && await Click("detail",arg:data.Map[row.Key].item.key)){
            var identity=new{number=row.Number,series=row.Series,form=row.Form,day=row.Day,tax=s.Tax,publication=row.Publication};
            await Stable(s,ct);
            if(await Read<bool>("dialog")&&await ExplicitXml(true)&&
                await Read<bool>("detailIdentity",true,identity))return true;
            throw new Stop("Không xác minh được định danh trong chi tiết hóa đơn. Kiểm tra MST, ký hiệu, số và ngày lập.");
        }
        if(!await Has("multi")&&!await Has("archive")){
            if(await Click("utilities",optional:true))await Stable(s,ct);
            if(!await Has("multi")&&!await Has("archive")&&await Click("manage",optional:true))await Stable(s,ct);
        }
        bool zip=!await Click("multi",optional:true);
        if(zip)await Click("archive");
        await Stable(s,ct);
        if(!await Read<bool>("dialog"))throw new Stop("Kiểm tra hộp thoại tải nhiều hóa đơn hoặc Lưu trữ.");
        await Set("form",row.Form,true);await Set("series",row.Series,true);
        if(await FileType(true,zip)=="")throw new Stop("Cần xác định loại tệp trước khi tải.");
        bool range=await Has("field",true,"low");
        if(range){
            await Set("low",row.Number,true);await Set("high",row.Number,true);
        }else{
            await Set("from",row.Day,true);await Set("to",row.Day,true);
        }
        async Task Verify()
        {
            var f=await Filters(true);
            if(f["tax"]!=""&&f["tax"]!=s.Tax || f["form"]!=row.Form || f["series"]!=row.Series ||
                !f["file"].Equals(zip?"ZIP":"XML",StringComparison.OrdinalIgnoreCase)||
                (range?f["low"]!=row.Number||f["high"]!=row.Number:Date(f["from"])!=row.Date||Date(f["to"])!=row.Date))
                throw new Stop("Phạm vi xuất Viettel không khớp danh sách kỳ vọng.");
        }
        await Guard(s);await Verify();
        // A ZIP-only dialog may export immediately. Never send an unreviewed date range.
        if(zip && range && !await Has("search",true) && await Has("download",true)){
            if((await Filters(true))["tax"]!=s.Tax)throw new Stop("Chưa xác minh MST trong Lưu trữ.");
            return true;
        }
        await Click("search",true);await Stable(s,ct);await Verify();
        var list=await Parse(s,true);
        await Choose(s,list,rows,true);await Verify();
        return true;
    }
    async Task<bool> ExplicitXml(bool modal)
    {
        await using var button=await Find("download",modal);
        return button!=null && await button.EvaluateAsync<bool>("e=>/XML/i.test(e.getAttribute('aria-label')||e.title||e.innerText)");
    }
    public async Task<Arrival> Download(Scope s,Sheet page,Row[] selection,CancellationToken ct)
    {
        if(Interlocked.Exchange(ref loading,1)!=0)throw new Stop("Đã có yêu cầu đang chạy.");
        try{
            if(selection.Length==0||selection.Length>page.Limit||selection.Select(r=>r.Symbol).Distinct().Count()!=1)
                throw new Stop("Lô không hợp lệ.");
            var data=await Parse(s);
            if(data.Signature!=page.Fingerprint||page.Total!=data.Table.total||
                selection.Any(r=>!data.Map.TryGetValue(r.Key,out var match)||match.row!=(r with {Web=r.Web==null?null:r.Web with {Page=0}})))throw new Stop("Danh sách thay đổi trước khi tải.");
            var keys=selection.Select(x=>x.Key).Order().ToArray();
            var pending=db.Waiting(s.Tax).Where(p=>p.Keys.Intersect(keys).Any()).ToArray();
            var row=selection[0];
            string origin=Files.Sha(System.Text.Encoding.UTF8.GetBytes(domain.OriginalString));
            bool panel=false;
            Pending? job=pending.FirstOrDefault();
            if(job!=null&&(pending.Length!=1||!job.Keys.SequenceEqual(keys)||job.Origin!=origin||job.From!=s.From||job.To!=s.To||
                job.Form!=row.Form||job.Series!=row.Series||job.Request==""))
                throw new Stop("Có tác vụ cũ chưa khớp phạm vi. Không gửi lại. Chọn đúng tệp từ lịch sử offline và bổ sung trên máy.");
            if(ByPublication&&job==null){
                if(selection.Length!=1)throw new Stop("Mỗi chi tiết Viettel chỉ tải một hóa đơn.");
                return await DownloadIssued(s,page,row,data.Map[row.Key].item,ct);
            }
            var channel=Channel.CreateBounded<IDownload>(10);
            if(job==null){
                panel=await Panel(s,data,selection,ct);
                await Guard(s);ct.ThrowIfCancellationRequested();
                var old=await Read<string>("request");
                bool offline=!await Has("download",panel)&&await Has("offline",panel);
                if(offline){
                    job=new(Guid.NewGuid().ToString("N"),s.Tax,origin,s.From,s.To,row.Form,row.Series,keys,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),"");
                    db.Track(run.Id,job);
                }
                downloads=channel;
                await Click(offline?"offline":"download",panel);
                for(int i=0;i<(testing?8:20)&&!channel.Reader.TryPeek(out _);i++){
                    await Task.Delay(testing?35:300,ct);await Guard(s);
                    var request=await Read<string>("request");
                    if(request==""||request==old&&request!="?")continue;
                    job??=new(Guid.NewGuid().ToString("N"),s.Tax,origin,s.From,s.To,row.Form,row.Series,keys,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),"");
                    job=job with{Request=request=="?"?"":request};
                    db.Track(run.Id,job);break;
                }
                if(panel && job!=null && await Read<bool>("dialog")){await Click("close",true);panel=false;await Stable(s,ct);}
            }
            if(job!=null && !channel.Reader.TryPeek(out _)){
                if(job.Request=="")throw new Stop("Viettel chưa trả mã yêu cầu rõ ràng. Chọn đúng tác vụ trong lịch sử offline, rồi nhập tệp.");
                downloads=channel;
                await Guard(s);await Click("history");await Stable(s,ct);
                panel=await Read<bool>("dialog");
                bool found=false;
                var filter=new{id=job.Request,utc=job.Started,tax=job.Tax,series=job.Series,form=job.Form,from=Day(job.From),to=Day(job.To)};
                for(int i=0;i<(testing?6:45);i++){
                    await Guard(s);ct.ThrowIfCancellationRequested();
                    if(await Click("result",panel,filter,true)){found=true;break;}
                    await Task.Delay(testing?50:2000,ct);
                }
                if(!found)throw new Stop("Yêu cầu offline chưa có kết quả trùng mã, MST, kỳ, ký hiệu và thời điểm. Đã lưu tiến độ. Mở lại danh sách rồi Tiếp tục hoặc chọn tệp thủ công.");
            }
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(testing?2:65));
            byte[]? pdf=null;
            try{
                while(true){
                    var handle=await channel.Reader.ReadAsync(limit.Token);
                    var path=await handle.PathAsync().WaitAsync(limit.Token);
                    if(path==null)throw new Transient();
                    byte[] bytes=Files.Read(path);
                    if(Files.Pdf(bytes)){pdf=bytes;continue;}
                    await Guard(s);
                    if(panel&&await Read<bool>("dialog")){await Click("close",true);await Stable(s,ct);}
                    var after=await Parse(s);
                    if(after.Signature!=page.Fingerprint)throw new Stop("Danh sách sau tải đã đổi. Kiểm tra phạm vi.");
                    foreach(var a in after.Map.Values.Where(a=>a.item.@checked && keys.Contains(a.row.Key)))await Click("box",false,a.item.key);
                    if(pdf!=null)db.Hold(run,pdf,"PDF đính kèm");
                    fulfilled=job;
                    return new(bytes,[]);
                }
            }catch(Exception e)when(!ct.IsCancellationRequested && e is OperationCanceledException or PlaywrightException){
                await Guard(s);
                if(pdf!=null)db.Hold(run,pdf,"PDF đính kèm");
                if(job!=null)throw new Stop("Đã lưu mã tác vụ offline, hãy tiếp tục sau.");
                throw new Transient();
            }
        }finally{downloads=null;Volatile.Write(ref loading,0);}
    }
}
