using System.Globalization;
using System.Text.RegularExpressions;

namespace MTLInvoice;

internal record InvoiceFilter(
    DateTime? From = null, DateTime? To = null, string Account = "", string Source = "",
    string Number = "", string Series = "", string Seller = "", string Buyer = "",
    decimal? Minimum = null, decimal? Maximum = null, string Product = "", string Tax = "", bool MissingBuyerTax = false)
{
    public int Count => new object?[] { From, To, Account, Source, Number, Series, Seller, Buyer, Minimum, Maximum, Product, Tax }
        .Count(x => x is not (null or "")) + (MissingBuyerTax ? 1 : 0);

    public static bool TryMoney(string text, out decimal? amount)
    {
        amount = null;
        text = text.Trim();
        if (text == "") return true;
        if (!Regex.IsMatch(text, @"^-?(?:[0-9]+|[0-9]{1,3}(?:\.[0-9]{3})+)(?:,[0-9]{1,2})?$")) return false;
        if (!decimal.TryParse(text.Replace(".", "").Replace(',', '.'), NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)) return false;
        amount = value;
        return true;
    }

    static bool Has(string text, string field) => field == "" || Mail.Plain(text).Contains(Mail.Plain(field));
    static bool Is(string text, string field) => field == "" || text.Equals(field, StringComparison.OrdinalIgnoreCase);

    public bool Matches(Outcome row, string quick = "")
    {
        // Both criteria must describe the same delivery, not two unrelated copies.
        if ((Account != "" || Source != "") && !row.Receipts.Any(r => Is(r.Account, Account) && Is(r.Source, Source))) return false;
        if ((From.HasValue || To.HasValue) && (row.Issued is not DateTime issued ||
            issued.Date < From?.Date || issued.Date > To?.Date)) return false;
        var data = row.Data;
        if (MissingBuyerTax && data?.BuyerTax != "") return false;
        var bill = row.File?.Bill;
        var seller = $"{bill?.Seller} {bill?.Tax}";
        var buyer = $"{data?.Buyer} {data?.BuyerTax}";
        var series = data?.Series ?? bill?.Series ?? "";
        if (!Has(bill?.Number ?? "", Number) || !Has(series, Series) || !Has(seller, Seller) || !Has(buyer, Buyer)) return false;
        if ((Minimum.HasValue || Maximum.HasValue) && (data?.Total is not decimal total || total < Minimum || total > Maximum))
            return false;
        if ((Product != "" || Tax != "") && data?.Items.Any(i => Is(i.Tax, Tax) && Has($"{i.Code} {i.Name}", Product)) != true)
            return false;
        if (quick == "") return true;
        var summary = $"{row.Number} {row.Detail} {row.Sources} {row.Accounts} {row.MailInfo.Subject} {row.MailInfo.Domain} {row.Day} {seller} {buyer} {series}";
        return Has(summary, quick) || data?.Items.Any(i => Has($"{i.Code} {i.Name}", quick)) == true;
    }
}
