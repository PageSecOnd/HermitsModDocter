using System.Reflection;
using HarmonyLib;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Diagnostics;

internal static class HarmonyScanner
{
    internal static List<HarmonyFinding> Scan(List<DiagnosticIssue> issues, List<string> warnings)
    {
        List<HarmonyFinding> findings = [];
        try
        {
            foreach (MethodBase method in Harmony.GetAllPatchedMethods())
            {
                HarmonyLib.Patches? patchInfo = Harmony.GetPatchInfo(method);
                if (patchInfo == null)
                    continue;

                List<HarmonyPatchEntry> entries = [];
                Add(entries, "Prefix", patchInfo.Prefixes);
                Add(entries, "Postfix", patchInfo.Postfixes);
                Add(entries, "Transpiler", patchInfo.Transpilers);
                Add(entries, "Finalizer", patchInfo.Finalizers);

                List<string> owners = entries
                    .Select(static x => x.Owner)
                    .Where(static x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (owners.Count < 2)
                    continue;

                int transpilerOwners = entries.Where(static x => x.Kind == "Transpiler")
                    .Select(static x => x.Owner).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                int skippingPrefixOwners = entries.Where(static x => x.Kind == "Prefix" && x.CanSkipOriginal)
                    .Select(static x => x.Owner).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                int finalizerOwners = entries.Where(static x => x.Kind == "Finalizer")
                    .Select(static x => x.Owner).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                bool mixedTranspilerAndSkippingPrefix = entries.Any(static x => x.Kind == "Transpiler") &&
                                                        entries.Any(static x => x.Kind == "Prefix" && x.CanSkipOriginal);

                DiagnosticSeverity severity;
                string summary;
                if (transpilerOwners >= 2)
                {
                    severity = DiagnosticSeverity.Error;
                    summary = "Multiple mod owners transpile the same method. IL edits may be order-dependent or incompatible.";
                }
                else if (skippingPrefixOwners >= 2)
                {
                    severity = DiagnosticSeverity.Error;
                    summary = "Multiple prefixes can skip the original method. The winning behavior depends on patch order.";
                }
                else if (mixedTranspilerAndSkippingPrefix)
                {
                    severity = DiagnosticSeverity.Warning;
                    summary = "A transpiler shares this target with a prefix that can skip the original method.";
                }
                else if (finalizerOwners >= 2)
                {
                    severity = DiagnosticSeverity.Warning;
                    summary = "Multiple finalizers handle exceptions on the same target.";
                }
                else
                {
                    severity = DiagnosticSeverity.Info;
                    summary = "Multiple owners patch this method, but no high-risk combination was detected.";
                }

                HarmonyFinding finding = new()
                {
                    TargetMethod = FormatMethod(method),
                    Severity = severity,
                    Summary = summary,
                    Owners = owners,
                    Patches = entries
                };
                findings.Add(finding);

                if (severity >= DiagnosticSeverity.Warning)
                {
                    issues.Add(DiagnosticIssue.Create(
                        severity == DiagnosticSeverity.Error ? "HARMONY_HIGH_RISK_COLLISION" : "HARMONY_SHARED_TARGET_WARNING",
                        severity,
                        "Potential Harmony patch conflict",
                        $"{finding.TargetMethod}: {summary}",
                        modIds: owners,
                        evidence: entries.Select(static x => $"{x.Kind} owner={x.Owner} priority={x.Priority} method={x.PatchMethod}"),
                        suggestedAction: "Update the involved mods first. If the problem persists, disable one at a time and reproduce the issue."));
                }
            }
        }
        catch (Exception e)
        {
            warnings.Add($"Harmony scan failed: {e}");
        }

        return findings
            .OrderByDescending(static x => x.Severity)
            .ThenBy(static x => x.TargetMethod, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void Add(List<HarmonyPatchEntry> entries, string kind, IEnumerable<Patch> patches)
    {
        foreach (Patch patch in patches)
        {
            MethodInfo? patchMethod = patch.PatchMethod;
            entries.Add(new HarmonyPatchEntry
            {
                Kind = kind,
                Owner = patch.owner ?? "unknown",
                Priority = patch.priority,
                PatchMethod = patchMethod == null
                    ? "unknown"
                    : $"{patchMethod.DeclaringType?.FullName}.{patchMethod.Name}",
                CanSkipOriginal = kind == "Prefix" && patchMethod?.ReturnType == typeof(bool)
            });
        }
    }

    private static string FormatMethod(MethodBase method)
    {
        string parameters = string.Join(", ", method.GetParameters().Select(static p => p.ParameterType.Name));
        return $"{method.DeclaringType?.FullName ?? "<unknown>"}.{method.Name}({parameters})";
    }
}
