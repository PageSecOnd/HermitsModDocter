using System.Text;
using Godot;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;
using HermitsModDoctor.Tools;

namespace HermitsModDoctor.UI;

public sealed partial class DoctorWindow : Window
{
    private readonly Label _status = new();
    private readonly RichTextLabel _overview = NewRichText();
    private readonly RichTextLabel _issues = NewRichText();
    private readonly RichTextLabel _mods = NewRichText();
    private readonly RichTextLabel _harmony = NewRichText();
    private readonly RichTextLabel _logs = NewRichText();
    private readonly RichTextLabel _tools = NewRichText();
    private readonly CheckButton _autoScan = new();
    private readonly CheckButton _autoOpen = new();
    private readonly CheckButton _includeWorkshop = new();
    private readonly CheckButton _scanHarmony = new();
    private readonly CheckButton _scanLogs = new();
    private readonly CheckButton _redactPaths = new();
    private readonly SpinBox _logTailKb = new();
    private bool _suppressSettingEvents;
    private ScanResult? _result;

    internal event Action? ScanRequested;
    internal event Action? ExportRequested;
    internal event Action? CopyRequested;
    internal event Action? OpenReportsRequested;
    internal event Action? GenerateToolsRequested;
    internal event Action? ClearMarkersRequested;

    public DoctorWindow()
    {
        Title = "Hermit's Mod Doctor";
        Size = new Vector2I(1180, 780);
        MinSize = new Vector2I(860, 560);
        Visible = false;
        CloseRequested += Hide;
        BuildUi();
        RefreshSettings();
    }

    internal void Open()
    {
        RefreshSettings();
        PopupCentered(Size);
        GrabFocus();
    }

    internal void SetScanning(bool scanning)
    {
        if (scanning)
        {
            _status.Text = Loc.T("Scanning mod state, manifests, Harmony patches, and logs…", "正在扫描模组状态、清单、Harmony 补丁与日志……");
        }
        else if (_result == null)
        {
            _status.Text = Loc.T("Ready", "就绪");
        }
    }

    internal void SetResult(ScanResult result)
    {
        _result = result;
        _status.Text = Loc.T(
            $"Finished in {result.Duration.TotalMilliseconds:F0} ms — {result.CriticalCount} critical, {result.ErrorCount} errors, {result.WarningCount} warnings",
            $"扫描完成，用时 {result.Duration.TotalMilliseconds:F0} ms——{result.CriticalCount} 个严重问题、{result.ErrorCount} 个错误、{result.WarningCount} 个警告");
        _overview.Text = BuildOverview(result);
        _issues.Text = BuildIssues(result);
        _mods.Text = BuildMods(result);
        _harmony.Text = BuildHarmony(result);
        _logs.Text = BuildLogs(result);
        _tools.Text = BuildTools(result);
    }

    internal string GetCopyText() => _result == null
        ? Loc.T("No scan has completed.", "尚未完成扫描。")
        : ReportExporter.BuildPlainSummary(_result, DoctorSettings.Current.RedactPathsInReports);

    internal void RefreshSettings()
    {
        _suppressSettingEvents = true;
        DoctorSettingsData settings = DoctorSettings.Current;
        _autoScan.ButtonPressed = settings.AutoScanOnStartup;
        _autoOpen.ButtonPressed = settings.AutoOpenOnErrors;
        _includeWorkshop.ButtonPressed = settings.IncludeWorkshop;
        _scanHarmony.ButtonPressed = settings.ScanHarmony;
        _scanLogs.ButtonPressed = settings.ScanLogs;
        _redactPaths.ButtonPressed = settings.RedactPathsInReports;
        _logTailKb.Value = settings.LogTailKilobytes;
        _suppressSettingEvents = false;
    }

    private void BuildUi()
    {
        MarginContainer margin = new();
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        AddChild(margin);

        VBoxContainer root = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 10);
        margin.AddChild(root);

