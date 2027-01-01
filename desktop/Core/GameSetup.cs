// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// Installs the package, runs its setup step (launcher/prepare.py) and starts the game. No UI in here: the window and
// the command line (--setup) share it.
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenJamboree.Desktop.Core;

/// <summary>Fraction is null for a plain log line</summary>
public sealed record SetupEvent(double? Fraction, string Text);

public sealed class SetupFailedException(string message) : Exception(message);

public sealed partial class GameSetup(Package package, string version)
{
    public Manifest Manifest { get; } = package.ReadManifest();

    public bool IsReady(PathContext ctx) => Package.InstalledVersion(ctx.Install) == version && Manifest.IsDone(ctx);

    public IEnumerable<InputSpec> MissingInputs(PathContext ctx) => Manifest.Inputs.Where(i =>
        ctx.Inputs.GetValueOrDefault(i.Id, "") is var p && (p.Length == 0 ? !i.Optional : !File.Exists(p)));

    // The first setup leaves the whole game unpacked in data/dump, because the built game reads it there, so an update can do
    // without the player's files. What prepare.py recorded about it is kept aside: prepare.py deletes its own during a rebuild.
    const string NeedsFiles = "The installed game data can't be reused";   // prepare_launcher.py
    string? refusedIn;   // the folder whose data prepare_launcher.py turned down
    static string BuildRecord(PathContext ctx) => Path.Combine(ctx.Install, "games", "openjamboree_build.json");
    static string DataRecord(PathContext ctx) => Path.Combine(ctx.Install, Package.StateDir, "game-data.json");

    /// <summary>a setup was finished in this folder and its game data is there; prepare_launcher.py checks it in full</summary>
    public bool HasGameData(PathContext ctx) => refusedIn != ctx.Install && (File.Exists(DataRecord(ctx)) || File.Exists(BuildRecord(ctx)))
        && File.Exists(Path.Combine(ctx.Data, "dump", "exefs", "main")) && Directory.Exists(Path.Combine(ctx.Data, "dump", "romfs"));

    public bool CanRun(PathContext ctx) => !MissingInputs(ctx).Any() || HasGameData(ctx);

    /// <summary>prepare.py decides what there is to do: it ends in seconds when the same files are already built</summary>
    /// <param name="repair">copy the package again even when this version is installed</param>
    public async Task RunAsync(PathContext ctx, bool repair, Action<SetupEvent> report, CancellationToken cancel)
    {
        using var _ = AcquireLock(ctx.Install);
        if (repair || Package.InstalledVersion(ctx.Install) != version)
            await Task.Run(() => package.Install(ctx.Install, version, f => report(new SetupEvent(f * 0.01, "Installing OpenJamboree")), cancel), cancel);
        using var awake = new KeepAwake();
        var fromData = MissingInputs(ctx).Any();
        if (!fromData) File.Delete(DataRecord(ctx));   // the files may be unpacked over the data: stopped halfway, it isn't complete
        try { await PrepareAsync(ctx, fromData, report, cancel); }
        catch (SetupFailedException e) when (e.Message.StartsWith(NeedsFiles, StringComparison.Ordinal)) { refusedIn = ctx.Install; throw; }
        if (!Manifest.IsDone(ctx)) throw new SetupFailedException("The setup step ended without building the game.");
        if (File.Exists(BuildRecord(ctx))) File.Copy(BuildRecord(ctx), DataRecord(ctx), true);
        refusedIn = null;
    }

    static FileStream AcquireLock(string dir)
    {
        try { return Package.Lock(dir); }
        catch (IOException e) when (e is not (DirectoryNotFoundException or PathTooLongException or DriveNotFoundException))
        { throw new SetupFailedException("Another launcher is already working in this folder."); }
    }

    async Task PrepareAsync(PathContext ctx, bool fromData, Action<SetupEvent> report, CancellationToken cancel)
    {
        using var p = new Process { StartInfo = PrepareCommand(ctx, fromData) };
        var tail = new List<string>(); var reportPart = false;
        void OnLine(string? line)
        {
            if (line == null) return;
            if (Progress().Match(line) is { Success: true } m)
            {
                report(new SetupEvent(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value));
                return;
            }
            report(new SetupEvent(null, line));
            // prepare.py ends a failure with a prefilled upstream issue link; the reason is the line before it
            lock (tail)
            {
                reportPart |= line.StartsWith("To report this, open this link", StringComparison.Ordinal);
                if (!reportPart && line.Trim().Length > 0) { tail.Add(line.Trim()); if (tail.Count > 20) tail.RemoveAt(0); }
            }
        }
        p.OutputDataReceived += (_, e) => OnLine(e.Data);
        p.ErrorDataReceived += (_, e) => OnLine(e.Data);
        cancel.ThrowIfCancellationRequested();
        p.Start();
        p.StandardInput.Close();   // no console: prepare.py must not wait for an answer
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(cancel); }
        catch (OperationCanceledException)
        {
            p.Kill(entireProcessTree: true);   // the compilers too
            await p.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        if (p.ExitCode != 0) lock (tail) throw new SetupFailedException(tail.Count > 0 ? tail[^1] : $"The setup step failed (exit {p.ExitCode}).");
    }

    ProcessStartInfo PrepareCommand(PathContext ctx, bool fromData)
    {
        var args = Manifest.ExpandArgs(ctx, withInputs: !fromData).ToList();
        var info = new ProcessStartInfo
        {
            WorkingDirectory = ctx.Install, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        var appDir = Environment.GetEnvironmentVariable("OPENJAMBOREE_APPDIR");
        var appImage = !OperatingSystem.IsWindows() && appDir is { Length: > 0 };
        info.FileName = appImage ? Path.Combine(appDir!, "usr", "python", "bin", "python3")   // the AppImage brings its own
            : fromData && !OperatingSystem.IsWindows() ? "python3" : Manifest.PreparePath(ctx);
        if (appImage || fromData)
        {
            // prepare_launcher.py in the place of the manifest's "-u {install}/launcher/prepare.py"
            args.RemoveRange(0, args.FindIndex(a => a.EndsWith("prepare.py", StringComparison.Ordinal)) + 1);
            args.InsertRange(0, fromData ? ["-u", WriteScript(ctx), ctx.Install, "--installed-data"] : ["-u", WriteScript(ctx), ctx.Install]);
        }
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var v in new[] { "PYTHONHOME", "PYTHONPATH", "PYTHONSTARTUP" }) info.Environment.Remove(v);   // the player's own Python setup
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        return info;
    }

    static string WriteScript(PathContext ctx)
    {
        var path = Path.Combine(ctx.Install, Package.StateDir, "prepare_launcher.py");
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("prepare_launcher.py")!;
        using var target = File.Create(path);
        source.CopyTo(target);
        return path;
    }

    public Process StartGame(PathContext ctx)
    {
        var exe = Manifest.StartPath(ctx);
        var info = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
        foreach (var v in new[] { "APPDIR", "APPIMAGE", "ARGV0", "OWD", "OPENJAMBOREE_APPDIR" }) info.Environment.Remove(v);
        return Process.Start(info) ?? throw new SetupFailedException("The game did not start.");
    }

    [GeneratedRegex(@"^progress ([01](?:\.\d+)?) (.*)$")]
    private static partial Regex Progress();
}
