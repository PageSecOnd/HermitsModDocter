using System.Text;
using System.Text.Json;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Tools;

internal sealed record ExportedReport(string Directory, string MarkdownPath, string JsonPath, string SummaryPath);

internal static class ReportExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    internal static ExportedReport Export(ScanResult result, DoctorSettingsData settings)
    {
        Directory.CreateDirectory(DoctorSettings.ReportsDirectory);
        string stamp = result.FinishedAt.ToString("yyyyMMdd-HHmmss");
        string prefix = Path.Combine(DoctorSettings.ReportsDirectory, $"mod-doctor-{stamp}");
        string markdownPath = prefix + ".md";
        string jsonPath = prefix + ".json";
        string summaryPath = prefix + "-summary.txt";

        File.WriteAllText(markdownPath, BuildMarkdown(result, settings.RedactPathsInReports), Encoding.UTF8);
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(BuildJsonModel(result, settings.RedactPathsInReports), JsonOptions), Encoding.UTF8);
        File.WriteAllText(summaryPath, BuildPlainSummary(result, settings.RedactPathsInReports), Encoding.UTF8);

        return new ExportedReport(DoctorSettings.ReportsDirectory, markdownPath, jsonPath, summaryPath);
    }

    internal static string BuildPlainSummary(ScanResult result, bool redact)
    {
        StringBuilder text = new();
        text.AppendLine("Hermit's Mod Doctor summary");
        text.AppendLine($"Scanned: {result.FinishedAt:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine($"Game version: {result.GameVersion}");
        text.AppendLine($"Game root: {PathHelper.Sanitize(result.GameRoot, redact)}");
        text.AppendLine($"Mods: {result.Mods.Count} discovered, {result.Mods.Count(static x => x.IsLoaded)} loaded");
        text.AppendLine($"Issues: {result.CriticalCount} critical, {result.ErrorCount} errors, {result.WarningCount} warnings, {result.InfoCount} info");
        text.AppendLine();

        foreach (DiagnosticIssue issue in result.Issues.Where(static x => x.Severity >= DiagnosticSeverity.Warning).Take(20))
        {
            text.AppendLine($"[{issue.Severity.ToString().ToUpperInvariant()}] {issue.Code}: {issue.Title}");
            text.AppendLine($"  {PathHelper.Sanitize(issue.Detail, redact)}");
            if (issue.ModIds.Count > 0)
                text.AppendLine($"  Mods: {string.Join(", ", issue.ModIds)}");
        }

        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Probabilistic log suspects:");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects.Take(5))
                text.AppendLine($"  {suspect.ModId}: score {suspect.Score} ({string.Join("; ", suspect.Reasons)})");
        }

        return text.ToString();
    }

    private static string BuildMarkdown(ScanResult result, bool redact)
    {
        StringBuilder md = new();
        md.AppendLine("# Hermit's Mod Doctor report");
        md.AppendLine();
        md.AppendLine($"- Scan time: `{result.FinishedAt:O}`");
        md.AppendLine($"- Duration: `{result.Duration.TotalMilliseconds:F0} ms`");
        md.AppendLine($"- Game version: `{Escape(result.GameVersion)}`");
        md.AppendLine($"- Game root: `{Escape(PathHelper.Sanitize(result.GameRoot, redact))}`");
        md.AppendLine($"- User data: `{Escape(PathHelper.Sanitize(result.UserDataRoot, redact))}`");
        md.AppendLine($"- Mods: `{result.Mods.Count}` discovered / `{result.Mods.Count(static x => x.IsLoaded)}` loaded");
        md.AppendLine($"- Issues: **{result.CriticalCount} critical**, **{result.ErrorCount} errors**, {result.WarningCount} warnings, {result.InfoCount} info");
        md.AppendLine();

        md.AppendLine("## Issues");
        md.AppendLine();
        if (result.Issues.Count == 0)
            md.AppendLine("No issues were detected by the current rules.");
        foreach (DiagnosticIssue issue in result.Issues)
        {
            md.AppendLine($"### [{issue.Severity.ToString().ToUpperInvariant()}] {Escape(issue.Code)} — {Escape(issue.Title)}");
            md.AppendLine();
            md.AppendLine(PathHelper.Sanitize(issue.Detail, redact));
            md.AppendLine();
            if (issue.ModIds.Count > 0)
                md.AppendLine($"- Mods: `{string.Join("`, `", issue.ModIds.Select(Escape))}`");
            if (!string.IsNullOrWhiteSpace(issue.SuggestedAction))
                md.AppendLine($"- Suggested action: {PathHelper.Sanitize(issue.SuggestedAction, redact)}");
            if (issue.Evidence.Count > 0)
            {
                md.AppendLine("- Evidence:");
                foreach (string evidence in issue.Evidence.Take(10))
                    md.AppendLine($"  - `{Escape(PathHelper.Sanitize(Compact(evidence), redact))}`");
            }
            md.AppendLine();
        }

        md.AppendLine("## Loaded and discovered mods");
        md.AppendLine();
        md.AppendLine("| Loaded | ID | Version | Source | Manifest | DLLs | PCKs |");
        md.AppendLine("|---:|---|---|---|---|---:|---:|");
        foreach (ModDescriptor mod in result.Mods)
        {
            md.AppendLine($"| {(mod.IsLoaded ? "yes" : "no")} | `{Escape(mod.Id)}` | `{Escape(mod.Version)}` | {mod.Source} | `{Escape(PathHelper.Sanitize(mod.ManifestPath, redact))}` | {mod.DllFiles.Count} | {mod.PckFiles.Count} |");
        }
        md.AppendLine();

        md.AppendLine("## Harmony shared targets");
        md.AppendLine();
        if (result.HarmonyFindings.Count == 0)
            md.AppendLine("No shared Harmony targets were detected, or Harmony scanning was disabled.");
        foreach (HarmonyFinding finding in result.HarmonyFindings)
        {
            md.AppendLine($"### [{finding.Severity.ToString().ToUpperInvariant()}] `{Escape(finding.TargetMethod)}`");
            md.AppendLine();
            md.AppendLine(finding.Summary);
            md.AppendLine();
            md.AppendLine($"Owners: `{string.Join("`, `", finding.Owners.Select(Escape))}`");
            foreach (HarmonyPatchEntry patch in finding.Patches)
                md.AppendLine($"- {patch.Kind}: `{Escape(patch.Owner)}` priority `{patch.Priority}` → `{Escape(patch.PatchMethod)}`{(patch.CanSkipOriginal ? " (can skip original)" : string.Empty)}");
            md.AppendLine();
        }

        md.AppendLine("## Recent log analysis");
        md.AppendLine();
        md.AppendLine($"- Log source: `{Escape(PathHelper.Sanitize(result.LogAnalysis.SourcePath, redact))}`");
        md.AppendLine($"- Last write: `{result.LogAnalysis.LastWriteTime:O}`");
        if (result.LogAnalysis.RecognizedProblems.Count > 0)
        {
            md.AppendLine("- Recognized problems:");
            foreach (string problem in result.LogAnalysis.RecognizedProblems)
                md.AppendLine($"  - {Escape(problem)}");
        }
        if (result.LogAnalysis.Suspects.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("### Probabilistic suspects");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects)
                md.AppendLine($"- `{Escape(suspect.ModId)}` — score **{suspect.Score}**: {Escape(string.Join("; ", suspect.Reasons))}");
        }
        foreach (string block in result.LogAnalysis.ErrorBlocks.Take(20))
        {
            md.AppendLine();
            md.AppendLine("```text");
            md.AppendLine(PathHelper.Sanitize(block, redact));
            md.AppendLine("```");
        }

        if (result.ScannerWarnings.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("## Scanner warnings");
            foreach (string warning in result.ScannerWarnings)
                md.AppendLine($"- `{Escape(PathHelper.Sanitize(Compact(warning), redact))}`");
        }

        md.AppendLine();
        md.AppendLine("> Mod attribution and Harmony conflict scoring are diagnostic heuristics. A high score is evidence to test, not proof of fault.");
        return md.ToString();
    }

    private static object BuildJsonModel(ScanResult result, bool redact) => new
    {
        schemaVersion = 1,
        scan = new
        {
            result.StartedAt,
            result.FinishedAt,
            durationMs = result.Duration.TotalMilliseconds,
            result.GameVersion,
            gameRoot = PathHelper.Sanitize(result.GameRoot, redact),
            userDataRoot = PathHelper.Sanitize(result.UserDataRoot, redact)
        },
        counts = new
        {
            mods = result.Mods.Count,
            loadedMods = result.Mods.Count(static x => x.IsLoaded),
            critical = result.CriticalCount,
            errors = result.ErrorCount,
            warnings = result.WarningCount,
            info = result.InfoCount
        },
        issues = result.Issues.Select(issue => new
        {
            issue.Code,
            severity = issue.Severity.ToString(),
            issue.Title,
            detail = PathHelper.Sanitize(issue.Detail, redact),
            issue.ModIds,
            evidence = issue.Evidence.Select(value => PathHelper.Sanitize(value, redact)),
            suggestedAction = PathHelper.Sanitize(issue.SuggestedAction, redact)
        }),
        mods = result.Mods.Select(mod => new
        {
            mod.Id,
            mod.Name,
            mod.Author,
            mod.Version,
            mod.MinimumGameVersion,
            source = mod.Source.ToString(),
            mod.IsLoaded,
            mod.IsManifestValid,
            directory = PathHelper.Sanitize(mod.DirectoryPath, redact),
            manifest = PathHelper.Sanitize(mod.ManifestPath, redact),
            mod.DeclaresDll,
            mod.DeclaresPck,
            mod.AffectsGameplay,
            dependencies = mod.Dependencies,
            dlls = mod.DllFiles.Select(value => PathHelper.Sanitize(value, redact)),
            pcks = mod.PckFiles.Select(value => PathHelper.Sanitize(value, redact)),
            mod.AssemblyNames
        }),
        harmony = result.HarmonyFindings,
        logs = new
        {
            source = PathHelper.Sanitize(result.LogAnalysis.SourcePath, redact),
            result.LogAnalysis.LastWriteTime,
            result.LogAnalysis.RecognizedProblems,
            result.LogAnalysis.Suspects,
            errorBlocks = result.LogAnalysis.ErrorBlocks.Select(value => PathHelper.Sanitize(value, redact))
        },
        scannerWarnings = result.ScannerWarnings.Select(value => PathHelper.Sanitize(value, redact))
    };

    private static string Escape(string? value) => (value ?? string.Empty).Replace("|", "\\|").Replace("`", "'");

    private static string Compact(string value) => string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
