using System.IO.Compression;
using System.Text;
using OpenJamboree.Desktop.Core;
using Xunit;

namespace OpenJamboree.Desktop.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("oj test é ").FullName;
    public string this[string name] => System.IO.Path.Combine(Path, name);
    public string Write(string name, string text = "x") { var p = this[name]; Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!); File.WriteAllText(p, text); return p; }
    public string Zip(string name, params (string Name, string Text)[] files)
    {
        using var zip = ZipFile.Open(this[name], ZipArchiveMode.Create);
        foreach (var (n, t) in files) { using var w = new StreamWriter(zip.CreateEntry(n).Open()); w.Write(t); }
        return this[name];
    }
    public void Dispose() => Directory.Delete(Path, true);
}

public class ManifestTests
{
    readonly Manifest m = Manifest.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "recomplauncher.json")));

    [Fact]
    public void Reads_the_projects_own_manifest()
    {
        Assert.Equal(["game", "update", "keys"], m.Inputs.Select(i => i.Id));
        Assert.Equal(["nsp"], m.Inputs[0].Extensions);
        Assert.Contains(m.Settings, s => s.Id == "online" && s.Choices.Count == 3);
        Assert.Contains("saves", m.Folders.Keys);
    }

    [Fact]
    public void Fills_every_placeholder_of_the_setup_command()
    {
        var root = Path.GetFullPath("somewhere");
        var ctx = new PathContext(root, new Dictionary<string, string> { ["game"] = "b.nsp", ["update"] = "u.nsp", ["keys"] = "my keys" });
        var args = m.ExpandArgs(ctx).ToList();
        Assert.Contains("--base=b.nsp", args); Assert.Contains("--keys=my keys", args);
        Assert.Contains("--data=" + Path.Combine(root, "data"), args);
        Assert.DoesNotContain(args, a => a.Contains('{'));
        Assert.StartsWith(Path.Combine(root, "games"), m.StartPath(ctx));
        Assert.Equal(OperatingSystem.IsWindows(), m.StartPath(ctx).EndsWith(".exe"));
    }

    [Fact]
    public void Leaves_out_an_optional_input_and_refuses_an_unknown_placeholder()
    {
        string Json(string arg) => """{"format":1,"inputs":[{"id":"a","label":"A"},{"id":"b","label":"B","optional":true}],"prepare":{"program":["p.exe","p"],"args":["--a={input:a}","ARG"],"done":["{install}/d"]},"start":{"program":["g.exe","g"]}}""".Replace("ARG", arg);
        var ctx = new PathContext(Path.GetFullPath("x"), new Dictionary<string, string> { ["a"] = "1" });
        Assert.Equal(["--a=1"], Manifest.Parse(Json("--b={input:b}")).ExpandArgs(ctx));
        Assert.Throws<InvalidDataException>(() => Manifest.Parse(Json("{python}")).ExpandArgs(ctx).ToList());
    }
}

public class IniTests
{
    [Fact]
    public void Changes_only_the_value_and_keeps_the_rest()
    {
        using var t = new TempDir();
        var p = t["game.ini"];
        File.WriteAllBytes(p, [.. Encoding.UTF8.Preamble, .. "; é\r\n[LAN]\r\nonline=0\r\n; online=5\r\n[Game]\r\ngame_dump=C:\\a=b\r\n"u8]);
        new IniFile(p).Set(new Dictionary<string, string> { ["LAN/online"] = "1", ["LAN/online_host"] = "auto" });
        var bytes = File.ReadAllBytes(p);
        Assert.Equal("; é\r\n[LAN]\r\nonline_host=auto\r\nonline=1\r\n; online=5\r\n[Game]\r\ngame_dump=C:\\a=b\r\n", Encoding.UTF8.GetString(bytes[3..]));
        Assert.Equal("C:\\a=b", new IniFile(p).Get("Game/game_dump"));
    }

    [Fact]
    public void Follows_the_last_assignment_like_the_game_does()
    {
        using var t = new TempDir();
        var ini = new IniFile(t.Write("g.ini", "online=0\n[LAN]\nonline=1\n"));
        Assert.Equal("1", ini.Get("LAN/online"));
        ini.Set(new Dictionary<string, string> { ["LAN/online"] = "2" });
        Assert.Equal("online=0\n[LAN]\nonline=2\n", File.ReadAllText(t["g.ini"]));
    }

    [Fact]
    public void Creates_a_missing_file()
    {
        using var t = new TempDir();
        var ini = new IniFile(t["new.ini"]);
        Assert.Null(ini.Get("LAN/online"));
        ini.Set(new Dictionary<string, string> { ["LAN/online"] = "1" });
        Assert.Equal("1", ini.Get("LAN/online"));
    }
}

