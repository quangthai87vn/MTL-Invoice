using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Collector;

// The catalog is independent of profiles.json and the company stores. Never serialize a SecureString.
internal sealed class ApiCatalog(string home)
{
    sealed record Saved(string Name,string Tax,string User,string Folder,byte[]? Protected,bool OriginalNames=false);
    readonly string directory=Path.Combine(home,"ViettelApiCompanies");
    string FileName(string tax){
        if(!Scope.ValidTax(tax))throw new Stop("Mã số thuế không hợp lệ.");
        return Path.Combine(directory,tax+".json");
    }
    Saved? Read(string tax){
        string path=FileName(tax);
        if(!File.Exists(path))return null;
        var item=JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(path));
        if(item==null||item.Tax!=tax||item.Name==null||item.User==null||item.Folder==null)
            throw new Stop("Hồ sơ API không hợp lệ.");
        return item;
    }
    public List<ApiCompany> All(){
        if(!Directory.Exists(directory))return [];
        return Directory.EnumerateFiles(directory,"*.json")
            .Select(path=>Read(Path.GetFileNameWithoutExtension(path))!)
            .Select(i=>new ApiCompany(i.Name,i.Tax,i.User,i.Folder,i.OriginalNames)).OrderBy(c=>c.Name).ToList();
    }
    string Last=>Path.Combine(directory,"active.txt");
    public ApiCompany? Active()=>File.Exists(Last)?All().FirstOrDefault(c=>c.Tax==File.ReadAllText(Last)):null;
    public void Select(ApiCompany? c){
        if(c!=null)Local.Atomic(Last,Encoding.UTF8.GetBytes(c.Tax));
        else if(File.Exists(Last))File.Delete(Last);
    }
    public bool Has(ApiCompany company)=>Read(company.Tax) is {Protected.Length:>0} item&&item.User==company.User;
    static byte[] Entropy(ApiCompany c)=>Encoding.UTF8.GetBytes("MTL.Collector.Viettel.v1|"+c.Tax+"|"+c.User);
    static byte[] Protect(ApiCompany c,SecureString secret){
        byte[] plain=new byte[secret.Length*2];
        var ptr=Marshal.SecureStringToBSTR(secret);
        try{
            Marshal.Copy(ptr,plain,0,plain.Length);
            return ProtectedData.Protect(plain,Entropy(c),DataProtectionScope.CurrentUser);
        }finally{
            Marshal.ZeroFreeBSTR(ptr);
            CryptographicOperations.ZeroMemory(plain);
        }
    }
    public SecureString Restore(ApiCompany c){
        var item=Read(c.Tax);
        if(item?.User!=c.User||item.Protected==null)throw new Stop("Nhập mật khẩu cho tài khoản này.");
        var bytes=ProtectedData.Unprotect(item.Protected,Entropy(c),DataProtectionScope.CurrentUser);
        try{
            var secret=new SecureString();
            foreach(var ch in MemoryMarshal.Cast<byte,char>(bytes))secret.AppendChar(ch);
            secret.MakeReadOnly();
            return secret;
        }finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    void Write(Saved entry,bool overwrite){
        Directory.CreateDirectory(directory);
        var file=FileName(entry.Tax);
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(entry));
            File.Move(tmp,file,overwrite);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public void Forget(ApiCompany c){
        if(Read(c.Tax) is {} item)Write(item with{Protected=null},true);
    }
    public void Save(ApiCompany c,SecureString secret,bool remember,bool add){
        c.Validate();
        var existing=Read(c.Tax);
        if(add&&existing!=null)throw new Stop("MST đã có hồ sơ. Chọn công ty trong danh sách để sửa.");
        byte[]? blob=null;
        if(remember){
            blob=secret.Length>0?Protect(c,secret):existing?.User==c.User?existing.Protected:null;
            if(blob==null)throw new Stop("Hãy nhập mật khẩu để ghi nhớ cho tài khoản này.");
        }
        Write(new(c.Name,c.Tax,c.User,c.Folder,blob,c.OriginalNames),!add);
    }
}
