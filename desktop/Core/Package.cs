// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// The release package carried by the launcher (payload.zip: upstream's own make_release output) and its installation.
using System.IO.Compression;
using System.Reflection;

namespace OpenJamboree.Desktop.Core;

public sealed class Package(string? overridePath = null)
{
    /// <summary>the launcher's own files in the install folder</summary>
    public const string StateDir = ".openjamboree-launcher";
    // made on the player's PC, never part of a package: the built game and its saves, the unpacked dump
    static readonly string[] PlayerDirs = ["games", "data"];
    // upstream code whose build products must not outlive it (runtime/mbedtls/win/libmbedtls.a is never rebuilt once there)
    static readonly string[] CodeDirs = ["runtime", "bin", "launcher", "tools"];

    Stream Open()
    {
        if (overridePath != null) return File.OpenRead(overridePath);
        var beside = Path.Combine(AppContext.BaseDirectory, "payload.zip");
        if (File.Exists(beside)) return File.OpenRead(beside);
        return Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
            ?? throw new FileNotFoundException("this build of the launcher carries no game package (payload.zip)");
    }

    public Manifest ReadManifest()
    {
        using var zip = new ZipArchive(Open(), ZipArchiveMode.Read);
        var entry = zip.GetEntry("recomplauncher.json") ?? throw new InvalidDataException("payload.zip has no recomplauncher.json");
        using var reader = new StreamReader(entry.Open());
        return Manifest.Parse(reader.ReadToEnd());
    }

    public IReadOnlyList<string> FileNames()
    {
        using var zip = new ZipArchive(Open(), ZipArchiveMode.Read);
        return zip.Entries.Where(e => e.Name.Length > 0).Select(e => Normalize(e.FullName)).ToList();
    }

    public static bool IsManaged(string dir) => File.Exists(Path.Combine(dir, StateDir, "files.txt"));

    public static string? InstalledVersion(string dir)
    {
        var f = Path.Combine(dir, StateDir, "package.txt");
        return File.Exists(f) ? File.ReadAllText(f).Trim() : null;
    }

    /// <summary>a folder with other things in it gets an OpenJamboree subfolder, so an update never deletes what isn't ours</summary>
    public static string ChooseInstallDir(string picked)
    {
        if (IsManaged(picked) || !Directory.Exists(picked) || !Directory.EnumerateFileSystemEntries(picked).Any()) return picked;
        return Path.Combine(picked, "OpenJamboree");
    }

    /// <summary>held while a package is unpacked or the game is built: two launchers must not do it in one folder</summary>
    public static FileStream Lock(string dir)
    {
        Directory.CreateDirectory(Path.Combine(dir, StateDir));
        return new FileStream(Path.Combine(dir, StateDir, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public void Install(string dir, string version, Action<double> progress, CancellationToken cancel)
    {
        dir = Path.GetFullPath(dir);
        var state = Path.Combine(dir, StateDir);
        Directory.CreateDirectory(state);
        var list = Path.Combine(state, "files.txt");
        var old = File.Exists(list) ? File.ReadAllLines(list) : [];
        // no version until every file is in place, so an interrupted copy starts over
        File.Delete(Path.Combine(state, "package.txt"));

        using var zip = new ZipArchive(Open(), ZipArchiveMode.Read);
        var entries = zip.Entries.Where(e => e.Name.Length > 0).Select(e => (Entry: e, Name: Normalize(e.FullName))).ToList();
        foreach (var (_, name) in entries)
            if (PlayerDirs.Contains(name.Split('/')[0]) || name.StartsWith(StateDir, StringComparison.Ordinal) || !IsInside(dir, name))
                throw new InvalidDataException($"payload.zip: {name} doesn't belong in a package");
        // recorded before the copy, with the previous list: after an interruption both are still known as ours
        var names = entries.Select(e => e.Name).ToHashSet(PathComparer);
        File.WriteAllLines(list, names.Union(old, PathComparer));

        long total = Math.Max(1, entries.Sum(e => e.Entry.Length)), copied = 0;
        foreach (var (entry, name) in entries)
        {
            cancel.ThrowIfCancellationRequested();
            var target = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);   // keeps the Unix permissions the zip carries
            progress((copied += entry.Length) / (double)total);
        }

        foreach (var name in old.Where(n => !names.Contains(n) && IsInside(dir, n))) File.Delete(Path.Combine(dir, name));
        foreach (var top in CodeDirs.Select(d => Path.Combine(dir, d)).Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories).ToList())
                if (!names.Contains(Normalize(Path.GetRelativePath(dir, file)))) File.Delete(file);
        File.WriteAllLines(list, names);
        File.WriteAllText(Path.Combine(state, "package.txt"), version);
    }

    static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    static string Normalize(string name) => name.Replace('\\', '/');

    static bool IsInside(string dir, string name)
    {
        var full = Path.GetFullPath(Path.Combine(dir, name));
        return full.StartsWith(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
