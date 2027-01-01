// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenJamboree.Desktop.Core;

namespace OpenJamboree.Desktop.Views;

public partial class MainWindow : Window
{
    bool quitting;
    MainViewModel Vm => (MainViewModel)DataContext!;

    public MainWindow() => InitializeComponent();

    public MainWindow(MainViewModel vm) : this()
    {
        DataContext = vm;
        void ToLogEnd() { if (vm.ShowLog && vm.Log.Count > 0) LogList.ScrollIntoView(vm.Log.Count - 1); }
        vm.Log.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Add) ToLogEnd(); };
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.ShowLog)) Dispatcher.UIThread.Post(ToLogEnd, DispatcherPriority.Background); };
        AddHandler(DragDrop.DropEvent, OnDrop);
        Closing += OnClosing;
    }

    async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not InputRow row) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = row.Name,
            FileTypeFilter = [new FilePickerFileType(row.Name) { Patterns = row.Spec.Extensions.Select(x => "*." + x).ToList() }, FilePickerFileTypes.All],
        });
        Vm.Pick(files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList(), row);
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        if (Vm.IsSetup && e.DataTransfer.TryGetFiles() is { } items)
            Vm.Pick(items.Select(f => f.TryGetLocalPath()).OfType<string>().Where(File.Exists).ToList());
    }

    async void OnChangeFolder(object? sender, RoutedEventArgs e)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Strings.InstallFolder });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } dir) Vm.ChooseFolder(dir);
    }

    async void OnInstall(object? sender, RoutedEventArgs e) => await Vm.SetupAsync(false);
    async void OnRepair(object? sender, RoutedEventArgs e) => await Vm.SetupAsync(true);
    async void OnPlay(object? sender, RoutedEventArgs e) => await Vm.PlayAsync();
    void OnCancel(object? sender, RoutedEventArgs e) => Vm.Cancel();
    void OnEditFiles(object? sender, RoutedEventArgs e) => Vm.EditFiles();
    async void OnUpdate(object? sender, RoutedEventArgs e) { if (await Vm.UpdateAsync()) Close(); }

    async void OnSaves(object? sender, RoutedEventArgs e) => await OpenFolder("saves");
    async void OnGameFolder(object? sender, RoutedEventArgs e) => await OpenFolder("game");
    async void OnOpenLog(object? sender, RoutedEventArgs e)
    {
        if (Vm.SetupLog is { } log) await Launcher.LaunchFileInfoAsync(new FileInfo(log)); else await OpenFolder("logs");
    }
    Task OpenFolder(string name) => Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Vm.Folder(name)));
    async void OnWhatsNew(object? sender, RoutedEventArgs e) { if (Vm.ReleasePage is { } url) await Launcher.LaunchUriAsync(new Uri(url)); }
    async void OnSource(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("https://github.com/" + (AppInfo.UpdateRepository is { Length: > 0 } r ? r : "Fulixts/OpenJamboree")));

    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (quitting || !Vm.IsBusy) return;
        e.Cancel = true;
        if (!await new ConfirmWindow().ShowDialog<bool>(this)) return;
        await Vm.StopAsync();   // no compiler left behind
        quitting = true; Close();
    }
}
