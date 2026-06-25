using System.Reflection;
using System.Text.Json;
using MegaCrit.Sts2.Core.Modding;

namespace HermitsModDoctor.Diagnostics;

internal static class GameVersionResolver
{
    private static readonly string[] PreferredKeys =
    [
        "game_version", "gameVersion", "version", "build_version", "buildVersion", "sts2_version", "sts2Version"
    ];

    internal static string Resolve(string gameRoot)
    {
        foreach (string filename in new[] { "release_info.json", "version.json", "build_info.json" })
        {
            string path = Path.Combine(gameRoot, filename);
            string? version = TryReadJsonVersion(path);
            if (!string.IsNullOrWhiteSpace(version))
                return version;
        }

        Assembly gameAssembly = typeof(ModManager).Assembly;
        string? informational = gameAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational;

        string? fileVersion = gameAssembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
        if (!string.IsNullOrWhiteSpace(fileVersion))
            return fileVersion;

        return gameAssembly.GetName().Version?.ToString() ?? "unknown";
    }

    private static string? TryReadJsonVersion(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            return FindVersion(document.RootElement);
        }
        catch
        {
            return null;
        }
    }

    private static string? FindVersion(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (string key in PreferredKeys)
            {
                if (element.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                {
                    string? text = value.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;
                }
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                string? nested = FindVersion(property.Value);
                if (!string.IsNullOrWhiteSpace(nested))
                    return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                string? nested = FindVersion(child);
                if (!string.IsNullOrWhiteSpace(nested))
                    return nested;
            }
        }

        return null;
    }
}
