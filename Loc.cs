using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace MonitorSnap;

public sealed record LanguageOption(string Code, string NativeName, string ShortCode);

public static class Loc
{
    public const string Auto = "auto";
    public const string English = "en";
    public const string Turkish = "tr";

    public static IReadOnlyList<LanguageOption> SupportedLanguages { get; } =
    [
        new("en", "English", "EN"),
        new("tr", "Türkçe", "TR"),
        new("es", "Español", "ES"),
        new("de", "Deutsch", "DE"),
        new("fr", "Français", "FR"),
        new("pt", "Português", "PT"),
        new("ru", "Русский", "RU"),
        new("zh", "简体中文", "中文"),
        new("ja", "日本語", "日本語"),
        new("ko", "한국어", "한국어")
    ];

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = LoadAllEmbeddedTables();

    public static string ConfiguredLanguage { get; private set; } = Auto;
    public static string ActiveLanguage { get; private set; } = ResolveSystemLanguage();

    public static IReadOnlyDictionary<string, string> GetTable(string code)
    {
        string normalized = NormalizeLanguage(code);
        string target = normalized == Auto ? English : normalized;
        return Tables.TryGetValue(target, out Dictionary<string, string>? table)
            ? table
            : Tables[English];
    }

    public static string NormalizeLanguage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Auto;
        }

        string cleaned = value.Trim().ToLowerInvariant();
        if (cleaned == Auto)
        {
            return Auto;
        }

        foreach (LanguageOption opt in SupportedLanguages)
        {
            if (cleaned == opt.Code ||
                cleaned.StartsWith(opt.Code + "-", StringComparison.Ordinal) ||
                cleaned.StartsWith(opt.Code + "_", StringComparison.Ordinal))
            {
                return opt.Code;
            }
        }

        return cleaned switch
        {
            "english" => "en",
            "turkish" or "türkçe" or "turkce" => "tr",
            "spanish" or "español" => "es",
            "german" or "deutsch" => "de",
            "french" or "français" => "fr",
            "portuguese" or "português" => "pt",
            "russian" or "русский" => "ru",
            "chinese" or "简体中文" => "zh",
            "japanese" or "日本語" => "ja",
            "korean" or "한국어" => "ko",
            _ => Auto
        };
    }

    public static void SetLanguage(string? value)
    {
        ConfiguredLanguage = NormalizeLanguage(value);
        ActiveLanguage = ConfiguredLanguage == Auto
            ? ResolveSystemLanguage()
            : ConfiguredLanguage;
    }

    public static string T(string key)
    {
        if (Tables.TryGetValue(ActiveLanguage, out Dictionary<string, string>? active) &&
            active.TryGetValue(key, out string? text))
        {
            return text;
        }

        if (Tables.TryGetValue(English, out Dictionary<string, string>? fallback) &&
            fallback.TryGetValue(key, out string? enText))
        {
            return enText;
        }

        return key;
    }

    public static string F(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);

    private static string ResolveSystemLanguage()
    {
        string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return SupportedLanguages.Any(l => l.Code == iso) ? iso : English;
    }

    private static Dictionary<string, Dictionary<string, string>> LoadAllEmbeddedTables()
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Assembly asm = typeof(Loc).Assembly;
        string[] resources = asm.GetManifestResourceNames();

        foreach (LanguageOption opt in SupportedLanguages)
        {
            string suffix = $".Locales.{opt.Code}.json";
            string? resName = resources.FirstOrDefault(r =>
                r.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            if (resName is null)
            {
                result[opt.Code] = new Dictionary<string, string>(StringComparer.Ordinal);
                continue;
            }

            using Stream? stream = asm.GetManifestResourceStream(resName);
            if (stream is null)
            {
                result[opt.Code] = new Dictionary<string, string>(StringComparer.Ordinal);
                continue;
            }

            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            result[opt.Code] = parsed is not null
                ? new Dictionary<string, string>(parsed, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return result;
    }
}
