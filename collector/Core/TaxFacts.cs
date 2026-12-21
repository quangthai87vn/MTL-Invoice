using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Collector;

// A failed read is not evidence of a negative business status.
public record FieldFact(string Value="",string Raw="",string Source="",string At="",string Tried="",string Reason="NEVER")
{
    public bool Stale=>At!=""&&At!=Tried;
    public bool Unavailable=>Reason=="API_UNAVAILABLE";
    public bool Missing=>Value==""||Stale||Reason is "AMBIGUOUS" or "UNMAPPED";
    public string Label=>Value!=""?Value:Reason switch{
        "API_UNAVAILABLE"=>"Chưa có dữ liệu API","NEVER"=>"Chưa đồng bộ","AMBIGUOUS"=>"Mâu thuẫn","NO_MCCQT" or "INVALID_MCCQT"=>"Chưa đọc được mã",
        "READ_ERROR"=>"Đọc lỗi",_=>"Chưa đọc"};
    public static string Local(string s)=>DateTimeOffset.TryParse(s,out var d)?d.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm:ss"):"—";
    public string Info=>Unavailable?"Nguồn API chưa cung cấp bằng chứng cho trường này.":$"{Label} · {(Stale?"Dữ liệu cũ · ":"")}{Source} · {Local(At)}\nLần thử {Local(Tried)} · {Reason}";
    public FieldFact Keep(FieldFact? old)=>(Value==""||Reason=="UNMAPPED")&&old?.Value.Length>0?
        old with{Tried=Tried,Reason=Reason}:this;
}
public record PortalObservation(string Status,string Clock,string Report,string Agreement,string At);
public record WebReading(FieldFact Sent,FieldFact Code,FieldFact Declared,FieldFact Converted)
{
    public PortalObservation? Portal {get;init;}
    public WebReading Keep(WebReading? old)=>new(Sent.Keep(old?.Sent),Code.Keep(old?.Code),Declared.Keep(old?.Declared),Converted.Keep(old?.Converted)){Portal=Portal};
    public static WebReading Failed(string time,string why){
        var none=new FieldFact(Source:"Viettel",Tried:time,Reason:why);return new(none,none,none,none);
    }
}
public record Observation(WebReading? Web=null,string XmlHash="",string XmlCode="",string XmlTime="",string XmlReason="");
public record TaxFacts(FieldFact Sent,FieldFact Code,FieldFact Declared,FieldFact Converted,
    string XmlCode,string WebCode,bool NewFile,bool Indexed,int History)
{
    public static TaxFacts Empty=>new(new(),new(),new(),new(),"","",false,false,0);
    public FieldFact[] All=>[Sent,Code,Declared,Converted];
    public bool Incomplete=>All.Any(f=>f.Missing&&!f.Unavailable);
    public bool Mismatch=>Code.Value=="Mã không khớp";
    public string Trace=>string.Join(" | ",All.Select(f=>$"{f.Source} {f.At} {f.Tried} {f.Reason}"));
    public static bool IsCode(string text)=>Regex.IsMatch(text,@"\A[A-Za-z0-9][A-Za-z0-9-]{7,63}\z")&&text.Any(char.IsDigit);
    public static string Business(Entry e){
        var text=(e.Issue+" "+e.Type).ToLowerInvariant();
        if(text.Contains("bị thay thế"))return "Bị thay thế";
        if(text.Contains("thay thế"))return "Hóa đơn thay thế";
        if(text.Contains("điều chỉnh"))return "Điều chỉnh";
        return e.Reference!=null?"Chứng từ liên quan":"";
    }
    public static FieldFact Read(int col,string? label,string source,string now,string why="NO_LABEL"){
        var raw=Regex.Replace((label??"").Normalize(),@"\s+"," ").Trim();
        if(raw==""||raw is "—" or "-" or "Chưa xác định" or "Chưa đọc")return new(Source:source,Tried:now,Reason:why);
        if(raw=="!AMBIGUOUS")return new(Source:source,Tried:now,Reason:"AMBIGUOUS");
        if(raw.Length>160||Regex.IsMatch(raw,@"[<>@/?&=]|https?:|token|cookie|password|mật khẩu|đăng nhập|bearer",RegexOptions.IgnoreCase))
            return new(Source:source,Tried:now,Reason:"INVALID_LABEL");
        var t=raw.ToLowerInvariant().Replace("hoá","hóa").Replace("cơ quan thuế","cqt");
        bool Has(string pattern)=>Regex.IsMatch(t,pattern);
        string val="";
        if(Has(@"^(không áp dụng|không thuộc diện|hóa đơn không có mã( của cqt)?)$"))val="Không áp dụng";
        else if(col==0){
            if(Has(@"chưa gửi|không gửi được|gửi thất bại|gửi không thành công"))val=Has("chưa gửi")?"Chưa gửi":"Lỗi gửi";
            else if(Has(@"từ chối|không chấp nhận|không tiếp nhận"))val="CQT từ chối";
            else if(Has(@"chờ (cqt )?(phản hồi|trả lời|xử lý|cấp mã)|đang chờ"))val="Đã gửi · Chờ phản hồi";
            else if(Has(@"chưa (được )?(cqt )?(chấp nhận|tiếp nhận)"))val="";
            else if(Has(@"chấp nhận|đã được cqt chấp thuận"))val="CQT chấp nhận";
            else if(Has(@"đã gửi|gửi (đến )?(cqt )?thành công"))val="Đã gửi · Chưa rõ phản hồi";
        }else if(col==1){
            var id=Regex.Replace(raw,@"^(?:mã (?:của )?(?:cơ quan thuế|cqt)|mccqt)\s*:\s*","",RegexOptions.IgnoreCase);
            if(IsCode(id))return new("Có mã",id,source,now,now,"OK");
            return new(Source:source,Tried:now,Reason:"NO_CODE_TEXT");
        }else if(col==2){
            if(Has(@"^(?:hóa đơn )?chưa (được )?(đánh dấu|kê khai)"))val="Chưa đánh dấu";
            else if(Has(@"^(?:hóa đơn )?đã (được )?(đánh dấu|kê khai)"))val="Đã đánh dấu";
        }else if(col==3){
            if(Has(@"^(?:hóa đơn )?chưa (được )?(lập bản )?chuyển đổi"))val="Chưa chuyển đổi";
            else if(Has(@"^(?:hóa đơn )?đã (được )?(lập bản )?chuyển đổi"))val="Đã chuyển đổi";
        }
        if(val!="")return new(val,raw,source,now,now,"OK");
        if(Has(@"^(gửi cqt|kê khai( thuế)?|chuyển đổi|gửi lại|cập nhật|xem chi tiết|gửi cơ quan thuế)$")||!raw.Any(char.IsLetter))
            return new(Source:source,Tried:now,Reason:"NO_LABEL");
        return new(raw,raw,source,now,now,"UNMAPPED");
    }
    public static WebReading FromRow(Row r,string time){
        var w=r.Web;
        if(w==null&&r.Authority=="")return new(new(),new(),new(),new());
        var sent=Read(0,w?.Sent,"Viettel · Gửi CQT",time);
        var reply=Read(0,r.Authority,"Viettel · Phản hồi",time);
        if(reply.Value is "CQT từ chối" or "CQT chấp nhận" or "Đã gửi · Chờ phản hồi"){
            sent=sent.Value=="Chưa gửi"||sent.Value.StartsWith("CQT ")&&sent.Value!=reply.Value?
                new(Source:"Viettel",Tried:time,Reason:"AMBIGUOUS"):reply;
        }
        return new(sent,Read(1,w?.Code,"Viettel · Mã",time),Read(2,w?.Declared,"Viettel · Kê khai",time),Read(3,w?.Conversion,"Viettel · Chuyển đổi",time));
    }
    public static TaxFacts Resolve(Run run,Entry e,(Observation? saved,int count) state,bool fresh,string now){
        var old=state.saved;
        var web=old?.Web??FromRow(e.Row,run.Started);
        if(run.Scope.Mode=="Api"&&e.Row.Source=="api"){
            // API listings do not constitute a browser observation. Keep real evidence if present.
            static FieldFact ForApi(FieldFact f)=>f.Value==""&&f.Reason is "NO_LABEL" or "NEVER"
                ? new(Source:"API Viettel",Reason:"API_UNAVAILABLE"):f;
            web=new(ForApi(web.Sent),ForApi(web.Code),ForApi(web.Declared),ForApi(web.Converted));
        }
        string xml=e.Verified?e.Preview?.TaxCode??"":"";
        string remote=web.Code.Value=="Có mã"?web.Code.Raw:"";
        bool indexed=e.Verified&&old?.XmlHash==e.Hash&&old.XmlCode==xml&&old.XmlReason==e.Preview?.TaxReason;
        var code=web.Code;
        if(xml!=""){
            string time=indexed?old!.XmlTime:now;
            bool mismatch=remote!=""&&xml!=remote||code.Value=="Không áp dụng";
            code=new(mismatch?"Mã không khớp":"Có mã",xml,mismatch?"XML và Viettel":"XML · HDon/MCCQT",time,
                mismatch&&web.Code.Stale?web.Code.Tried:time,mismatch?"CODE_MISMATCH":"OK");
        }else if(code.Value==""&&e.Verified&&e.Preview!=null){
            code=Regex.IsMatch(e.Row.Series,@"^K[0-9]{2}[A-Z0-9]{3}$")?
                new("Không áp dụng","","XML · KHHDon",now,now,"NO_CODE_TYPE"):
                new(Source:"XML · HDon/MCCQT",Tried:now,Reason:e.Preview.TaxReason);
        }
        return new(web.Sent,code,web.Declared,web.Converted,xml,remote,fresh,indexed,state.count){RemoteEvidence=web.Code,Portal=old?.Web?.Portal};
    }
    public PortalObservation? Portal {get;init;}
    public FieldFact RemoteEvidence {get;init;}=new();
}

