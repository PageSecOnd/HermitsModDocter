using System.Text;
using System.Text.Json;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Tools;

internal sealed record ExportedReport(string Directory, string MarkdownPath, string JsonPath, string SummaryPath);

internal static class ReportExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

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
        text.AppendLine(Loc.T("report.summary_title", "Hermit's Mod Doctor summary"));
        text.AppendLine(new string('=', 48));
        text.AppendLine($"{Loc.T("report.scanned", "Scanned")}: {result.FinishedAt:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine($"{Loc.T("report.game_version", "Game version")}: {result.GameVersion}");
        text.AppendLine($"{Loc.T("report.game_root", "Game root")}: {PathHelper.Sanitize(result.GameRoot, redact)}");
        text.AppendLine($"{Loc.T("report.mods", "Mods")}: {Loc.F("report.loaded_discovered", "{0} discovered, {1} loaded", result.Mods.Count, result.Mods.Count(static x => x.IsLoaded))}");
        text.AppendLine($"{Loc.T("report.issues", "Issues")}: {Loc.F("report.issue_counts", "{0} critical, {1} errors, {2} warnings, {3} info", result.CriticalCount, result.ErrorCount, result.WarningCount, result.InfoCount)}");
        text.AppendLine();

        foreach (DiagnosticIssue issue in result.Issues.Where(static x => x.Severity >= DiagnosticSeverity.Warning).Take(20))
        {
            text.AppendLine($"[{SeverityLabel(issue.Severity)}] {IssuePresentation.Title(issue)} ({issue.Code})");
            WritePlainSection(text, Loc.T("issues.detected", "What was detected"), IssuePresentation.Detail(issue), redact);
            WritePlainSection(text, Loc.T("issues.cause", "Why this happens"), IssuePresentation.Cause(issue), redact);
            WritePlainSection(text, Loc.T("issues.impact", "What it can affect"), IssuePresentation.Impact(issue), redact);
            if (issue.ModIds.Count > 0)
                WritePlainSection(text, Loc.T("issues.mods", "Affected mods"), string.Join(", ", issue.ModIds), redact);
            WritePlainSection(text, Loc.T("issues.fix", "Recommended fix"), IssuePresentation.Action(issue), redact);
            text.AppendLine();
        }

        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine(Loc.T("overview.suspects", "Likely log suspects (probabilistic)"));
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects.Take(5))
                text.AppendLine($"  - {suspect.ModId}: {Loc.F("overview.score", "score {0}", suspect.Score)} ({string.Join("; ", suspect.Reasons)})");
        }
        return text.ToString();
    }

    private static string BuildMarkdown(ScanResult result, bool redact)
    {
        StringBuilder md = new();
        md.AppendLine($"# {Loc.T("report.title", "Hermit's Mod Doctor report")}");
        md.AppendLine();
        md.AppendLine($"- {Loc.T("report.scan_time", "Scan time")}: `{result.FinishedAt:O}`");
        md.AppendLine($"- {Loc.T("overview.duration", "Duration")}: `{result.Duration.TotalMilliseconds:F0} ms`");
        md.AppendLine($"- {Loc.T("report.game_version", "Game version")}: `{Escape(result.GameVersion)}`");
        md.AppendLine($"- {Loc.T("report.game_root", "Game root")}: `{Escape(PathHelper.Sanitize(result.GameRoot, redact))}`");
        md.AppendLine($"- {Loc.T("report.user_data", "User data")}: `{Escape(PathHelper.Sanitize(result.UserDataRoot, redact))}`");
        md.AppendLine($"- {Loc.T("report.mods", "Mods")}: `{Loc.F("report.loaded_discovered", "{0} discovered, {1} loaded", result.Mods.Count, result.Mods.Count(static x => x.IsLoaded))}`");
        md.AppendLine($"- {Loc.T("report.issues", "Issues")}: **{Loc.F("report.issue_counts", "{0} critical, {1} errors, {2} warnings, {3} info", result.CriticalCount, result.ErrorCount, result.WarningCount, result.InfoCount)}**");
        md.AppendLine();

        md.AppendLine($"## {Loc.T("report.issues", "Issues")}");
        md.AppendLine();
        if (result.Issues.Count == 0)
            md.AppendLine(Loc.T("overview.no_issues", "No issues were detected by the current rules."));
        foreach (DiagnosticIssue issue in result.Issues)
        {
            md.AppendLine($"### [{SeverityLabel(issue.Severity)}] {Escape(IssuePresentation.Title(issue))}");
            md.AppendLine();
            md.AppendLine($"`{Escape(issue.Code)}`");
            md.AppendLine();
            WriteMarkdownSection(md, Loc.T("issues.detected", "What was detected"), IssuePresentation.Detail(issue), redact);
            WriteMarkdownSection(md, Loc.T("issues.cause", "Why this happens"), IssuePresentation.Cause(issue), redact);
            WriteMarkdownSection(md, Loc.T("issues.impact", "What it can affect"), IssuePresentation.Impact(issue), redact);
            if (issue.ModIds.Count > 0)
                WriteMarkdownSection(md, Loc.T("issues.mods", "Affected mods"), string.Join(", ", issue.ModIds.Select(id => $"`{Escape(id)}`")), redact, sanitize: false);
            WriteMarkdownSection(md, Loc.T("issues.fix", "Recommended fix"), IssuePresentation.Action(issue), redact);
            if (issue.Evidence.Count > 0)
            {
                md.AppendLine($"**{Loc.T("issues.evidence", "Technical evidence")}**");
                md.AppendLine();
                md.AppendLine("<details>");
                md.AppendLine($"<summary>{Loc.T("issues.show_evidence", "Show technical evidence")}</summary>");
                md.AppendLine();
                foreach (string evidence in issue.Evidence.Take(10))
                    md.AppendLine($"- `{Escape(PathHelper.Sanitize(Compact(evidence), redact))}`");
                md.AppendLine();
                md.AppendLine("</details>");
                md.AppendLine();
            }
        }

        md.AppendLine($"## {Loc.T("report.mods", "Loaded and discovered mods")}");
        md.AppendLine();
        md.AppendLine("| Loaded | ID | Version | Source | Manifest | DLLs | PCKs |");
        md.AppendLine("|---:|---|---|---|---|---:|---:|");
        foreach (ModDescriptor mod in result.Mods)
            md.AppendLine($"| {(mod.IsLoaded ? "yes" : "no")} | `{Escape(mod.Id)}` | `{Escape(mod.Version)}` | {mod.Source} | `{Escape(PathHelper.Sanitize(mod.ManifestPath, redact))}` | {mod.DllFiles.Count} | {mod.PckFiles.Count} |");
        md.AppendLine();

        md.AppendLine($"## {Loc.T("report.harmony", "Harmony shared targets")}");
        md.AppendLine();
        if (result.HarmonyFindings.Count == 0)
            md.AppendLine(Loc.T("harmony.none", "No shared Harmony targets were detected."));

        foreach (HarmonyFinding finding in result.HarmonyFindings.Where(static f => f.Severity >= DiagnosticSeverity.Warning))
            WriteHarmonyFinding(md, finding, includeTechnical: true);

        List<HarmonyFinding> informational = result.HarmonyFindings.Where(static f => f.Severity == DiagnosticSeverity.Info).ToList();
        if (informational.Count > 0)
        {
            md.AppendLine("<details>");
            md.AppendLine($"<summary>{Loc.F("harmony.informational_hidden", "{0} low-risk targets", informational.Count)}</summary>");
            md.AppendLine();
            foreach (HarmonyFinding finding in informational)
                WriteHarmonyFinding(md, finding, includeTechnical: false);
            md.AppendLine("</details>");
            md.AppendLine();
        }

        md.AppendLine($"## {Loc.T("report.logs", "Recent log analysis")}");
        md.AppendLine();
        md.AppendLine($"- {Loc.T("logs.source", "Source")}: `{Escape(PathHelper.Sanitize(result.LogAnalysis.SourcePath, redact))}`");
        md.AppendLine($"- {Loc.T("logs.last_write", "Last write")}: `{result.LogAnalysis.LastWriteTime:O}`");
        if (result.LogAnalysis.RecognizedProblems.Count > 0)
        {
            md.AppendLine($"- {Loc.T("logs.recognized", "Recognized problems")}:");
            foreach (string problem in result.LogAnalysis.RecognizedProblems)
                md.AppendLine($"  - {Escape(problem)}");
        }
        if (result.LogAnalysis.Suspects.Count > 0)
        {
            md.AppendLine();
            md.AppendLine($"### {Loc.T("overview.suspects", "Probabilistic suspects")}");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects)
                md.AppendLine($"- `{Escape(suspect.ModId)}` — **{Loc.F("overview.score", "score {0}", suspect.Score)}**: {Escape(string.Join("; ", suspect.Reasons))}");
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
            md.AppendLine($"## {Loc.T("report.scanner_warnings", "Scanner warnings")}");
            foreach (string warning in result.ScannerWarnings)
                md.AppendLine($"- `{Escape(PathHelper.Sanitize(Compact(warning), redact))}`");
        }

        md.AppendLine();
        md.AppendLine($"> {Loc.T("report.disclaimer", "Diagnostic scores are evidence to test, not proof of fault.")}");
        return md.ToString();
    }

    private static void WriteHarmonyFinding(StringBuilder md, HarmonyFinding finding, bool includeTechnical)
    {
        md.AppendLine($"### [{SeverityLabel(finding.Severity)}] {Escape(finding.FriendlyTarget)}");
        md.AppendLine();
        md.AppendLine($"- **{Loc.T("harmony.affected_mods", "Mods involved")}**: `{string.Join("`, `", finding.Owners.Select(Escape))}`");
        md.AppendLine($"- **{Loc.T("harmony.meaning", "What this means")}**: {Loc.T($"harmony.risk.{finding.RiskKind}.meaning", finding.Summary)}");
        md.AppendLine($"- **{Loc.T("harmony.impact", "Possible impact")}**: {Loc.T($"harmony.risk.{finding.RiskKind}.impact", string.Empty)}");
        md.AppendLine($"- **{Loc.T("harmony.recommendation", "What to do")}**: {Loc.T($"harmony.risk.{finding.RiskKind}.action", string.Empty)}");
        md.AppendLine();
        if (includeTechnical)
        {
            md.AppendLine("<details>");
            md.AppendLine($"<summary>{Loc.T("harmony.technical", "Technical details")}</summary>");
            md.AppendLine();
            md.AppendLine($"Target: `{Escape(finding.TargetMethod)}`");
            foreach (HarmonyPatchEntry patch in finding.Patches)
                md.AppendLine($"- {patch.Kind}: `{Escape(patch.Owner)}` priority `{patch.Priority}` → `{Escape(patch.PatchMethod)}`{(patch.CanSkipOriginal ? " (can skip original)" : string.Empty)}");
            md.AppendLine();
            md.AppendLine("</details>");
            md.AppendLine();
        }
    }

    private static object BuildJsonModel(ScanResult result, bool redact) => new
    {
        schemaVersion = 2,
        language = Loc.CurrentLanguage,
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
            title = IssuePresentation.Title(issue),
            detected = PathHelper.Sanitize(IssuePresentation.Detail(issue), redact),
            cause = IssuePresentation.Cause(issue),
            impact = IssuePresentation.Impact(issue),
            affectedMods = issue.ModIds,
            recommendedAction = PathHelper.Sanitize(IssuePresentation.Action(issue), redact),
            evidence = issue.Evidence.Select(value => PathHelper.Sanitize(value, redact))
        }),
        mods = result.Mods.Select(mod => new
        {
            mod.Id, mod.Name, mod.Author, mod.Version, mod.MinimumGameVersion,
            source = mod.Source.ToString(), mod.IsLoaded, mod.IsManifestValid,
            directory = PathHelper.Sanitize(mod.DirectoryPath, redact),
            manifest = PathHelper.Sanitize(mod.ManifestPath, redact),
            mod.DeclaresDll, mod.DeclaresPck, mod.AffectsGameplay,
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

    private static void WritePlainSection(StringBuilder text, string heading, string value, bool redact)
    {
        if (!string.IsNullOrWhiteSpace(value))
            text.AppendLine($"  {heading}: {PathHelper.Sanitize(value, redact)}");
    }

    private static void WriteMarkdownSection(StringBuilder md, string heading, string value, bool redact, bool sanitize = true)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;
        md.AppendLine($"**{heading}**");
        md.AppendLine();
        md.AppendLine(sanitize ? PathHelper.Sanitize(value, redact) : value);
        md.AppendLine();
    }

    private static string SeverityLabel(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Critical => Loc.T("severity.critical", "CRITICAL"),
        DiagnosticSeverity.Error => Loc.T("severity.error", "ERROR"),
        DiagnosticSeverity.Warning => Loc.T("severity.warning", "WARNING"),
        _ => Loc.T("severity.info", "INFO")
    };

    private static string Escape(string? value) => (value ?? string.Empty).Replace("|", "\\|").Replace("`", "'");
    private static string Compact(string value) => string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
