using System.IO.Compression;
using System.Xml.Linq;
using MTLInvoice;

namespace Collector;

public record SalesIssue(string Code, string Reason);
public record SalesCurrency(string Code, int Count)
{
    public override string ToString() => $"{Code} ({Count})";
}
internal record SalesItem(CheckedRow Source, string Hash, string Reason, ExcelInvoice? Invoice);
public sealed class SalesChanged(SalesPreview refreshed) : Stop("XML hoặc điều kiện xuất đã thay đổi. Hãy xem lại và xác nhận trước khi lưu.")
{
    public SalesPreview Refreshed { get; } = refreshed;
}

// The entire filtered list is frozen before paging. Selection never broadens that list.
public sealed class SalesSource
{
    readonly CheckedRow[] rows;
    readonly Dictionary<string,string> references;
    readonly HashSet<string> selected;
    public Run Run { get; }
    public string Basis { get; }
    public int Count => rows.Length;
    public int SelectedCount => rows.Count(i=>selected.Contains(i.Row.Key));
    public SalesSource(Audit report, IEnumerable<CheckedRow> filtered, IEnumerable<string> selection)
    {
        Run = report.Run;
        Basis = report.Basis;
        rows = filtered.ToArray();
        selected = selection.ToHashSet();
        var members = report.Items.ToHashSet();
        if (rows.Any(x=>!members.Contains(x))) throw new Stop("Có dòng không thuộc lượt đang xem.");
        // An original remains on hold even when its replacement is hidden by search or pagination.
        references = report.Items.Where(i=>i.Entry.Reference != null)
            .GroupBy(i=>i.Entry.Reference!.Key)
            .ToDictionary(g=>g.Key, g=>"Có hóa đơn liên quan " + string.Join(", ",g.Select(x=>x.Code).Distinct()));
    }

    public SalesPreview Inspect(Store db, CancellationToken ct = default, IProgress<int>? progress = null)
    {
        ct.ThrowIfCancellationRequested();
        if (db.Get(Run.Id).Scope != Run.Scope) throw new Stop("Hồ sơ hoặc lượt đã thay đổi. Hãy mở lại lịch sử.");
        var saved = db.Rows(Run.Id).ToHashSet();
        var checkedNow = db.Check(Run, rows.Select(x=>x.Row), ct:ct);
        var result = new List<SalesItem>();
        for (int n=0; n<rows.Length; n++)
        {
            ct.ThrowIfCancellationRequested();
            var item = rows[n];
            var e = checkedNow[n];
            var row = item.Row;
            try
            {
                if (row.Tax != Run.Scope.Tax) throw new Stop("Sai MST người bán.");
                if (!saved.Contains(row) || !Run.Scope.Includes(row)) throw new Stop("Ngoài lượt, kỳ hoặc ký hiệu đã chọn.");
                if (item.Business != "") throw new Stop(item.Business + " · Chờ kiểm tra nghiệp vụ");
                if (references.TryGetValue(row.Key,out string? link)) throw new Stop(link);
                if (!e.Ready) throw new Stop(e.Reason.Length>0 ? e.Reason : e.Status);
                if (!item.Entry.Ready || e.Hash != item.Entry.Hash || e.Amounts!=item.Entry.Amounts)
                    throw new Stop("Dữ liệu đã thay đổi so với danh sách. Hãy mở lại lượt.");
                var bytes = Files.Read(db.Full(e.Path),Files.XmlMax);
                if (Files.Sha(bytes) != e.Hash) throw new Stop("XML thay đổi SHA-256.");
                var invoice = ConvertXml(bytes, Run.Scope, row);
                result.Add(new(item,e.Hash,"",invoice));
            }
            catch (Exception ex) when (ex is Stop or IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                result.Add(new(item,e.Hash,ex is Stop ? ex.Message :
                    ex is IOException or UnauthorizedAccessException ? "XML bị khóa hoặc không đọc được." : "Số liệu XML không hợp lệ.",null));
            }
            if (n%10==0 || n+1==rows.Length) progress?.Report((n+1)*100/rows.Length);
        }
        return new(this,result.ToArray(),selected);
    }

