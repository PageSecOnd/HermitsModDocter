using Godot;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Diagnostics;

internal static class DoctorScanner
{
    internal static ScanResult Run(DoctorSettingsData settings)
    {
        ScanResult result = new()
        {
            StartedAt = DateTimeOffset.Now,
            GameRoot = PathHelper.GetGameRoot(),
            UserDataRoot = OS.GetUserDataDir()
        };

        try
        {
            result.GameVersion = GameVersionResolver.Resolve(result.GameRoot);
            List<ModDescriptor> loaded = LoadedModScanner.Snapshot(result.ScannerWarnings);
            result.Mods = ManifestScanner.Scan(
                result.GameRoot,
                result.GameVersion,
                settings,
                loaded,
                result.Issues,
                result.ScannerWarnings);

            if (settings.ScanHarmony)
                result.HarmonyFindings = HarmonyScanner.Scan(result.Issues, result.ScannerWarnings);
            if (settings.ScanLogs)
                result.LogAnalysis = LogScanner.Scan(settings, result.Mods, result.Issues, result.ScannerWarnings);
        }
        catch (Exception e)
        {
            result.ScannerWarnings.Add(e.ToString());
            result.Issues.Add(DiagnosticIssue.Create(
                "SCANNER_INTERNAL_FAILURE",
                DiagnosticSeverity.Error,
                "Mod Doctor scan did not complete",
                e.Message,
                evidence: [e.ToString()],
                suggestedAction: "Export the report and include this internal error when reporting the bug."));
        }

        result.Issues = result.Issues
            .OrderByDescending(static x => x.Severity)
            .ThenBy(static x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static x => x.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        result.FinishedAt = DateTimeOffset.Now;
        return result;
    }
}
