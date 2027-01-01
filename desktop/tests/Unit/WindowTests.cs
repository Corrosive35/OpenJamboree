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

    (MainViewModel Vm, MainWindow Window) Open(string language)
    {
        var zip = t.Zip($"p{Guid.NewGuid():N}.zip", ("recomplauncher.json", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "recomplauncher.json"))));
        var settings = Settings.Load(t["config"]);
        settings.InstallDir = t["install"]; settings.Language = language;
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

    void BuiltGame()
    {
        foreach (var f in new[] { "games/openjamboree_build.json", "games/release-0.0.0-dev.txt", "games/SuperMarioPartyJamboree", "games/SuperMarioPartyJamboree.exe", ".openjamboree-launcher/files.txt" }) t.Write("install/" + f);
        t.Write("install/.openjamboree-launcher/package.txt", "1");
        t.Write("install/games/SuperMarioPartyJamboree.ini", "[LAN]\nonline=1\nonline_host=auto\n");
    }

    static Button Find(Window w, string text) => w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == text);

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public async Task Files_are_sorted_then_install_is_allowed(string language) => await Session.Dispatch(() =>
    {
        var (vm, w) = Open(language);
        Shot(w, $"setup-empty-{language}");
        Assert.False(Find(w, vm.L.Install).IsEnabled);
        vm.Pick([t.Write("my [0100965017338800][v458752].nsp"), t.Write("prod.keys"), t.Write("Super Mario Party Jamboree [0100965017338000][v0].nsp")]);
        Assert.EndsWith("8000][v0].nsp", vm.Inputs[0].Path); Assert.EndsWith("8800][v458752].nsp", vm.Inputs[1].Path); Assert.EndsWith("prod.keys", vm.Inputs[2].Path);
        Shot(w, $"setup-filled-{language}");
        Assert.True(Find(w, vm.L.Install).IsEnabled);
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task Without_ids_in_the_names_the_bigger_file_is_the_base_game() => await Session.Dispatch(() =>
    {
        var (vm, w) = Open("en");
        vm.Pick([t.Write("patch.nsp", "small"), t.Write("party.nsp", "much bigger file")]);
        Assert.EndsWith("party.nsp", vm.Inputs[0].Path); Assert.EndsWith("patch.nsp", vm.Inputs[1].Path);
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task Ready_screen_reads_and_writes_the_online_setting() => await Session.Dispatch(async () =>
    {
        BuiltGame();
        var (vm, w) = Open("fr");
        Assert.True(vm.IsReady);
        Assert.Equal(1, vm.SettingRows.Single().Selected);
        vm.SettingRows[0].Selected = 0;
        Assert.Contains("online=0", File.ReadAllText(t["install/games/SuperMarioPartyJamboree.ini"]));
        vm.OfferUpdate(new Release(new Version(0, 4, 19, 1), "https://example.invalid", "https://example.invalid", 1, null));
        Shot(w, "ready-fr");
        // the dump is gone: updating would leave a game that can't be rebuilt
        Assert.False(await vm.UpdateAsync());
        Assert.Equal(vm.L.UpdateNeedsFiles, vm.UpdateText);
        w.Width = w.MinWidth; w.Height = w.MinHeight;
        Shot(w, "ready-fr-small");
        w.Close();
        return true;
    }, default);

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task Without_the_files_the_installed_game_data_is_enough(string language) => await Session.Dispatch(() =>
    {
        BuiltGame();
        t.Write("install/.openjamboree-launcher/package.txt", "0");   // an older one: the setup screen
        t.Write("install/data/dump/exefs/main"); t.Write("install/data/dump/romfs/x");
        var (vm, w) = Open(language);
        vm.Pick([t["deleted.nsp"]], vm.Inputs[0]);
        w.Width = w.MinWidth; w.Height = w.MinHeight;
        Shot(w, $"setup-data-{language}");
        Assert.True(Find(w, vm.L.Install).IsEnabled);
        Assert.All(vm.Inputs, i => { Assert.Equal(vm.L.FileNotNeeded, i.Display); Assert.False(i.IsGone); });
        Fits(w, $"setup with data, {language}");
        Directory.Delete(t["install/data"], true);
        vm.EditFiles(); Dispatcher.UIThread.RunJobs();
        Assert.False(Find(w, vm.L.Install).IsEnabled);
        Assert.Equal(vm.L.FileGone, vm.Inputs[0].Display); Assert.Equal(vm.L.NotPicked, vm.Inputs[1].Display);
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task A_long_translated_error_and_its_log_fit() => await Session.Dispatch(() =>
    {
        var (vm, w) = Open("fr");
        vm.Preview(Screen.Working, 0.63, "Compiling game code: 142/431 files", "");
        Shot(w, "working-fr");
        for (var i = 0; i < 60; i++) vm.Log.Add($"  compiled {i * 7}/431 ({i * 3}s)");
        vm.Preview(Screen.Failed, 0.63, "", "Your prod.keys can't open base.nsp. Dump prod.keys again from your Switch.");
        Assert.StartsWith("Vos prod.keys", vm.Error);
        Shot(w, "failed-fr");
        w.Close();
        return true;
    }, default);

    [Fact]
    public async Task Another_language_changes_the_open_window_and_is_remembered() => await Session.Dispatch(() =>
    {
        BuiltGame();
        var (vm, w) = Open("de");
        vm.OfferUpdate(new Release(new Version(0, 4, 19, 1), "https://example.invalid", "https://example.invalid", 1, null));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Spielen", w.FindControl<Button>("PlayButton")!.Content);
        var list = w.FindControl<ComboBox>("LanguageList")!;
        list.IsDropDownOpen = true;
        Shot(w, "languages");
        list.SelectedItem = Strings.Match("ja"); list.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        var ja = Strings.Match("ja");
        Assert.Equal(ja.Play, w.FindControl<Button>("PlayButton")!.Content);
        var shown = w.GetVisualDescendants().OfType<TextBlock>().Where(b => b.IsEffectivelyVisible).Select(b => b.Text).ToList();
        foreach (var s in new[] { ja.Tagline, ja.ReadyTitle, ja.Saves, ja.Upstream("Online play"), ja.UpdateAvailable("0.4.19.1") }) Assert.Contains(s, shown);
        Assert.DoesNotContain("Spielstände", shown);
        Assert.Equal(1, w.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name != "LanguageList").SelectedIndex);   // the setting it had
        Assert.Contains("online=1", File.ReadAllText(t["install/games/SuperMarioPartyJamboree.ini"]));
        Assert.Equal("ja", Settings.Load(t["config"]).Language);
        w.Close();
        return true;
    }, default);

    public static TheoryData<string> Languages => new(Strings.All.Select(l => l.Code));

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task Every_screen_fits_the_smallest_window(string language) => await Session.Dispatch(() =>
    {
        var (vm, w) = Open(language);
        w.Width = w.MinWidth; w.Height = w.MinHeight;
        void Check(string screen) { Shot(w, $"{language}-{screen}"); Fits(w, screen); }
        Check("1-setup");
        vm.Preview(Screen.Working, 0.63, "Compiling game code: 142/431 files", "");
        Check("2-working");
        vm.Preview(Screen.Failed, 0.63, "", "Unpacking the game failed: no permission to read the .nsp files or to write the game folder.");
        Check("3-failed");
        BuiltGame();
        vm.OfferUpdate(new Release(new Version(0, 4, 19, 1), "https://example.invalid", "https://example.invalid", 1, null));
        vm.ChooseFolder(t["install"]);
        Check("4-ready");
        w.Close();
        var q = new ConfirmWindow(); q.Show();
        Shot(q, $"{language}-5-quit"); Fits(q, "quit");
        q.Close();
        return true;
    }, default);

    /// <summary>no text is cut by its own box, leaves the window or runs into another one</summary>
    static void Fits(Window w, string screen)
    {
        var seen = new List<(string Text, Rect Box)>();
        foreach (var b in w.GetVisualDescendants().OfType<TextBlock>().Where(b => b.IsEffectivelyVisible && b.Text?.Length > 0 && b.FindAncestorOfType<ListBox>() == null))
        {
            var box = new Rect(b.Bounds.Size).TransformToAABB(b.TransformToVisual(w)!.Value);
            if (b.TextTrimming == Avalonia.Media.TextTrimming.None)
                Assert.True(b.TextLayout.Width <= b.Bounds.Width + 1 && b.TextLayout.Height <= b.Bounds.Height + 1, $"{screen}: \"{b.Text}\" is cut");
            if (b.FindAncestorOfType<ScrollViewer>() is { } s && s.FindAncestorOfType<ScrollViewer>() == null)
                box = box.Intersect(new Rect(s.Bounds.Size).TransformToAABB(s.TransformToVisual(w)!.Value));   // the rest can be scrolled to
            if (box.Width <= 0 || box.Height <= 0) continue;
            Assert.True(new Rect(w.ClientSize).Inflate(1).Contains(box), $"{screen}: \"{b.Text}\" leaves the window ({box})");
            foreach (var (text, other) in seen)
                Assert.False(box.Deflate(1).Intersects(other), $"{screen}: \"{b.Text}\" runs into \"{text}\"");
            seen.Add((b.Text!, box));
        }
        Assert.True(seen.Count > 2, screen + ": nothing was drawn");
    }
}
