using System.Diagnostics;
using Godot;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Diagnostics;
using HermitsModDoctor.Models;
using HermitsModDoctor.Tools;

namespace HermitsModDoctor.UI;

public sealed partial class DoctorRoot : Node
{
    internal static DoctorRoot? Instance { get; private set; }

    private DoctorWindow? _window;
    private Button? _notificationButton;
    private bool _scanQueued;
    private bool _scanning;
    private bool _autoOpenedForCurrentResult;
    private string _appliedLanguage = Loc.AutoLanguage;

    internal ScanResult? LatestResult { get; private set; }

    internal static void DeferredAttach()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            return;
        tree.ProcessFrame += AttachOnNextFrame;
    }

    private static void AttachOnNextFrame()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            return;
        tree.ProcessFrame -= AttachOnNextFrame;
        if (Instance != null)
            return;
        tree.Root.AddChild(new DoctorRoot { Name = ModEntry.ModId });
    }

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        SetProcessUnhandledInput(true);
        SessionMarker.Start();
        _appliedLanguage = DoctorSettings.Current.Language;
        BuildUi();
        DoctorSettings.Changed += OnSettingsChanged;

        if (DoctorSettings.Current.AutoScanOnStartup)
        {
            SceneTreeTimer timer = GetTree().CreateTimer(1.25, processAlways: true);
            timer.Timeout += RequestScan;
        }
    }

    public override void _ExitTree()
    {
        DoctorSettings.Changed -= OnSettingsChanged;
        SessionMarker.MarkClean();
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo || key.Keycode != Key.F8)
            return;
        ToggleWindow();
        GetViewport().SetInputAsHandled();
    }

    internal void OpenWindow()
    {
        _window?.Open();
        _notificationButton?.Hide();
    }

    internal void ToggleWindow()
    {
        if (_window == null)
            return;
        if (_window.Visible)
            _window.Hide();
        else
            OpenWindow();
    }

    internal void RequestScan()
    {
        if (_scanning || _scanQueued)
            return;
        _scanQueued = true;
        _window?.SetScanning(true);
        Callable.From(PerformScan).CallDeferred();
    }

    internal ExportedReport? ExportLatest()
    {
        if (LatestResult == null)
            return null;
        ExportedReport report = ReportExporter.Export(LatestResult, DoctorSettings.Current);
        ModEntry.Logger.Info($"Diagnostic report exported to {report.MarkdownPath}");
        return report;
    }

    internal GeneratedTools? GenerateTools()
    {
        if (LatestResult == null)
            return null;
        GeneratedTools tools = SafeModeToolGenerator.Generate(LatestResult);
        ModEntry.Logger.Info($"Recovery tools generated at {tools.Directory}");
        return tools;
    }

    internal void ClearOldMarkers()
    {
        foreach (string path in new[] { SessionMarker.PreviousUncleanPath, SessionMarker.LastUnhandledPath })
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception e)
            {
                ModEntry.Logger.Warn($"Could not delete marker {path}: {e.Message}");
            }
        }
        _window?.ShowActionResult(Loc.T("action.markers_cleared", "Old crash markers cleared."));
        RequestScan();
    }

    private void PerformScan()
    {
        _scanQueued = false;
        if (_scanning)
            return;
        _scanning = true;
        _autoOpenedForCurrentResult = false;
        try
        {
            LatestResult = DoctorScanner.Run(DoctorSettings.Current);
            _window?.SetResult(LatestResult);
            UpdateNotification(LatestResult);
            if (LatestResult.HasSeriousIssues && DoctorSettings.Current.AutoOpenOnErrors && !_autoOpenedForCurrentResult)
            {
                _autoOpenedForCurrentResult = true;
                OpenWindow();
            }
        }
        catch (Exception e)
        {
            ModEntry.Logger.Error($"Unexpected Mod Doctor UI scan failure: {e}");
            _window?.ShowActionResult(e.Message, failed: true);
        }
        finally
        {
            _scanning = false;
            _window?.SetScanning(false);
        }
    }

    private void BuildUi()
    {
        _window = new DoctorWindow();
        _window.ScanRequested += RequestScan;
        _window.ExportRequested += ExportFromUi;
        _window.CopyRequested += CopyFromUi;
        _window.OpenReportsRequested += () => OpenDirectory(DoctorSettings.ReportsDirectory);
        _window.GenerateToolsRequested += GenerateToolsFromUi;
        _window.OpenToolsRequested += () => OpenDirectory(DoctorSettings.ToolsDirectory);
        _window.RestartNoModsRequested += RestartNoModsFromUi;
        _window.StartBisectRequested += StartBisectFromUi;
        _window.ClearMarkersRequested += ClearOldMarkers;
        AddChild(_window);

        CanvasLayer layer = new() { Layer = 120 };
        AddChild(layer);
        _notificationButton = new Button
        {
            Text = "🩺 Mod Doctor (F8)",
            Visible = false,
            AnchorLeft = 1f,
            AnchorRight = 1f,
            OffsetLeft = -330f,
            OffsetRight = -22f,
            OffsetTop = 22f,
            OffsetBottom = 66f,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _notificationButton.Pressed += OpenWindow;
        layer.AddChild(_notificationButton);
    }

    private void UpdateNotification(ScanResult result)
    {
        if (_notificationButton == null)
            return;
        int serious = result.CriticalCount + result.ErrorCount;
        if (serious == 0 && result.WarningCount == 0)
        {
            _notificationButton.Hide();
            return;
        }

        _notificationButton.Text = serious > 0
            ? $"🩺 {Loc.T("app.title", "Mod Doctor")}: {serious} {Loc.T("severity.error", "errors")} (F8)"
            : $"🩺 {Loc.T("app.title", "Mod Doctor")}: {result.WarningCount} {Loc.T("severity.warning", "warnings")} (F8)";
        _notificationButton.Show();
    }

    private void ExportFromUi()
    {
        try
        {
            ExportedReport? report = ExportLatest();
            if (report == null)
            {
                _window?.ShowActionResult(Loc.T("action.no_result", "Run a scan first."), failed: true);
                return;
            }
            DisplayServer.ClipboardSet(report.MarkdownPath);
            OpenDirectory(report.Directory);
            _window?.ShowActionResult(Loc.T("action.report_exported", "Report exported."));
        }
        catch (Exception e)
        {
            _window?.ShowActionResult(e.Message, failed: true);
        }
    }

    private void CopyFromUi()
    {
        try
        {
            if (_window == null)
                return;
            DisplayServer.ClipboardSet(_window.GetCopyText());
            _window.ShowActionResult(Loc.T("action.summary_copied", "Summary copied."));
        }
        catch (Exception e)
        {
            _window?.ShowActionResult(e.Message, failed: true);
        }
    }

    private void GenerateToolsFromUi()
    {
        try
        {
            GeneratedTools? tools = GenerateTools();
            if (tools == null)
            {
                _window?.ShowActionResult(Loc.T("action.no_result", "Run a scan first."), failed: true);
                return;
            }
            OpenDirectory(tools.Directory);
            _window?.ShowActionResult(Loc.T("action.tools_generated", "Recovery files generated."));
        }
        catch (Exception e)
        {
            _window?.ShowActionResult(e.Message, failed: true);
        }
    }

    private void RestartNoModsFromUi()
    {
        if (!OperatingSystem.IsWindows())
        {
            _window?.ShowActionResult(Loc.T("action.unsupported_platform", "This action is supported only on Windows."), failed: true);
            return;
        }

        try
        {
            GeneratedTools? tools = GenerateTools();
            if (tools == null)
            {
                _window?.ShowActionResult(Loc.T("action.no_result", "Run a scan first."), failed: true);
                return;
            }
            StartPowerShell(tools.NoModsScript, "-WaitForPid", System.Environment.ProcessId.ToString());
            _window?.ShowActionResult(Loc.T("action.nomods_started", "Safe-mode restart helper started."));
            GetTree().Quit();
        }
        catch (Exception e)
        {
            _window?.ShowActionResult(e.Message, failed: true);
        }
    }

    private void StartBisectFromUi()
    {
        if (!OperatingSystem.IsWindows())
        {
            _window?.ShowActionResult(Loc.T("action.unsupported_platform", "This action is supported only on Windows."), failed: true);
            return;
        }

        try
        {
            GeneratedTools? tools = GenerateTools();
            if (tools == null)
            {
                _window?.ShowActionResult(Loc.T("action.no_result", "Run a scan first."), failed: true);
                return;
            }
            StartPowerShell(tools.BisectScript, "-Action", "start", "-WaitForPid", System.Environment.ProcessId.ToString());
            _window?.ShowActionResult(Loc.T("action.bisect_started", "Bisection assistant started."));
            GetTree().Quit();
        }
        catch (Exception e)
        {
            _window?.ShowActionResult(e.Message, failed: true);
        }
    }

    private static void StartPowerShell(string scriptPath, params string[] scriptArguments)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = "powershell.exe",
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(scriptPath) ?? string.Empty
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        foreach (string argument in scriptArguments)
            startInfo.ArgumentList.Add(argument);
        Process? process = Process.Start(startInfo);
        if (process == null)
            throw new InvalidOperationException("PowerShell process could not be started.");
    }

    private static void OpenDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            Error result = OS.ShellOpen(PathHelper.ToFileUri(directory));
            if (result != Error.Ok)
                ModEntry.Logger.Warn($"OS.ShellOpen returned {result} for {directory}");
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"Could not open directory {directory}: {e.Message}");
        }
    }

    private void OnSettingsChanged()
    {
        string requestedLanguage = DoctorSettings.Current.Language;
        bool languageChanged = !_appliedLanguage.Equals(requestedLanguage, StringComparison.OrdinalIgnoreCase);
        if (languageChanged)
        {
            _appliedLanguage = requestedLanguage;
            Loc.SetLanguage(requestedLanguage);
            _window?.ApplyLocalization();
            RequestScan();
        }
        _window?.RefreshSettings();
    }
}
