using System.Reflection;
using System.Text;
using System.Text.Json;
using HermitsModDoctor.Config;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Tools;

internal sealed record GeneratedTools(string Directory, string NoModsScript, string BisectScript, string ReadmePath);

internal static class SafeModeToolGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static GeneratedTools Generate(ScanResult result)
    {
        Directory.CreateDirectory(DoctorSettings.ToolsDirectory);
        string gameRoot = result.GameRoot;
        string executable = Path.Combine(gameRoot, "SlayTheSpire2.exe");

        string noModsPath = Path.Combine(DoctorSettings.ToolsDirectory, "Start-STS2-NoMods.ps1");
        string bisectPath = Path.Combine(DoctorSettings.ToolsDirectory, "ModDoctor.Bisect.ps1");
        string readmePath = Path.Combine(DoctorSettings.ToolsDirectory, "README.txt");
        string suspectsPath = Path.Combine(DoctorSettings.ToolsDirectory, "suspects-and-errors.txt");
        string inventoryPath = Path.Combine(DoctorSettings.ToolsDirectory, "local-mod-inventory.json");

        File.WriteAllText(noModsPath, BuildNoModsScript(executable), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.WriteAllText(bisectPath, LoadBisectScript(gameRoot), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.WriteAllText(readmePath, BuildReadme(), Encoding.UTF8);
        File.WriteAllText(suspectsPath, BuildSuspects(result), Encoding.UTF8);
        File.WriteAllText(inventoryPath, JsonSerializer.Serialize(result.Mods
            .Where(static x => x.Source == ModSourceKind.Local)
            .Select(static x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.DirectoryPath,
                x.IsLoaded,
                dependencies = x.Dependencies.Select(static d => d.Id)
            }), JsonOptions), Encoding.UTF8);

        return new GeneratedTools(DoctorSettings.ToolsDirectory, noModsPath, bisectPath, readmePath);
    }

    private static string BuildNoModsScript(string executable)
    {
        string escaped = executable.Replace("'", "''");
        return $$"""
            $ErrorActionPreference = 'Stop'
            $exe = '{{escaped}}'
            if (-not (Test-Path -LiteralPath $exe)) {
                throw "SlayTheSpire2.exe was not found: $exe"
            }
            Start-Process -FilePath $exe -ArgumentList '--nomods'
            """;
    }

    private static string LoadBisectScript(string gameRoot)
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        string? resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(static name => name.EndsWith("ModDoctor.Bisect.ps1", StringComparison.OrdinalIgnoreCase));
        if (resourceName == null)
            throw new InvalidOperationException("Embedded bisection script was not found.");

        using Stream stream = assembly.GetManifestResourceStream(resourceName)
                              ?? throw new InvalidOperationException("Embedded bisection script stream was null.");
        using StreamReader reader = new(stream, Encoding.UTF8);
        string script = reader.ReadToEnd();
        return script.Replace("__DEFAULT_GAME_DIR__", gameRoot.Replace("'", "''"), StringComparison.Ordinal);
    }

    private static string BuildReadme() => """
        Hermit's Mod Doctor — generated recovery tools
        =================================================

        1. Start-STS2-NoMods.ps1
           Launches Slay the Spire 2 with --nomods. This is the safest way to confirm whether a problem requires mods at all.

        2. ModDoctor.Bisect.ps1
           Moves LOCAL mod folders between `mods` and `mods.__moddoctor_disabled` to narrow a reproducible failure.
           Steam Workshop subscriptions are not changed.

           Close the game before every command, then open PowerShell in this folder:

             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 start
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 bad
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 good
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 status
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 restore

           `bad` means the original problem still occurred with the current enabled set.
           `good` means the original problem did not occur.

        Important limitations
        ---------------------
        - Back up saves before diagnosing severe corruption.
        - The bisection helper cannot prove faults caused only by interactions between two mods placed in different halves.
        - Dependency closure may keep extra mods enabled.
        - Workshop mods must be disabled through Steam or copied to a controlled local setup.
        - Never remove a content mod from the middle of an important run unless that mod explicitly supports removal.
        """;

    private static string BuildSuspects(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine("Serious diagnostic issues");
        text.AppendLine("=========================");
        foreach (DiagnosticIssue issue in result.Issues.Where(static x => x.Severity >= DiagnosticSeverity.Error))
        {
            text.AppendLine($"[{issue.Severity}] {issue.Code}: {issue.Title}");
            text.AppendLine(issue.Detail);
            if (issue.ModIds.Count > 0)
                text.AppendLine($"Mods: {string.Join(", ", issue.ModIds)}");
            text.AppendLine();
        }

        text.AppendLine("Probabilistic log suspects");
        text.AppendLine("==========================");
        foreach (LogSuspect suspect in result.LogAnalysis.Suspects)
        {
            text.AppendLine($"{suspect.ModId}: score {suspect.Score}");
            foreach (string reason in suspect.Reasons)
                text.AppendLine($"  - {reason}");
        }
        return text.ToString();
    }
}
