using System.Text;
using Godot;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;
using HermitsModDoctor.Tools;

namespace HermitsModDoctor.UI;

public sealed partial class DoctorWindow : Window
{
    private readonly Label _titleLabel = new();
    private readonly Label _status = new();
    private readonly TabContainer _tabs = new();
    private readonly RichTextLabel _overview = NewRichText();
    private readonly RichTextLabel _issues = NewRichText();
    private readonly RichTextLabel _mods = NewRichText();
    private readonly RichTextLabel _logs = NewRichText();

    private readonly Label _harmonySummary = new();
    private readonly CheckButton _showInformationalHarmony = new();
    private readonly CheckButton _showTechnicalHarmony = new();
    private readonly Tree _harmonyTree = new();
    private readonly RichTextLabel _harmonyDetails = NewRichText();
    private readonly Dictionary<TreeItem, HarmonyFinding> _harmonyItems = new();
    private HarmonyFinding? _selectedHarmonyFinding;

    private readonly Label _toolsExplanation = new();
    private readonly Label _toolsPaths = new();
    private readonly Label _settingsExplanation = new();
    private readonly Label _languageLabel = new();
    private readonly Label _logTailLabel = new();

    private readonly CheckButton _autoScan = new();
    private readonly CheckButton _autoOpen = new();
    private readonly CheckButton _includeWorkshop = new();
    private readonly CheckButton _scanHarmony = new();
    private readonly CheckButton _scanLogs = new();
    private readonly CheckButton _redactPaths = new();
    private readonly SpinBox _logTailKb = new();
    private readonly OptionButton _language = new();

    private readonly Button _rescanButton = new();
    private readonly Button _exportButton = new();
    private readonly Button _copyButton = new();
    private readonly Button _recoveryButton = new();
    private readonly Button _openReportsButton = new();
    private readonly Button _clearMarkersButton = new();
    private readonly Button _closeButton = new();

    private readonly MarginContainer _overviewTab = new();
    private readonly MarginContainer _issuesTab = new();
    private readonly MarginContainer _modsTab = new();
    private readonly MarginContainer _harmonyTab = new();
    private readonly MarginContainer _logsTab = new();
    private readonly MarginContainer _toolsTab = new();
    private readonly ScrollContainer _settingsTab = new();

    private readonly List<(Button Button, string ButtonKey, Label Description, string DescriptionKey)> _toolActionControls = [];
    private readonly ConfirmationDialog _confirmation = new();
    private Action? _pendingConfirmation;
    private bool _suppressSettingEvents;
    private ScanResult? _result;

    internal event Action? ScanRequested;
    internal event Action? ExportRequested;
    internal event Action? CopyRequested;
    internal event Action? OpenReportsRequested;
    internal event Action? GenerateToolsRequested;
    internal event Action? OpenToolsRequested;
    internal event Action? RestartNoModsRequested;
    internal event Action? StartBisectRequested;
    internal event Action? ClearMarkersRequested;

    public DoctorWindow()
    {
        Title = "Hermit's Mod Doctor";
        Size = new Vector2I(1260, 820);
        MinSize = new Vector2I(900, 600);
        Visible = false;
        CloseRequested += Hide;
        BuildUi();
        ApplyLocalization();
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
            _status.Text = Loc.T("status.scanning", "Scanning…");
        else if (_result == null)
            _status.Text = Loc.T("status.ready", "Ready");
    }

    internal void SetResult(ScanResult result)
    {
        _result = result;
        _status.Text = Loc.F("status.finished", "Finished in {0:F0} ms — {1} critical, {2} errors, {3} warnings",
            result.Duration.TotalMilliseconds, result.CriticalCount, result.ErrorCount, result.WarningCount);
        _overview.Text = BuildOverview(result);
        _issues.Text = BuildIssues(result);
        _mods.Text = BuildMods(result);
        _logs.Text = BuildLogs(result);
        PopulateHarmony(result);
        UpdateToolsPaths(result);
    }

    internal void ShowActionResult(string message, bool failed = false)
    {
        _status.Text = failed
            ? Loc.F("status.action_failed", "Action failed: {0}", message)
            : Loc.F("status.action_success", "Done: {0}", message);
    }

    internal string GetCopyText() => _result == null
        ? Loc.T("action.no_result", "Run a scan first.")
        : ReportExporter.BuildPlainSummary(_result, DoctorSettings.Current.RedactPathsInReports);

