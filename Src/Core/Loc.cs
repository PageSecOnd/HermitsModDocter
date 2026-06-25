using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Godot;

namespace HermitsModDoctor.Core;

internal static class Loc
{
    internal const string AutoLanguage = "auto";
    internal const string EnglishLanguage = "en";
    internal const string SimplifiedChineseLanguage = "zh-CN";

    private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = LoadCatalogs();
    private static string _configuredLanguage = AutoLanguage;

    internal static string CurrentLanguage
    {
        get
        {
            if (!_configuredLanguage.Equals(AutoLanguage, StringComparison.OrdinalIgnoreCase))
                return NormalizeLanguage(_configuredLanguage);
            return NormalizeLanguage(TranslationServer.GetLocale());
        }
    }

    internal static bool IsChinese => CurrentLanguage.Equals(SimplifiedChineseLanguage, StringComparison.OrdinalIgnoreCase);

    internal static void SetLanguage(string? language)
    {
        _configuredLanguage = string.IsNullOrWhiteSpace(language) ? AutoLanguage : language.Trim();
    }

    internal static string T(string key) => T(key, key);

    internal static string T(string key, string fallback)
    {
        string language = CurrentLanguage;
        if (Catalogs.TryGetValue(language, out Dictionary<string, string>? catalog) &&
            catalog.TryGetValue(key, out string? value) &&
            !string.IsNullOrWhiteSpace(value))
            return value;

        if (!language.Equals(EnglishLanguage, StringComparison.OrdinalIgnoreCase) &&
            Catalogs.TryGetValue(EnglishLanguage, out Dictionary<string, string>? english) &&
            english.TryGetValue(key, out string? englishValue) &&
            !string.IsNullOrWhiteSpace(englishValue))
            return englishValue;

        return fallback;
    }

    internal static string F(string key, string fallback, params object?[] args)
    {
        string format = T(key, fallback);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    internal static IReadOnlyList<(string Code, string DisplayName)> SupportedLanguages =>
    [
        (AutoLanguage, T("language.auto", "Automatic")),
        (EnglishLanguage, T("language.en", "English")),
        (SimplifiedChineseLanguage, T("language.zh-CN", "Simplified Chinese"))
    ];

    private static Dictionary<string, Dictionary<string, string>> LoadCatalogs()
    {
        Dictionary<string, Dictionary<string, string>> result = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            foreach (string resourceName in assembly.GetManifestResourceNames()
                         .Where(static name => name.Contains(".Localization.", StringComparison.OrdinalIgnoreCase) &&
                                               name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                string language = resourceName.EndsWith("zh-CN.json", StringComparison.OrdinalIgnoreCase)
                    ? SimplifiedChineseLanguage
                    : resourceName.EndsWith("en.json", StringComparison.OrdinalIgnoreCase)
                        ? EnglishLanguage
                        : string.Empty;
                if (string.IsNullOrWhiteSpace(language))
                    continue;

                using Stream stream = assembly.GetManifestResourceStream(resourceName)
                                      ?? throw new InvalidOperationException($"Localization resource stream was null: {resourceName}");
                Dictionary<string, string>? catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                if (catalog != null)
                    result[language] = new Dictionary<string, string>(catalog, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"Hermit's Mod Doctor localization failed to load: {e.Message}");
        }

        return result;
    }

    private static string NormalizeLanguage(string? language)
    {
        if (!string.IsNullOrWhiteSpace(language) && language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return SimplifiedChineseLanguage;
        return EnglishLanguage;
    }
}
