// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// Looks for a newer launcher in the GitHub releases of the repository that published this one, and replaces itself.
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace OpenJamboree.Desktop.Core;

public sealed record Release(Version Version, string PageUrl, string AssetUrl, long Size, string? Sha256);

public static class Updater
{
    /// <param name="releases">another list than the publishing repository's (tests/update.py)</param>
    public static async Task<Release?> CheckAsync(string? releases = null, CancellationToken cancel = default)
    {
        if (releases == null && AppInfo.UpdateRepository.Length == 0) return null;
        using var http = Client();
        http.Timeout = TimeSpan.FromSeconds(20);
        var json = await http.GetStringAsync(releases ?? $"https://api.github.com/repos/{AppInfo.UpdateRepository}/releases?per_page=30", cancel);
        return Newest(json, AppInfo.Version, AppInfo.AssetName);
    }

    public static Release? Newest(string json, Version current, string assetName)
    {
        using var doc = JsonDocument.Parse(json);
        Release? best = null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
            if (!tag.StartsWith(AppInfo.TagPrefix, StringComparison.Ordinal) || !Version.TryParse(tag[AppInfo.TagPrefix.Length..], out var v)) continue;
            if (v <= (best?.Version ?? current)) continue;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != assetName) continue;
                var digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
                best = new Release(v, r.GetProperty("html_url").GetString()!, a.GetProperty("browser_download_url").GetString()!,
                    a.GetProperty("size").GetInt64(), digest?.StartsWith("sha256:", StringComparison.Ordinal) == true ? digest[7..] : null);
            }
        }
        return best;
    }

    /// <summary>a connection that sends nothing for this long is given up; HttpClient's own timeout ends with the headers</summary>
    internal static TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    /// <summary>downloads the release next to the running file and puts it in its place; the caller then restarts it</summary>
    public static async Task InstallAsync(Release release, string self, Action<double> progress, CancellationToken cancel)
    {
        var next = self + ".new";
        try
        {
            using (var http = Client())
            using (var response = await http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using var source = await response.Content.ReadAsStreamAsync(cancel);
                await using var target = File.Create(next);
                var buffer = new byte[1 << 17]; long done = 0;
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                async Task<int> Read()
                {
                    stall.CancelAfter(StallLimit);
                    try { return await source.ReadAsync(buffer, stall.Token); }
                    catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new InvalidDataException("The download is damaged. Try again."); }
                }
                for (int n; (n = await Read()) > 0;)
                {
                    hash.AppendData(buffer, 0, n);
                    await target.WriteAsync(buffer.AsMemory(0, n), cancel);
                    progress(Math.Min(1, (done += n) / (double)Math.Max(1, release.Size)));
                }
                if (done != release.Size || (release.Sha256 != null &&
                    !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("The download is damaged. Try again.");
            }
            LoadAssemblies();
            Replace(self, next);
        }
        catch { File.Delete(next); throw; }
    }

    /// <summary>A single-file .exe reads an assembly from its own path the first time it is used. Once another build is there
    /// that fails, so everything the rest of this run may need (starting the new one, closing) is loaded before.</summary>
    static void LoadAssemblies()
    {
        var seen = new HashSet<string>();
        void Load(Assembly from)
        {
            foreach (var name in from.GetReferencedAssemblies().Where(n => seen.Add(n.FullName)))
                try { Load(Assembly.Load(name)); }
                catch (Exception e) when (e is IOException or BadImageFormatException) { }   // a reference nothing uses isn't packed
        }
        Load(Assembly.GetExecutingAssembly());
    }

    static void Replace(string self, string next)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(next, File.GetUnixFileMode(self));
            File.Move(next, self, true);   // the running AppImage keeps its old file open
            return;
        }
        // Windows refuses to overwrite a running .exe but lets it be renamed; CleanUp removes it on the next start
        File.Move(self, self + ".old", true);
        try { File.Move(next, self); }
        catch { File.Move(self + ".old", self); throw; }
    }

    public static void Restart(string self)
    {
        var info = new ProcessStartInfo(self) { UseShellExecute = false };
        foreach (var v in new[] { "APPDIR", "APPIMAGE", "ARGV0", "OWD", "OPENJAMBOREE_APPDIR" }) info.Environment.Remove(v);
        Process.Start(info)?.Dispose();
    }

    public static void CleanUp()
    {
        if (AppInfo.SelfPath is not { } self || !OperatingSystem.IsWindows()) return;
        try { File.Delete(self + ".old"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // still closing: the next start gets it
    }

    static HttpClient Client()
    {
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OpenJamboree-Launcher", AppInfo.Version.ToString()));
        return http;
    }
}
