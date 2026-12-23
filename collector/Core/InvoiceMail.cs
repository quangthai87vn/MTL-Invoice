using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MimeKit;
using MTLInvoice;

namespace Collector;

// These signals can only put a message in the review queue. Only the ledger can approve an XML.
internal static class InvoiceMail {
    const string Mark=@"\b(?:hoa\s*don|hd\s*dt|(?:e[- ]?)?invoice)s?\b";
    const string Serial=@"\b[1-6]?[ck]\d{2}[a-z]{3}(?:\d{1,8})?\b";
    const string Notice=@"\b(?:ket qua (?:kiem tra|xu ly|tiep nhan)|thong bao (?:sai sot|ve viec|tiep nhan)|sai sot|04[ /.-]*ss|bien ban|de nghi thanh toan|xac nhan thanh toan|billing statement|payment reminder)\b";
    const string Number=@"\b(?:so hoa don(?: dien tu)?|hoa don(?: dien tu)?\s+so|so hd|invoice\s*(?:number|no)?|hddt\s*(?:so)?)\s*[.:#-]*\s*[0-9]{1,8}\b";
    const string Lookup=@"\b(?:ma (?:tra cuu|nhan hoa don)|invoice code)\s*[:#-]?\s*[a-z0-9-]{5,64}\b";
    const string Promo=@"\b(?:quang cao|khuyen mai|uu dai|dung thu|hoi thao|tap huan|bang gia|bao gia|huong dan|dang ky|yeu cau xuat|de nghi xuat|nhac no|doi chieu cong no|newsletter|webinar|quotation|proforma)\b";
    const string Delivery=@"\b(?:gui (?:den )?(?:quy khach (?:hang )?)?hoa don|da phat hanh|phat hanh hoa don|invoice (?:attached|issued)|your invoice)\b";
    static string Normalize(string value)=>Regex.Replace(Mail.Plain(value).Replace('_',' '),@"\s+"," ").Trim();
    static bool Has(string text,string pattern)=>Regex.IsMatch(text,pattern,RegexOptions.NonBacktracking|RegexOptions.CultureInvariant);

    internal static bool InvoiceShape(byte[] data){
        // Include malformed and DTD-blocked invoices without trying to resolve external entities.
        var prefix=Encoding.UTF8.GetString(data,0,Math.Min(data.Length,8192)).Replace("\0","");
        return Has(prefix,@"<(?:[\w.-]+:)?(?:HDon|HDonDT|DLHDon|Invoice|InvoiceData)(?:\s|/|>)");
    }
    internal static bool IsPromotion(Letter letter){
        string title=Normalize(letter.Subject);
        return (letter.Domain=="google.com"&&title.StartsWith("cam on ban da dien vao bieu mau"))||Has(title,Promo);
    }
    internal static string? Reason(MimeMessage mail,Letter letter,bool broken,bool known=false){
        string title=Normalize(letter.Subject);
        if(Has(title,Notice))return null;
        string body=mail.TextBody??"";
        if(mail.HtmlBody is {Length:>0 and <=2_000_000} html){
            var doc=new HtmlDocument();
            doc.LoadHtml(html);
            var visible=doc.DocumentNode.Descendants("#text").Where(n=>n.ParentNode?.Name is not ("style" or "script" or "head" or "title"));
            body=body[..Math.Min(body.Length,65536)]+" "+WebUtility.HtmlDecode(string.Join(" ",visible.Select(n=>n.InnerText)));
        }
        string text=title+" "+Normalize(body[..Math.Min(body.Length,65536)]);
        bool pdf=false,named=false;
        foreach(var part in mail.BodyParts.OfType<MimePart>()){
            string name=Normalize(part.FileName??"");
            string ext=Path.GetExtension(name);
            bool isPdf=ext==".pdf"||part.ContentType.MimeType.Equals("application/pdf",StringComparison.OrdinalIgnoreCase);
            if(!isPdf&&ext is not (".zip" or ".xml"))continue;
            pdf|=isPdf;
            if(Has(name,Notice)||Has(name,Promo))continue;
            if(Has(name,Serial)||Has(name,Number)||Has(name,Mark)&&(Has(title,Mark)||Has(name,@"\b\d{3,8}\b")))named=true;
        }
        if(!named&&(Has(text,Notice)||!Has(title,Mark)&&Has(text,Promo)))return null;
        bool identified=Has(text,Mark)&&(Has(text,Number)||Has(text,Serial)||Has(text,Lookup));
        bool delivered=(pdf||broken)&&Has(text,Mark)&&Has(text,Delivery);
        bool familiar=known&&pdf&&Has(title,Mark)&&!Has(text,Promo);
        if(!identified&&!named&&!delivered&&!familiar)return null;
        if(broken)return "Tệp XML/ZIP nghi là hóa đơn bị lỗi hoặc quá giới hạn. Kiểm tra thư gốc.";
        return pdf?"Có dấu hiệu hóa đơn kèm PDF. Cần XML để đối chiếu MST người mua.":
            "Có thông tin nhận diện hóa đơn nhưng thiếu XML và liên kết được hỗ trợ. Kiểm tra thư gốc.";
    }
}
