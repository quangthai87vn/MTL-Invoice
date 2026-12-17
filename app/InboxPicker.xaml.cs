using System.Windows;
using System.Windows.Controls;

namespace MTLInvoice;

public partial class InboxPicker : Window
{
    readonly HashSet<string> found;
    internal string[]? Accounts => All.IsChecked == true ? null : Choices.Children.OfType<CheckBox>()
        .Where(x => x.IsChecked == true).Select(x => (string)x.Tag).ToArray();

    internal InboxPicker(IEnumerable<Inbox> boxes, string[]? selected)
    {
        InitializeComponent();
        found = boxes.Select(b => b.Account).ToHashSet(StringComparer.OrdinalIgnoreCase);
        All.IsChecked = selected == null;
        foreach (var address in found.Union(selected ?? [], StringComparer.OrdinalIgnoreCase).Order())
        {
            var choice = new CheckBox {
                Tag = address, Content = new TextBlock { Text = address + (found.Contains(address) ? "" : "  ·  Chưa đồng bộ"), MaxWidth = 310, TextTrimming = TextTrimming.CharacterEllipsis },
                Foreground = (System.Windows.Media.Brush)FindResource("Ink"),
                ToolTip = found.Contains(address) ? address : address + "  ·  Chưa đồng bộ INBOX",
                IsChecked = selected == null || selected.Contains(address, StringComparer.OrdinalIgnoreCase)
            };
            choice.Click += (_, _) => { All.IsChecked = false; ValidateChoice(); };
            Choices.Children.Add(choice);
        }
        ValidateChoice();
    }

    void ValidateChoice()
    {
        var selected = Accounts;
        Save.IsEnabled = found.Count > 0 && (selected == null || selected.Any(found.Contains));
        Note.Text = found.Count == 0 ? "Chưa tìm thấy INBOX. Hãy mở Thunderbird và đồng bộ thư."
            : !Save.IsEnabled ? "Chọn ít nhất một hộp thư đã đồng bộ."
            : selected != null && selected.Any(a => !found.Contains(a)) ? "Có hộp thư chưa đồng bộ. Ứng dụng sẽ thử lại ở lượt sau." : "";
    }

    void ToggleAll(object sender, RoutedEventArgs e)
    {
        foreach (CheckBox choice in Choices.Children)
            choice.IsChecked = All.IsChecked == true && found.Contains((string)choice.Tag);
        ValidateChoice();
    }
    void Apply(object sender, RoutedEventArgs e) => DialogResult = true;
}
