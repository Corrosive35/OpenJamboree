// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace OpenJamboree.Desktop.Views;

public partial class ConfirmWindow : Window
{
    public ConfirmWindow() { InitializeComponent(); DataContext = Strings.Current; }
    void OnYes(object? sender, RoutedEventArgs e) => Close(true);
    void OnNo(object? sender, RoutedEventArgs e) => Close(false);
}