    internal void ApplyLocalization()
    {
        Title = Loc.T("app.title", "Hermit's Mod Doctor");
        _titleLabel.Text = $"🩺 {Title}";
        _rescanButton.Text = Loc.T("button.rescan", "Rescan");
        _exportButton.Text = Loc.T("button.export", "Export report");
        _copyButton.Text = Loc.T("button.copy", "Copy summary");
        _recoveryButton.Text = Loc.T("button.recovery", "Recovery tools");
        _openReportsButton.Text = Loc.T("button.open_reports", "Open report folder");
        _clearMarkersButton.Text = Loc.T("button.clear_markers", "Clear old crash markers");
        _closeButton.Text = Loc.T("button.close", "Close");

        _overviewTab.Name = Loc.T("tab.overview", "Overview");
        _issuesTab.Name = Loc.T("tab.issues", "Issues");
        _modsTab.Name = Loc.T("tab.mods", "Mods");
        _harmonyTab.Name = Loc.T("tab.harmony", "Harmony");
        _logsTab.Name = Loc.T("tab.logs", "Logs");
        _toolsTab.Name = Loc.T("tab.tools", "Tools");
        _settingsTab.Name = Loc.T("tab.settings", "Settings");

        _settingsExplanation.Text = Loc.T("settings.explanation", "These settings are stored locally.");
        _languageLabel.Text = Loc.T("settings.language", "Interface and report language");
        _autoScan.Text = Loc.T("settings.auto_scan", "Scan automatically after startup");
        _autoOpen.Text = Loc.T("settings.auto_open", "Open automatically when serious problems are found");
        _includeWorkshop.Text = Loc.T("settings.workshop", "Scan Steam Workshop manifests");
        _scanHarmony.Text = Loc.T("settings.harmony", "Scan Harmony shared patch targets");
        _scanLogs.Text = Loc.T("settings.logs", "Analyze recent logs and live errors");
        _redactPaths.Text = Loc.T("settings.redact", "Redact personal paths in reports");
        _logTailLabel.Text = Loc.T("settings.log_tail", "Maximum recent log data (KiB):");

        _showInformationalHarmony.Text = Loc.T("harmony.show_info", "Show low-risk shared targets");
        _showTechnicalHarmony.Text = Loc.T("harmony.show_technical", "Show raw method and patch names");
        ConfigureHarmonyColumns();
        _toolsExplanation.Text = Loc.T("tools.explanation", "These buttons perform the action directly.");
        foreach ((Button button, string buttonKey, Label description, string descriptionKey) in _toolActionControls)
        {
            button.Text = Loc.T(buttonKey, buttonKey);
            description.Text = Loc.T(descriptionKey, descriptionKey);
        }
        PopulateLanguageOptions();

        if (_result != null)
            SetResult(_result);
        else
            _status.Text = Loc.T("status.no_scan", "No scan has completed yet.");
    }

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
        SelectLanguage(settings.Language);
        _suppressSettingEvents = false;
    }

    private void BuildUi()
    {
        MarginContainer outerMargin = new();
        outerMargin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", 16);
        outerMargin.AddThemeConstantOverride("margin_right", 16);
        outerMargin.AddThemeConstantOverride("margin_top", 14);
        outerMargin.AddThemeConstantOverride("margin_bottom", 14);
        AddChild(outerMargin);

        VBoxContainer root = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 10);
        outerMargin.AddChild(root);

        HBoxContainer header = new();
        header.AddThemeConstantOverride("separation", 8);
        root.AddChild(header);

        _titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _titleLabel.AddThemeFontSizeOverride("font_size", 24);
        header.AddChild(_titleLabel);
        ConfigureButton(_rescanButton, () => ScanRequested?.Invoke());
        ConfigureButton(_exportButton, () => ExportRequested?.Invoke());
        ConfigureButton(_copyButton, () => CopyRequested?.Invoke());
        ConfigureButton(_recoveryButton, () => GenerateToolsRequested?.Invoke());
        header.AddChild(_rescanButton);
        header.AddChild(_exportButton);
        header.AddChild(_copyButton);
        header.AddChild(_recoveryButton);

        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_status);

        _tabs.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _tabs.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        root.AddChild(_tabs);

        SetupRichTab(_overviewTab, _overview);
        SetupRichTab(_issuesTab, _issues);
        SetupRichTab(_modsTab, _mods);
        SetupHarmonyTab();
        SetupRichTab(_logsTab, _logs);
        SetupToolsTab();
        SetupSettingsTab();
        _tabs.AddChild(_overviewTab);
        _tabs.AddChild(_issuesTab);
        _tabs.AddChild(_modsTab);
        _tabs.AddChild(_harmonyTab);
        _tabs.AddChild(_logsTab);
        _tabs.AddChild(_toolsTab);
        _tabs.AddChild(_settingsTab);

        HBoxContainer footer = new();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);
        ConfigureButton(_openReportsButton, () => OpenReportsRequested?.Invoke());
        ConfigureButton(_clearMarkersButton, () => Confirm(
            Loc.T("confirm.clear.title", "Clear old crash markers?"),
            Loc.T("confirm.clear.body", "This removes only Mod Doctor marker files."),
            () => ClearMarkersRequested?.Invoke()));
        ConfigureButton(_closeButton, Hide);
        footer.AddChild(_openReportsButton);
        footer.AddChild(_clearMarkersButton);
        footer.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        footer.AddChild(_closeButton);

        _confirmation.Confirmed += () =>
        {
            Action? action = _pendingConfirmation;
            _pendingConfirmation = null;
            action?.Invoke();
        };
        AddChild(_confirmation);
    }

    private static void SetupRichTab(MarginContainer tab, RichTextLabel label)
    {
        ApplyTabMargins(tab);
        tab.AddChild(label);
    }

    private void SetupHarmonyTab()
    {
        ApplyTabMargins(_harmonyTab);
        VBoxContainer box = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);
        _harmonyTab.AddChild(box);

        _harmonySummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_harmonySummary);

        HBoxContainer options = new();
        options.AddThemeConstantOverride("separation", 16);
        _showInformationalHarmony.Toggled += _ => _result?.Let(PopulateHarmony);
        _showTechnicalHarmony.Toggled += _ => RenderHarmonyDetails(_selectedHarmonyFinding);
        options.AddChild(_showInformationalHarmony);
        options.AddChild(_showTechnicalHarmony);
        box.AddChild(options);

        VSplitContainer split = new()
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SplitOffset = 390
        };
        box.AddChild(split);

        _harmonyTree.Columns = 4;
        _harmonyTree.HideRoot = true;
        _harmonyTree.ColumnTitlesVisible = true;
        _harmonyTree.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _harmonyTree.ItemSelected += OnHarmonyItemSelected;
        split.AddChild(_harmonyTree);

        _harmonyDetails.CustomMinimumSize = new Vector2(0, 210);
        split.AddChild(_harmonyDetails);
    }

    private void SetupToolsTab()
    {
        ApplyTabMargins(_toolsTab);
        ScrollContainer scroll = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        scroll.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _toolsTab.AddChild(scroll);

        VBoxContainer box = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        box.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(box);

        _toolsExplanation.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_toolsExplanation);

        AddActionRow(box, "button.export", "tools.export_desc", () => ExportRequested?.Invoke());
        AddActionRow(box, "button.generate_tools", "tools.generate_desc", () => GenerateToolsRequested?.Invoke());
        AddActionRow(box, "button.restart_nomods", "tools.nomods_desc", () => Confirm(
            Loc.T("confirm.nomods.title", "Restart without mods?"),
            Loc.T("confirm.nomods.body", "The current game will close and restart without mods."),
            () => RestartNoModsRequested?.Invoke()));
        AddActionRow(box, "button.start_bisect", "tools.bisect_desc", () => Confirm(
            Loc.T("confirm.bisect.title", "Start mod bisection?"),
            Loc.T("confirm.bisect.body", "The current game will close and local mod folders may be moved."),
            () => StartBisectRequested?.Invoke()));
        AddActionRow(box, "button.open_tools", "tools.workshop_warning", () => OpenToolsRequested?.Invoke());
        AddActionRow(box, "button.clear_markers", "tools.clear_desc", () => Confirm(
            Loc.T("confirm.clear.title", "Clear old crash markers?"),
            Loc.T("confirm.clear.body", "This removes only Mod Doctor marker files."),
            () => ClearMarkersRequested?.Invoke()));

        _toolsPaths.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_toolsPaths);
    }

    private void SetupSettingsTab()
    {
        _settingsTab.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        MarginContainer margin = new();
        ApplyTabMargins(margin);
        _settingsTab.AddChild(margin);

        VBoxContainer box = new();
        box.AddThemeConstantOverride("separation", 12);
        margin.AddChild(box);

        _settingsExplanation.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_settingsExplanation);

        HBoxContainer languageRow = new();
        _languageLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        languageRow.AddChild(_languageLabel);
        _language.CustomMinimumSize = new Vector2(260, 0);
        _language.ItemSelected += OnLanguageSelected;
        languageRow.AddChild(_language);
        box.AddChild(languageRow);

        ConfigureCheck(_autoScan, value => UpdateSetting(s => s.AutoScanOnStartup = value, "autoScanOnStartup", value));
        ConfigureCheck(_autoOpen, value => UpdateSetting(s => s.AutoOpenOnErrors = value, "autoOpenOnErrors", value));
        ConfigureCheck(_includeWorkshop, value => UpdateSetting(s => s.IncludeWorkshop = value, "includeWorkshop", value));
        ConfigureCheck(_scanHarmony, value => UpdateSetting(s => s.ScanHarmony = value, "scanHarmony", value));
        ConfigureCheck(_scanLogs, value => UpdateSetting(s => s.ScanLogs = value, "scanLogs", value));
        ConfigureCheck(_redactPaths, value => UpdateSetting(s => s.RedactPathsInReports = value, "redactPaths", value));
        box.AddChild(_autoScan);
        box.AddChild(_autoOpen);
        box.AddChild(_includeWorkshop);
        box.AddChild(_scanHarmony);
        box.AddChild(_scanLogs);
        box.AddChild(_redactPaths);

        HBoxContainer logTailRow = new();
        _logTailLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        logTailRow.AddChild(_logTailLabel);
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

    private void AddActionRow(VBoxContainer parent, string buttonKey, string descriptionKey, Action action)
    {
        HBoxContainer row = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        row.AddThemeConstantOverride("separation", 14);
        Button button = new()
        {
            Text = Loc.T(buttonKey, buttonKey),
            CustomMinimumSize = new Vector2(230, 40),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        button.Pressed += action;
        row.AddChild(button);
        Label description = new()
        {
            Text = Loc.T(descriptionKey, descriptionKey),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.AddChild(description);
        _toolActionControls.Add((button, buttonKey, description, descriptionKey));
        parent.AddChild(row);
    }

    private static void ApplyTabMargins(MarginContainer margin)
    {
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
    }

    private void ConfigureHarmonyColumns()
    {
        _harmonyTree.SetColumnTitle(0, Loc.T("harmony.column.risk", "Risk"));
        _harmonyTree.SetColumnTitle(1, Loc.T("harmony.column.target", "Game behavior being modified"));
        _harmonyTree.SetColumnTitle(2, Loc.T("harmony.column.mods", "Mods"));
        _harmonyTree.SetColumnTitle(3, Loc.T("harmony.column.reason", "Why it was flagged"));
        _harmonyTree.SetColumnCustomMinimumWidth(0, 110);
        _harmonyTree.SetColumnCustomMinimumWidth(1, 320);
        _harmonyTree.SetColumnCustomMinimumWidth(2, 250);
        _harmonyTree.SetColumnExpand(3, true);
    }

    private void PopulateHarmony(ScanResult result)
    {
        _harmonyItems.Clear();
        _harmonyTree.Clear();
        _selectedHarmonyFinding = null;

        int highRisk = result.HarmonyFindings.Count(static x => x.Severity >= DiagnosticSeverity.Error);
        int caution = result.HarmonyFindings.Count(static x => x.Severity == DiagnosticSeverity.Warning);
        int info = result.HarmonyFindings.Count(static x => x.Severity == DiagnosticSeverity.Info);
        _harmonySummary.Text = Loc.F("harmony.summary", "{0} high-risk, {1} caution, {2} informational shared targets.", highRisk, caution, info);
        if (!_showInformationalHarmony.ButtonPressed && info > 0)
            _harmonySummary.Text += " " + Loc.F("harmony.informational_hidden", "{0} low-risk targets are hidden.", info);

        TreeItem root = _harmonyTree.CreateItem();
        IEnumerable<HarmonyFinding> visible = result.HarmonyFindings
            .Where(finding => _showInformationalHarmony.ButtonPressed || finding.Severity >= DiagnosticSeverity.Warning);
        foreach (HarmonyFinding finding in visible)
        {
            TreeItem item = _harmonyTree.CreateItem(root);
            item.SetText(0, SeverityText(finding.Severity));
            item.SetText(1, finding.FriendlyTarget);
            item.SetText(2, string.Join(", ", finding.Owners));
            item.SetText(3, Loc.T($"harmony.risk.{finding.RiskKind}.summary", finding.Summary));
            _harmonyItems[item] = finding;
        }

        if (_harmonyItems.Count == 0)
        {
            _harmonyDetails.Text = result.HarmonyFindings.Count == 0
                ? Loc.T("harmony.none", "No shared Harmony targets were found.")
                : Loc.T("harmony.no_risk", "No dangerous Harmony combination was detected.");
        }
        else
        {
            _harmonyDetails.Text = Loc.T("harmony.select", "Select a row to see an explanation.");
        }
    }

    private void OnHarmonyItemSelected()
    {
        TreeItem? selected = _harmonyTree.GetSelected();
        if (selected != null && _harmonyItems.TryGetValue(selected, out HarmonyFinding? finding))
        {
            _selectedHarmonyFinding = finding;
            RenderHarmonyDetails(finding);
        }
    }

    private void RenderHarmonyDetails(HarmonyFinding? finding)
    {
        if (finding == null)
        {
            _harmonyDetails.Text = Loc.T("harmony.select", "Select a row to see an explanation.");
            return;
        }

        StringBuilder text = new();
        text.AppendLine($"[font_size=21]{SeverityTag(finding.Severity)} [b]{Bb(finding.FriendlyTarget)}[/b][/font_size]");
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("harmony.affected_mods", "Mods involved")}:[/b] {Bb(string.Join(", ", finding.Owners))}");
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("harmony.meaning", "What this means")}[/b]");
        text.AppendLine(Bb(Loc.T($"harmony.risk.{finding.RiskKind}.meaning", finding.Summary)));
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("harmony.impact", "Possible impact")}[/b]");
        text.AppendLine(Bb(Loc.T($"harmony.risk.{finding.RiskKind}.impact", string.Empty)));
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("harmony.recommendation", "What to do")}[/b]");
        text.AppendLine(Bb(Loc.T($"harmony.risk.{finding.RiskKind}.action", string.Empty)));
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("harmony.patch_summary", "Patch summary")}[/b]");
        foreach (IGrouping<string, HarmonyPatchEntry> owner in finding.Patches.GroupBy(static p => p.Owner, StringComparer.OrdinalIgnoreCase))
        {
            string summary = string.Join(", ", owner.GroupBy(static p => p.Kind)
                .Select(group => $"{group.Count()}× {Loc.T($"harmony.kind.{group.Key.ToLowerInvariant()}", group.Key)}"));
            text.AppendLine($"• [b]{Bb(owner.Key)}[/b]: {Bb(summary)}");
        }

        if (_showTechnicalHarmony.ButtonPressed)
        {
            text.AppendLine();
            text.AppendLine($"[b]{Loc.T("harmony.technical", "Technical details")}[/b]");
            text.AppendLine($"[code]{Bb(finding.TargetMethod)}[/code]");
            foreach (HarmonyPatchEntry patch in finding.Patches)
            {
                string skip = patch.CanSkipOriginal ? " can-skip-original" : string.Empty;
                text.AppendLine($"[code]{Bb($"{patch.Kind} [{patch.Owner}] priority={patch.Priority}{skip} -> {patch.PatchMethod}")}[/code]");
            }
        }

        _harmonyDetails.Text = text.ToString();
    }

    private void UpdateToolsPaths(ScanResult result)
    {
        _toolsPaths.Text = $"{Loc.T("tools.report_directory", "Report directory")}: {DoctorSettings.ReportsDirectory}\n" +
                           $"{Loc.T("tools.tools_directory", "Recovery tools directory")}: {DoctorSettings.ToolsDirectory}\n" +
                           $"{Loc.T("tools.game_root", "Game root")}: {result.GameRoot}";
    }

    private void PopulateLanguageOptions()
    {
        string selectedCode = DoctorSettings.Current.Language;
        _suppressSettingEvents = true;
        _language.Clear();
        foreach ((string code, string name) in Loc.SupportedLanguages)
        {
            int index = _language.ItemCount;
            _language.AddItem(name);
            _language.SetItemMetadata(index, code);
        }
        SelectLanguage(selectedCode);
        _suppressSettingEvents = false;
    }

    private void SelectLanguage(string code)
    {
        for (int index = 0; index < _language.ItemCount; index++)
        {
            if (_language.GetItemMetadata(index).AsString().Equals(code, StringComparison.OrdinalIgnoreCase))
            {
                _language.Selected = index;
                return;
            }
        }
        _language.Selected = 0;
    }

    private void OnLanguageSelected(long index)
    {
        if (_suppressSettingEvents || index < 0 || index >= _language.ItemCount)
            return;
        string code = _language.GetItemMetadata((int)index).AsString();
        DoctorSettings.Update(settings => settings.Language = code);
    }

    private void Confirm(string title, string body, Action action)
    {
        _pendingConfirmation = action;
        _confirmation.Title = title;
        _confirmation.DialogText = body;
        _confirmation.GetOkButton().Text = Loc.T("button.confirm", "Continue");
        _confirmation.GetCancelButton().Text = Loc.T("button.cancel", "Cancel");
        _confirmation.PopupCentered(new Vector2I(660, 280));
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
        text.AppendLine($"[font_size=26][b]{Loc.T("overview.title", "Diagnostic summary")}[/b][/font_size]");
        text.AppendLine();
        text.AppendLine($"[b]{Loc.T("overview.game_version", "Game version")}:[/b] {Bb(result.GameVersion)}");
        text.AppendLine($"[b]{Loc.T("overview.discovered_mods", "Discovered mods")}:[/b] {result.Mods.Count}");
        text.AppendLine($"[b]{Loc.T("overview.loaded_mods", "Loaded mods")}:[/b] {result.Mods.Count(static x => x.IsLoaded)}");
        text.AppendLine($"[b]{Loc.T("overview.duration", "Scan duration")}:[/b] {result.Duration.TotalMilliseconds:F0} ms");
        text.AppendLine();
        text.AppendLine($"[color=#ff5b5b][b]{Loc.T("severity.critical", "CRITICAL")}:[/b] {result.CriticalCount}[/color]    " +
                        $"[color=#ff9b55][b]{Loc.T("severity.error", "ERROR")}:[/b] {result.ErrorCount}[/color]    " +
                        $"[color=#ffd65b][b]{Loc.T("severity.warning", "WARNING")}:[/b] {result.WarningCount}[/color]    " +
                        $"[color=#8fc7ff][b]{Loc.T("severity.info", "INFO")}:[/b] {result.InfoCount}[/color]");
        text.AppendLine();

        if (result.Issues.Count == 0)
            text.AppendLine($"[color=#7ee787][b]{Loc.T("overview.no_issues", "No issues were detected.")}[/b][/color]");
        else
        {
            text.AppendLine($"[b]{Loc.T("overview.high_priority", "Highest-priority findings")}[/b]");
            foreach (DiagnosticIssue issue in result.Issues.Take(10))
                text.AppendLine($"• {SeverityTag(issue.Severity)} [b]{Bb(IssuePresentation.Title(issue))}[/b] — {Bb(Compact(IssuePresentation.Detail(issue), 220))}");
        }

        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"[b]{Loc.T("overview.suspects", "Likely log suspects")}[/b]");
            foreach (LogSuspect suspect in result.LogAnalysis.Suspects.Take(5))
                text.AppendLine($"• [b]{Bb(suspect.ModId)}[/b] — {Loc.F("overview.score", "score {0}", suspect.Score)}: {Bb(string.Join("; ", suspect.Reasons))}");
        }
        return text.ToString();
    }

    private static string BuildIssues(ScanResult result)
    {
        if (result.Issues.Count == 0)
            return $"[color=#7ee787]{Loc.T("issues.none", "No issues detected.")}[/color]";

        StringBuilder text = new();
        foreach (DiagnosticIssue issue in result.Issues)
        {
            text.AppendLine($"[font_size=20]{SeverityTag(issue.Severity)} [b]{Bb(IssuePresentation.Title(issue))}[/b][/font_size]");
            text.AppendLine($"[color=#888888]{Bb(issue.Code)}[/color]");
            text.AppendLine();
            AppendSection(text, Loc.T("issues.detected", "What was detected"), IssuePresentation.Detail(issue));
            AppendSection(text, Loc.T("issues.cause", "Why this happens"), IssuePresentation.Cause(issue));
            AppendSection(text, Loc.T("issues.impact", "What it can affect"), IssuePresentation.Impact(issue));
            if (issue.ModIds.Count > 0)
                AppendSection(text, Loc.T("issues.mods", "Affected mods"), string.Join(", ", issue.ModIds));
            AppendSection(text, Loc.T("issues.fix", "Recommended fix"), IssuePresentation.Action(issue));
            if (issue.Evidence.Count > 0)
            {
                text.AppendLine($"[b]{Loc.T("issues.evidence", "Technical evidence")}[/b]");
                text.AppendLine($"[color=#999999]{Loc.T("issues.evidence_hidden", "Technical evidence follows.")}[/color]");
                foreach (string evidence in issue.Evidence.Take(8))
                    text.AppendLine($"  [color=#aaaaaa]• {Bb(Compact(evidence, 900))}[/color]");
            }
            text.AppendLine("[color=#555555]────────────────────────────────────────────────────────[/color]");
            text.AppendLine();
        }
        return text.ToString();
    }

    private static void AppendSection(StringBuilder text, string heading, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;
        text.AppendLine($"[b]{Bb(heading)}[/b]");
        text.AppendLine(Bb(value));
        text.AppendLine();
    }

    private static string BuildMods(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine($"[b]{Loc.T("mods.header", "Loaded | ID | Version | Source | DLL/PCK | Path")}[/b]");
        text.AppendLine();
        foreach (ModDescriptor mod in result.Mods)
        {
            string loaded = mod.IsLoaded
                ? $"[color=#7ee787]{Loc.T("mods.loaded_yes", "YES")}[/color]"
                : $"[color=#999999]{Loc.T("mods.loaded_no", "no")}[/color]";
            text.AppendLine($"{loaded} | [b]{Bb(mod.Id)}[/b] | {Bb(mod.Version)} | {mod.Source} | {mod.DllFiles.Count}/{mod.PckFiles.Count} | {Bb(mod.ManifestPath)}");
            if (mod.Dependencies.Count > 0)
                text.AppendLine($"    ↳ {Loc.T("mods.dependencies", "dependencies")}: {Bb(string.Join(", ", mod.Dependencies.Select(static x => x.Id)))}");
        }
        return text.ToString();
    }

    private static string BuildLogs(ScanResult result)
    {
        StringBuilder text = new();
        text.AppendLine($"[b]{Loc.T("logs.source", "Source")}:[/b] {Bb(result.LogAnalysis.SourcePath)}");
        text.AppendLine($"[b]{Loc.T("logs.last_write", "Last write")}:[/b] {result.LogAnalysis.LastWriteTime:O}");
        text.AppendLine();
        if (result.LogAnalysis.RecognizedProblems.Count > 0)
        {
            text.AppendLine($"[b]{Loc.T("logs.recognized", "Recognized problem signatures")}[/b]");
            foreach (string problem in result.LogAnalysis.RecognizedProblems)
                text.AppendLine($"• {Bb(problem)}");
            text.AppendLine();
        }
        if (result.LogAnalysis.Suspects.Count > 0)
        {
            text.AppendLine($"[b]{Loc.T("logs.attribution", "Probabilistic attribution")}[/b]");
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
            text.AppendLine(Loc.T("logs.none", "No recognized error blocks were found."));
        return text.ToString();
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

    private static void ConfigureButton(Button button, Action action) => button.Pressed += action;

    private static void ConfigureCheck(CheckButton button, Action<bool> changed) =>
        button.Toggled += toggled => changed(toggled);

    private static string SeverityText(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Critical => Loc.T("severity.critical", "CRITICAL"),
        DiagnosticSeverity.Error => Loc.T("severity.error", "ERROR"),
        DiagnosticSeverity.Warning => Loc.T("severity.warning", "WARNING"),
        _ => Loc.T("severity.info", "INFO")
    };

    private static string SeverityTag(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Critical => $"[color=#ff4f6d][b][{SeverityText(severity)}][/b][/color]",
        DiagnosticSeverity.Error => $"[color=#ff8a4f][b][{SeverityText(severity)}][/b][/color]",
        DiagnosticSeverity.Warning => $"[color=#ffd65b][b][{SeverityText(severity)}][/b][/color]",
        _ => $"[color=#8fc7ff][{SeverityText(severity)}][/color]"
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

internal static class FunctionalExtensions
{
    internal static void Let<T>(this T value, Action<T> action) => action(value);
}
