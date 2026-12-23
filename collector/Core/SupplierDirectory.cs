namespace Collector;

internal record PortalPermission(string Sender,string Host);
internal record SupplierContact(string Seller,string Tax,string Sender,string Sources,int Invoices,DateTime Latest);
internal record LookupSite(string Host,string Sender,string Source,int Invoices,int Pending,DateTime Latest,
    bool Discovered,bool Permitted){
    public string Status=>!Discovered?"Có hỗ trợ":Sender==""?"Thiếu email":Permitted?"Đã cho phép":"Chưa cho phép";
    internal PortalPermission Key=>new(Sender,Host);
}
internal record SupplierDirectory(SupplierContact[] Suppliers,LookupSite[] Sites){
    // Project from verified XML and its actual receipts, never from the latest scan's counters.
    internal static SupplierDirectory Build(IEnumerable<PurchaseView> rows,IReadOnlySet<PortalPermission> permissions){
        var receipts=rows.Where(r=>r.File==null||r.Data!=null)
            .SelectMany(r=>r.Origins.Select(o=>(Origin:o,Row:r))).OrderByDescending(x=>x.Origin.Received).ToArray();
        var suppliers=receipts.Where(x=>x.Row.Data!=null&&x.Origin.Sender!="")
            .GroupBy(x=>(x.Origin.Sender,x.Row.Data!.SellerTax))
            .Select(g=>new SupplierContact(g.First().Row.Data!.Seller,g.Key.SellerTax,g.Key.Sender,
                string.Join(", ",g.Select(x=>x.Origin.Source).Distinct()),g.Select(x=>x.Row.File!.Hash).Distinct().Count(),
                g.First().Origin.Received)).ToArray();
        var sites=receipts.Where(x=>x.Origin.Host!="")
            .GroupBy(x=>(x.Origin.Host,x.Origin.Sender,x.Origin.Discovered))
            .Select(g=>new LookupSite(g.Key.Host,g.Key.Sender,g.Key.Discovered?NewPortal.Label:g.First().Origin.Source,
                g.Where(x=>x.Row.File!=null).Select(x=>x.Row.File!.Hash).Distinct().Count(),
                g.Where(x=>x.Row.File==null).Select(x=>x.Origin.LinkHash).Distinct().Count(),g.First().Origin.Received,
                g.Key.Discovered,g.Key.Discovered&&permissions.Contains(new(g.Key.Sender,g.Key.Host)))).ToList();
        foreach(var key in permissions)
            if(!sites.Any(s=>s.Discovered&&s.Key==key))sites.Add(new(key.Host,key.Sender,NewPortal.Label,0,0,default,true,true));
        return new(suppliers,sites.OrderByDescending(s=>s.Discovered&&!s.Permitted).ThenByDescending(s=>s.Latest).ToArray());
    }
}

internal sealed partial class IncomingLedger {
    readonly HashSet<string> senders=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> hosts=new(StringComparer.OrdinalIgnoreCase);
    void Remember(Delivery origin){
        if(origin.Sender!="")senders.Add(origin.Sender);
        if(origin.Host!="")hosts.Add(origin.Host);
    }
    internal bool SeenHost(string host)=>hosts.Contains(host);
    internal bool SeenSender(string sender)=>sender!=""&&senders.Contains(sender);
    static (string Connection,string Id,DateTime Time,string Via,string Hash) ReceiptKey(Delivery o)=>
        (o.ConnectionId??o.Box,o.Message,o.Received,o.Source,o.LinkHash);
    static bool SameReceipt(Delivery a,Delivery b)=>ReceiptKey(a)==ReceiptKey(b);
    internal SupplierDirectory DirectoryView(IEnumerable<PurchaseView>? rows=null)=>SupplierDirectory.Build(rows??Rows(),book.PortalPermissions);
    internal bool Permitted(string sender,string host)=>book.PortalPermissions.Contains(new(sender,host));
    internal void SetPermission(PortalPermission key,bool allow){
        if(allow){
            if(key.Sender==""||!DirectoryView().Sites.Any(s=>s.Discovered&&s.Key==key))
                throw new Stop("Không tìm thấy cặp người gửi và cổng tra cứu trong công ty này.");
            book.PortalPermissions.Add(key);
        }else book.PortalPermissions.Remove(key);
        Commit();
    }
    internal HashSet<string> EnrichMessages(string connection)=>book.Invoices.SelectMany(x=>x.Origins)
        .Concat(book.Waiting.Select(x=>x.Origin))
        .Where(o=>(o.ConnectionId??o.Box)==connection&&o.Method=="IMAP"&&o.Sender=="")
        .Select(o=>o.Message).ToHashSet();
    internal HashSet<string> NewlyAllowed(string connection)=>book.Waiting
        .Where(x=>x.Origin.ConnectionId==connection&&x.Origin.Discovered&&x.Reason==NewPortal.NeedPermission&&
            Permitted(x.Origin.Sender,x.Origin.Host)).Select(x=>x.Origin.Message).ToHashSet();
}
