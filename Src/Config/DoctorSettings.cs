using System.Text.Json;
using Godot;

namespace HermitsModDoctor.Config;

internal sealed class DoctorSettingsData
{
    public string Language { get; set; } = "auto";
    public bool AutoScanOnStartup { get; set; } = true;
    public bool AutoOpenOnErrors { get; set; } = false;
    public bool IncludeWorkshop { get; set; } = true;
    public bool ScanHarmony { get; set; } = true;
    public bool ScanLogs { get; set; } = true;
    public bool RedactPathsInReports { get; set; } = true;
    public int LogTailKilobytes { get; set; } = 1536;
    public List<string> ExtraModRoots { get; set; } = [];
}

internal static class DoctorSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    internal static DoctorSettingsData Current { get; private set; } = new();
    internal static event Action? Changed;

    internal static string SettingsDirectory => Path.Combine(OS.GetUserDataDir(), ModEntry.ModId);
    internal static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");
    internal static string ReportsDirectory => Path.Combine(SettingsDirectory, "reports");
    internal static string ToolsDirectory => Path.Combine(SettingsDirectory, "tools");

    internal static void Load()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            if (!File.Exists(SettingsPath))
            {
                Save();
                return;
            }

            DoctorSettingsData? loaded = JsonSerializer.Deserialize<DoctorSettingsData>(File.ReadAllText(SettingsPath), JsonOptions);
            if (loaded != null)
                Current = Normalize(loaded);
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"Failed to load Mod Doctor settings; defaults will be used. {e.Message}");
            Current = new DoctorSettingsData();
        }
    }

    internal static void Update(Action<DoctorSettingsData> change, bool persist = true)
    {
        change(Current);
        Current = Normalize(Current);
        if (persist)
            Save();
        Changed?.Invoke();
    }

    internal static void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"Failed to save Mod Doctor settings. {e.Message}");
        }
    }

    private static DoctorSettingsData Normalize(DoctorSettingsData data)
    {
        data.Language = data.Language is "en" or "zh-CN" ? data.Language : "auto";
        data.LogTailKilobytes = Math.Clamp(data.LogTailKilobytes, 128, 16384);
        data.ExtraModRoots ??= [];
        data.ExtraModRoots = data.ExtraModRoots
            .Where(static p => !string.IsNullOrWhiteSpace(p))
            .Select(static p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return data;
    }
}
