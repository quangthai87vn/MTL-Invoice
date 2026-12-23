using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;

namespace Collector;

// MST is immutable. Only profiles without S-Invoice own a name/path here.
// Existing C5 profiles remain the authority for API identity, base directory and DPAPI.
internal sealed class CompanyBook {
    // Apply only when creating a profile. A saved false is an explicit opt-out.
    internal const bool DefaultLinks=true;
    sealed record Settings(string Tax,string? Name,string? Folder,DateTime Start,MailSource[] Boxes,bool Auto,bool Links);
    sealed record Catalog(int Version,List<Settings> Companies);
    sealed record Transaction(string Tax,byte[]? Company,byte[]? Prior);
    readonly string home,file,journal;
    readonly ApiCatalog api;
    string ApiPath(string tax)=>Path.Combine(home,"ViettelApiCompanies",tax+".json");
    string ActiveFile=>Path.Combine(home,"selected-company.txt");
    public CompanyBook(string home){
        this.home=home;api=new(home);
        file=Path.Combine(home,"companies-v1.json");journal=file+".pending";
        if(File.Exists(journal)){using var gate=Lock();if(File.Exists(journal))Recover();}
    }
    FileStream Lock()=>File.Open(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    static byte[]? Read(string name)=>File.Exists(name)?File.ReadAllBytes(name):null;
    static void Restore(string path,byte[]? data){
        if(data!=null)Local.Atomic(path,data);
        else if(File.Exists(path))File.Delete(path);
    }
    void Recover(){
        var undo=JsonSerializer.Deserialize<Transaction>(File.ReadAllBytes(journal))??throw new InvalidDataException();
        if(!Scope.ValidTax(undo.Tax))throw new Stop("Kiểm tra bản sao danh mục.");
        Restore(ApiPath(undo.Tax),undo.Company);Restore(file,undo.Prior);
        File.Delete(journal);
    }
    Catalog Load(){
        var data=Read(file);
        var state=data==null?new Catalog(1,[]):JsonSerializer.Deserialize<Catalog>(data);
        if(state?.Version!=1||state.Companies.Select(c=>c.Tax).Distinct().Count()!=state.Companies.Count)
            throw new Stop("Danh mục trùng MST hoặc sai phiên bản. Kiểm tra bản sao.");
        return state;
    }
    public List<ApiCompany> All(){
        var result=api.All();
        foreach(var item in Load().Companies){
            var old=result.SingleOrDefault(x=>x.Tax==item.Tax);
            if(old!=null&&item.Folder==null)continue;
            if(old!=null||item.Folder==null||item.Name==null||!Scope.ValidTax(item.Tax))
                throw new Stop("Cần đối chiếu hai hồ sơ và đường dẫn của MST "+item.Tax+". Kho được giữ nguyên.");
            result.Add(new(item.Name,item.Tax,"",item.Folder));
        }
        return result.OrderBy(c=>c.Name).ToList();
    }
    public MailPlan Plan(ApiCompany c){
        var p=Load().Companies.SingleOrDefault(x=>x.Tax==c.Tax);
        return new(c.Tax,c.Folder,p?.Start??new DateTime(DateTime.Today.Year,1,1),p?.Boxes??[],p?.Auto??false,p?.Links??DefaultLinks);
    }
    public MailAccess Access(string tax)=>new(tax,(source,token)=>{
        if(source.Cipher==null){MailSecrets.Set(tax,source,token);return;}
        using var gate=Lock();
        if(File.Exists(journal))Recover();
        var catalog=Load();
        var row=catalog.Companies.Single(c=>c.Tax==tax);
        int pos=Array.FindIndex(row.Boxes,b=>b.Id==source.Id&&b.Revision==source.Revision&&b.Cipher!=null);
        if(pos<0)throw new Stop("Kết nối đã đổi. Mở lại cấu hình.");
        row.Boxes[pos]=source with{Cipher=MailSecrets.Seal(tax,source,token)};
        Local.Atomic(file,JsonSerializer.SerializeToUtf8Bytes(catalog));
        MailSecrets.Set(tax,source,token);
    },Allowed:source=>Load().Companies.Any(c=>c.Tax==tax&&c.Boxes.Any(b=>b.Enabled&&b.Id==source.Id&&b.Revision==source.Revision)));
    public bool Shared(string id,string tax)=>Load().Companies.Any(c=>c.Tax!=tax&&c.Boxes.Any(b=>b.Id==id));
    public ApiCompany? Active(){
        if(File.Exists(ActiveFile)){
            string tax=File.ReadAllText(ActiveFile);
            if(tax=="Web")return null;
            if(All().FirstOrDefault(c=>c.Tax==tax) is {} selected)return selected;
        }
        return api.Active();
    }
    public void Select(ApiCompany? company){
        Local.Atomic(ActiveFile,Encoding.UTF8.GetBytes(company?.Tax??"Web"));
        if(company is { User.Length:>0 })api.Select(company);
    }
    public void Save(ApiCompany company,MailPlan plan,SecureString password,bool remember,ApiCompany? original){
        using var gate=Lock();
        if(File.Exists(journal))Recover();
        if(company.Tax!=plan.Tax||company.Folder!=plan.Parent||company.Name.Length<2||company.Name.Any(char.IsControl)||!Directory.Exists(company.Folder))
            throw new Stop("Kiểm tra tên công ty, MST và thư mục cha có sẵn.");
        plan.Validate();
        var old=All().SingleOrDefault(c=>c.Tax==company.Tax);
        if(original!=old)throw new Stop("MST đã có hồ sơ hoặc hồ sơ vừa thay đổi. Mở lại để đối chiếu.");
        bool enabled=company.User!="";
        if(!enabled&&(original?.User.Length>0||remember||password.Length>0))throw new Stop("Nhập tên đăng nhập S-Invoice hoặc bỏ mật khẩu.");
        if(enabled){
            company.Validate();
            if(original?.User.Length is null or 0||original.Folder!=company.Folder)company.Prepare();
        }
        var state=Load();
        state.Companies.RemoveAll(c=>c.Tax==company.Tax);
        state.Companies.Add(new(company.Tax,enabled?null:company.Name,enabled?null:company.Folder,plan.Start,plan.Boxes,plan.Auto,plan.Links));
        var snapshot=new Transaction(company.Tax,Read(ApiPath(company.Tax)),Read(file));
        string backup=Path.Combine(home,"Before-merge");
        Local.Private(backup);
        foreach(string path in new[]{ApiPath(company.Tax),file,Path.Combine(home,"profiles.json"),Path.Combine(home,"ViettelApiCompanies","active.txt")}){
            var dest=Path.Combine(backup,Path.GetFileName(path));
            if(File.Exists(path)&&!File.Exists(dest))Local.Atomic(dest,File.ReadAllBytes(path),false);
        }
        Local.Atomic(journal,JsonSerializer.SerializeToUtf8Bytes(snapshot),false);
        try{
            if(enabled&&(original!=company||password.Length!=0||remember!=api.Has(company)))
                api.Save(company,password,remember,snapshot.Company==null);
            Local.Atomic(file,JsonSerializer.SerializeToUtf8Bytes(state));
            File.Delete(journal);
        }catch{Recover();throw;}
    }
}
