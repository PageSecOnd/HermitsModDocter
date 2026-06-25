using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Diagnostics;

internal static partial class HarmonyScanner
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
                string riskKind;
                if (transpilerOwners >= 2)
                {
                    severity = DiagnosticSeverity.Warning;
                    riskKind = "multiple_transpilers";
                }
                else if (skippingPrefixOwners >= 2)
                {
                    severity = DiagnosticSeverity.Warning;
                    riskKind = "multiple_skipping_prefixes";
                }
                else if (mixedTranspilerAndSkippingPrefix)
                {
                    severity = DiagnosticSeverity.Warning;
                    riskKind = "transpiler_and_skip";
                }
                else if (finalizerOwners >= 2)
                {
                    severity = DiagnosticSeverity.Warning;
                    riskKind = "multiple_finalizers";
                }
                else
                {
                    severity = DiagnosticSeverity.Info;
                    riskKind = "shared_low";
                }

                string summary = Loc.T($"harmony.risk.{riskKind}.summary", "Multiple mods patch this game method.");
                HarmonyFinding finding = new()
                {
                    TargetMethod = FormatMethod(method),
                    FriendlyTarget = FormatFriendlyMethod(method),
                    RiskKind = riskKind,
                    Severity = severity,
                    Summary = summary,
                    Owners = owners,
                    Patches = entries
                };
                findings.Add(finding);

                if (severity >= DiagnosticSeverity.Warning)
                {
                    string code = severity == DiagnosticSeverity.Error
                        ? "HARMONY_HIGH_RISK_COLLISION"
                        : "HARMONY_SHARED_TARGET_WARNING";
                    issues.Add(DiagnosticIssue.Create(
                        code,
                        severity,
                        Loc.T($"issue.{code}.title", "Potential Harmony patch conflict"),
                        $"{finding.FriendlyTarget}: {summary}",
                        modIds: owners,
                        evidence: entries.Select(static x => $"{x.Kind} owner={x.Owner} priority={x.Priority} method={x.PatchMethod}"),
                        suggestedAction: Loc.T($"issue.{code}.action", "Update the involved mods and test them separately.")));
                }
            }
        }
        catch (Exception e)
        {
            warnings.Add($"Harmony scan failed: {e}");
        }

        return findings
            .OrderByDescending(static x => x.Severity)
            .ThenBy(static x => x.FriendlyTarget, StringComparer.OrdinalIgnoreCase)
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
        string parameters = string.Join(", ", method.GetParameters().Select(static p => FriendlyTypeName(p.ParameterType)));
        return $"{method.DeclaringType?.FullName ?? "<unknown>"}.{method.Name}({parameters})";
    }

    private static string FormatFriendlyMethod(MethodBase method)
    {
        string typeName = method.DeclaringType?.Name ?? "Unknown type";
        if (typeName.Length > 1 && typeName[0] == 'N' && char.IsUpper(typeName[1]))
            typeName = typeName[1..];
        return $"{Humanize(typeName)} → {Humanize(method.Name)}";
    }

    private static string FriendlyTypeName(Type type)
    {
        if (type.IsGenericType)
        {
            string name = type.Name.Split('`')[0];
            return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(FriendlyTypeName))}>";
        }
        if (type.IsArray)
            return $"{FriendlyTypeName(type.GetElementType()!)}[]";
        return type.Name;
    }

    private static string Humanize(string value)
    {
        string spaced = PascalBoundaryRegex().Replace(value.Replace('_', ' '), "$1 $2");
        spaced = AcronymBoundaryRegex().Replace(spaced, "$1 $2");
        return spaced.Trim();
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex PascalBoundaryRegex();

    [GeneratedRegex("([A-Z]+)([A-Z][a-z])")]
    private static partial Regex AcronymBoundaryRegex();
}