        HBoxContainer header = new();
        header.AddThemeConstantOverride("separation", 8);
        root.AddChild(header);

        Label title = new()
        {
            Text = "🩺 Hermit's Mod Doctor",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        header.AddChild(title);
        header.AddChild(MakeButton(Loc.T("Rescan", "重新扫描"), () => ScanRequested?.Invoke()));
        header.AddChild(MakeButton(Loc.T("Export report", "导出报告"), () => ExportRequested?.Invoke()));
        header.AddChild(MakeButton(Loc.T("Copy summary", "复制摘要"), () => CopyRequested?.Invoke()));
        header.AddChild(MakeButton(Loc.T("Recovery tools", "恢复工具"), () => GenerateToolsRequested?.Invoke()));

        _status.Text = Loc.T("No scan has completed yet.", "尚未完成扫描。按 F8 可随时打开此窗口。");
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_status);

        TabContainer tabs = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        root.AddChild(tabs);

        AddRichTab(tabs, Loc.T("Overview", "概览"), _overview);
        AddRichTab(tabs, Loc.T("Issues", "问题"), _issues);
        AddRichTab(tabs, Loc.T("Mods", "模组"), _mods);
        AddRichTab(tabs, "Harmony", _harmony);
        AddRichTab(tabs, Loc.T("Logs", "日志"), _logs);
        AddRichTab(tabs, Loc.T("Tools", "工具"), _tools);
        AddSettingsTab(tabs);

