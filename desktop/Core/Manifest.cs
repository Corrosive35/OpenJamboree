// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// Reads the package's own recomplauncher.json: which files to ask for, the setup command, what to start, the settings.
// The launcher hardcodes none of that, so an upstream release that changes it needs no change here.
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenJamboree.Desktop.Core;

public sealed record InputSpec(string Id, string Label, string Role, bool Optional, IReadOnlyList<string> Extensions, IReadOnlyList<string> TitleIds);
public sealed record ChoiceSpec(string Label, IReadOnlyDictionary<string, string> Set);
public sealed record SettingSpec(string Id, string Label, string Help, IReadOnlyList<ChoiceSpec> Choices, IReadOnlyDictionary<string, string> Defaults);

/// <summary>the values behind {install}, {data} and {input:id}</summary>
public sealed record PathContext(string Install, IReadOnlyDictionary<string, string> Inputs)
{
    public string Data => Path.Combine(Install, "data");
}

public sealed partial class Manifest
{
    public required IReadOnlyList<InputSpec> Inputs { get; init; }
    public required IReadOnlyList<string> PreparePrograms { get; init; }
    public required IReadOnlyList<string> PrepareArgs { get; init; }
    public required IReadOnlyList<string> Done { get; init; }
    public required IReadOnlyList<string> StartPrograms { get; init; }
    public required IReadOnlyList<SettingSpec> Settings { get; init; }
    public required string ConfigFile { get; init; }
    public required IReadOnlyDictionary<string, string> Folders { get; init; }

    public static Manifest Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("format").GetInt32() != 1) throw new InvalidDataException("recomplauncher.json: unknown format");
        var prepare = root.GetProperty("prepare");
        var m = new Manifest
        {
            Inputs = Items(root, "inputs").Select(i => new InputSpec(
                Text(i, "id"), Text(i, "label"), Text(i, "role", "game"), i.TryGetProperty("optional", out var o) && o.GetBoolean(),
                Items(i, "formats").SelectMany(f => Strings(f, "extensions")).Distinct().ToList(),
                i.TryGetProperty("check", out var c) ? Strings(c, "ids") : [])).ToList(),
            PreparePrograms = Strings(prepare, "program"),
            PrepareArgs = Strings(prepare, "args"),
            Done = Strings(prepare, "done"),
            StartPrograms = Strings(root.GetProperty("start"), "program"),
            Settings = Items(root, "settings").Where(s => s.TryGetProperty("choices", out _)).Select(s => new SettingSpec(
                Text(s, "id"), Text(s, "label"), Text(s, "help", ""),
                Items(s, "choices").Select(c => new ChoiceSpec(Text(c, "label"), Map(c, "set"))).ToList(), Map(s, "defaults"))).ToList(),
            ConfigFile = Items(root, "config").SelectMany(c => Items(c, "file")).Select(f => Text(f, "path")).FirstOrDefault() ?? "",
            Folders = root.TryGetProperty("folders", out var dirs)
                ? dirs.EnumerateObject().ToDictionary(d => d.Name, d => Text(d.Value[0], "path")) : new Dictionary<string, string>(),
        };
        if (m.Inputs.Count == 0 || m.PrepareArgs.Count == 0 || m.Done.Count == 0 || m.StartPrograms.Count == 0)
            throw new InvalidDataException("recomplauncher.json: no inputs, setup step, done files or program to start");
        return m;
    }

    /// <summary>fills the placeholders; an argument naming an optional input nobody picked is null (left out)</summary>
    public string? Expand(string text, PathContext ctx)
    {
        var skip = false;
        var s = Placeholder().Replace(text, m =>
        {
            var key = m.Groups[1].Value;
            if (key == "install") return ctx.Install;
            if (key == "data") return ctx.Data;
            if (key.StartsWith("input:", StringComparison.Ordinal))
            {
                var id = key["input:".Length..];
                if (ctx.Inputs.TryGetValue(id, out var path) && path.Length > 0) return path;
                if (Inputs.Any(i => i.Id == id && i.Optional)) { skip = true; return ""; }
            }
            throw new InvalidDataException($"recomplauncher.json: nothing to put in {{{key}}}");
        });
        return skip ? null : s;
    }

    public string ExpandPath(string text, PathContext ctx) =>
        Path.GetFullPath((Expand(text, ctx) ?? throw new InvalidDataException(text)).Replace('/', Path.DirectorySeparatorChar), ctx.Install);

    public IEnumerable<string> ExpandArgs(PathContext ctx, bool withInputs = true) =>
        PrepareArgs.Where(a => withInputs || !a.Contains("{input:", StringComparison.Ordinal)).Select(a => Expand(a, ctx)).OfType<string>();
    public bool IsDone(PathContext ctx) => Done.All(d => File.Exists(ExpandPath(d, ctx))) && File.Exists(StartPath(ctx));
    public string StartPath(PathContext ctx) => Pick(StartPrograms, ctx);
    public string PreparePath(PathContext ctx) => Pick(PreparePrograms, ctx);

    /// <summary>the lists carry one entry per system; only the Windows one ends in .exe</summary>
    string Pick(IReadOnlyList<string> programs, PathContext ctx)
    {
        var want = programs.FirstOrDefault(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == OperatingSystem.IsWindows())
            ?? throw new InvalidDataException("recomplauncher.json: no program for this system");
        return ExpandPath(want, ctx);
    }

    static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : [];
    static List<string> Strings(JsonElement e, string name) => Items(e, name).Select(x => x.GetString() ?? "").ToList();
    static string Text(JsonElement e, string name, string? fallback = null) =>
        e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : fallback ?? throw new InvalidDataException($"recomplauncher.json: {name} is missing");
    static Dictionary<string, string> Map(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "") : [];

    [GeneratedRegex(@"\{([a-z]+(?::[A-Za-z0-9_-]+)?)\}")]
    private static partial Regex Placeholder();
}
