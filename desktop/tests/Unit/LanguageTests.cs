using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenJamboree.Desktop.Tests;

/// <summary>checks every file in desktop/lang, a new one included</summary>
public partial class LanguageTests
{
    static readonly Strings English = Strings.Match("en");
    public static TheoryData<string> Codes => new(Strings.All.Select(l => l.Code));

    [Fact]
    public void English_has_exactly_the_texts_the_launcher_uses()
    {
        var used = typeof(Strings).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m is PropertyInfo or MethodInfo { IsSpecialName: false }).Select(m => m.Name)
            .Except([nameof(Strings.Code), nameof(Strings.InputName), nameof(Strings.Upstream)])
            .Concat(Strings.UpstreamTexts.Select(u => u.Key));
        Assert.Equal(used.Order(), English.Texts.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void A_language_has_known_texts_with_the_same_values_in_them(string code)
    {
        var l = Strings.All.Single(x => x.Code == code);
        Assert.Empty(l.Texts.Keys.Except(English.Texts.Keys));
        Assert.True(l.Texts.ContainsKey(nameof(Strings.LanguageName)), "LanguageName is the name shown in the list");
        foreach (var (key, text) in l.Texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            string[] Values(string s) => Value().Matches(s).Select(m => m.Value).Order().ToArray();
            Assert.True(Values(English.Texts[key]).SequenceEqual(Values(text)), $"{key}: the same {{0}} and {{1}} as in en.json");
            _ = string.Format(text, "0", "1");
        }
    }

    [Fact]
    public void The_list_tells_the_languages_apart() => Assert.Equal(Strings.All.Count, Strings.All.Select(l => l.LanguageName).Distinct().Count());

    [Theory]
    [InlineData("fr-CA", "fr")]
    [InlineData("fr_FR.UTF-8", "fr")]
    [InlineData("de_DE@euro", "de")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("pt_PT.UTF-8", "pt-BR")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("sv-SE", "en")]
    [InlineData("C", "en")]
    [InlineData("", "en")]
    public void Picks_the_closest_language(string system, string expected) => Assert.Equal(expected, Strings.Match(system).Code);

    [Fact]
    public void Upstream_messages_are_translated_and_unknown_ones_kept()
    {
        foreach (var (key, pattern) in Strings.UpstreamTexts) Assert.Matches(pattern, string.Format(English.Texts[key], "12", "34"));
        var fr = Strings.Match("fr");
        Assert.Equal("Compilation du jeu : 142 fichiers sur 431", fr.Upstream("Compiling game code: 142/431 files"));
        Assert.Contains("v65536. Il faut la 2.3.0 :", fr.Upstream("Your update is version v65536. OpenJamboree needs 2.3.0 (v458752): update the game on your Switch to 2.3.0 and dump the update again."));
        Assert.Equal("A phase from next year", fr.Upstream("A phase from next year"));
        Assert.Equal("Your prod.keys can't open base.nsp.", English.Upstream("Your prod.keys can't open base.nsp."));
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Value();
}
