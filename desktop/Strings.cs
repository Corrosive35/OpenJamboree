// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// The launcher's texts, one file per language in lang/ named by its language tag. A member here has the name of its text.
// To add a language, translate a copy of en.json: nothing else lists them, and tests/Unit/LanguageTests.cs checks it.
// A text a file doesn't have shows in English, so a new one only has to go into en.json.
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media;

namespace OpenJamboree.Desktop;

public sealed class Strings
{
    const string Prefix = "lang/", Suffix = ".json", Fallback = "en";

    /// <summary>every language in this build, sorted by its own name</summary>
    public static IReadOnlyList<Strings> All { get; } = Load();
    static readonly Strings english = All.First(l => l.Code == Fallback);
    /// <summary>the one in use</summary>
    public static Strings Current { get; set; } = Match(SystemLanguage());

    public string Code { get; }
    internal IReadOnlyDictionary<string, string> Texts { get; }

    Strings(string code, IReadOnlyDictionary<string, string> texts) { Code = code; Texts = texts; }

    static List<Strings> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Suffix, StringComparison.Ordinal)).Select(n =>
        {
            using var s = assembly.GetManifestResourceStream(n)!;
            return new Strings(n[Prefix.Length..^Suffix.Length], JsonSerializer.Deserialize<Dictionary<string, string>>(s)!);
        }).OrderBy(l => l.LanguageName, StringComparer.Ordinal).ToList();
    }

    /// <summary>the language for a tag like fr-CA, pt_BR.UTF-8 or C: itself, else another variant of it, else English</summary>
    public static Strings Match(string tag)
    {
        tag = tag.Split('.', '@')[0].Replace('_', '-');
        static string Primary(string t) => t.Split('-')[0];
        return All.FirstOrDefault(l => l.Code.Equals(tag, StringComparison.OrdinalIgnoreCase))
            ?? All.FirstOrDefault(l => Primary(l.Code).Equals(Primary(tag), StringComparison.OrdinalIgnoreCase))
            ?? english;
    }

    public static string SystemLanguage()
    {
        if (OperatingSystem.IsWindows()) return CultureInfo.CurrentUICulture.Name;
        return new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
    }

    string T([CallerMemberName] string key = "") => Texts.GetValueOrDefault(key) ?? english.Texts[key];
    string F(object a, object? b = null, [CallerMemberName] string key = "") => string.Format(CultureInfo.InvariantCulture, T(key), a, b);

    public string LanguageName => T();
    public string Language => T();
    /// <summary>Inter, then the fonts to draw what it lacks: left alone, Windows picks Traditional Chinese shapes for Simplified</summary>
    public FontFamily Font => new(T());

    public string Tagline => T();
    public string Credits => T();
    public string SourceLink => T();
    public string VersionLine(string version) => F(version);

    public string SetupTitle => T();
    public string SetupText => T();
    public string InputGame => T();
    public string InputUpdate => T();
    public string InputKeys => T();
    public string Browse => T();
    public string NotPicked => T();
    public string FileGone => T();
    public string FileNotNeeded => T();
    public string InstallFolder => T();
    public string Change => T();
    public string FreeSpace(double gb) => F(gb.ToString("0", CultureInfo.InvariantCulture));
    public string LowSpace(double gb, double wanted) => F(gb.ToString("0", CultureInfo.InvariantCulture), wanted);
    public string Install => T();
    public string InstallHint => T();

    public string WorkingTitle => T();
    public string UpdatingTitle => T();
    public string WorkingHint => T();
    public string Elapsed(TimeSpan t) => F((int)t.TotalMinutes, t.Seconds.ToString("00", CultureInfo.InvariantCulture));
    public string Percent(double fraction) => F(Math.Floor(fraction * 100));
    public string Details => T();
    public string Cancel => T();
    public string Cancelling => T();

    public string FailedTitle => T();
    public string Retry => T();
    public string ChangeFiles => T();
    public string OpenLog => T();

    public string ReadyTitle => T();
    public string ReadyHint => T();
    public string Play => T();
    public string Playing => T();
    public string Saves => T();
    public string GameFolder => T();
    public string Repair => T();
    public string GameCrashed(int code) => F(code);

    public string UpdateAvailable(string version) => F(version);
    public string UpdateNow => T();
    public string WhatsNew => T();
    public string UpdateNeedsFiles => F(ChangeFiles);
    public string Downloading(double fraction) => F(Percent(fraction));
    public string UpdateFailed(string why) => F(why);

    public string QuitTitle => T();
    public string QuitText => T();
    public string QuitYes => T();
    public string QuitNo => T();

    /// <summary>the files every release has asked for; the manifest's own label for any other</summary>
    public string InputName(string id, string label) => id switch { "game" => InputGame, "update" => InputUpdate, "keys" => InputKeys, _ => label };

    // What the setup step, the manifest and the launcher's own errors say in English. The first match wins.
    internal static readonly (string Key, Regex Pattern)[] UpstreamTexts =
    [
        ("ErrorSwapped", new(@"^The base game and the update are swapped")),
        ("ErrorBaseIsUpdate", new(@"^The file picked as the base game is the update")),
        ("ErrorUpdateIsBase", new(@"^The file picked as the update is the base game")),
        ("ErrorOtherGame", new(@"^The base game \.nsp is another game")),
        ("ErrorOtherUpdate", new(@"^The update \.nsp is not a Super Mario Party Jamboree update")),
        ("ErrorUpdateVersion", new(@"^Your update is version v(\d+)\. OpenJamboree needs ([\d.]+)")),
        ("ErrorKeys", new(@"^(?:Your prod\.keys can't open|Unpacking the game failed: your prod\.keys)")),
        ("ErrorCompiler", new(@"^Getting the compiler failed")),
        ("ErrorDiskFull", new(@"^Unpacking the game failed: the disk is full")),
        ("ErrorDamaged", new(@"^Unpacking the game failed: the \.nsp looks damaged")),
        ("ErrorPermission", new(@"^Unpacking the game failed: no permission")),
        ("ErrorNeedsFiles", new(@"^The installed game data can't be reused")),
        ("ErrorBusy", new(@"^Another launcher is already working")),
        ("ErrorDownload", new(@"^The download is damaged")),

        ("PhaseCopy", new(@"^Installing OpenJamboree$")),
        ("PhaseCheck", new(@"^Checking your copy of the game$")),
        ("PhaseCompiler", new(@"^Getting the compiler")),
        ("PhaseUnpack", new(@"^Unpacking your game")),
        ("PhaseRestore", new(@"^Restoring missing game data")),
        ("PhaseRuntime", new(@"^Building the runtime$")),
        ("PhaseRecompile", new(@"^Recompiling the game code")),
        ("PhaseAnalyze", new(@"^Analyzing game code$")),
        ("PhaseGenerate", new(@"^Generating game code: (\d+)/(\d+) chunks$")),
        ("PhaseCompile", new(@"^Compiling game code: (\d+)/(\d+) files$")),
        ("PhaseLink", new(@"^Linking compiled game code$")),
        ("PhasePads", new(@"^Pads and the short opening movie$")),
        ("PhaseShaders", new(@"^(?:Listing the game's shaders|Preparing shaders)")),
        ("PhaseDone", new(@"^(?:Already built|Ready)$")),

        ("SettingOnline", new(@"^Online play$")),
        ("OnlineOff", new(@"^Off$")),
        ("OnlineAuto", new(@"^Automatic \(join whoever hosts, or host\)$")),
        ("OnlineHost", new(@"^I host$")),
    ];

    /// <summary>translates a text that comes in English; one it doesn't know stays as it is, so a new upstream message still
    /// reads fine. In English too it stays as it is: it can say more, like which file is wrong</summary>
    public string Upstream(string text)
    {
        if (this == english) return text;
        foreach (var (key, pattern) in UpstreamTexts)
            if (pattern.Match(text) is { Success: true } m && Texts.TryGetValue(key, out var mine))
                return string.Format(CultureInfo.InvariantCulture, mine, m.Groups[1].Value, m.Groups[2].Value);
        return text;
    }
}
