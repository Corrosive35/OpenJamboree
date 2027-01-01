using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using OpenJamboree.Desktop.Core;
using Xunit;

namespace OpenJamboree.Desktop.Tests;

/// <summary>a shell script in the place of prepare.py</summary>
public class SetupProcessTests
{
    static readonly bool Win = OperatingSystem.IsWindows();

    static (GameSetup, PathContext) Make(TempDir t, string windows, string unix)
    {
        var script = Win ? "s.cmd" : "s.sh";
        var json = """{"format":1,"inputs":[{"id":"game","label":"G"}],"prepare":{"program":["C:/Windows/System32/cmd.exe","/bin/sh"],"args":[ARGS],"done":["{install}/games/done"]},"start":{"program":["games/g.exe","games/g"]}}"""
            .Replace("ARGS", Win ? """
                "/c",".\\s.cmd"
                """ : "\"s.sh\"");
        var zip = t.Zip("p.zip", ("recomplauncher.json", json), (script, Win ? "@echo off\r\n" + windows.Replace("\n", "\r\n") : unix));
        return (new GameSetup(new Package(zip), "1"), new PathContext(t["install"], new Dictionary<string, string> { ["game"] = t.Write("g.nsp") }));
    }

    [Fact]
    public async Task Reports_progress_and_ends_ready()
    {
        using var t = new TempDir(); var events = new List<SetupEvent>();
        var (setup, ctx) = Make(t, "echo progress 0.45 Analyzing game code\necho a log line\nmkdir games\necho x> games\\done\necho x> games\\g.exe",
            "echo 'progress 0.45 Analyzing game code'; echo 'a log line'; mkdir games; echo > games/done; echo > games/g");
        await setup.RunAsync(ctx, false, e => { lock (events) events.Add(e); }, default);
        Assert.Contains(new SetupEvent(0.45, "Analyzing game code"), events);
        Assert.Contains(new SetupEvent(null, "a log line"), events);
        Assert.True(setup.IsReady(ctx));
    }

    [Fact]
    public async Task A_failure_gives_the_reason_not_the_issue_link()
    {
        using var t = new TempDir();
        var (setup, ctx) = Make(t, "echo noise\necho The disk is full.\necho To report this, open this link (x):\necho https://example.invalid\nexit /b 1",
            "echo noise; echo 'The disk is full.'; echo 'To report this, open this link (x):'; echo https://example.invalid; exit 1");
        var e = await Assert.ThrowsAsync<SetupFailedException>(() => setup.RunAsync(ctx, false, _ => { }, default));
        Assert.Equal("The disk is full.", e.Message);
        Assert.False(setup.IsReady(ctx));
    }

    [Fact]
    public async Task Installed_game_data_stands_in_for_the_files_until_it_is_refused()
    {
        using var t = new TempDir();
        var (setup, ctx) = Make(t, "mkdir games\necho x> games\\done\necho x> games\\g.exe\necho record> games\\openjamboree_build.json",
            "mkdir -p games; echo > games/done; echo > games/g; echo record > games/openjamboree_build.json");
        await setup.RunAsync(ctx, false, _ => { }, default);
        Assert.Contains("record", File.ReadAllText(t["install/.openjamboree-launcher/game-data.json"]));
        File.Delete(ctx.Inputs["game"]);
        Assert.False(setup.CanRun(ctx));   // a finished setup, but its data is not there
        t.Write("install/data/dump/exefs/main"); t.Write("install/data/dump/romfs/x");
        Assert.True(setup.CanRun(ctx));
        File.Delete(t["install/games/openjamboree_build.json"]);   // as a rebuild stopped halfway leaves it
        Assert.True(setup.CanRun(ctx));
        Assert.False(setup.CanRun(ctx with { Install = t["elsewhere"] }));
    }

    [Fact]
    public async Task Cancel_stops_the_compilers_it_started_too()
    {
        using var t = new TempDir(); using var cancel = new CancellationTokenSource(); var pid = new TaskCompletionSource<int>();
        var (setup, ctx) = Make(t, "powershell -NoProfile -Command \"$PID; Start-Sleep 120\"", "sh -c 'echo $$; sleep 120; true'; true");
        var run = setup.RunAsync(ctx, false, e => { if (int.TryParse(e.Text, out var n)) pid.TrySetResult(n); }, cancel.Token);
        var child = Process.GetProcessById(await pid.Task.WaitAsync(TimeSpan.FromSeconds(60)));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(child.WaitForExit(5000));
        Package.Lock(ctx.Install).Dispose();   // and the folder is free again
    }
}

public sealed class UpdateInstallTests : IDisposable
{
    readonly TempDir t = new(); readonly HttpListener http = new(); readonly byte[] content = RandomNumberGenerator.GetBytes(300_000); readonly string url;

    public UpdateInstallTests()
    {
        for (var port = 20000 + Random.Shared.Next(20000); ; port++)
        {
            try { http.Prefixes.Clear(); http.Prefixes.Add(url = $"http://localhost:{port}/"); http.Start(); break; }
            catch (HttpListenerException) { }
        }
        _ = Task.Run(async () =>
        {
            while (http.IsListening)
            {
                var c = await http.GetContextAsync();
                c.Response.ContentLength64 = content.Length;
                if (c.Request.Url!.AbsolutePath == "/stalls") { await c.Response.OutputStream.WriteAsync(content.AsMemory(0, 1000)); await c.Response.OutputStream.FlushAsync(); continue; }
                await c.Response.OutputStream.WriteAsync(content); c.Response.Close();
            }
        });
    }

    public void Dispose() { http.Close(); t.Dispose(); }
    Release Release(string sha, int extra = 0) => new(new Version(1, 0), url, url + "file", content.Length + extra, sha);

    [Fact]
    public async Task The_new_file_takes_the_old_ones_place()
    {
        var self = t.Write("OpenJamboree.exe", "old"); var last = 0.0;
        await Updater.InstallAsync(Release(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()), self, f => last = f, default);
        Assert.Equal(content, File.ReadAllBytes(self)); Assert.Equal(1, last);
        Assert.False(File.Exists(self + ".new"));
    }

    [Fact]
    public async Task A_download_that_stops_halfway_is_given_up()
    {
        var self = t.Write("OpenJamboree.exe", "old"); var limit = Updater.StallLimit;
        Updater.StallLimit = TimeSpan.FromSeconds(1);
        try { await Assert.ThrowsAsync<InvalidDataException>(() => Updater.InstallAsync(Release("") with { AssetUrl = url + "stalls" }, self, _ => { }, default).WaitAsync(TimeSpan.FromSeconds(20))); }
        finally { Updater.StallLimit = limit; }
        Assert.Equal(["OpenJamboree.exe"], Directory.GetFiles(t.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_damaged_download_changes_nothing(bool wrongHash)
    {
        var self = t.Write("OpenJamboree.exe", "old");
        var release = wrongHash ? Release(new string('0', 64)) : Release(Convert.ToHexString(SHA256.HashData(content)), extra: 1);
        await Assert.ThrowsAsync<InvalidDataException>(() => Updater.InstallAsync(release, self, _ => { }, default));
        Assert.Equal("old", File.ReadAllText(self));
        Assert.Equal(["OpenJamboree.exe"], Directory.GetFiles(t.Path).Select(Path.GetFileName));
    }
}
