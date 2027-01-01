// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Reflection;

namespace OpenJamboree.Desktop.Core;

public static class AppInfo
{
    /// <summary>upstream version plus the launcher's own build number: 0.4.18.2 is the second launcher build of 0.4.18</summary>
    public static Version Version => typeof(AppInfo).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
    public static string UpstreamVersion => Meta("UpstreamVersion");
    /// <summary>owner/name of the GitHub repository that published this build; empty in a dev build, which never updates</summary>
    public static string UpdateRepository => Meta("UpdateRepository");
    public const string TagPrefix = "launcher-v";
    public const string WindowsAsset = "OpenJamboree.exe", LinuxAsset = "OpenJamboree-x86_64.AppImage";
    public static string AssetName => OperatingSystem.IsWindows() ? WindowsAsset : LinuxAsset;

    /// <summary>the .AppImage file itself (its runtime sets APPIMAGE), or the running .exe</summary>
    public static string? SelfPath => OperatingSystem.IsWindows() ? Environment.ProcessPath : Environment.GetEnvironmentVariable("APPIMAGE");

    static string Meta(string key) => typeof(AppInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == key)?.Value ?? "";
}
