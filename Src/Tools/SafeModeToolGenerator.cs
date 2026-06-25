using System.Reflection;
using System.Text;
using System.Text.Json;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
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
            param([int]$WaitForPid = 0)
            $ErrorActionPreference = 'Stop'
            if ($WaitForPid -gt 0) {
                Wait-Process -Id $WaitForPid -ErrorAction SilentlyContinue
            }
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

    private static string BuildReadme() => Loc.IsChinese ? """
        Hermit's Mod Doctor——生成的恢复工具
        =================================

        1. Start-STS2-NoMods.ps1
           使用 --nomods 启动《杀戮尖塔 2》，用于确认问题是否必须在加载模组时才会出现。

        2. ModDoctor.Bisect.ps1
           在 mods 与 mods.__moddoctor_disabled 之间移动本地模组文件夹，逐步缩小可稳定复现问题的来源。
           不会修改 Steam 创意工坊订阅。

           关闭游戏后，在此目录打开 PowerShell：

             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 start
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 bad
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 good
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 status
             powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 restore

           bad：当前启用集合仍然出现原问题。
           good：当前启用集合没有出现原问题。

        重要限制
        --------
        - 排查严重损坏前先备份存档。
        - 如果故障只由两个分处不同集合的模组共同触发，二分法可能无法直接定位。
        - 为满足依赖关系，某些前置模组会一直保持启用。
        - 创意工坊模组需要通过 Steam 禁用，或复制到受控的本地测试环境。
        - 除非内容模组明确支持移除，否则不要在重要对局中途卸载它。
        """ : """
        Hermit's Mod Doctor — generated recovery tools
        =================================================

        1. Start-STS2-NoMods.ps1
           Launches Slay the Spire 2 with --nomods. This confirms whether the problem requires mods at all.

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
        - The helper cannot prove faults caused only by interactions between two mods placed in different halves.
        - Dependency closure may keep extra mods enabled.
        - Workshop mods must be disabled through Steam or copied to a controlled local setup.
        - Never remove a content mod from an important run unless that mod explicitly supports removal.
        """;

    private static string BuildSuspects(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine(Loc.T("report.issues", "Serious diagnostic issues"));
        text.AppendLine(new string('=', 42));
        foreach (DiagnosticIssue issue in result.Issues.Where(static x => x.Severity >= DiagnosticSeverity.Error))
        {
            text.AppendLine($"[{issue.Severity}] {IssuePresentation.Title(issue)} ({issue.Code})");
            text.AppendLine($"{Loc.T("issues.detected", "What was detected")}: {IssuePresentation.Detail(issue)}");
            text.AppendLine($"{Loc.T("issues.cause", "Why this happens")}: {IssuePresentation.Cause(issue)}");
            text.AppendLine($"{Loc.T("issues.impact", "What it can affect")}: {IssuePresentation.Impact(issue)}");
            if (issue.ModIds.Count > 0)
                text.AppendLine($"{Loc.T("issues.mods", "Affected mods")}: {string.Join(", ", issue.ModIds)}");
            text.AppendLine($"{Loc.T("issues.fix", "Recommended fix")}: {IssuePresentation.Action(issue)}");
            text.AppendLine();
        }

        text.AppendLine(Loc.T("overview.suspects", "Probabilistic log suspects"));
        text.AppendLine(new string('=', 42));
        foreach (LogSuspect suspect in result.LogAnalysis.Suspects)
        {
            text.AppendLine($"{suspect.ModId}: {Loc.F("overview.score", "score {0}", suspect.Score)}");
            foreach (string reason in suspect.Reasons)
                text.AppendLine($"  - {reason}");
        }
        return text.ToString();
    }

}
