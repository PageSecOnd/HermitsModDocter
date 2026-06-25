namespace HermitsModDoctor.Models;

internal sealed class HarmonyPatchEntry
{
    public string Kind { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string PatchMethod { get; init; } = string.Empty;
    public int Priority { get; init; }
    public bool CanSkipOriginal { get; init; }
}

internal sealed class HarmonyFinding
{
    public required string TargetMethod { get; init; }
    public string FriendlyTarget { get; init; } = string.Empty;
    public string RiskKind { get; init; } = "shared_low";
    public required DiagnosticSeverity Severity { get; init; }
    public required string Summary { get; init; }
    public List<string> Owners { get; init; } = [];
    public List<HarmonyPatchEntry> Patches { get; init; } = [];
}
