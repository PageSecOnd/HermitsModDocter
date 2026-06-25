using System.Reflection;
using Godot;
using HermitsModDoctor.UI;

namespace HermitsModDoctor.Config;

/// <summary>
/// Optional integration with xhyrzldf/ModConfig-STS2. No compile-time DLL reference is used.
/// </summary>
internal static class ModConfigBridge
{
    private static bool _available;
    private static bool _registered;
    private static Type? _apiType;
    private static Type? _entryType;
    private static Type? _configTypeEnum;

    internal static void DeferredRegister()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            return;
        tree.ProcessFrame += OnNextFrame;
    }

    private static void OnNextFrame()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            return;
        tree.ProcessFrame -= OnNextFrame;
        Detect();
        if (_available)
            Register();
    }

    private static void Detect()
    {
        try
        {
            Type[] allTypes = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(static assembly =>
                {
                    try { return assembly.GetTypes(); }
                    catch { return Type.EmptyTypes; }
                })
                .ToArray();
            _apiType = allTypes.FirstOrDefault(static type => type.FullName == "ModConfig.ModConfigApi");
            _entryType = allTypes.FirstOrDefault(static type => type.FullName == "ModConfig.ConfigEntry");
            _configTypeEnum = allTypes.FirstOrDefault(static type => type.FullName == "ModConfig.ConfigType");
            _available = _apiType != null && _entryType != null && _configTypeEnum != null;
        }
        catch
        {
            _available = false;
        }
    }

    private static void Register()
    {
        if (_registered)
            return;
        _registered = true;

        try
        {
            Array entries = BuildEntries();
            Dictionary<string, string> names = new()
            {
                ["en"] = "Hermit's Mod Doctor",
                ["zhs"] = "Hermit's Mod Doctor"
            };

            MethodInfo register = _apiType!.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(static method => method.Name == "Register" && method.GetParameters().Length is 3 or 4)
                .OrderByDescending(static method => method.GetParameters().Length)
                .First();
            if (register.GetParameters().Length == 4)
                register.Invoke(null, new object[] { ModEntry.ModId, names["en"], names, entries });
            else
                register.Invoke(null, new object[] { ModEntry.ModId, names["en"], entries });

            DoctorSettings.Update(settings =>
            {
                settings.AutoScanOnStartup = GetValue("autoScanOnStartup", settings.AutoScanOnStartup);
                settings.AutoOpenOnErrors = GetValue("autoOpenOnErrors", settings.AutoOpenOnErrors);
                settings.IncludeWorkshop = GetValue("includeWorkshop", settings.IncludeWorkshop);
                settings.ScanHarmony = GetValue("scanHarmony", settings.ScanHarmony);
                settings.ScanLogs = GetValue("scanLogs", settings.ScanLogs);
                settings.RedactPathsInReports = GetValue("redactPaths", settings.RedactPathsInReports);
                settings.LogTailKilobytes = (int)Math.Round(GetValue("logTailKb", (float)settings.LogTailKilobytes));
            });
            ModEntry.Logger.Info("Optional ModConfig integration registered.");
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"ModConfig registration failed; local settings remain available. {e}");
        }
    }

    internal static void SetValue(string key, object value)
    {
        if (!_available)
            return;
        try
        {
            _apiType!.GetMethod("SetValue", BindingFlags.Public | BindingFlags.Static)
                ?.Invoke(null, new[] { (object)ModEntry.ModId, key, value });
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"Could not mirror Mod Doctor setting '{key}' to ModConfig. {e.Message}");
        }
    }

    private static T GetValue<T>(string key, T fallback)
    {
        if (!_available)
            return fallback;
        try
        {
            object? value = _apiType!.GetMethod("GetValue", BindingFlags.Public | BindingFlags.Static)
                ?.MakeGenericMethod(typeof(T))
                .Invoke(null, new object[] { ModEntry.ModId, key });
            return value is T typed ? typed : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static Array BuildEntries()
    {
        DoctorSettingsData defaults = DoctorSettings.Current;
        List<object> entries = [];

        entries.Add(Entry(entry =>
        {
            Set(entry, "Label", "Diagnostics");
            Set(entry, "Labels", L("Diagnostics", "诊断设置"));
            Set(entry, "Type", EnumValue("Header"));
        }));

        entries.Add(Toggle("autoScanOnStartup", "Scan automatically after startup", "启动后自动扫描",
            defaults.AutoScanOnStartup, value => DoctorSettings.Update(settings => settings.AutoScanOnStartup = value)));
        entries.Add(Toggle("autoOpenOnErrors", "Open automatically when errors are found", "发现错误时自动打开",
            defaults.AutoOpenOnErrors, value => DoctorSettings.Update(settings => settings.AutoOpenOnErrors = value)));
        entries.Add(Toggle("includeWorkshop", "Scan Steam Workshop manifests", "扫描 Steam 创意工坊清单",
            defaults.IncludeWorkshop, value => DoctorSettings.Update(settings => settings.IncludeWorkshop = value)));
        entries.Add(Toggle("scanHarmony", "Scan Harmony shared patch targets", "扫描 Harmony 共享补丁目标",
            defaults.ScanHarmony, value => DoctorSettings.Update(settings => settings.ScanHarmony = value)));
        entries.Add(Toggle("scanLogs", "Analyze recent logs and live errors", "分析近期日志和实时错误",
            defaults.ScanLogs, value => DoctorSettings.Update(settings => settings.ScanLogs = value)));
        entries.Add(Toggle("redactPaths", "Redact personal paths in reports", "导出报告时隐藏个人路径",
            defaults.RedactPathsInReports, value => DoctorSettings.Update(settings => settings.RedactPathsInReports = value)));

        entries.Add(Entry(entry =>
        {
            Set(entry, "Key", "logTailKb");
            Set(entry, "Label", "Recent log data (KiB)");
            Set(entry, "Labels", L("Recent log data (KiB)", "读取近期日志大小（KiB）"));
            Set(entry, "Type", EnumValue("Slider"));
            Set(entry, "DefaultValue", (object)(float)defaults.LogTailKilobytes);
            Set(entry, "Min", 128f);
            Set(entry, "Max", 16384f);
            Set(entry, "Step", 128f);
            Set(entry, "Format", "F0");
            Set(entry, "OnChanged", new Action<object>(value =>
            {
                int converted = (int)Math.Round(Convert.ToSingle(value));
                DoctorSettings.Update(settings => settings.LogTailKilobytes = converted);
            }));
        }));

        entries.Add(Entry(entry =>
        {
            Set(entry, "Key", "openDoctor");
            Set(entry, "Label", "Open Mod Doctor");
            Set(entry, "Labels", L("Open Mod Doctor", "打开 Mod Doctor"));
            Set(entry, "Type", EnumValue("Button"));
            Set(entry, "ButtonText", "Open");
            Set(entry, "ButtonTexts", L("Open", "打开"));
            Set(entry, "OnChanged", new Action<object>(_ => DoctorRoot.Instance?.OpenWindow()));
        }));

        Array result = Array.CreateInstance(_entryType!, entries.Count);
        for (int index = 0; index < entries.Count; index++)
            result.SetValue(entries[index], index);
        return result;
    }

    private static object Toggle(string key, string english, string chinese, bool defaultValue, Action<bool> changed) =>
        Entry(entry =>
        {
            Set(entry, "Key", key);
            Set(entry, "Label", english);
            Set(entry, "Labels", L(english, chinese));
            Set(entry, "Type", EnumValue("Toggle"));
            Set(entry, "DefaultValue", (object)defaultValue);
            Set(entry, "OnChanged", new Action<object>(value => changed(Convert.ToBoolean(value))));
        });

    private static object Entry(Action<object> configure)
    {
        object instance = Activator.CreateInstance(_entryType!)!;
        configure(instance);
        return instance;
    }

    private static void Set(object target, string property, object value) =>
        target.GetType().GetProperty(property)?.SetValue(target, value);

    private static Dictionary<string, string> L(string english, string chinese) =>
        new() { ["en"] = english, ["zhs"] = chinese };

    private static object EnumValue(string name) => Enum.Parse(_configTypeEnum!, name);
}