public class PackageTests
{
    [Fact]
    public void Update_removes_old_code_and_keeps_what_the_player_has()
    {
        using var t = new TempDir(); var dir = t["game"];
        new Package(t.Zip("1.zip", ("setup.py", "1"), ("runtime/old.c", "1"), ("docs/gone.md", "1"))).Install(dir, "1", _ => { }, default);
        foreach (var f in new[] { "games/save", "data/dump/x", "gcc/bin/gcc", "runtime/mbedtls/win/lib.a", "docs/mine.txt" }) t.Write("game/" + f);
        new Package(t.Zip("2.zip", ("setup.py", "2"), ("runtime/new.c", "2"))).Install(dir, "2", _ => { }, default);
        var left = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Where(f => f[0] != '.').Order();
        Assert.Equal(["data/dump/x", "docs/mine.txt", "games/save", "gcc/bin/gcc", "runtime/new.c", "setup.py"], left);
        Assert.Equal("2", Package.InstalledVersion(dir));
        Assert.Equal("2", File.ReadAllText(Path.Combine(dir, "setup.py")));
    }

    [Theory]
    [InlineData("../out.txt")]
    [InlineData("games/SuperMarioPartyJamboree.exe")]
    [InlineData("data/dump/exefs/main")]
    public void Refuses_a_package_that_writes_where_it_must_not(string name)
    {
        using var t = new TempDir();
        Assert.Throws<InvalidDataException>(() => new Package(t.Zip("p.zip", ("ok", "1"), (name, "1"))).Install(t["game"], "1", _ => { }, default));
        Assert.Null(Package.InstalledVersion(t["game"]));
        Assert.False(File.Exists(t["game/ok"]));
    }

    [Fact]
    public void An_interrupted_copy_is_not_installed()
    {
        using var t = new TempDir(); using var cancel = new CancellationTokenSource();
        var p = new Package(t.Zip("p.zip", ("a", "1"), ("b", "1")));
        p.Install(t["game"], "1", _ => { }, default);
        Assert.Throws<OperationCanceledException>(() => p.Install(t["game"], "2", _ => cancel.Cancel(), cancel.Token));
        Assert.Null(Package.InstalledVersion(t["game"]));
    }

    [Fact]
    public void A_folder_with_other_files_gets_a_subfolder()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t["empty"]); t.Write("full/photo.jpg");
        new Package(t.Zip("p.zip", ("a", "1"))).Install(t["ours"], "1", _ => { }, default);
        Assert.Equal(t["empty"], Package.ChooseInstallDir(t["empty"]));
        Assert.Equal(t["new"], Package.ChooseInstallDir(t["new"]));
        Assert.Equal(t["ours"], Package.ChooseInstallDir(t["ours"]));
        Assert.Equal(Path.Combine(t["full"], "OpenJamboree"), Package.ChooseInstallDir(t["full"]));
    }

    [Fact]
    public void Only_one_launcher_works_in_a_folder()
    {
        using var t = new TempDir();
        using (Package.Lock(t.Path)) Assert.ThrowsAny<IOException>(() => Package.Lock(t.Path));
        Package.Lock(t.Path).Dispose();
    }
}

public class UpdaterTests
{
    static string Rel(string tag, string asset = "OpenJamboree.exe", bool pre = false, string digest = "\"sha256:ab\"") =>
        $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":{{(pre ? "true" : "false")}},"html_url":"https://x/{{tag}}","assets":[{"name":"{{asset}}","size":5,"digest":{{digest}},"browser_download_url":"https://x/{{tag}}/{{asset}}"}]}""";

    [Fact]
    public void Picks_the_highest_launcher_release_with_a_file_for_this_system()
    {
        var json = $"[{Rel("v9.9.9")},{Rel("launcher-v0.4.9.3")},{Rel("launcher-v0.4.18.2")},{Rel("launcher-v0.4.18.10")},{Rel("launcher-v0.5.0.1", pre: true)},{Rel("launcher-v0.6.0.1", "other.zip")}]";
        var r = Updater.Newest(json, new Version(0, 4, 18, 2), "OpenJamboree.exe");
        Assert.Equal(new Version(0, 4, 18, 10), r!.Version); Assert.Equal("ab", r.Sha256);
        Assert.Null(Updater.Newest(json, new Version(0, 4, 18, 10), "OpenJamboree.exe"));
        Assert.Null(Updater.Newest($"[{Rel("launcher-v1.0.0.1", digest: "null")}]", new Version(0, 1, 0, 0), "OpenJamboree.exe")!.Sha256);
    }
}
