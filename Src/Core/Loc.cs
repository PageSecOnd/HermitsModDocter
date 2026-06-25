using Godot;

namespace HermitsModDoctor.Core;

internal static class Loc
{
    internal static bool IsChinese => TranslationServer.GetLocale().StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    internal static string T(string english, string chinese) => IsChinese ? chinese : english;
}
