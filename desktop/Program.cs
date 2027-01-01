// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
//   OpenJamboree                    the window
//   OpenJamboree --play             the window, starting the game right away when it is built (for a Steam shortcut)
//   OpenJamboree --setup [--install-dir DIR] --input game=... --input update=... --input keys=...
//                                   the same setup without a window; exit 0 = the game is ready. An update of an
//                                   installed game can leave the inputs out
//   OpenJamboree --update           replaces this launcher with the newest release, if there is one, and opens it
//                                   (--releases URL: another list of releases, for tests/update.py)
//   OpenJamboree --self-test        checks the package inside this launcher (CI)
using Avalonia;
using OpenJamboree.Desktop.Core;

namespace OpenJamboree.Desktop;

public sealed class Options
{
    public bool Play, Setup, Update, SelfTest;
    public string? InstallDir, ConfigDir, Payload, Releases;
    public Dictionary<string, string> Inputs = [];

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value");
            switch (args[i])
            {
                case "--play": o.Play = true; break;
                case "--setup": o.Setup = true; break;
                case "--update": o.Update = true; break;
                case "--self-test": o.SelfTest = true; break;
                case "--install-dir": o.InstallDir = Path.GetFullPath(Value()); break;
                case "--config-dir": o.ConfigDir = Path.GetFullPath(Value()); break;
                case "--releases": o.Releases = Value(); break;
                case "--payload": o.Payload = Path.GetFullPath(Value()); break;
                case "--input":
                    var v = Value(); var eq = v.IndexOf('=');
                    if (eq <= 0) throw new ArgumentException("--input takes id=path");
                    o.Inputs[v[..eq]] = Path.GetFullPath(v[(eq + 1)..]); break;
                default: throw new ArgumentException($"unknown option {args[i]}");
            }
        }
        return o;
    }

    public GameSetup CreateSetup() => new(new Package(Payload), AppInfo.Version.ToString());

    public Settings LoadSettings()
    {
        var s = Settings.Load(ConfigDir);
        if (InstallDir != null) s.InstallDir = InstallDir;
        foreach (var (id, path) in Inputs) s.Inputs[id] = path;
        return s;
    }
}

static class Program
{
    public static Options? Options { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        try { Options = Options.Parse(args); }
        catch (ArgumentException e) { Console.Error.WriteLine(e.Message); return 2; }
        if (Options.SelfTest) return SelfTest(Options);
        if (Options.Setup) return RunSetup(Options).GetAwaiter().GetResult();
        if (Options.Update) return RunUpdate(Options).GetAwaiter().GetResult();
        Updater.CleanUp();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    static async Task<int> RunSetup(Options o)
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            var setup = o.CreateSetup(); var settings = o.LoadSettings();
            var ctx = new PathContext(settings.InstallDir, settings.Inputs);
            if (!setup.CanRun(ctx) && setup.MissingInputs(ctx).First() is var missing)
            {
                Console.Error.WriteLine($"missing: --input {missing.Id}=<{missing.Label}>"); return 2;
            }
            await setup.RunAsync(ctx, false, e => Console.WriteLine(e.Fraction is { } f ? FormattableString.Invariant($"progress {f:0.00} {e.Text}") : e.Text), cancel.Token);
            Console.WriteLine("ready: " + setup.Manifest.StartPath(ctx));
            return 0;
        }
        catch (OperationCanceledException) { Console.Error.WriteLine("stopped"); return 130; }
        catch (Exception e) { Console.Error.WriteLine("error: " + e.Message); return 1; }
    }

    static async Task<int> RunUpdate(Options o)
    {
        try
        {
            var setup = o.CreateSetup(); var settings = o.LoadSettings();
            var ctx = new PathContext(settings.InstallDir, settings.Inputs);
            if (AppInfo.SelfPath is not { } self) throw new InvalidOperationException("only the .exe and the AppImage update themselves");
            if (await Updater.CheckAsync(o.Releases) is not { } release) { Console.WriteLine("up to date: " + AppInfo.Version); return 0; }
            if (setup.IsReady(ctx) && !setup.CanRun(ctx)) throw new InvalidOperationException("the update needs your .nsp files and prod.keys");
            await Updater.InstallAsync(release, self, _ => { }, CancellationToken.None);
            Updater.Restart(self);
            Console.WriteLine("updated: " + release.Version);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine($"error: {e.GetType().Name}: {e.Message}"); return 1; }
    }

    /// <summary>the manifest reads, every placeholder in it is known, and the programs it names are in the package</summary>
    static int SelfTest(Options o)
    {
        try
        {
            var package = new Package(o.Payload); var m = package.ReadManifest(); var files = package.FileNames().ToHashSet();
            var root = Path.GetFullPath("self-test");
            var ctx = new PathContext(root, m.Inputs.ToDictionary(i => i.Id, i => Path.Combine(root, i.Id)));
            string InPackage(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
            _ = m.ExpandArgs(ctx).ToList(); _ = m.Done.Select(d => m.ExpandPath(d, ctx)).ToList();
            _ = m.Folders.Values.Append(m.ConfigFile).Where(f => f.Length > 0).Select(f => m.ExpandPath(f, ctx)).ToList();
            var needed = new List<string> { InPackage(m.PreparePath(ctx)), "launcher/prepare.py", "LICENSE.txt", "NOTICE.txt" };
            needed.AddRange(OperatingSystem.IsWindows() ? ["tools/nsp_extract.exe"] : ["tools/nsp_extract/out/nsp_extract", "bin/runtime_linux_x11", "lib/libSDL2-2.0.so.0", "tool/get_deps.py"]);
            if (needed.Where(f => !files.Contains(f)).ToList() is { Count: > 0 } missing) throw new InvalidDataException("not in the package: " + string.Join(", ", missing));
            Console.WriteLine($"ok: OpenJamboree {AppInfo.UpstreamVersion}, launcher {AppInfo.Version}, {files.Count} files, inputs: {string.Join(", ", m.Inputs.Select(i => i.Id))}");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine("self-test failed: " + e.Message); return 1; }
    }
}
