namespace HermitsModDoctor.Models;

internal sealed class ScanResult
{
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset FinishedAt { get; set; }
    public string GameVersion { get; set; } = "unknown";
    public string GameRoot { get; set; } = string.Empty;
    public string UserDataRoot { get; set; } = string.Empty;
    public List<ModDescriptor> Mods { get; set; } = [];
    public List<DiagnosticIssue> Issues { get; set; } = [];
    public List<HarmonyFinding> HarmonyFindings { get; set; } = [];
    public LogAnalysis LogAnalysis { get; set; } = new();
    public List<string> ScannerWarnings { get; set; } = [];

    public TimeSpan Duration => FinishedAt > StartedAt ? FinishedAt - StartedAt : TimeSpan.Zero;
    public int CriticalCount => Issues.Count(static x => x.Severity == DiagnosticSeverity.Critical);
    public int ErrorCount => Issues.Count(static x => x.Severity == DiagnosticSeverity.Error);
    public int WarningCount => Issues.Count(static x => x.Severity == DiagnosticSeverity.Warning);
    public int InfoCount => Issues.Count(static x => x.Severity == DiagnosticSeverity.Info);
    public bool HasSeriousIssues => CriticalCount > 0 || ErrorCount > 0;
}
