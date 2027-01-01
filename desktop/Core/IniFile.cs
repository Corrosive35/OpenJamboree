// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Text;

namespace OpenJamboree.Desktop.Core;

/// <summary>Edits "Section/key" values in the game's .ini and leaves every other byte of it alone.</summary>
public sealed class IniFile(string path)
{
    public string? Get(string sectionKey)
    {
        var key = Split(sectionKey).Item2;
        if (!File.Exists(path)) return null;
        var (lines, _, _) = Read();
        return Find(lines, key) is var i and >= 0 ? lines[i][(lines[i].IndexOf('=') + 1)..].Trim() : null;
    }

    public void Set(IReadOnlyDictionary<string, string> values)
    {
        var (lines, eol, bom) = File.Exists(path) ? Read() : ([], Environment.NewLine, false);
        foreach (var (sectionKey, value) in values)
        {
            if (value.AsSpan().ContainsAny('\r', '\n')) throw new ArgumentException("a setting can't contain a line break");
            var (section, key) = Split(sectionKey);
            var i = Find(lines, key);
            if (i >= 0) { lines[i] = lines[i][..(lines[i].IndexOf('=') + 1)] + value; continue; }
            var head = lines.FindIndex(l => IsSection(l, section));
            if (head >= 0) { lines.Insert(head + 1, $"{key}={value}"); continue; }
            if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            lines.AddRange([$"[{section}]", $"{key}={value}", ""]);
        }
        var tmp = path + ".launcher.tmp";
        File.WriteAllText(tmp, string.Join(eol, lines), new UTF8Encoding(bom));
        File.Move(tmp, path, true);
    }

    (List<string> Lines, string Eol, bool Bom) Read()
    {
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        return (text.Split(eol).ToList(), eol, bom);
    }

    // the game ignores section names and takes the last assignment of a key, so that is the one to read and change
    static int Find(List<string> lines, string key) => lines.FindLastIndex(line =>
    {
        var l = line.Trim(); var eq = l.IndexOf('=');
        return eq > 0 && l[0] is not (';' or '#') && l[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
    });

    static bool IsSection(string line, string section) => line.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase);
    static (string, string) Split(string s) { var i = s.LastIndexOf('/'); return i < 0 ? ("Game", s) : (s[..i], s[(i + 1)..]); }
}
