// Draws the real window without a desktop, one picture per screen. SCREENSHOTS=<folder> keeps them.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenJamboree.Desktop.Core;
using OpenJamboree.Desktop.Views;
using Xunit;

namespace OpenJamboree.Desktop.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class WindowTests : IDisposable
{
    static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));
    readonly TempDir t = new();
    public void Dispose() => t.Dispose();

    (MainViewModel Vm, MainWindow Window) Open(bool french)
    {
        Strings.French = french;
        var zip = t.Zip($"p{Guid.NewGuid():N}.zip", ("recomplauncher.json", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "recomplauncher.json"))));
        var settings = Settings.Load(t["config"]);
        settings.InstallDir = t["install"];
        var vm = new MainViewModel(new GameSetup(new Package(zip), "1"), settings);
        var w = new MainWindow(vm); w.Show();
        return (vm, w);
    }

    static void Shot(Window w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("SCREENSHOTS") is { Length: > 0 } dir) { Directory.CreateDirectory(dir); frame.Save(Path.Combine(dir, name + ".png"), new PngBitmapEncoderOptions()); }
    }

    static Button Find(Window w, string text) => w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == text);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Files_are_sorted_then_install_is_allowed(bool french) => await Session.Dispatch(() =>
    {
        var (vm, w) = Open(french);
        Shot(w, $"setup-empty-{(french ? "fr" : "en")}");
        Assert.False(Find(w, Strings.Install).IsEnabled);
        vm.Pick([t.Write("my [0100965017338800][v458752].nsp"), t.Write("prod.keys"), t.Write("Super Mario Party Jamboree [0100965017338000][v0].nsp")]);
        Assert.EndsWith("8000][v0].nsp", vm.Inputs[0].Path); Assert.EndsWith("8800][v458752].nsp", vm.Inputs[1].Path); Assert.EndsWith("prod.keys", vm.Inputs[2].Path);
        Shot(w, $"setup-filled-{(french ? "fr" : "en")}");
        Assert.True(Find(w, Strings.Install).IsEnabled);
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task Without_ids_in_the_names_the_bigger_file_is_the_base_game() => await Session.Dispatch(() =>
    {
        var (vm, w) = Open(false);
        vm.Pick([t.Write("patch.nsp", "small"), t.Write("party.nsp", "much bigger file")]);
        Assert.EndsWith("party.nsp", vm.Inputs[0].Path); Assert.EndsWith("patch.nsp", vm.Inputs[1].Path);
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task Ready_screen_reads_and_writes_the_online_setting() => await Session.Dispatch(async () =>
    {
        foreach (var f in new[] { "games/openjamboree_build.json", "games/release-0.0.0-dev.txt", "games/SuperMarioPartyJamboree", "games/SuperMarioPartyJamboree.exe", ".openjamboree-launcher/files.txt" }) t.Write("install/" + f);
        t.Write("install/.openjamboree-launcher/package.txt", "1");
        t.Write("install/games/SuperMarioPartyJamboree.ini", "[LAN]\nonline=1\nonline_host=auto\n");
        var (vm, w) = Open(true);
        Assert.True(vm.IsReady);
        Assert.Equal(1, vm.SettingRows.Single().Selected);
        vm.SettingRows[0].Selected = 0;
        Assert.Contains("online=0", File.ReadAllText(t["install/games/SuperMarioPartyJamboree.ini"]));
        vm.OfferUpdate(new Release(new Version(0, 4, 19, 1), "https://example.invalid", "https://example.invalid", 1, null));
        Shot(w, "ready-fr");
        // the dump is gone: updating would leave a game that can't be rebuilt
        Assert.False(await vm.UpdateAsync());
        Assert.Equal(Strings.UpdateNeedsFiles, vm.UpdateText);
        w.Width = w.MinWidth; w.Height = w.MinHeight;
        Shot(w, "ready-fr-small");
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task A_long_translated_error_and_its_log_fit() => await Session.Dispatch(() =>
    {
        var (vm, w) = Open(true);
        vm.Preview(Screen.Working, 0.63, "Compiling game code: 142/431 files", "");
        Shot(w, "working-fr");
        for (var i = 0; i < 60; i++) vm.Log.Add($"  compiled {i * 7}/431 ({i * 3}s)");
        vm.Preview(Screen.Failed, 0.63, "", "Your prod.keys can't open base.nsp. Dump prod.keys again from your Switch.");
        Assert.StartsWith("Vos prod.keys", vm.Error);
        Shot(w, "failed-fr");
        w.Close();
        return true;
    }, default);
}
