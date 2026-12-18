using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace Collector;

// Read values only. XLSX is never opened by Office, linked workbooks are not resolved.
public sealed class Statements
{
    public static readonly string[] Fields=["MST bán","Mẫu số","Ký hiệu","Số hóa đơn","Ngày lập","Tiền tệ","Trước thuế","Thuế GTGT","Thanh toán","Số dòng","Phát hành","Phản hồi CQT","Loại chứng từ"];
    public string[] Sheets {get;}
    readonly string[] paths;
    readonly byte[] data;
    const int MaxRows=50000,MaxColumns=160;
    static XDocument Read(ZipArchive z,string name)
    {
        var e=z.GetEntry(name)??throw new Stop("Không thấy trang tính trong XLSX.");
        if(e.Length>Files.Max)throw new Stop("Trang tính quá lớn.");
        using var input=e.Open();
        var buf=new byte[(int)e.Length];
        input.ReadExactly(buf);if(input.ReadByte()!=-1)throw new Stop("Kích thước trang tính không hợp lệ.");
        var config=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Files.Max};
        using(var check=XmlReader.Create(new MemoryStream(buf),config)){
            int n=0;while(check.Read())if(check.Depth>64||++n>1800000)throw new Stop("Trang tính quá phức tạp.");
        }
        using var reader=XmlReader.Create(new MemoryStream(buf),config);
        return XDocument.Load(reader);
    }
    static IEnumerable<XElement> Nodes(XContainer x,string name)=>x.Descendants().Where(e=>e.Name.LocalName==name);
    public Statements(string file)
    {
        data=Files.Read(file,Files.Max);
        if(Path.GetExtension(file).Equals(".csv",StringComparison.OrdinalIgnoreCase)){
            Sheets=["CSV"];paths=[];return;
        }
        if(!Path.GetExtension(file).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))throw new Stop("Chọn bảng kê CSV hoặc XLSX.");
        using var z=new ZipArchive(new MemoryStream(data,false));
        if(z.Entries.Count>1000||z.Entries.Select(x=>x.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=z.Entries.Count ||
            z.Entries.Any(e=>e.FullName.Contains("vbaProject",StringComparison.OrdinalIgnoreCase) || e.FullName.Contains("..")))
            throw new Stop("Từ chối XLSX có macro hoặc tên mục bất thường.");
        var doc=Read(z,"xl/workbook.xml");
        if(Nodes(doc,"workbookPr").Any(e=>(string?)e.Attribute("date1904") is "1" or "true"))throw new Stop("Hãy xuất lại ngày dạng văn bản dd/MM/yyyy.");
        var rel=Nodes(Read(z,"xl/_rels/workbook.xml.rels"),"Relationship")
            .Where(r=>r.Attribute("TargetMode")?.Value!="External").ToDictionary(r=>r.Attribute("Id")!.Value,r=>r.Attribute("Target")!.Value);
        var sheets=Nodes(doc,"sheet").Where(s=>s.Attribute("state")?.Value is null or "visible").ToArray();
        Sheets=sheets.Select(s=>s.Attribute("name")!.Value).ToArray();
        paths=sheets.Select(s=>rel[s.Attributes().Single(x=>x.Name.LocalName=="id").Value])
            .Select(p=>p.StartsWith('/')?p[1..]:"xl/"+p).ToArray();
        if(paths.Length==0||paths.Any(p=>!p.StartsWith("xl/worksheets/")||p.Contains("..")))throw new Stop("Không xác định được trang tính.");
    }
    public List<string[]> Values(int sheet)
    {
        var rows=new List<string[]>();
        void Add(string[] values){
            if(values.Length>MaxColumns||rows.Count>=MaxRows || values.Any(v=>v.Length>4096))throw new Stop("Bảng kê vượt giới hạn 50.000 dòng, 160 cột hoặc ô quá dài.");
            rows.Add(values);
        }
        if(paths.Length==0){
            using var content=new MemoryStream(data,false);
            using var csv=new TextFieldParser(content,new UTF8Encoding(false,true),true);
            string line=csv.PeekChars(4096)?.Split('\n')[0]??"";
            var delim=new[]{';','\t',','}.MaxBy(d=>line.Count(c=>c==d));
            csv.SetDelimiters(delim.ToString());csv.HasFieldsEnclosedInQuotes=true;
            while(!csv.EndOfData)Add(csv.ReadFields()??[]);
        }else{
            using var z=new ZipArchive(new MemoryStream(data,false));
            string Rich(XElement x)=>string.Concat(Nodes(x,"t").Select(v=>v.Value));
            string[] strings=z.GetEntry("xl/sharedStrings.xml")==null?[]:Nodes(Read(z,"xl/sharedStrings.xml"),"si").Select(Rich).ToArray();
            foreach(var row in Nodes(Read(z,paths[sheet]),"row")){
                var cells=new List<string>();
                foreach(var c in row.Elements().Where(x=>x.Name.LocalName=="c")){
                    if(Nodes(c,"f").Any())throw new Stop("Bảng có công thức. Xuất lại thành giá trị tĩnh để đối chiếu.");
                    int col=0;
                    foreach(char ch in (c.Attribute("r")?.Value??"").TakeWhile(char.IsAsciiLetterUpper))col=checked(col*26+ch-'A'+1);
                    if(col==0)col=cells.Count+1;
                    if(col<=cells.Count||col>MaxColumns)throw new Stop("Sai thứ tự cột XLSX.");
                    while(cells.Count<col-1)cells.Add("");
                    string v=Nodes(c,"v").FirstOrDefault()?.Value??"";
                    cells.Add((c.Attribute("t")?.Value switch {"s"=>strings[int.Parse(v,CultureInfo.InvariantCulture)],"inlineStr"=>Rich(c),_=>v}).Trim());
                }
                Add(cells.ToArray());
            }
        }
        if(rows.Count<2)throw new Stop("Cần ít nhất một dòng tiêu đề và một dòng hóa đơn.");
        return rows;
    }
    public static int[] Guess(string[] header)
    {
        string[][] aliases=[["MST bán","MST người bán","Mã số thuế người bán","MST NCC"],["Mẫu","Mẫu số","Mẫu hóa đơn"],["Ký hiệu","Seri hóa đơn","Serial"],["Số HĐ","Số hóa đơn"],["Ngày HĐ","Ngày lập","Ngày hóa đơn"],["Tiền tệ","Loại tiền","DVTTe"],["Trước thuế","Tiền trước thuế"],["Thuế","Thuế GTGT","Tiền thuế"],["Thanh toán","Tổng thanh toán","Tổng tiền"],["Số dòng","Dòng"],["Trạng thái","Phát hành","Trạng thái phát hành"],["Phản hồi CQT","Trạng thái CQT"],["Loại chứng từ","Hình thức hóa đơn"]];
        return aliases.Select(a=>Array.FindIndex(header,h=>a.Contains(h.Trim().Replace("hoá","hóa"),StringComparer.OrdinalIgnoreCase))).ToArray();
    }
    public static Row[] Map(Scope scope,List<string[]> data,int header,int[] map,bool vi)
    {
        if(map.Length!=Fields.Length||map.Take(5).Any(x=>x<0)||map.Where(x=>x>=0).Distinct().Count()!=map.Count(x=>x>=0))
            throw new Stop("Ánh xạ 5 cột nhận diện riêng biệt, không dùng trùng cột.");
        var result=new Dictionary<string,Row>();
        for(int j=header+1;j<data.Count;j++)
        {
            var cells=data[j];if(cells.All(string.IsNullOrWhiteSpace))continue;
            string Val(int n)=>map[n]<0||map[n]>=cells.Length?"":cells[map[n]].Trim();
            var err=new Stop($"Dòng {j+1} sai khóa, ngày, MST, kỳ, số tiền hoặc bị trùng. Kiểm tra lại ánh xạ.");
            decimal? Amount(int n)
            {
                var v=Val(n);
                if(v.Length==0)return null;
                if(!System.Text.RegularExpressions.Regex.IsMatch(v,vi?@"^[+-]?(\d+|\d{1,3}(\.\d{3})+)(,\d+)?$":@"^[+-]?(\d+|\d{1,3}(,\d{3})+)(\.\d+)?$") ||
                   v.Count(char.IsDigit)>28||!decimal.TryParse(v,NumberStyles.Number,vi?CultureInfo.GetCultureInfo("vi-VN"):CultureInfo.InvariantCulture,out var number))throw err;
                return number;
            }
            if(!DateOnly.TryParseExact(Val(4),["d/M/yyyy","dd/MM/yyyy","yyyy-MM-dd"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)){
                if(!int.TryParse(Val(4),out int days)||days<10000||days>100000)throw err;
                date=DateOnly.FromDateTime(DateTime.FromOADate(days));
            }
            int lines=-1;
            if(Val(9)!=""&&(!int.TryParse(Val(9),out lines)||lines<0))throw err;
            if(Enumerable.Range(10,3).Any(n=>Val(n).Length>90||Val(n).Contains("://")||Val(n).Contains('@'))||Val(5).Length>5)throw err;
            var listed=new Money(Val(5).ToUpperInvariant(),Amount(6),Amount(7),Amount(8),lines);
            string form=Val(1),series=Val(2).ToUpperInvariant();
            if(series.Length==7&&series.StartsWith(form))series=series[form.Length..];
            var row=new Row(Val(0),form,series,Val(3),date,Val(10),"","statement",Val(11),Val(12),listed);
            if(!row.Valid||!scope.Includes(row)||!result.TryAdd(row.Key,row))throw err;
        }
        if(result.Count==0)throw new Stop("Không có khóa hóa đơn để đối chiếu.");
        return result.Values.ToArray();
    }
}
