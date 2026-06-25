namespace HermitsModDoctor.Models;

internal sealed class LogSuspect
{
    public required string ModId { get; init; }
    public int Score { get; set; }
    public List<string> Reasons { get; init; } = [];
    public List<string> Evidence { get; init; } = [];
}

internal sealed class LogAnalysis
{
    public string SourcePath { get; set; } = string.Empty;
    public DateTimeOffset? LastWriteTime { get; set; }
    public List<string> ErrorBlocks { get; set; } = [];
    public List<LogSuspect> Suspects { get; set; } = [];
    public List<string> RecognizedProblems { get; set; } = [];
}
