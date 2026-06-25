using HermitsModDoctor.Models;

namespace HermitsModDoctor.Core;

internal static class IssuePresentation
{
    internal static string Title(DiagnosticIssue issue) =>
        Loc.T($"issue.{issue.Code}.title", issue.Title);

    internal static string Detail(DiagnosticIssue issue)
    {
        string[] mods = issue.ModIds.ToArray();
        return issue.Code switch
        {
            "DEPENDENCY_NOT_INSTALLED" when mods.Length >= 2 =>
                Loc.F("issue.DEPENDENCY_NOT_INSTALLED.detected", "{0} requires {1}, but it was not found.", mods[0], mods[1]),
            "DEPENDENCY_NOT_LOADED" when mods.Length >= 2 =>
                Loc.F("issue.DEPENDENCY_NOT_LOADED.detected", "{0} requires {1}, but it is not loaded.", mods[0], mods[1]),
            "DEPENDENCY_VERSION_MISMATCH" when mods.Length >= 2 =>
                Loc.F("issue.DEPENDENCY_VERSION_MISMATCH.detected", "{0} requires a different version of {1}. {2}", mods[0], mods[1], issue.Detail),
            "DUPLICATE_MOD_ID" when mods.Length >= 1 =>
                Loc.F("issue.DUPLICATE_MOD_ID.detected", "Multiple installed manifests use the mod ID {0}.", mods[0]),
            "DECLARED_DLL_MISSING" when mods.Length >= 1 =>
                Loc.F("issue.DECLARED_DLL_MISSING.detected", "{0} declares code in a DLL, but no DLL was found beside its manifest.", mods[0]),
            "DECLARED_PCK_MISSING" when mods.Length >= 1 =>
                Loc.F("issue.DECLARED_PCK_MISSING.detected", "{0} declares a PCK asset package, but no PCK was found beside its manifest.", mods[0]),
            "GAME_VERSION_TOO_OLD" when mods.Length >= 1 =>
                Loc.F("issue.GAME_VERSION_TOO_OLD.detected", "The installed game version does not meet the minimum required by {0}. {1}", mods[0], issue.Detail),
            "HARMONY_HIGH_RISK_COLLISION" or "HARMONY_SHARED_TARGET_WARNING" =>
                Loc.F("issue.HARMONY.detected", "The listed mods patch the same game behavior: {0}", issue.Detail),
            "LOG_LIKELY_SUSPECT" when mods.Length >= 1 =>
                Loc.F("issue.LOG_LIKELY_SUSPECT.detected", "The log evidence most often points to {0}. {1}", mods[0], issue.Detail),
            _ => issue.Detail
        };
    }

    internal static string Cause(DiagnosticIssue issue) =>
        Loc.T($"issue.{issue.Code}.cause", string.Empty);

    internal static string Impact(DiagnosticIssue issue) =>
        Loc.T($"issue.{issue.Code}.impact", string.Empty);

    internal static string Action(DiagnosticIssue issue)
    {
        string localized = Loc.T($"issue.{issue.Code}.action", string.Empty);
        return string.IsNullOrWhiteSpace(localized) ? issue.SuggestedAction : localized;
    }
}
