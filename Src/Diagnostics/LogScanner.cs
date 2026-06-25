using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using SysEnvironment = System.Environment;
using SysFileAccess = System.IO.FileAccess;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Diagnostics;

internal static partial class LogScanner
{
    private sealed record ProblemPattern(string Code, DiagnosticSeverity Severity, string DescriptionKey, string FallbackDescription, Regex Pattern)
    {
        internal string Description => Loc.T(DescriptionKey, FallbackDescription);
    }

    private static readonly ProblemPattern[] Patterns =
    [
        new("REFLECTION_TYPE_LOAD", DiagnosticSeverity.Error, "logpattern.REFLECTION_TYPE_LOAD", "A mod assembly could not load one or more types.", ReflectionTypeLoadRegex()),
        new("MISSING_ASSEMBLY", DiagnosticSeverity.Error, "logpattern.MISSING_ASSEMBLY", "A required DLL or assembly dependency could not be loaded.", MissingAssemblyRegex()),
        new("HARMONY_PATCH_FAILURE", DiagnosticSeverity.Error, "logpattern.HARMONY_PATCH_FAILURE", "Harmony failed to locate or patch a target method.", HarmonyFailureRegex()),
        new("MOD_VERSION_MISMATCH", DiagnosticSeverity.Error, "logpattern.MOD_VERSION_MISMATCH", "The game or multiplayer session reported a mod version mismatch.", VersionMismatchRegex()),
        new("FAILED_TO_LOAD_MOD", DiagnosticSeverity.Error, "logpattern.FAILED_TO_LOAD_MOD", "The loader reported that a mod failed to load.", FailedModRegex()),
        new("DUPLICATE_MOD_RUNTIME", DiagnosticSeverity.Warning, "logpattern.DUPLICATE_MOD_RUNTIME", "The runtime log mentions a duplicate mod or duplicate ID.", DuplicateRegex()),
        new("NULL_REFERENCE", DiagnosticSeverity.Warning, "logpattern.NULL_REFERENCE", "A NullReferenceException occurred. The stack trace is needed to identify ownership.", NullReferenceRegex()),
        new("GENERAL_EXCEPTION", DiagnosticSeverity.Warning, "logpattern.GENERAL_EXCEPTION", "An exception or fatal error was recorded.", GeneralExceptionRegex())
    ];

    internal static LogAnalysis Scan(
        DoctorSettingsData settings,
        IReadOnlyList<ModDescriptor> mods,
        List<DiagnosticIssue> issues,
        List<string> warnings)
    {
        LogAnalysis analysis = new();
        try
        {
            string? logPath = FindLatestLog();
            string diskText = string.Empty;
            if (!string.IsNullOrWhiteSpace(logPath))
            {
                analysis.SourcePath = logPath;
                analysis.LastWriteTime = File.GetLastWriteTime(logPath);
                diskText = ReadTail(logPath, settings.LogTailKilobytes * 1024L);
            }

            List<LiveLogEntry> liveEntries = DoctorLogListener.Snapshot(600);
            string liveText = string.Join(SysEnvironment.NewLine,
                liveEntries.Select(static x => $"[{x.Timestamp:HH:mm:ss}] {(x.IsError ? "ERROR" : "LOG")} {x.Message}"));
            string combined = string.Join(SysEnvironment.NewLine,
                new[] { diskText, liveText }.Where(static x => !string.IsNullOrWhiteSpace(x)));

            AnalyzeText(combined, mods, analysis, issues);
            AnalyzeMarkers(analysis, issues);
        }
        catch (Exception e)
        {
            warnings.Add($"Log analysis failed: {e}");
        }
        return analysis;
    }

    private static string? FindLatestLog()
    {
        List<string> directories =
        [
            Path.Combine(OS.GetUserDataDir(), "logs"),
            Path.Combine(SysEnvironment.GetFolderPath(SysEnvironment.SpecialFolder.ApplicationData), "SlayTheSpire2", "logs"),
            Path.Combine(SysEnvironment.GetFolderPath(SysEnvironment.SpecialFolder.LocalApplicationData), "SlayTheSpire2", "logs")
        ];

        return directories
            .Where(Directory.Exists)
            .SelectMany(static directory => SafeFiles(directory, "*.log"))
            .OrderByDescending(static path =>
            {
                try { return File.GetLastWriteTimeUtc(path); }
                catch { return DateTime.MinValue; }
            })
            .FirstOrDefault();
    }

    private static string ReadTail(string path, long maximumBytes)
    {
        using FileStream stream = File.Open(path, FileMode.Open, SysFileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long start = Math.Max(0, stream.Length - Math.Max(4096, maximumBytes));
        stream.Seek(start, SeekOrigin.Begin);
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: false);
        if (start > 0)
            reader.ReadLine();
        return reader.ReadToEnd();
    }