    internal static ExcelInvoice ConvertXml(byte[] data, Scope scope, Row source)
    {
        var bill = Reader.Parse(data,out _,out var doc);
        if (bill.Identity.Tax != scope.Tax) throw new Stop("Sai MST người bán.");
        if (!scope.Includes(source) || source.Key != bill.Identity.Key || !source.DateMatches(bill.Identity))
            throw new Stop("Khóa hoặc ngày hóa đơn không khớp.");
        if (bill.Reason != "") throw new Stop(bill.Reason);
        var invoice = ExcelInvoice.ReadData(doc) ?? throw new Stop("Không đọc được hóa đơn.");
        var money = bill.Amounts;
        if (invoice.SellerTax != scope.Tax || invoice.Net != money.Net || invoice.Vat != money.Vat ||
            invoice.Paid != money.Paid || !invoice.Calculated || invoice.Items.Length != money.Lines)
            throw new Stop("Dữ liệu xuất khác XML đã xác minh.");
        // Some issuers already store the full model + C/K series in KHHDon.
        // Never construct column B from the provider's display string.
        var id=bill.Identity;
        if (id.Series.StartsWith(id.Form+"C",StringComparison.Ordinal) ||
            id.Series.StartsWith(id.Form+"K",StringComparison.Ordinal))
            invoice=invoice with {Series=invoice.Series[id.Form.Length..]};
        // The shared purchase parser tolerates malformed optional fields. Sales must distinguish
        // absent values from invalid numbers, particularly discounts on explanatory lines.
        var lines = doc.Elements().Single(x=>x.Name.LocalName=="NDHDon").Elements()
            .Single(x=>x.Name.LocalName=="DSHHDVu").Elements().Where(x=>x.Name.LocalName=="HHDVu");
        int index=0;
        foreach (var line in lines)
        {
            var entry = invoice.Items[index++];
            foreach (var (tag,number) in new[]{("SLuong",entry.Quantity),("DGia",entry.Price),("ThTien",entry.Amount),("STCKhau",entry.Discount)})
            {
                var field = line.Elements().Where(x=>x.Name.LocalName==tag).ToArray();
                if (field.Length>1 || field.Any(x=>x.HasElements || (x.Value.Trim()!="" && number==null)))
                    throw new Stop($"Dòng {index} có {tag} không hợp lệ.");
            }
            if (entry.Order.Length>32767) throw new Stop($"Dòng {index} có STT quá dài.");
            if (entry.Amount.HasValue) _ = entry.Total(index+4);
        }
        return invoice;
    }
}

public sealed class SalesPreview
{
    internal readonly SalesItem[] Items;
    readonly HashSet<string> selection;
    public SalesSource Source { get; }
    internal SalesPreview(SalesSource source, SalesItem[] items, HashSet<string> chosen)
    {
        Source=source;
        Items=items;
        selection=chosen;
    }
    internal bool Matches(SalesPreview other) => Items.Length == other.Items.Length &&
        Items.Zip(other.Items).All(pair=>pair.First.Hash==pair.Second.Hash && pair.First.Reason==pair.Second.Reason &&
            pair.First.Source.Row==pair.Second.Source.Row);
    public SalesPlan Choose(bool selectedOnly=false, string? currency=null)
    {
        var subset=Items.Where(x=>!selectedOnly || selection.Contains(x.Source.Row.Key)).ToArray();
        return new(this,subset,selectedOnly,currency);
    }
}

public sealed class SalesPlan
{
    readonly SalesPreview preview;
    readonly bool selectedOnly;
    internal readonly ExcelInvoice[] Invoices;
    public SalesCurrency[] Choices { get; }
    public string Currency { get; }
    public int SourceCount { get; }
    public int Count => Invoices.Length;
    public int Lines { get; }
    public decimal Net { get; }
    public decimal Vat { get; }
    public decimal Paid { get; }
    public SalesIssue[] Excluded { get; }
    public string SuggestedName
    {
        get
        {
            var s=preview.Source.Run.Scope;
            return FormattableString.Invariant($"MTL-BANRA-{s.Tax}-{s.From:yyyyMMdd}-{s.To:yyyyMMdd}-{Count}HD-{Currency}.xlsx");
        }
    }
    internal SalesPlan(SalesPreview preview, SalesItem[] subset, bool selectedOnly, string? currency)
    {
        this.preview=preview;
        this.selectedOnly=selectedOnly;
        SourceCount=subset.Length;
        var problems=new List<SalesIssue>();
        var valid=new List<SalesItem>();
        foreach (var group in subset.GroupBy(x=>x.Source.Row.Key))
        {
            bool conflict=group.Select(x=>x.Hash).Where(x=>x!="").Distinct().Skip(1).Any();
            bool used=false;
            foreach (var item in group)
            {
                string reason=conflict ? "Cùng khóa có nhiều phiên bản XML." : item.Reason;
                if (reason=="" && used) reason="Trùng chứng từ và SHA-256.";
                if (reason!="") problems.Add(new(item.Source.Code,reason));
                else { valid.Add(item); used=true; }
            }
        }
        Choices=valid.GroupBy(i=>i.Source.Entry.Currency).OrderByDescending(g=>g.Key=="VND")
            .ThenBy(g=>g.Key).Select(g=>new SalesCurrency(g.Key,g.Count())).ToArray();
        Currency=currency??Choices.FirstOrDefault()?.Code??"";
        var keep=new List<ExcelInvoice>();
        foreach (var x in valid)
            if (x.Source.Entry.Currency==Currency) keep.Add(x.Invoice!);
            else problems.Add(new(x.Source.Code,"Khác loại tiền · "+x.Source.Entry.Currency));
        Invoices=InvoiceWorkbook.Sorted(keep);
        Excluded=problems.ToArray();
        if (Count>1_048_570 || Invoices.Sum(i=>(long)i.Items.Length)>1_048_571)
            throw new Stop("Quá giới hạn Excel. Hãy thu hẹp bộ lọc.");
        Lines=Invoices.Sum(i=>i.Items.Length);
        Net=Invoices.Sum(i=>i.Net!.Value);
        Vat=Invoices.Sum(i=>i.Vat!.Value);
        Paid=Invoices.Sum(i=>i.Paid!.Value);
    }

