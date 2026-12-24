using System.Text.RegularExpressions;
using MonitorSnap;
using Xunit;

namespace MonitorSnap.Tests;

public partial class LocalizationTests
{
    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderRegex();

    [Fact]
    public void SupportedLanguages_ContainsTenGlobalLanguages()
    {
        Assert.Equal(10, Loc.SupportedLanguages.Count);
        string[] expected = ["en", "tr", "es", "de", "fr", "pt", "ru", "zh", "ja", "ko"];
        Assert.Equal(expected, Loc.SupportedLanguages.Select(l => l.Code).ToArray());
    }

    [Fact]
    public void AllLocaleTables_HaveExactKeyAndPlaceholderParityWithEnglish()
    {
        IReadOnlyDictionary<string, string> en = Loc.GetTable("en");
        Assert.NotEmpty(en);

        foreach (LanguageOption lang in Loc.SupportedLanguages)
        {
            IReadOnlyDictionary<string, string> table = Loc.GetTable(lang.Code);
            Assert.Equal(en.Count, table.Count);

            foreach ((string key, string enValue) in en)
            {
                Assert.True(table.TryGetValue(key, out string? localized),
                    $"Language '{lang.Code}' is missing key '{key}'.");
                Assert.False(string.IsNullOrWhiteSpace(localized),
                    $"Language '{lang.Code}' has empty value for key '{key}'.");

                string[] enPlaceholders = PlaceholderRegex().Matches(enValue)
                    .Select(m => m.Value).OrderBy(x => x).ToArray();
                string[] locPlaceholders = PlaceholderRegex().Matches(localized!)
                    .Select(m => m.Value).OrderBy(x => x).ToArray();

                Assert.Equal(enPlaceholders, locPlaceholders);
            }
        }
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("tr-TR", "tr")]
    [InlineData("de-DE", "de")]
    [InlineData("es_ES", "es")]
    [InlineData("fr-FR", "fr")]
    [InlineData("pt-BR", "pt")]
    [InlineData("ru-RU", "ru")]
    [InlineData("zh-CN", "zh")]
    [InlineData("ja-JP", "ja")]
    [InlineData("ko-KR", "ko")]
    [InlineData("unknown", "auto")]
    [InlineData("", "auto")]
    [InlineData(null, "auto")]
    public void NormalizeLanguage_ResolvesRegionCodesAndFallback(string? input, string expected)
    {
        Assert.Equal(expected, Loc.NormalizeLanguage(input));
    }

    [Fact]
    public void SetLanguage_SwitchesStringsAndConflictMessagesLive()
    {
        string previous = Loc.ConfiguredLanguage;
        try
        {
            Loc.SetLanguage("en");
            Assert.Equal("Shortcuts", Loc.T("TabShortcuts"));

            var cfg = new AppConfig
            {
                Hotkey = "Alt+Q",
                SwapMonitorsHotkey = "alt+q"
            };
            Assert.Contains("conflicts", cfg.FindDuplicateHotkeys()[0]);

            Loc.SetLanguage("tr");
            Assert.Equal("Kısayollar", Loc.T("TabShortcuts"));
            Assert.Contains("çakışıyor", cfg.FindDuplicateHotkeys()[0]);

            Loc.SetLanguage("de");
            Assert.Equal("Tastenkürzel", Loc.T("TabShortcuts"));
            Assert.Contains("kollidiert", cfg.FindDuplicateHotkeys()[0]);
        }
        finally
        {
            Loc.SetLanguage(previous);
        }
    }
}
