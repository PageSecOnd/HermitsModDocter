using System.Text.RegularExpressions;
using Godot;
using SysEnvironment = System.Environment;

namespace HermitsModDoctor.Core;

internal static partial class PathHelper
{
    internal static string GetGameRoot()
    {
        try
        {
            string executable = OS.GetExecutablePath();
            if (!string.IsNullOrWhiteSpace(executable))
                return Path.GetFullPath(Path.GetDirectoryName(executable) ?? ".");
        }
        catch
        {
            // ignored
        }

        return Path.GetFullPath(AppContext.BaseDirectory);
    }

    internal static string? FindSteamAppsDirectory(string gameRoot)
    {
        try
        {
            DirectoryInfo? current = new(gameRoot);
            while (current != null)
            {
                if (current.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
                    return current.FullName;
                current = current.Parent;
            }
        }
        catch
        {
            // ignored
        }

        return null;
    }

    internal static string? GetWorkshopRoot(string gameRoot)
    {
        string? steamApps = FindSteamAppsDirectory(gameRoot);
        if (steamApps == null)
            return null;
        return Path.Combine(steamApps, "workshop", "content", "2868840");
    }

    internal static string Sanitize(string value, bool redact)
    {
        if (!redact || string.IsNullOrWhiteSpace(value))
            return value;

        string result = value;
        foreach (string sensitive in new[]
                 {
                     SysEnvironment.GetFolderPath(SysEnvironment.SpecialFolder.UserProfile),
                     SysEnvironment.GetFolderPath(SysEnvironment.SpecialFolder.ApplicationData),
                     SysEnvironment.GetFolderPath(SysEnvironment.SpecialFolder.LocalApplicationData)
                 }.Where(static x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            result = result.Replace(sensitive, sensitive.EndsWith("AppData", StringComparison.OrdinalIgnoreCase)
                ? "%APPDATA_ROOT%"
                : "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        result = SteamUserDataRegex().Replace(result, "Steam\\userdata\\<STEAM_ID>");
        return result;
    }

    internal static string ToFileUri(string path)
    {
        try
        {
            return new Uri(Path.GetFullPath(path)).AbsoluteUri;
        }
        catch
        {
            return path;
        }
    }

    [GeneratedRegex(@"Steam[\\/]userdata[\\/]\d+", RegexOptions.IgnoreCase)]
    private static partial Regex SteamUserDataRegex();
}
