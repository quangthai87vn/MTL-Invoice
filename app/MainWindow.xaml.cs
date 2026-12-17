using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MTLInvoice;

public partial class MainWindow : Window
{
    readonly string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MTLInvoice", "settings.json");
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(5) };
    readonly Sync engine = new();
    readonly ObservableCollection<Outcome> rows = new();
    readonly ICollectionView view;
    Options options = Options.Default;
    InvoiceFilter filter = new();
    Inbox[] current = [];
    Summary? latest;
    bool settingMailbox;
    CancellationTokenSource? running;
    bool ready, exitRequested;
    string term = "";

    public MainWindow()
    {
        InitializeComponent();
        Email.Text = "Tất cả hộp thư";
        view = CollectionViewSource.GetDefaultView(rows);
        view.SortDescriptions.Add(new(nameof(Outcome.SortDate), ListSortDirection.Descending));
        view.Filter = Match;
        Results.ItemsSource = view;
        SyncMailboxView();
        timer.Tick += async (_, _) => await ScanAsync(false);
    }

    async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(configPath))
            {
                var cfg = JsonSerializer.Deserialize<Options>(File.ReadAllText(configPath));
                if (cfg == null || string.IsNullOrWhiteSpace(cfg.Output) || !Path.IsPathFullyQualified(cfg.Output))
                    throw new JsonException();
                options = cfg;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Status.Text = "Không đọc được cài đặt. Kiểm tra thư mục lưu và các tùy chọn trước khi quét.";
            options = Options.Default with { Auto = false, PortalsEnabled = false };
        }
        From.SelectedDate = options.From;
        Auto.IsChecked = options.Auto;
        Network.IsChecked = options.PortalsEnabled;
        PathLabel.ToolTip = PathLabel.Text = options.Output;
        ready = true;
        if (options.Auto) await ScanAsync(false);
        else Locate();
    }

    Inbox[] Discover()
    {
        try { return Inbox.Find().ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return []; }
    }

    Inbox[] Locate()
    {
        current = options.SelectInboxes(Discover());
        SyncMailboxView();
        Email.Text = options.Accounts switch
        {
            null => "Tất cả hộp thư", [var address] => address, _ => $"{options.Accounts.Length} hộp thư đã chọn"
        };
        Mailboxes.ToolTip = "Chọn hộp thư Thunderbird" + string.Concat(current.Select(x => "\n" + x.Account));
        Connection.Text = current.Length == 0 ? "Chưa kết nối" : $"Tìm thấy {current.Length} hộp thư";
        Dot.Fill = current.Length == 0 ? Brushes.Goldenrod : new SolidColorBrush(Color.FromRgb(89, 229, 176));
        if (current.Length == 0)
            Status.Text = "Chưa đọc được INBOX đã chọn. Mở Thunderbird để đồng bộ thư và kiểm tra lại danh sách hộp thư.";
        return current;
    }

    async void PickInboxes(object sender, RoutedEventArgs e)
    {
        timer.Stop();
        var dialog = new InboxPicker(Discover(), options.Accounts) { Owner = this };
        if (dialog.ShowDialog() != true) { RestartTimer(); return; }
        options = options with { Accounts = dialog.Accounts };
        Remember();
        ResetRows();
        ResetFilters(sender, e);
        AllTab.IsChecked = true;
        await ScanAsync(true);
    }

    void Remember()
    {
        options = options with { From = From.SelectedDate ?? options.From, PortalsEnabled = Network.IsChecked == true, Auto = Auto.IsChecked == true };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
            Store.WriteJson(configPath, options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Không lưu được cài đặt. Thay đổi chỉ áp dụng cho lần mở này.", Title);
        }
        RestartTimer();
    }

    void RestartTimer()
    {
        timer.Stop();
        if (options.Auto && running == null && !exitRequested) timer.Start();
    }

    void ToggleChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        Remember();
        if (sender == Auto)
            Status.Text = options.Auto ? "Sẽ quét lại sau 5 phút khi ứng dụng đang mở." : "Đã tắt tự động quét. Chọn Quét ngay để chạy thủ công.";
        else
            Status.Text = options.PortalsEnabled ? "Lần quét tiếp theo sẽ tải XML từ các trang tra cứu được hỗ trợ." : "Chỉ xử lý tệp đính kèm và đối chiếu XML đã lưu.";
    }

    void DateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready) return;
        if (From.SelectedDate == null) { From.SelectedDate = options.From; return; }
        Remember();
        ResetRows();
        Status.Text = "Đã đổi ngày bắt đầu. Chọn Quét ngay để cập nhật danh sách.";
    }

    void InvalidDate(object sender, DatePickerDateValidationErrorEventArgs e)
    {
        e.ThrowException = false;
        Status.Text = "Vui lòng chọn ngày hợp lệ trên lịch.";
    }

    async void StartStop(object sender, RoutedEventArgs e)
    {
        if (running != null)
        {
            running.Cancel();
            Run.IsEnabled = false;
            Status.Text = "Đang dừng…";
        }
        else await ScanAsync(true);
    }

    void ResetRows()
    {
        rows.Clear();
        latest = null;
        WorkbookStats.Text = "";
        NumMail.Text = NumFiles.Text = NumReview.Text = NumWeb.Text = "0";
        Subtitle.Text = $"Thư từ {options.From:dd/MM/yyyy}";
        UpdateFooter();
    }

    async Task ScanAsync(bool manual)
    {
        if (running != null) return;
        var inboxes = Locate();
        if (inboxes.Length == 0) { RestartTimer(); return; }
        timer.Stop();
        using var source = new CancellationTokenSource();
        running = source;
        RunText.Text = "Dừng";
        RunIcon.Text = "\uE71A";
        Settings.IsEnabled = Change.IsEnabled = OpenExcel.IsEnabled = Filters.IsEnabled = MailboxView.IsEnabled = false;
        Busy.Visibility = Visibility.Visible;
        ResetRows();
        Status.Text = "Đang chuẩn bị…";
        var progress = new Progress<Update>(OnProgress);
        try
        {
            var result = await Task.Run(() => engine.RunAsync(inboxes, options, manual, ((IProgress<Update>)progress).Report, source.Token));
            latest = result;
            Connection.Text = $"Đã quét {result.InboxCount} hộp thư";
            if (result.Missing.Length > 0) Dot.Fill = Brushes.Goldenrod;
            Subtitle.Text = $"Thư từ {options.From:dd/MM/yyyy}     ·     Quét lúc {DateTime.Now:HH:mm, dd/MM/yyyy}";
            var warnings = result.Mailboxes.Where(x => x.Excel.Warning != null).Select(x => $"   ·   {x.Account} — {x.Excel.Warning}");
            Status.Text = $"{result.Created} XML mới   ·   {result.Mailboxes.Length} hộp thư đã xử lý" +
                (result.Missing.Length > 0 ? $"   ·   Chưa đọc được hộp thư {string.Join(", ", result.Missing)}" : "") +
                string.Concat(warnings) +
                (result.Excel.Warning != null ? $"   ·   {result.Excel.Warning}" : "") +
                (result.Unreadable > 0 ? $"   ·   Không đọc được {result.Unreadable} thư" : "") +
                (options.Auto ? $"   ·   Lần quét tiếp theo lúc {DateTime.Now.AddMinutes(5):HH:mm}" : "   ·   Đã tắt tự quét");
        }
        catch (OperationCanceledException)
        {
            Status.Text = "Đã dừng lượt quét. Các tệp đã lưu được giữ nguyên." + (options.Auto ? " Sẽ tự quét lại sau 5 phút." : "");
        }
        catch (Exception error)
        {
            Status.Text = error switch
            {
                UnauthorizedAccessException => "Không đủ quyền đọc thư hoặc ghi tệp. Kiểm tra thư mục lưu.",
                IOException => "Không đọc hoặc ghi được tệp. Kiểm tra hộp thư và dung lượng ổ đĩa.",
                _ => $"Chưa hoàn tất lượt quét ({error.GetType().Name}). Hãy kiểm tra cài đặt và thử lại."
            };
        }
        finally
        {
            running = null;
            Settings.IsEnabled = Change.IsEnabled = OpenExcel.IsEnabled = Run.IsEnabled = Filters.IsEnabled = MailboxView.IsEnabled = true;
            RunText.Text = "Quét ngay";
            RunIcon.Text = "\uE72C";
            Busy.Visibility = Visibility.Collapsed;
            RefreshMailboxStats();
            UpdateFooter();
            if (exitRequested) Close();
            else RestartTimer();
        }
    }

    void OnProgress(Update message)
    {
        if (running == null || running.IsCancellationRequested) return;
        if (message.Message.Length > 0) Status.Text = message.Message;
        if (message.Scanned > 0 && filter.Account == "") NumMail.Text = message.Scanned.ToString();
        if (message.Row is { } row)
        {
            rows.Add(row);
            Empty.Visibility = Results.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    void SyncMailboxView()
    {
        var addresses = current.Select(b => b.Account).Concat(rows.SelectMany(x => x.Receipts.Select(r => r.Account)))
            .Append(filter.Account).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
        settingMailbox = true;
        try
        {
            MailboxView.ItemsSource = addresses.Prepend("Tất cả hộp thư").ToArray();
            MailboxView.SelectedIndex = 1 + addresses.FindIndex(a => a.Equals(filter.Account, StringComparison.OrdinalIgnoreCase));
        }
        finally { settingMailbox = false; }
        RefreshMailboxStats();
    }

    void MailboxViewChanged(object sender, SelectionChangedEventArgs e)
    {
        if (settingMailbox || !ready || MailboxView.SelectedIndex < 0) return;
        filter = filter with { Account = MailboxView.SelectedIndex == 0 ? "" : (string)MailboxView.SelectedItem };
        view.Refresh();
        RefreshMailboxStats();
        UpdateFooter();
    }

    void RefreshMailboxStats()
    {
        var account = filter.Account;
        bool all = account == "";
        var report = latest?.Mailboxes.FirstOrDefault(x => x.Account.Equals(account, StringComparison.OrdinalIgnoreCase));
        var workbook = all ? latest?.Excel : report?.Excel;
        ExcelLabel.Text = all ? "Mở Excel tổng hợp" : "Mở Excel riêng";
        OpenExcel.ToolTip = Path.Combine(options.Output, InvoiceWorkbook.WorkbookName(account));
        WorkbookStats.Text = workbook == null ? "" : workbook.Warning != null && workbook.Count == 0
            ? "Kiểm tra tệp Excel" : $"{workbook.Count} hóa đơn  ·  {workbook.ItemCount} dòng hàng";
        WorkbookStats.ToolTip = workbook?.Warning ?? "Toàn bộ dữ liệu trong tệp Excel của nguồn đang chọn";
        NumMail.Text = (all ? latest?.Scanned : report?.Scanned)?.ToString() ?? "0";
        bool Include(Receipt receipt) => all || receipt.Account.Equals(account, StringComparison.OrdinalIgnoreCase);
        var received = rows.Where(x => x.Receipts.Any(Include)).ToArray();
        NumFiles.Text = received.Count(x => x.File != null).ToString();
        NumReview.Text = received.Count(x => x.File == null).ToString();
        NumWeb.Text = received.Count(x => x.File != null && x.Receipts.Any(r => Include(r) && r.Source != "Đính kèm")).ToString();
    }

    bool Match(object value)
    {
        if (value is not Outcome row) return false;
        if (SavedTab.IsChecked == true && row.File == null || ReviewTab.IsChecked == true && row.File != null) return false;
        return filter.Matches(row, term);
    }

    void PickFilter(object sender, RoutedEventArgs e)
    {
        timer.Stop();
        var dialog = new FilterWindow(filter, rows, current.Select(x => x.Account)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            filter = dialog.Filter;
            SyncMailboxView();
            view.Refresh();
            UpdateFooter();
        }
        RestartTimer();
    }

    void ResetFilters(object sender, RoutedEventArgs e)
    {
        filter = new();
        SyncMailboxView();
        Search.Clear();
        view.Refresh();
        UpdateFooter();
    }

    void UpdateFooter()
    {
        int count = Results.Items.Count;
        var visible = Results.Items.OfType<Outcome>().Where(x => x.Data != null).ToArray();
        Shown.Text = $"{count} / {rows.Count} kết quả";
        if (visible.Length > 0 && visible.All(r => r.Data!.Total.HasValue))
        {
            var total = visible.Sum(r => r.Data!.Total!.Value);
            Shown.Text += "   ·   " + total.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " đ";
        }
        ExportExcel.IsEnabled = running == null && visible.Length > 0;
        FilterLabel.Text = filter.Count == 0 ? "Bộ lọc" : $"Bộ lọc ({filter.Count})";
        Filters.Background = filter.Count == 0 ? Brushes.White : new SolidColorBrush(Color.FromRgb(223, 236, 255));
        ClearFilters.Visibility = filter.Count > 0 || term.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = running != null ? "Đang tìm hóa đơn…" : rows.Count == 0 ? "Chưa có kết quả trong khoảng thời gian này." : "Không có kết quả phù hợp.";
        if (count != 0 && Results.SelectedIndex == -1) Results.SelectedIndex = 0;
    }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        term = Search.Text.Trim();
        SearchHint.Visibility = Search.Text == "" ? Visibility.Visible : Visibility.Hidden;
        view.Refresh();
        UpdateFooter();
    }
    void TabChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        view.Refresh();
        UpdateFooter();
    }
    void Selected(object sender, SelectionChangedEventArgs e)
    {
        if (ShowItem == null) return;
        var row = Results.SelectedItem as Outcome;
        ShowItem.IsEnabled = row != null;
        ShowItem.Content = row?.File != null ? "Xem vị trí tệp" : "Xem chi tiết";
        Shown.ToolTip = "Số kết quả và tổng thanh toán của các hóa đơn có thể xuất Excel.";
    }
    void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; ShowRow(); }
    }
    void ActionClick(object sender, RoutedEventArgs e) => ShowRow();
    void RowOpened(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(Results, element) is DataGridRow) ShowRow();
    }

    void ShowRow()
    {
        if (Results.SelectedItem is not Outcome row) return;
        if (row.File is { } file)
        {
            var path = Path.Combine(options.Output, file.Relative);
            if (File.Exists(path)) OpenExplorer(path, true);
            else MessageBox.Show(this, "Tệp đã được di chuyển hoặc xóa. Chọn Quét ngay để tải lại.", Title);
        }
        else
        {
            MessageBox.Show(this, $"{row.Hint}\n\nTìm tiêu đề trên trong Thunderbird để kiểm tra thư gốc.", "Chi tiết thư cần kiểm tra", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    void SaveSelection(object sender, RoutedEventArgs e)
    {
        var selection = Results.Items.OfType<Outcome>().Where(x => x.File != null).ToArray();
        var dialog = new SaveFileDialog {
            Title = "Xuất hóa đơn và hàng hóa vào tệp mới", DefaultExt = ".xlsx", AddExtension = true,
            Filter = "Excel (*.xlsx)|*.xlsx", InitialDirectory = options.Output, OverwritePrompt = false,
            FileName = $"Hóa đơn đã lọc {DateTime.Now:yyyyMMdd-HHmmss}.xlsx"
        };
        timer.Stop();
        try
        {
            while (dialog.ShowDialog(this) == true)
            {
                if (File.Exists(dialog.FileName) || current.Select(x => x.Account).Append("").Append(filter.Account)
                    .Any(account => string.Equals(Path.GetFullPath(dialog.FileName),
                        Path.GetFullPath(Path.Combine(options.Output, InvoiceWorkbook.WorkbookName(account))), StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, "Hãy chọn tên mới để giữ nguyên tệp có sẵn và bảng tổng hợp.", Title);
                    continue;
                }
                InvoiceWorkbook.Export(dialog.FileName, selection);
                var saved = selection.Count(x => x.Data != null);
                Status.Text = $"Đã xuất {saved} hóa đơn và {selection.Sum(x => x.Data?.Items.Length ?? 0)} dòng hàng vào {dialog.FileName}" +
                    (saved < selection.Length ? $"   ·   Bỏ qua {selection.Length - saved} XML chưa đủ dữ liệu." : "");
                break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        { MessageBox.Show(this, ex is InvalidDataException ? ex.Message : "Không xuất được Excel. Kiểm tra tên tệp và quyền ghi.", Title); }
        finally { RestartTimer(); }
    }

    void OpenWorkbook(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(options.Output, InvoiceWorkbook.WorkbookName(filter.Account));
        if (!File.Exists(path))
        {
            MessageBox.Show(this, "Chọn Quét ngay để tạo bảng Excel từ các hóa đơn XML đã lưu.", Title);
            return;
        }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Win32Exception) { OpenExplorer(path, true); }
    }

    void OpenFolder(object sender, RoutedEventArgs e) => OpenExplorer(options.Output, false);
    void OpenExplorer(string path, bool select)
    {
        try
        {
            if (!select) Directory.CreateDirectory(path);
            var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
            if (select) psi.ArgumentList.Add("/select,");
            psi.ArgumentList.Add(path);
            Process.Start(psi);
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, "Không mở được đường dẫn đã chọn.", Title); }
    }
    void Pick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Chọn nơi lưu XML", InitialDirectory = options.Output };
        if (dialog.ShowDialog(this) != true) return;
        var folder = Path.GetFullPath(dialog.FolderName);
        if (string.Equals(folder, options.Output, StringComparison.OrdinalIgnoreCase)) return;
        options = options with { Output = folder };
        PathLabel.ToolTip = PathLabel.Text = folder;
        Remember();
        ResetRows();
        Status.Text = "Lượt sau sẽ lưu vào thư mục mới. Các tệp cũ vẫn ở vị trí ban đầu.";
    }
    void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (running == null) return;
        e.Cancel = true;
        exitRequested = true;
        running.Cancel();
    }
}
