using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace MTLInvoice;

public partial class FilterWindow : Window
{
    internal InvoiceFilter Filter { get; private set; }
    static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    bool invalidDate;

    internal FilterWindow(InvoiceFilter filter, IEnumerable<Outcome> rows, IEnumerable<string> accounts)
    {
        InitializeComponent();
        Filter = filter;
        static void Fill(ComboBox box, IEnumerable<string> choices, string current)
        {
            var values = choices.Append(current).Where(s => s != "").Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
            box.ItemsSource = values.Prepend("Tất cả").ToArray();
            box.SelectedIndex = values.FindIndex(x => x.Equals(current, StringComparison.OrdinalIgnoreCase)) + 1;
        }
        var receipts = rows.SelectMany(r => r.Receipts).ToArray();
        Fill(AccountChoice, accounts.Concat(receipts.Select(r => r.Account)), filter.Account);
        Fill(Origin, receipts.Select(r => r.Source), filter.Source);
        Fill(Tax, rows.Where(r => r.Data != null).SelectMany(r => r.Data!.Items).Select(i => i.Tax), filter.Tax);
        StartDay.SelectedDate = filter.From;
        EndDay.SelectedDate = filter.To;
        InvoiceNumber.Text = filter.Number;
        Series.Text = filter.Series;
        Seller.Text = filter.Seller;
        Buyer.Text = filter.Buyer;
        Minimum.Text = filter.Minimum?.ToString("#,0.##", Vi) ?? "";
        Maximum.Text = filter.Maximum?.ToString("#,0.##", Vi) ?? "";
        Product.Text = filter.Product;
        NoBuyerTax.IsChecked = filter.MissingBuyerTax;
    }

    void Clear(object sender, RoutedEventArgs e)
    {
        Filter = new();
        DialogResult = true;
    }

    void DateError(object sender, DatePickerDateValidationErrorEventArgs e)
    {
        e.ThrowException = false;
        invalidDate = true;
        Warning.Text = "Ngày không hợp lệ. Hãy kiểm tra lại theo dạng ngày/tháng/năm.";
    }

    void Apply(object sender, RoutedEventArgs e)
    {
        if (invalidDate) { invalidDate = false; Warning.Text = "Kiểm tra lại ngày đã chọn rồi nhấn Áp dụng."; return; }
        if (StartDay.SelectedDate > EndDay.SelectedDate)
        { Warning.Text = "Ngày bắt đầu phải trước hoặc trùng ngày kết thúc."; return; }
        if (!InvoiceFilter.TryMoney(Minimum.Text, out var min) || !InvoiceFilter.TryMoney(Maximum.Text, out var max))
        { Warning.Text = "Số tiền không hợp lệ. Ví dụ 1500000 hoặc 1.500.000."; return; }
        if (min > max) { Warning.Text = "Số tiền tối thiểu phải nhỏ hơn hoặc bằng số tiền tối đa."; return; }
        static string Choice(ComboBox box) => box.SelectedIndex <= 0 ? "" : (string)box.SelectedItem;
        Filter = new(StartDay.SelectedDate, EndDay.SelectedDate, Choice(AccountChoice), Choice(Origin),
            InvoiceNumber.Text.Trim(), Series.Text.Trim(), Seller.Text.Trim(), Buyer.Text.Trim(), min, max,
            Product.Text.Trim(), Choice(Tax), NoBuyerTax.IsChecked == true);
        DialogResult = true;
    }
}