        HBoxContainer footer = new();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);
        footer.AddChild(MakeButton(Loc.T("Open report folder", "打开报告目录"), () => OpenReportsRequested?.Invoke()));
        footer.AddChild(MakeButton(Loc.T("Clear old crash markers", "清除旧崩溃标记"), () => ClearMarkersRequested?.Invoke()));
        Control spacer = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        footer.AddChild(spacer);
        footer.AddChild(MakeButton(Loc.T("Close", "关闭"), Hide));
    }

    private void AddSettingsTab(TabContainer tabs)
    {
        ScrollContainer scroll = new() { Name = Loc.T("Settings", "设置") };
        scroll.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        tabs.AddChild(scroll);

        MarginContainer margin = new();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        scroll.AddChild(margin);

        VBoxContainer box = new();
        box.AddThemeConstantOverride("separation", 12);
        margin.AddChild(box);

        Label explanation = new()
        {
            Text = Loc.T(
                "These settings are stored locally. ModConfig is optional and mirrors the same values when installed.",
                "这些设置保存在本地。安装 ModConfig 后，它只会作为同一组设置的可选入口。"),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        box.AddChild(explanation);

        ConfigureCheck(_autoScan, Loc.T("Scan automatically after startup", "启动后自动扫描"),
            value => UpdateSetting(s => s.AutoScanOnStartup = value, "autoScanOnStartup", value));
        ConfigureCheck(_autoOpen, Loc.T("Open the window automatically when errors are found", "发现错误时自动打开窗口"),
            value => UpdateSetting(s => s.AutoOpenOnErrors = value, "autoOpenOnErrors", value));
        ConfigureCheck(_includeWorkshop, Loc.T("Scan Steam Workshop manifests", "扫描 Steam 创意工坊清单"),
            value => UpdateSetting(s => s.IncludeWorkshop = value, "includeWorkshop", value));
        ConfigureCheck(_scanHarmony, Loc.T("Scan Harmony shared patch targets", "扫描 Harmony 共享补丁目标"),
            value => UpdateSetting(s => s.ScanHarmony = value, "scanHarmony", value));
        ConfigureCheck(_scanLogs, Loc.T("Analyze recent logs and live errors", "分析近期日志和本次运行错误"),
            value => UpdateSetting(s => s.ScanLogs = value, "scanLogs", value));
        ConfigureCheck(_redactPaths, Loc.T("Redact personal paths in exported reports", "导出报告时隐藏个人路径"),
            value => UpdateSetting(s => s.RedactPathsInReports = value, "redactPaths", value));

        box.AddChild(_autoScan);
        box.AddChild(_autoOpen);
        box.AddChild(_includeWorkshop);
        box.AddChild(_scanHarmony);
        box.AddChild(_scanLogs);
        box.AddChild(_redactPaths);

        HBoxContainer logTailRow = new();
        logTailRow.AddChild(new Label
        {
            Text = Loc.T("Maximum recent log data (KiB):", "最多读取近期日志（KiB）："),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        });
        _logTailKb.MinValue = 128;
        _logTailKb.MaxValue = 16384;
        _logTailKb.Step = 128;
        _logTailKb.AllowGreater = false;
        _logTailKb.AllowLesser = false;
        _logTailKb.ValueChanged += value =>
        {
            if (_suppressSettingEvents) return;
            int converted = (int)Math.Round(value);
            DoctorSettings.Update(s => s.LogTailKilobytes = converted);
            ModConfigBridge.SetValue("logTailKb", (float)converted);
        };
        logTailRow.AddChild(_logTailKb);
        box.AddChild(logTailRow);
    }

    private static void AddRichTab(TabContainer tabs, string name, RichTextLabel label)
    {
        MarginContainer margin = new() { Name = name };
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        margin.AddChild(label);
        tabs.AddChild(margin);
    }

    private static RichTextLabel NewRichText() => new()
    {
        BbcodeEnabled = true,
        SelectionEnabled = true,
        ScrollActive = true,
        FitContent = false,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        SizeFlagsVertical = Control.SizeFlags.ExpandFill
    };

    private static Button MakeButton(string text, Action action)
    {
        Button button = new() { Text = text };
        button.Pressed += action;
        return button;
    }

    private static void ConfigureCheck(CheckButton button, string text, Action<bool> changed)
    {
        button.Text = text;
        button.Toggled += toggled => changed(toggled);
    }

    private void UpdateSetting(Action<DoctorSettingsData> change, string modConfigKey, bool value)
    {
        if (_suppressSettingEvents)
            return;
        DoctorSettings.Update(change);
        ModConfigBridge.SetValue(modConfigKey, value);
    }

    private static string BuildOverview(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine($"[font_size=26][b]{Loc.T("Diagnostic summary", "诊断摘要")}[/b][/font_size]");
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("Game version", "游戏版本")}:[/b] {Bb(result.GameVersion)}");
        text.AppendLine($"[b]{Loc.T("Discovered mods", "发现模组")}:[/b] {result.Mods.Count}");
        text.AppendLine($"[b]{Loc.T("Loaded mods", "已加载模组")}:[/b] {result.Mods.Count(static x => x.IsLoaded)}");
        text.AppendLine($"[b]{Loc.T("Scan duration", "扫描耗时")}:[/b] {result.Duration.TotalMilliseconds:F0} ms");
        text.AppendLine();
        text.AppendLine($"[color=#ff5b5b][b]{Loc.T("Critical", "严重")}:[/b] {result.CriticalCount}[/color]    " +
                        $"[color=#ff9b55][b]{Loc.T("Errors", "错误")}:[/b] {result.ErrorCount}[/color]    " +
                        $"[color=#ffd65b][b]{Loc.T("Warnings", "警告")}:[/b] {result.WarningCount}[/color]    " +
                        $"[color=#8fc7ff][b]{Loc.T("Info", "信息")}:[/b] {result.InfoCount}[/color]");
        text.AppendLine();

        if (result.Issues.Count == 0)
        {
            text.AppendLine($"[color=#7ee787][b]{Loc.T("No issues were detected by the current rules.", "当前规则未发现问题。")}[/b][/color]");
        }
        else
        {
            text.AppendLine($"[b]{Loc.T("Highest-priority findings", "最高优先级问题")}[/b]");
            foreach (DiagnosticIssue issue in result.Issues.Take(10))
                text.AppendLine($"• {SeverityTag(issue.Severity)} [b]{Bb(issue.Title)}[/b] — {Bb(Compact(issue.Detail, 220))}");
        }

        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"[b]{Loc.T("Likely log suspects (probabilistic)", "日志疑似来源（概率判断）")}[/b]");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects.Take(5))
                text.AppendLine($"• [b]{Bb(suspect.ModId)}[/b] — score {suspect.Score}: {Bb(string.Join("; ", suspect.Reasons))}");
        }

        return text.ToString();
    }

    private static string BuildIssues(ScanResult result)
    {
        if (result.Issues.Count == 0)
            return $"[color=#7ee787]{Loc.T("No issues detected.", "未发现问题。")}[/color]";

        StringBuilder text = new();
        foreach (DiagnosticIssue issue in result.Issues)
        {
            text.AppendLine($"[font_size=19]{SeverityTag(issue.Severity)} [b]{Bb(issue.Code)} — {Bb(issue.Title)}[/b][/font_size]");
            text.AppendLine(Bb(issue.Detail));
            if (issue.ModIds.Count > 0)
                text.AppendLine($"[b]{Loc.T("Mods", "模组")}:[/b] {Bb(string.Join(", ", issue.ModIds))}");
            if (!string.IsNullOrWhiteSpace(issue.SuggestedAction))
                text.AppendLine($"[b]{Loc.T("Suggested action", "建议处理")}:[/b] {Bb(issue.SuggestedAction)}");
            foreach (string evidence in issue.Evidence.Take(8))
                text.AppendLine($"  [color=#aaaaaa]• {Bb(Compact(evidence, 900))}[/color]");
            text.AppendLine();
        }
        return text.ToString();
    }

    private static string BuildMods(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine($"[b]{Loc.T("Loaded", "加载")} | ID | {Loc.T("Version", "版本")} | {Loc.T("Source", "来源")} | DLL/PCK | {Loc.T("Path", "路径")}[/b]");
        text.AppendLine();
        foreach (ModDescriptor mod in result.Mods)
        {
            string loaded = mod.IsLoaded ? "[color=#7ee787]YES[/color]" : "[color=#999999]no[/color]";
            text.AppendLine($"{loaded} | [b]{Bb(mod.Id)}[/b] | {Bb(mod.Version)} | {mod.Source} | {mod.DllFiles.Count}/{mod.PckFiles.Count} | {Bb(mod.ManifestPath)}");
            if (mod.Dependencies.Count > 0)
                text.AppendLine($"    ↳ {Loc.T("dependencies", "依赖")}: {Bb(string.Join(", ", mod.Dependencies.Select(static x => x.Id)))}");
        }
        return text.ToString();
    }

    private static string BuildHarmony(ScanResult result)
    {
        if (result.HarmonyFindings.Count == 0)
            return Loc.T("No shared Harmony targets were found, or Harmony scanning is disabled.", "没有发现共享的 Harmony 目标，或 Harmony 扫描已关闭。");

        StringBuilder text = new();
        foreach (HarmonyFinding finding in result.HarmonyFindings)
        {
            text.AppendLine($"{SeverityTag(finding.Severity)} [b]{Bb(finding.TargetMethod)}[/b]");
            text.AppendLine(Bb(finding.Summary));
            text.AppendLine($"{Loc.T("Owners", "所有者")}: {Bb(string.Join(", ", finding.Owners))}");
            foreach (HarmonyPatchEntry patch in finding.Patches)
            {
                text.AppendLine($"  • {patch.Kind} [{Bb(patch.Owner)}] p={patch.Priority} → {Bb(patch.PatchMethod)}{(patch.CanSkipOriginal ? " [color=#ff9b55](can skip original)[/color]" : string.Empty)}");
            }
            text.AppendLine();
        }
        return text.ToString();
    }

    private static string BuildLogs(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine($"[b]{Loc.T("Source", "来源")}:[/b] {Bb(result.LogAnalysis.SourcePath)}");
        text.AppendLine($"[b]{Loc.T("Last write", "最后写入")}:[/b] {result.LogAnalysis.LastWriteTime:O}");
        text.AppendLine();

        if (result.LogAnalysis.RecognizedProblems.Count > 0)
        {
            text.AppendLine($"[b]{Loc.T("Recognized problem signatures", "识别到的问题特征")}[/b]");
            foreach (string problem in result.LogAnalysis.RecognizedProblems)
                text.AppendLine($"• {Bb(problem)}");
            text.AppendLine();
        }

        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine($"[b]{Loc.T("Probabilistic attribution", "概率归因")}[/b]");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects)
            {
                text.AppendLine($"• [b]{Bb(suspect.ModId)}[/b] — score {suspect.Score}");
                foreach (string reason in suspect.Reasons)
                    text.AppendLine($"    {Bb(reason)}");
            }
            text.AppendLine();
        }

        foreach (string block in result.LogAnalysis.ErrorBlocks.Take(20))
        {
            text.AppendLine("[code]");
            text.AppendLine(Bb(block));
            text.AppendLine("[/code]");
            text.AppendLine();
        }

        if (result.LogAnalysis.ErrorBlocks.Count == 0)
            text.AppendLine(Loc.T("No recognized error blocks were found in the scanned log tail or live logger buffer.", "在扫描的日志尾部和实时日志缓冲中没有发现已识别的错误块。"));
        return text.ToString();
    }

    private static string BuildTools(ScanResult result)
    {
        return $"""
            [font_size=22][b]{Loc.T("Recovery and support workflow", "恢复与支持流程")}[/b][/font_size]

            [b]1.[/b] {Loc.T("Export a Markdown and JSON report before changing files.", "修改文件前先导出 Markdown 与 JSON 报告。")}
            [b]2.[/b] {Loc.T("Use Start-STS2-NoMods.ps1 to verify whether the failure requires mods.", "使用 Start-STS2-NoMods.ps1 验证问题是否必须在加载模组时才出现。")}
            [b]3.[/b] {Loc.T("For a reproducible local-mod failure, use ModDoctor.Bisect.ps1.", "对于可稳定复现的本地模组问题，使用 ModDoctor.Bisect.ps1 二分排查。")}
            [b]4.[/b] {Loc.T("Do not remove content mods from an important in-progress run unless they explicitly support removal.", "除非内容模组明确支持卸载，否则不要在重要的进行中存档里直接移除它。")}

            [b]{Loc.T("Report directory", "报告目录")}:[/b] {Bb(DoctorSettings.ReportsDirectory)}
            [b]{Loc.T("Recovery tools directory", "恢复工具目录")}:[/b] {Bb(DoctorSettings.ToolsDirectory)}
            [b]{Loc.T("Game root", "游戏目录")}:[/b] {Bb(result.GameRoot)}

            [color=#ffd65b]{Loc.T("The bisection helper manages only local mod folders. Steam Workshop subscriptions are not moved.", "二分工具只管理本地模组文件夹，不会移动 Steam 创意工坊订阅。")}[/color]
            """;
    }

    private static string SeverityTag(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Critical => "[color=#ff4f6d][b][CRITICAL][/b][/color]",
        DiagnosticSeverity.Error => "[color=#ff8a4f][b][ERROR][/b][/color]",
        DiagnosticSeverity.Warning => "[color=#ffd65b][b][WARN][/b][/color]",
        _ => "[color=#8fc7ff][INFO][/color]"
    };

    private static string Bb(string? value) => (value ?? string.Empty)
        .Replace("[", "［", StringComparison.Ordinal)
        .Replace("]", "］", StringComparison.Ordinal);

    private static string Compact(string value, int maximum)
    {
        string compact = string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return compact.Length <= maximum ? compact : compact[..maximum] + "…";
    }
}
