namespace HermitsModDoctor.Models;

internal sealed class DiagnosticIssue
{
    public required string Code { get; init; }
    public required DiagnosticSeverity Severity { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public List<string> ModIds { get; init; } = [];
    public List<string> Evidence { get; init; } = [];
    public string SuggestedAction { get; init; } = string.Empty;

    public static DiagnosticIssue Create(
        string code,
        DiagnosticSeverity severity,
        string title,
        string detail,
        IEnumerable<string>? modIds = null,
        IEnumerable<string>? evidence = null,
        string suggestedAction = "") => new()
    {
        Code = code,
        Severity = severity,
        Title = title,
        Detail = detail,
        ModIds = modIds?.Where(static x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [],
        Evidence = evidence?.Where(static x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList() ?? [],
        SuggestedAction = suggestedAction
    };
}