    private static void AnalyzeText(
        string text,
        IReadOnlyList<ModDescriptor> mods,
        LogAnalysis analysis,
        List<DiagnosticIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        Dictionary<string, LogSuspect> suspects = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> problemCodes = new(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            List<ProblemPattern> matched = Patterns.Where(pattern => pattern.Pattern.IsMatch(line)).ToList();
            if (matched.Count > 1 && matched.Any(static pattern => pattern.Code != "GENERAL_EXCEPTION"))
                matched.RemoveAll(static pattern => pattern.Code == "GENERAL_EXCEPTION");
            if (matched.Count == 0)
                continue;

            int begin = Math.Max(0, index - 2);
            int end = Math.Min(lines.Length - 1, index + 10);
            while (end + 1 < lines.Length && end - index < 24 && LooksLikeStackContinuation(lines[end + 1]))
                end++;

            string block = string.Join(SysEnvironment.NewLine, lines[begin..(end + 1)]).Trim();
            if (!string.IsNullOrWhiteSpace(block) && !analysis.ErrorBlocks.Contains(block))
                analysis.ErrorBlocks.Add(block);

            List<ProblemPattern> blockMatches = Patterns.Where(pattern => pattern.Pattern.IsMatch(block)).ToList();
            if (blockMatches.Count > 1 && blockMatches.Any(static pattern => pattern.Code != "GENERAL_EXCEPTION"))
                blockMatches.RemoveAll(static pattern => pattern.Code == "GENERAL_EXCEPTION");

            foreach (ProblemPattern pattern in blockMatches)
            {
                if (problemCodes.Add(pattern.Code))
                    analysis.RecognizedProblems.Add($"{pattern.Code}: {pattern.Description}");
            }

            AttributeBlock(block, mods, suspects, blockMatches);
            index = Math.Max(index, end - 2);
            if (analysis.ErrorBlocks.Count >= 30)
                break;
        }

        analysis.Suspects = suspects.Values
            .OrderByDescending(static x => x.Score)
            .ThenBy(static x => x.ModId, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();

        foreach (ProblemPattern problem in Patterns.Where(pattern => problemCodes.Contains(pattern.Code)))
        {
            issues.Add(DiagnosticIssue.Create(
                $"LOG_{problem.Code}",
                problem.Severity,
                "Recent log contains a recognized modding failure",
                problem.Description,
                evidence: analysis.ErrorBlocks.Where(block => problem.Pattern.IsMatch(block)).Take(3),
                suggestedAction: "Open the Logs tab and inspect the first mod-owned stack frame. Update or temporarily disable the implicated mod."));
        }

        if (analysis.Suspects.Count > 0)
        {
            LogSuspect top = analysis.Suspects[0];
            issues.Add(DiagnosticIssue.Create(
                "LOG_LIKELY_SUSPECT",
                DiagnosticSeverity.Warning,
                "Log attribution found a likely suspect",
                $"{top.ModId} received the highest evidence score ({top.Score}). This is probabilistic, not proof.",
                modIds: [top.ModId],
                evidence: top.Evidence.Take(5),
                suggestedAction: "Reproduce once with this mod disabled, or use the generated bisection tool."));
        }
    }

    private static void AttributeBlock(
        string block,
        IReadOnlyList<ModDescriptor> mods,
        Dictionary<string, LogSuspect> suspects,
        IReadOnlyList<ProblemPattern> matchedProblems)
    {
        foreach (ModDescriptor mod in mods.Where(static m => !string.IsNullOrWhiteSpace(m.Id)))
        {
            int score = 0;
            List<string> reasons = [];
            foreach ((string token, int weight, string reason) in BuildTokens(mod))
            {
                if (token.Length < 3 || block.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                score += weight;
                reasons.Add(reason);
            }

            if (score == 0)
                continue;

            if (matchedProblems.Any(static x => x.Severity >= DiagnosticSeverity.Error))
                score += 2;

            if (!suspects.TryGetValue(mod.Id, out LogSuspect? suspect))
            {
                suspect = new LogSuspect { ModId = mod.Id };
                suspects[mod.Id] = suspect;
            }

            suspect.Score += score;
            foreach (string reason in reasons)
                if (!suspect.Reasons.Contains(reason))
                    suspect.Reasons.Add(reason);
            if (suspect.Evidence.Count < 8 && !suspect.Evidence.Contains(block))
                suspect.Evidence.Add(block);
        }
    }

    private static IEnumerable<(string Token, int Weight, string Reason)> BuildTokens(ModDescriptor mod)
    {
        yield return (mod.Id, 8, Loc.T("logreason.mod_id", "mod ID appears in the error block"));
        if (!string.IsNullOrWhiteSpace(mod.Name) && !mod.Name.Equals(mod.Id, StringComparison.OrdinalIgnoreCase))
            yield return (mod.Name, 4, Loc.T("logreason.display_name", "display name appears in the error block"));
        foreach (string assembly in mod.AssemblyNames)
            yield return (assembly, 7, Loc.F("logreason.assembly", "assembly name '{0}' appears in the stack or loader error", assembly));
        if (!string.IsNullOrWhiteSpace(mod.DirectoryPath))
        {
            string folder = Path.GetFileName(mod.DirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!string.IsNullOrWhiteSpace(folder))
                yield return (folder, 3, Loc.F("logreason.folder", "mod folder '{0}' appears in the error block", folder));
        }
    }

    private static void AnalyzeMarkers(LogAnalysis analysis, List<DiagnosticIssue> issues)
    {
        if (File.Exists(SessionMarker.PreviousUncleanPath))
        {
            string evidence = SafeRead(SessionMarker.PreviousUncleanPath);
            analysis.RecognizedProblems.Add(Loc.T("logpattern.PREVIOUS_UNCLEAN_SESSION", "PREVIOUS_UNCLEAN_SESSION: a prior Mod Doctor session marker was not removed during shutdown."));
            issues.Add(DiagnosticIssue.Create(
                "PREVIOUS_UNCLEAN_SESSION",
                DiagnosticSeverity.Warning,
                "Previous game session may have ended uncleanly",
                "The prior session marker survived until the next launch. A forced close, crash, or power loss can cause this.",
                evidence: [evidence],
                suggestedAction: "Compare the timestamp with the latest godot.log. This signal alone does not identify a mod."));
        }

        if (File.Exists(SessionMarker.LastUnhandledPath))
        {
            string evidence = SafeRead(SessionMarker.LastUnhandledPath);
            analysis.RecognizedProblems.Add(Loc.T("logpattern.UNHANDLED_EXCEPTION_MARKER", "UNHANDLED_EXCEPTION_MARKER: Mod Doctor captured an unhandled .NET exception."));
            issues.Add(DiagnosticIssue.Create(
                "UNHANDLED_EXCEPTION_CAPTURED",
                DiagnosticSeverity.Error,
                "An unhandled .NET exception was captured",
                "The previous exception marker contains the exception type, message, and stack trace.",
                evidence: [evidence],
                suggestedAction: "Search the stack trace for the first namespace or assembly belonging to a mod."));
        }
    }

    private static bool LooksLikeStackContinuation(string line)
    {
        string trimmed = line.TrimStart();
        return trimmed.StartsWith("at ", StringComparison.Ordinal) ||
               trimmed.StartsWith("---", StringComparison.Ordinal) ||
               trimmed.StartsWith("Inner Exception", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("Caused by", StringComparison.OrdinalIgnoreCase) ||
               line.StartsWith(' ') || line.StartsWith('\t');
    }

    private static IEnumerable<string> SafeFiles(string directory, string pattern)
    {
        try { return Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).ToArray(); }
        catch { return []; }
    }

    private static string SafeRead(string path)
    {
        try
        {
            string text = File.ReadAllText(path);
            if (text.Length > 12000)
                text = text[^12000..];
            return text;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    [GeneratedRegex(@"ReflectionTypeLoadException|Unable to load one or more of the requested types", RegexOptions.IgnoreCase)]
    private static partial Regex ReflectionTypeLoadRegex();

    [GeneratedRegex(@"Could not load (?:file or )?assembly|FileNotFoundException.*\.dll|FileLoadException", RegexOptions.IgnoreCase)]
    private static partial Regex MissingAssemblyRegex();

    [GeneratedRegex(@"HarmonyException|Undefined target method|Patching exception|failed to patch|target method.*not found", RegexOptions.IgnoreCase)]
    private static partial Regex HarmonyFailureRegex();

    [GeneratedRegex(@"mod version.*mismatch|version mismatch|sts2 version mismatch", RegexOptions.IgnoreCase)]
    private static partial Regex VersionMismatchRegex();

    [GeneratedRegex(@"failed to load mod|error loading mod|could not load mod", RegexOptions.IgnoreCase)]
    private static partial Regex FailedModRegex();

    [GeneratedRegex(@"duplicate mod|duplicate.*mod id|already contains.*mod", RegexOptions.IgnoreCase)]
    private static partial Regex DuplicateRegex();

    [GeneratedRegex(@"NullReferenceException|Object reference not set", RegexOptions.IgnoreCase)]
    private static partial Regex NullReferenceRegex();

    [GeneratedRegex(@"\b(?:FATAL|ERROR)\b.*|\b[A-Za-z0-9_.]+Exception\b", RegexOptions.IgnoreCase)]
    private static partial Regex GeneralExceptionRegex();
}