    public string Save(Store db, string path, CancellationToken ct=default, IProgress<int>? progress=null)
    {
        ct.ThrowIfCancellationRequested();
        if (Count==0) throw new Stop("Không có hóa đơn đủ điều kiện.");
        if (!string.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains(':')) throw new Stop("Hãy chọn tệp .xlsx.");
        var fresh=preview.Source.Inspect(db,ct,progress);
        if (!preview.Matches(fresh)) throw new SalesChanged(fresh);
        var plan=fresh.Choose(selectedOnly,Currency);
        if ((Count,Lines,Net,Vat,Paid)!=(plan.Count,plan.Lines,plan.Net,plan.Vat,plan.Paid))
            throw new SalesChanged(fresh);
        var full=Path.GetFullPath(path);
        var dir=Path.GetDirectoryName(full)!;
        var temp=Path.Combine(dir,$".{Guid.NewGuid():N}.tmp");
        try
        {
            ct.ThrowIfCancellationRequested();
            InvoiceWorkbook.WriteSales(temp,plan.Invoices,ct);
            Verify(temp,ct);
            for(int i=0;i<10000;i++)
            {
                ct.ThrowIfCancellationRequested();
                var output=i==0?full:Path.Combine(dir,$"{Path.GetFileNameWithoutExtension(full)} ({i}).xlsx");
                if(File.Exists(output)||Directory.Exists(output))continue;
                try { File.Move(temp,output,overwrite:false); return output; }
                catch(IOException) when (File.Exists(output)) { }
            }
            throw new Stop("Có quá nhiều tệp trùng tên. Hãy chọn tên khác.");
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    void Verify(string path,CancellationToken ct)
    {
        XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var zip=ZipFile.OpenRead(path);
        XElement Read(string part)
        {
            ct.ThrowIfCancellationRequested();
            using var stream=(zip.GetEntry(part)??throw new Stop("Thiếu thành phần Excel.")).Open();
            return XElement.Load(stream);
        }
        var names=Read("xl/workbook.xml").Descendants(ns+"sheet").Select(x=>(string?)x.Attribute("name"));
        if (!names.SequenceEqual(["Hóa đơn","Hàng hóa"])) throw new Stop("Sai cấu trúc workbook.");
        _=Read("xl/styles.xml");
        for(int page=1;page<=2;page++)
        {
            var data=Read($"xl/worksheets/sheet{page}.xml").Element(ns+"sheetData")!;
            var rows=data.Elements(ns+"row").ToArray();
            if (rows.Length!=(page==1?6+Count:5+Math.Max(1,Lines))) throw new Stop("Sai số dòng Excel.");
            var summary=(page==1?rows[3]:rows[^1]).Elements(ns+"c").ToArray();
            void Check(int col,decimal total)
            {
                if ((decimal?)summary[col].Element(ns+"v")!=total) throw new Stop("Tổng Excel khác bản xem trước.");
            }
            if (page==1) { Check(2,Count);Check(5,Net);Check(7,Vat);Check(9,Paid); }
            else
            {
                Check(6,Invoices.SelectMany(i=>i.Items).Sum(x=>x.Quantity??0m));
                Check(8,Invoices.SelectMany(i=>i.Items).Sum(x=>x.Amount??0m));
            }
            int next=page==1?6:4;
            foreach(var invoice in Invoices)
            {
                ct.ThrowIfCancellationRequested();
                for(int i=0; i<(page==1?1:invoice.Items.Length); i++)
                {
                    var cells=rows[next++].Elements(ns+"c").ToArray();
                    void Amount(int column,decimal? expected)
                    {
                        if ((decimal?)cells[column].Element(ns+"v")!=expected)
                            throw new Stop($"Số liệu tại dòng {next} khác XML.");
                    }
                    if (cells.Length!=10 || cells[0].Value!=invoice.Number || cells[1].Value!=invoice.Series)
                        throw new Stop($"Sai số hoặc ký hiệu hóa đơn tại dòng {next}.");
                    if (page==1)
                    {
                        if(cells[4].Value!=invoice.SellerTax)throw new Stop("MST bán không khớp.");
                        Amount(7,invoice.Net);Amount(8,invoice.Vat);Amount(9,invoice.Paid);
                    }
                    else
                    {
                        var item=invoice.Items[i];
                        Amount(6,item.Quantity);Amount(7,item.Price);Amount(8,item.Amount);Amount(9,item.Rate);
                    }
                }
            }
        }
    }
}
