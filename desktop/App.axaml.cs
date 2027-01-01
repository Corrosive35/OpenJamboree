// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using OpenJamboree.Desktop.Views;

namespace OpenJamboree.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Program.Options is { } options)
        {
            var vm = new MainViewModel(options.CreateSetup(), options.LoadSettings());
            desktop.MainWindow = new MainWindow(vm);
            desktop.MainWindow.Opened += async (_, _) =>
            {
                if (vm.IsReady && options.Play) await vm.PlayAsync();
                else await vm.ResumeUpdateAsync();
            };
            desktop.MainWindow.Opened += async (_, _) => await vm.CheckForUpdateAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
