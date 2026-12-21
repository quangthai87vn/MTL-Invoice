using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace Collector;

internal sealed class ViettelApiFiles
{
    internal string Folder {get;}
    readonly Dictionary<string,string> hashes=new(StringComparer.OrdinalIgnoreCase);

    internal ViettelApiFiles(string parent,string tax)
    {
        if(!Scope.ValidTax(tax))throw new Stop("Cần MST người bán 10 số, có thể kèm -xxx.");
        Folder=Path.GetFullPath(Path.Combine(parent,"ApiTests","Viettel",tax,$"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"));
    }

    static void CheckPath(string path)
    {
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent){
            if(d.Exists&&(d.Attributes.HasFlag(FileAttributes.ReparsePoint)||
                d.Name.Equals(Store.DirectoryName,StringComparison.OrdinalIgnoreCase)||
                File.Exists(Path.Combine(d.FullName,".collector-v1"))||File.Exists(Path.Combine(d.FullName,".mtl-index.json"))||
                Directory.Exists(Path.Combine(d.FullName,".git"))||File.Exists(Path.Combine(d.FullName,".git"))))
                throw new ApiProblem("Thư mục thử phải nằm ngoài kho chính, kho mua vào, mã nguồn và liên kết thư mục.",true);
        }
    }

    internal void Create()
    {
        CheckPath(Folder);
        if(Directory.Exists(Folder))throw new ApiProblem("Thư mục thử đã tồn tại. Hãy mở lượt mới.",true);
        var dir=Directory.CreateDirectory(Folder);
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        using var user=WindowsIdentity.GetCurrent();
        acl.AddAccessRule(new FileSystemAccessRule(user.User!,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        dir.SetAccessControl(acl);
        foreach(string ext in new[]{"XML","PDF"})Directory.CreateDirectory(Path.Combine(Folder,ext));
    }

    internal string Save(Row row,bool pdf,byte[] bytes,CancellationToken ct)
    {
        string ext=pdf?"PDF":"XML";
        string dir=Path.Combine(Folder,ext);
        CheckPath(dir);
        string file=Path.Combine(dir,$"{row.Form}-{row.Series}-{row.Number}.{ext.ToLowerInvariant()}");
        if(!row.Valid||Path.GetDirectoryName(Path.GetFullPath(file))!=dir)
            throw new ApiProblem("Tên tệp không an toàn.",true);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".part";
        string hash=Files.Sha(bytes);
        if(Files.FreeSpace(file)<bytes.Length+8L*Files.MiB)throw new ApiProblem("Ổ lưu kết quả không đủ dung lượng.",true);
        // Unlike an import, cancelling a probe must remove its temporary file.
        bool created=false;
        try{
            ct.ThrowIfCancellationRequested();
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                stream.Write(bytes);
                stream.Flush(true);
            }
            if(hash!=Files.Sha(Files.Read(tmp,Files.Max)))throw new ApiProblem("Tệp tạm không toàn vẹn.",true);
            ct.ThrowIfCancellationRequested();
            File.Move(tmp,file,overwrite:false);
            created=false;
            hashes.Add(file,hash);
            return file;
        }finally{if(created)File.Delete(tmp);}
    }

    internal bool CanOpen(string path)
    {
        try{
            if(path==Folder){CheckPath(path);return Directory.Exists(path);}
            if(!hashes.TryGetValue(path,out var hash))return false;
            CheckPath(Path.GetDirectoryName(path)!);
            return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)&&Files.Sha(Files.Read(path,Files.Max))==hash;
        }catch(Exception){return false;}
    }

    // The representation ZIP may contain XSL and images. Inspect entries in
    // memory only, never use server-provided paths as local filenames.
    internal static (byte[] Data,DateOnly Date,string Name) Xml(byte[] bytes,Row expected,CancellationToken ct)
    {
        if(!Files.Zip(bytes))throw new ApiProblem("Thiếu ZIP chứa XML.");
        try{
            using var zip=new ZipArchive(new MemoryStream(bytes,false),ZipArchiveMode.Read);
            if(zip.Entries.Count is 0 or >Files.Entries)throw new ApiProblem("Số mục ZIP không hợp lệ.");
            int left=Files.Max;
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            byte[]? chosen=null;
            DateOnly date=default;
            bool wrong=false;string original="";
            foreach(var e in zip.Entries){
                ct.ThrowIfCancellationRequested();
                string name=e.FullName.Replace('\\','/').Normalize();
                var parts=name.TrimEnd('/').Split('/');
                if(!paths.Add(name)||parts.Length>5||parts.Any(x=>x.Length==0||x.EndsWith('.')||x.EndsWith(' ')||
                    x.Contains(':')||x.Any(char.IsControl))||(e.ExternalAttributes>>16&0xf000)==0xa000)
                    throw new ApiProblem("ZIP có đường dẫn nguy hiểm hoặc tên trùng.");
                if(name.EndsWith('/')&&e.Length==0)continue;
                if(e.Length>left||e.Length>Files.XmlMax)throw new ApiProblem("ZIP vượt giới hạn giải nén.");
                byte[] content=new byte[(int)e.Length];
                left-=content.Length;
                using var raw=e.Open();
                raw.ReadExactly(content);
                if(raw.ReadByte()!=-1||Files.Zip(content))throw new ApiProblem("ZIP lồng hoặc sai kích thước.");
                var ext=Path.GetExtension(name).ToLowerInvariant();
                if(ext is ".xsl" or ".xslt" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".css" or ".pdf")continue;
                if(ext!=".xml")throw new ApiProblem("ZIP chứa định dạng không hỗ trợ.");
                var bill=Reader.Parse(content);
                if(bill.Identity.Tax!=expected.Tax)throw new ApiProblem("XML khác MST người bán. Dừng lượt kiểm tra.",true);
                if(bill.Identity.Key!=expected.Key){wrong=true;continue;}
                if(chosen!=null&&!chosen.AsSpan().SequenceEqual(content))
                    throw new ApiProblem("Nhiều XML cùng khóa nhưng khác nội dung.",skipPair:true);
                original=parts[^1];chosen=content;
                date=bill.Identity.Date;
            }
            if(wrong)throw new ApiProblem("ZIP chứa hóa đơn sai mẫu, ký hiệu hoặc số.",skipPair:true);
            if(chosen==null)throw new ApiProblem("Không có XML hóa đơn trong ZIP.");
            return (chosen,date,original);
        }
        catch(Stop){throw new ApiProblem("XML sai cấu trúc, có DTD hoặc thiếu dữ liệu nhận diện.");}
        catch(Exception ex) when(ex is InvalidDataException or IOException or ArgumentException or NotSupportedException){
            throw new ApiProblem("Không đọc được ZIP hoặc ZIP bị cắt ngắn.");
        }
    }

    internal static void ValidatePdf(byte[] bytes)
    {
        // Structural check only. PDF content and digital signatures are not authenticated.
        if(bytes.Length<64||!Files.Pdf(bytes)||!Regex.IsMatch(Encoding.ASCII.GetString(bytes,0,9),@"^%PDF-[12]\.[0-9][\r\n]"))
            throw new ApiProblem("Thiếu đầu PDF hợp lệ.");
        var tail=Encoding.ASCII.GetString(bytes,Math.Max(0,bytes.Length-4096),Math.Min(bytes.Length,4096));
        var end=Regex.Match(tail,@"startxref\s+([0-9]+)\s+%%EOF\s*\z");
        if(!end.Success||!int.TryParse(end.Groups[1].Value,out var offset)||offset<9||offset>=bytes.Length)
            throw new ApiProblem("PDF thiếu bảng tham chiếu hoặc bị cắt ngắn.");
        string section=Encoding.ASCII.GetString(bytes,offset,Math.Min(bytes.Length-offset,1024));
        bool classic=section.StartsWith("xref",StringComparison.Ordinal)&&tail.Contains("trailer");
        bool stream=Regex.IsMatch(section,@"^\d+\s+\d+\s+obj\b")&&Regex.IsMatch(section,@"/Type\s*/XRef\b");
        if((!classic&&!stream)||bytes.AsSpan().IndexOf("endobj"u8)<0)
            throw new ApiProblem("Cấu trúc PDF không hợp lệ.");
    }
}
