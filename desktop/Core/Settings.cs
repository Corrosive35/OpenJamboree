// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Text.Json;

namespace OpenJamboree.Desktop.Core;

/// <summary>What the launcher remembers: where the game is installed, which files the player picked (paths only) and the language.</summary>
public sealed class Settings
{
    public string InstallDir { get; set; } = "";
    public Dictionary<string, string> Inputs { get; set; } = [];
    /// <summary>the language picked in the window; empty follows the system</summary>
    public string Language { get; set; } = "";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    string file = "";

    public static string DefaultDir => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenJamboree Launcher")
        : Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "openjamboree-launcher");

    public static string DefaultInstallDir => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenJamboree")
        : Path.Combine(Xdg("XDG_DATA_HOME", Path.Combine(".local", "share")), "OpenJamboree");

    public static Settings Load(string? dir = null)
    {
        var file = Path.Combine(dir ?? DefaultDir, "settings.json");
        Settings s = new();
        try { if (File.Exists(file)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(file)) ?? s; }
        catch (JsonException) { }   // damaged: the player picks the files again
        s.file = file;
        if (s.InstallDir.Length == 0) s.InstallDir = DefaultInstallDir;
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(this, Json));
        File.Move(file + ".tmp", file, true);
    }

    static string Xdg(string variable, string fallback) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } v && Path.IsPathRooted(v)
        ? v : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), fallback);
}
