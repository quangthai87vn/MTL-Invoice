using System.Text;
using System.Text.RegularExpressions;

namespace Collector;

public record CopySummary(int Written,int Existing,int Fallback,int Versions,int Errors){
    public override string ToString()=>$"Bản xuất · {Written} mới · {Existing} có sẵn"+
        (Fallback>0?$" · {Fallback} dùng tên thay thế":"")+
        (Versions>0?$" · {Versions} cặp trùng tên hoặc khác phiên bản, cần kiểm tra":"")+
        (Errors>0?$" · {Errors} lỗi sao chép. Kiểm tra ổ đĩa và chọn Tạo lại bản xuất.":"");
}

public sealed partial class Store
{
    internal void ExportRule(string id,bool original)=>Exec("INSERT INTO api_export VALUES($0,$1)",id,original?1:0);
    public bool OriginalRule(string id)=>Query("SELECT original FROM api_export WHERE run=$0",r=>r.GetInt32(0),id).FirstOrDefault()==1;
    internal static bool SafeName(string name,string extension)=>name.Length is >4 and <=100&&
        name.EndsWith(extension,StringComparison.OrdinalIgnoreCase)&&name.Trim()==name&&
        !name.StartsWith('.')&&!name.Contains("..")&&!name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)&&
        name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *\.",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal void NameFile(Row row,string hash,string name,bool pdf){
        if(SafeName(name,pdf?".pdf":".xml"))
            Exec("INSERT OR IGNORE INTO api_filenames VALUES($0,$1,$2)",row.Key,hash,name);
    }
    public static string PreviewName(Row row,bool original)=>original?$"{row.Form}-{row.Series}-{row.Number}":$"{row.Date:yyyyMMdd}_{row.Series}_{row.Number.PadLeft(8,'0')}";
    public static string ExportFolder(ApiCompany company,params string[] parts){
        var dir=company.Exports;
        foreach(string part in parts){
            if(!Regex.IsMatch(part,@"\A(XML|PDF|[0-9]{2}|[0-9]{4})\z"))throw new Stop("Thư mục bản xuất không hợp lệ.");
            dir=Path.Combine(dir,part);
        }
        for(var d=new DirectoryInfo(dir);d!=null;d=d.Parent)
            if(d.Exists&&d.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new Stop("Thư mục bản xuất là liên kết.");
        Directory.CreateDirectory(dir);
        return dir;
    }
    internal string? ApiPath(Run run,Row row,bool pdf,string hash){
        var stored=Query("SELECT xml,pdf FROM api_files WHERE run=$0 AND k=$1",r=>r.GetString(pdf?1:0),run.Id,row.Key).SingleOrDefault();
        if(stored!=hash)return null;
        if(pdf)return Full(PdfRelative(run.Scope.Tax,row.Key,hash));
        var rel=Query("SELECT rel FROM docs WHERE tax=$0 AND k=$1 AND hash=$2",r=>r.GetString(0),run.Scope.Tax,row.Key,hash).SingleOrDefault();
        return rel==null?null:Full(rel);
    }
    public string? CopyName(Run run,CheckedRow row,bool pdf){
        if(run.Scope.Mode!="Api")return null;
        var name=Query("SELECT path FROM api_copies c JOIN api_files a ON a.k=c.k WHERE a.run=$0 AND a.k=$1 AND c.hash="+
            (pdf?"a.pdf":"a.xml")+" ORDER BY c.rowid DESC LIMIT 1",r=>r.GetString(0),run.Id,row.Row.Key).SingleOrDefault();
        return name==null?null:Path.GetFileName(name);
    }
    public CopySummary ExportCopies(ApiCompany company,string id,CancellationToken ct,string? onlyKey=null){
        var run=Get(id);
        if(run.Scope.Mode!="Api"||company.Tax!=run.Scope.Tax||!Root.Equals(company.Root,StringComparison.OrdinalIgnoreCase))
            throw new Stop("Chọn đúng hồ sơ của kho API.");
        bool original=OriginalRule(id);
        bool partial=ApiGaps(id).Length>0;
        int written=0,existing=0,fallback=0,versions=0,errors=0;
        var hashes=Query("SELECT k,xml,pdf FROM api_files WHERE run=$0",r=>(Key:r.GetString(0),Xml:r.GetString(1),Pdf:r.GetString(2)),id).ToDictionary(t=>t.Key);
        foreach(var row in Rows(id)){
            ct.ThrowIfCancellationRequested();
            if(onlyKey!=null&&row.Key!=onlyKey||!row.Valid||!hashes.TryGetValue(row.Key,out var files))continue;
            try{
                byte[]? xml=CachedApiFile(run,row,files.Xml,false),pdf=CachedApiFile(run,row,files.Pdf,true);
                if(xml==null&&(partial||pdf==null))continue;
                var identity=xml==null?row:Reader.Parse(xml).Identity;
                if(identity.Date==default){
                    if(!DateOnly.TryParseExact(row.Web?.Clock,"dd/MM/yyyy",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var day)){
                        errors++;continue;
                    }
                    identity=row with{Date=day};
                }
                if(row.Number.Length>identity.Number.Length)identity=identity with{Number=row.Number};
                string Stem(string hash,string ext){
                    if(original&&hash!=""){
                        var name=Query("SELECT name FROM api_filenames WHERE k=$0 AND hash=$1",r=>r.GetString(0),row.Key,hash).SingleOrDefault();
                        if(name!=null&&SafeName(name,ext))return Path.GetFileNameWithoutExtension(name);
                        fallback++;
                    }
                    return PreviewName(identity,original);
                }
                var month=identity.Date.ToString("MM",System.Globalization.CultureInfo.InvariantCulture);
                var year=identity.Date.ToString("yyyy",System.Globalization.CultureInfo.InvariantCulture);
                var pair=new[]{(Data:xml,Hash:files.Xml,Dir:ExportFolder(company,year,month,"XML"),Stem:Stem(files.Xml,".xml"),Ext:".xml"),
                               (Data:pdf,Hash:files.Pdf,Dir:ExportFolder(company,year,month,"PDF"),Stem:Stem(files.Pdf,".pdf"),Ext:".pdf")};
                string suffix="";
                for(int version=0;;version++){
                    if(version>99)throw new Stop("Trùng quá nhiều tên.");
                    if(version>0)suffix="_"+Files.Sha(Encoding.UTF8.GetBytes(row.Key))[..10]+"_"+version;
                    bool conflict=false;
                    foreach(var f in pair){
                        string path=Path.Combine(f.Dir,f.Stem+suffix+f.Ext);
                        if(path.Length>245||!SafeName(Path.GetFileName(path),f.Ext))throw new Stop("Tên bản xuất quá dài.");
                        var prior=Query("SELECT k,hash FROM api_copies WHERE path=$0",r=>(Key:r.GetString(0),Hash:r.GetString(1)),path).SingleOrDefault();
                        if(prior.Key!=null&&(prior.Key!=row.Key||f.Data!=null&&prior.Hash!=f.Hash)){conflict=true;break;}
                        if(File.Exists(path)&&(prior.Key==null||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)||Files.Sha(Files.Read(path,Files.Max))!=prior.Hash)){conflict=true;break;}
                    }
                    if(!conflict)break;
                }
                if(suffix!="")versions++;
                foreach(var f in pair){
                    if(f.Data==null)continue;
                    ct.ThrowIfCancellationRequested();
                    string path=Path.Combine(f.Dir,f.Stem+suffix+f.Ext);
                    if(File.Exists(path)){existing++;continue;}
                    Files.Atomic(path,f.Data);
                    Exec("INSERT OR IGNORE INTO api_copies VALUES($0,$1,$2)",path,row.Key,f.Hash);
                    written++;
                }
            }catch(Exception e) when(e is not OperationCanceledException){errors++;}
        }
        return new(written,existing,fallback,versions,errors);
    }
}