public sealed partial class Store
{
    bool HasEvents()=>Query("SELECT name FROM sqlite_master WHERE type='table' AND name='vt_events'",r=>r.GetString(0)).Count>0;
    void PrepareObservations(){
        if(HasEvents())return;
        if(Query("SELECT name FROM sqlite_master WHERE type='table' AND name='runs'",r=>r.GetString(0)).Count>0){
            string name=$"pre-vt-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.sqlite";
            using var copy=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Full(name),Pooling=false}.ToString());
            copy.Open();db.BackupDatabase(copy);
            using var cmd=copy.CreateCommand();cmd.CommandText="PRAGMA quick_check";
            if((string?)cmd.ExecuteScalar()!="ok")throw new Stop("Không xác minh được bản sao chỉ mục.");
        }
        Exec("""
            CREATE TABLE vt_events(run TEXT NOT NULL,k TEXT NOT NULL,stamp TEXT NOT NULL,origin TEXT NOT NULL,
                evidence TEXT NOT NULL,PRIMARY KEY(run,k,stamp,origin));
            """);
    }
    Dictionary<string,(Observation? saved,int count)> LatestFacts(string run){
        if(!HasEvents())return new();
        return Query("""
            SELECT k,evidence,n FROM (SELECT k,evidence,count(*) OVER(PARTITION BY k) n,
              row_number() OVER(PARTITION BY k ORDER BY rowid DESC) pos FROM vt_events WHERE run=$0)
              WHERE pos=1
            """,r=>(Key:r.GetString(0),Data:JsonSerializer.Deserialize<Observation>(r.GetString(1)),N:r.GetInt32(2)),run)
            .ToDictionary(a=>a.Key,a=>(a.Data,a.N));
    }
    public List<string> ObservationHistory(string id,string key)=>!HasEvents()?[]:Query(
        "SELECT stamp,origin,evidence FROM vt_events WHERE run=$0 AND k=$1 ORDER BY rowid DESC LIMIT 30",r=>{
            var a=JsonSerializer.Deserialize<Observation>(r.GetString(2))!;
            return FieldFact.Local(r.GetString(0))+" · "+r.GetString(1)+" · "+(r.GetString(1)=="XML"?a.XmlReason:
                string.Join(" / ",new[]{a.Web!.Sent,a.Web.Code,a.Web.Declared,a.Web.Converted}.Select(f=>f.Label+" ("+f.Reason+")")));
        },id,key);
    internal void RecordWebPage(string id,Dictionary<string,WebReading> readings,string at){
        using var tx=db.BeginTransaction();
        foreach(var (key,web) in readings){
            using var cmd=Cmd("INSERT OR IGNORE INTO vt_events VALUES($0,$1,$2,$3,$4)",id,key,at,"DOM",Json(new Observation(web)));
            cmd.Transaction=tx;cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    public int SaveXmlObservations(Audit preview){
        var fresh=AuditRun(Get(preview.Run.Id),preview.Bundle);
        if(!fresh.Items.Select(i=>(i.Row.Key,i.Entry.Hash,i.Entry.Verified,i.Facts.XmlCode)).SequenceEqual(
            preview.Items.Select(i=>(i.Row.Key,i.Entry.Hash,i.Entry.Verified,i.Facts.XmlCode))))
            throw new Stop("Kho vừa thay đổi. Vui lòng xem trước lại.");
        return SaveObservations(fresh,null,Now);
    }
    public int SaveObservations(Audit a,Dictionary<string,WebReading>? web,string stamp){
        var saved=LatestFacts(a.Run.Id);
        int n=0;
        using var tx=db.BeginTransaction();
        foreach(var i in a.Items){
            var key=i.Row.Key;
            var old=saved.GetValueOrDefault(key).saved??new();
            Observation update;
            if(web==null){
                if(!i.Entry.Verified||i.Entry.Preview==null||i.Facts.Indexed)continue;
                update=old with{XmlHash=i.Entry.Hash,XmlCode=i.Facts.XmlCode,XmlTime=stamp,XmlReason=i.Entry.Preview.TaxReason};
            }else{
                var result=web.GetValueOrDefault(key)??WebReading.Failed(stamp,"NOT_IN_RANGE");
                update=old with{Web=result.Keep(old.Web??TaxFacts.FromRow(i.Row,a.Run.Started))};
            }
            using var cmd=Cmd("INSERT OR IGNORE INTO vt_events VALUES($0,$1,$2,$3,$4)",a.Run.Id,key,stamp,web==null?"XML":"Web",Json(update));
            cmd.Transaction=tx;n+=cmd.ExecuteNonQuery();
        }
        tx.Commit();return n;
    }
}
