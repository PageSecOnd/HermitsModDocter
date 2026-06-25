using System.Security.Cryptography;
using System.Text.Json;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;

namespace HermitsModDoctor.Diagnostics;

internal static class ManifestScanner
{
    private const long MaximumManifestBytes = 4L * 1024L * 1024L;

    private sealed record ScanRoot(string Path, ModSourceKind Source);

    internal static List<ModDescriptor> Scan(
        string gameRoot,
        string gameVersion,
        DoctorSettingsData settings,
        List<ModDescriptor> loadedMods,
        List<DiagnosticIssue> issues,
        List<string> warnings)
    {
        List<ScanRoot> roots = BuildRoots(gameRoot, settings);
        List<ModDescriptor> discovered = [];

        foreach (ScanRoot root in roots)
        {
            if (!Directory.Exists(root.Path))
                continue;

            try
            {
                foreach (string jsonPath in EnumerateJsonFiles(root.Path, maxDepth: root.Source == ModSourceKind.Workshop ? 3 : 4))
                {
                    ModDescriptor? descriptor = TryParseManifest(jsonPath, root, issues);
                    if (descriptor != null)
                        discovered.Add(descriptor);
                }
            }
            catch (Exception e)
            {
                warnings.Add($"Manifest root scan failed for {root.Path}: {e.Message}");
            }
        }

        DeduplicateSameManifest(discovered);
        MergeLoadedMods(discovered, loadedMods, issues);
        Validate(discovered, roots, gameVersion, issues);
        return discovered
            .OrderByDescending(static m => m.IsLoaded)
            .ThenBy(static m => m.Id, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static m => m.ManifestPath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<ScanRoot> BuildRoots(string gameRoot, DoctorSettingsData settings)
    {
        List<ScanRoot> roots = [new(Path.Combine(gameRoot, "mods"), ModSourceKind.Local)];

        if (settings.IncludeWorkshop)
        {
            string? workshop = PathHelper.GetWorkshopRoot(gameRoot);
            if (!string.IsNullOrWhiteSpace(workshop))
                roots.Add(new ScanRoot(workshop, ModSourceKind.Workshop));
        }

        roots.AddRange(settings.ExtraModRoots.Select(static path => new ScanRoot(path, ModSourceKind.Extra)));
        return roots
            .GroupBy(static x => SafeFullPath(x.Path), StringComparer.OrdinalIgnoreCase)
            .Select(static group => group.First())
            .ToList();
    }

    private static IEnumerable<string> EnumerateJsonFiles(string root, int maxDepth)
    {
        Stack<(string Directory, int Depth)> pending = new();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            (string directory, int depth) = pending.Pop();
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                continue;
            }

            foreach (string file in files)
                yield return file;

            if (depth >= maxDepth)
                continue;

            IEnumerable<string> directories;
            try
            {
                directories = Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                continue;
            }

            foreach (string child in directories)
            {
                string name = Path.GetFileName(child);
                if (name is ".git" or ".github" or "bin" or "obj" or "localization" or "localisation" or "assets" or "Assets")
                    continue;
                pending.Push((child, depth + 1));
            }
        }
    }

    private static ModDescriptor? TryParseManifest(string jsonPath, ScanRoot root, List<DiagnosticIssue> issues)
    {
        try
        {
            FileInfo info = new(jsonPath);
            if (info.Length <= 0 || info.Length > MaximumManifestBytes)
                return null;

            using FileStream stream = File.Open(jsonPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });

            JsonElement element = document.RootElement;
            if (element.ValueKind != JsonValueKind.Object || !LooksLikeManifest(element))
                return null;

            string directory = Path.GetDirectoryName(jsonPath) ?? string.Empty;
            ModDescriptor descriptor = new()
            {
                Id = GetString(element, "id", "mod_id", "modId"),
                Name = GetString(element, "name", "display_name", "displayName"),
                Author = GetString(element, "author", "authors"),
                Version = GetString(element, "version"),
                MinimumGameVersion = NullIfEmpty(GetString(element, "min_game_version", "minGameVersion")),
                DirectoryPath = directory,
                ManifestPath = jsonPath,
                Source = root.Source,
                DeclaresDll = GetBool(element, "has_dll", "hasDll"),
                DeclaresPck = GetBool(element, "has_pck", "hasPck"),
                AffectsGameplay = GetBool(element, "affects_gameplay", "affectsGameplay"),
                Dependencies = ParseDependencies(element)
            };

            if (string.IsNullOrWhiteSpace(descriptor.Name))
                descriptor.Name = descriptor.Id;

            descriptor.DllFiles = SafeEnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly).ToList();
            descriptor.PckFiles = SafeEnumerateFiles(directory, "*.pck", SearchOption.TopDirectoryOnly).ToList();
            descriptor.AssemblyNames = descriptor.DllFiles
                .Select(static path => Path.GetFileNameWithoutExtension(path))
                .Where(static name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (descriptor.DllFiles.Count == 0)
            {
                List<string> nestedDlls = SafeEnumerateFiles(directory, "*.dll", SearchOption.AllDirectories)
                    .Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                                   !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    .Take(20)
                    .ToList();
                if (nestedDlls.Count > 0)
                    descriptor.ParseWarnings.Add("DLL files exist only in nested directories; the game may not load them from this manifest directory.");
            }

            return descriptor;
        }
        catch (JsonException e)
        {
            if (IsLikelyManifestFilename(jsonPath))
            {
                issues.Add(DiagnosticIssue.Create(
                    "INVALID_MANIFEST_JSON",
                    DiagnosticSeverity.Error,
                    "Invalid mod manifest JSON",
                    $"The likely manifest could not be parsed: {jsonPath}",
                    evidence: [$"{e.Message} (line {e.LineNumber}, byte {e.BytePositionInLine})"],
                    suggestedAction: "Correct the JSON syntax or reinstall the mod."));
            }
        }
        catch (Exception e)
        {
            if (IsLikelyManifestFilename(jsonPath))
            {
                issues.Add(DiagnosticIssue.Create(
                    "MANIFEST_READ_FAILURE",
                    DiagnosticSeverity.Warning,
                    "Could not read a mod manifest",
                    jsonPath,
                    evidence: [e.Message],
                    suggestedAction: "Check file permissions and whether another program is replacing the file."));
            }
        }

        return null;
    }

    private static bool LooksLikeManifest(JsonElement element)
    {
        bool hasId = TryGetProperty(element, out JsonElement id, "id", "mod_id", "modId") && id.ValueKind == JsonValueKind.String;
        if (!hasId)
            return false;

        return TryGetProperty(element, out _, "name") ||
               TryGetProperty(element, out _, "version") ||
               TryGetProperty(element, out _, "has_dll", "hasDll") ||
               TryGetProperty(element, out _, "has_pck", "hasPck") ||
               TryGetProperty(element, out _, "dependencies");
    }

    private static List<ModDependency> ParseDependencies(JsonElement element)
    {
        List<ModDependency> dependencies = [];
        if (!TryGetProperty(element, out JsonElement array, "dependencies") || array.ValueKind != JsonValueKind.Array)
            return dependencies;

        foreach (JsonElement dependency in array.EnumerateArray())
        {
            if (dependency.ValueKind == JsonValueKind.String)
            {
                string? id = dependency.GetString();
                if (!string.IsNullOrWhiteSpace(id))
                    dependencies.Add(new ModDependency { Id = id });
                continue;
            }

            if (dependency.ValueKind != JsonValueKind.Object)
                continue;

            string objectId = GetString(dependency, "id", "mod_id", "modId");
            if (string.IsNullOrWhiteSpace(objectId))
                continue;

            dependencies.Add(new ModDependency
            {
                Id = objectId,
                MinimumVersion = NullIfEmpty(GetString(dependency, "min_version", "minVersion", "minimum_version", "minimumVersion")),
                MaximumVersion = NullIfEmpty(GetString(dependency, "max_version", "maxVersion", "maximum_version", "maximumVersion")),
                ExactVersion = NullIfEmpty(GetString(dependency, "version", "exact_version", "exactVersion"))
            });
        }

        return dependencies;
    }

    private static void DeduplicateSameManifest(List<ModDescriptor> descriptors)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        descriptors.RemoveAll(item => !seen.Add(SafeFullPath(item.ManifestPath)));
    }

    private static void MergeLoadedMods(
        List<ModDescriptor> discovered,
        List<ModDescriptor> loaded,
        List<DiagnosticIssue> issues)
    {
        foreach (ModDescriptor runtime in loaded)
        {
            ModDescriptor? match = discovered.FirstOrDefault(item =>
                !string.IsNullOrWhiteSpace(runtime.Id) &&
                item.Id.Equals(runtime.Id, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(runtime.DirectoryPath) ||
                 string.IsNullOrWhiteSpace(item.DirectoryPath) ||
                 IsSameOrParent(item.DirectoryPath, runtime.DirectoryPath) ||
                 IsSameOrParent(runtime.DirectoryPath, item.DirectoryPath)));

            match ??= discovered.FirstOrDefault(item =>
                !string.IsNullOrWhiteSpace(runtime.Id) && item.Id.Equals(runtime.Id, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                discovered.Add(runtime);
                issues.Add(DiagnosticIssue.Create(
                    "LOADED_MOD_MANIFEST_NOT_DISCOVERED",
                    DiagnosticSeverity.Info,
                    "Loaded mod manifest was outside scanned roots",
                    $"{runtime.DisplayName} is loaded, but its manifest was not found in the local, Workshop, or configured extra roots.",
                    modIds: [runtime.Id],
                    suggestedAction: "No action is required. Add its directory to ExtraModRoots if you want full file validation."));
                continue;
            }

            match.IsLoaded = true;
            match.Source = match.Source == ModSourceKind.Unknown ? ModSourceKind.Loaded : match.Source;
            if (string.IsNullOrWhiteSpace(match.Version)) match.Version = runtime.Version;
            if (string.IsNullOrWhiteSpace(match.Name)) match.Name = runtime.Name;
            if (string.IsNullOrWhiteSpace(match.Author)) match.Author = runtime.Author;
            if (match.Dependencies.Count == 0) match.Dependencies = runtime.Dependencies;
            foreach (string assemblyName in runtime.AssemblyNames)
                if (!match.AssemblyNames.Contains(assemblyName, StringComparer.OrdinalIgnoreCase))
                    match.AssemblyNames.Add(assemblyName);
        }
    }

    private static void Validate(
        List<ModDescriptor> mods,
        List<ScanRoot> roots,
        string gameVersion,
        List<DiagnosticIssue> issues)
    {
        foreach (ModDescriptor mod in mods)
        {
            ValidateBasicFields(mod, issues);
            ValidateFiles(mod, issues);
            ValidateNesting(mod, roots, issues);
            ValidateMinimumGameVersion(mod, gameVersion, issues);
            foreach (string warning in mod.ParseWarnings)
            {
                issues.Add(DiagnosticIssue.Create(
                    "MANIFEST_LAYOUT_WARNING",
                    DiagnosticSeverity.Warning,
                    "Suspicious mod file layout",
                    warning,
                    modIds: [mod.Id],
                    evidence: [mod.DirectoryPath]));
            }
        }

        ValidateDuplicateIds(mods, issues);
        ValidateDependencies(mods, issues);
        ValidateDuplicateAssemblies(mods, issues);
    }

    private static void ValidateBasicFields(ModDescriptor mod, List<DiagnosticIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(mod.Id))
        {
            mod.IsManifestValid = false;
            issues.Add(DiagnosticIssue.Create(
                "MANIFEST_ID_MISSING",
                DiagnosticSeverity.Error,
                "Manifest has no mod ID",
                mod.ManifestPath,
                suggestedAction: "Add a non-empty string field named 'id'."));
        }

        if (string.IsNullOrWhiteSpace(mod.Version))
        {
            issues.Add(DiagnosticIssue.Create(
                "MANIFEST_VERSION_MISSING",
                DiagnosticSeverity.Warning,
                "Manifest has no version",
                $"{mod.DisplayName} does not declare a version.",
                modIds: [mod.Id],
                evidence: [mod.ManifestPath],
                suggestedAction: "Add a version such as 'v1.0.0' so multiplayer and support reports can identify the build."));
        }

        if (!string.IsNullOrWhiteSpace(mod.Id) && !string.IsNullOrWhiteSpace(mod.ManifestPath))
        {
            string filename = Path.GetFileNameWithoutExtension(mod.ManifestPath);
            if (!filename.Equals(mod.Id, StringComparison.OrdinalIgnoreCase) &&
                !filename.Equals("mod_manifest", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(DiagnosticIssue.Create(
                    "NONSTANDARD_MANIFEST_FILENAME",
                    DiagnosticSeverity.Info,
                    "Non-standard manifest filename",
                    $"Manifest filename '{Path.GetFileName(mod.ManifestPath)}' does not match mod ID '{mod.Id}'.",
                    modIds: [mod.Id],
                    suggestedAction: "This may be valid, but naming the file <mod-id>.json is more portable across current loaders."));
            }
        }
    }

    private static void ValidateFiles(ModDescriptor mod, List<DiagnosticIssue> issues)
    {
        // Runtime-only descriptors may not expose a filesystem path. Do not infer missing files without a discovered manifest.
        if (string.IsNullOrWhiteSpace(mod.ManifestPath) || !File.Exists(mod.ManifestPath))
            return;

        if (mod.DeclaresDll == true && mod.DllFiles.Count == 0)
        {
            issues.Add(DiagnosticIssue.Create(
                "DECLARED_DLL_MISSING",
                DiagnosticSeverity.Error,
                "Manifest declares a DLL, but none exists",
                mod.DirectoryPath,
                modIds: [mod.Id],
                suggestedAction: "Reinstall the mod or place its compiled DLL next to the manifest."));
        }
        else if (mod.DeclaresDll == false && mod.DllFiles.Count > 0)
        {
            issues.Add(DiagnosticIssue.Create(
                "UNDECLARED_DLL_PRESENT",
                DiagnosticSeverity.Warning,
                "DLL exists while has_dll is false",
                string.Join(", ", mod.DllFiles.Select(Path.GetFileName)),
                modIds: [mod.Id],
                suggestedAction: "Set has_dll to true if this DLL is part of the mod."));
        }

        if (mod.DeclaresPck == true && mod.PckFiles.Count == 0)
        {
            issues.Add(DiagnosticIssue.Create(
                "DECLARED_PCK_MISSING",
                DiagnosticSeverity.Error,
                "Manifest declares a PCK, but none exists",
                mod.DirectoryPath,
                modIds: [mod.Id],
                suggestedAction: "Reinstall the mod or place its PCK next to the manifest."));
        }
        else if (mod.DeclaresPck == false && mod.PckFiles.Count > 0)
        {
            issues.Add(DiagnosticIssue.Create(
                "UNDECLARED_PCK_PRESENT",
                DiagnosticSeverity.Warning,
                "PCK exists while has_pck is false",
                string.Join(", ", mod.PckFiles.Select(Path.GetFileName)),
                modIds: [mod.Id],
                suggestedAction: "Set has_pck to true if this PCK is part of the mod."));
        }

        if (!string.IsNullOrWhiteSpace(mod.DirectoryPath))
        {
            List<string> backups = SafeEnumerateFiles(mod.DirectoryPath, "*.dll.bak*", SearchOption.TopDirectoryOnly).ToList();
            if (backups.Count > 0)
            {
                issues.Add(DiagnosticIssue.Create(
                    "DLL_BACKUPS_PRESENT",
                    DiagnosticSeverity.Info,
                    "Backup DLL files are present",
                    string.Join(", ", backups.Select(Path.GetFileName)),
                    modIds: [mod.Id],
                    suggestedAction: "Normally harmless. Remove stale backups if a third-party loader mistakenly scans them."));
            }
        }
    }

    private static void ValidateNesting(ModDescriptor mod, List<ScanRoot> roots, List<DiagnosticIssue> issues)
    {
        ScanRoot? containing = roots.FirstOrDefault(root => IsSameOrParent(root.Path, mod.ManifestPath));
        if (containing == null || containing.Source == ModSourceKind.Workshop)
            return;

        string relative = Path.GetRelativePath(containing.Path, mod.DirectoryPath);
        int depth = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Length;
        if (depth > 1)
        {
            issues.Add(DiagnosticIssue.Create(
                "NESTED_MOD_DIRECTORY",
                DiagnosticSeverity.Warning,
                "Mod is nested more than one directory below its mod root",
                relative,
                modIds: [mod.Id],
                suggestedAction: "Move the folder containing the manifest directly under the game's mods directory unless your loader explicitly supports nesting."));
        }
    }

    private static void ValidateMinimumGameVersion(ModDescriptor mod, string gameVersion, List<DiagnosticIssue> issues)
    {
        if (!SemVersion.TryParse(mod.MinimumGameVersion, out SemVersion minimum) ||
            !SemVersion.TryParse(gameVersion, out SemVersion current))
            return;

        if (current.CompareTo(minimum) < 0)
        {
            issues.Add(DiagnosticIssue.Create(
                "GAME_VERSION_TOO_OLD",
                DiagnosticSeverity.Error,
                "Game version is below the mod minimum",
                $"{mod.DisplayName} requires {mod.MinimumGameVersion}; detected game version is {gameVersion}.",
                modIds: [mod.Id],
                suggestedAction: "Update the game or install a compatible older version of the mod."));
        }
    }

    private static void ValidateDuplicateIds(List<ModDescriptor> mods, List<DiagnosticIssue> issues)
    {
        foreach (IGrouping<string, ModDescriptor> group in mods
                     .Where(static x => !string.IsNullOrWhiteSpace(x.Id))
                     .GroupBy(static x => x.Id, StringComparer.OrdinalIgnoreCase)
                     .Where(static x => x.Count() > 1))
        {
            List<ModDescriptor> distinct = group
                .GroupBy(static x => SafeFullPath(x.ManifestPath), StringComparer.OrdinalIgnoreCase)
                .Select(static x => x.First())
                .ToList();
            if (distinct.Count <= 1)
                continue;

            issues.Add(DiagnosticIssue.Create(
                "DUPLICATE_MOD_ID",
                DiagnosticSeverity.Critical,
                "Duplicate mod ID",
                $"{group.Key} is declared by {distinct.Count} manifests.",
                modIds: [group.Key],
                evidence: distinct.Select(static x => $"{x.Version} — {x.ManifestPath}"),
                suggestedAction: "Keep only one copy/version enabled. Duplicate IDs can make load order and multiplayer hashes nondeterministic."));
        }
    }

    private static void ValidateDependencies(List<ModDescriptor> mods, List<DiagnosticIssue> issues)
    {
        Dictionary<string, List<ModDescriptor>> byId = mods
            .Where(static x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(static x => x.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static x => x.Key, static x => x.ToList(), StringComparer.OrdinalIgnoreCase);

        HashSet<string> loadedIds = mods.Where(static x => x.IsLoaded).Select(static x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (ModDescriptor mod in mods)
        {
            foreach (ModDependency dependency in mod.Dependencies)
            {
                if (!byId.TryGetValue(dependency.Id, out List<ModDescriptor>? candidates))
                {
                    issues.Add(DiagnosticIssue.Create(
                        "DEPENDENCY_NOT_INSTALLED",
                        mod.IsLoaded ? DiagnosticSeverity.Critical : DiagnosticSeverity.Error,
                        Loc.T("issue.DEPENDENCY_NOT_INSTALLED.title", "Required dependency is not installed"),
                        $"{mod.DisplayName} requires {dependency.Id}.",
                        modIds: [mod.Id, dependency.Id],
                        suggestedAction: $"Install {dependency.Id}, or disable {mod.Id}."));
                    continue;
                }

                if (mod.IsLoaded && !loadedIds.Contains(dependency.Id))
                {
                    issues.Add(DiagnosticIssue.Create(
                        "DEPENDENCY_NOT_LOADED",
                        DiagnosticSeverity.Critical,
                        Loc.T("issue.DEPENDENCY_NOT_LOADED.title", "Dependency is installed but not loaded"),
                        $"{mod.DisplayName} requires {dependency.Id}, but the dependency is not in the loaded mod set.",
                        modIds: [mod.Id, dependency.Id],
                        evidence: candidates.Select(static x => x.ManifestPath),
                        suggestedAction: "Enable the dependency and restart the game."));
                }

                ModDescriptor dependencyMod = candidates.FirstOrDefault(static x => x.IsLoaded) ?? candidates[0];
                ValidateDependencyVersion(mod, dependency, dependencyMod, issues);
            }
        }
    }

    private static void ValidateDependencyVersion(
        ModDescriptor owner,
        ModDependency requirement,
        ModDescriptor dependency,
        List<DiagnosticIssue> issues)
    {
        if (!SemVersion.TryParse(dependency.Version, out SemVersion installed))
            return;

        if (SemVersion.TryParse(requirement.ExactVersion, out SemVersion exact) && installed.CompareTo(exact) != 0)
        {
            AddVersionIssue($"exactly {requirement.ExactVersion}");
            return;
        }
        if (SemVersion.TryParse(requirement.MinimumVersion, out SemVersion minimum) && installed.CompareTo(minimum) < 0)
        {
            AddVersionIssue($"at least {requirement.MinimumVersion}");
            return;
        }
        if (SemVersion.TryParse(requirement.MaximumVersion, out SemVersion maximum) && installed.CompareTo(maximum) > 0)
            AddVersionIssue($"at most {requirement.MaximumVersion}");

        void AddVersionIssue(string expected)
        {
            issues.Add(DiagnosticIssue.Create(
                "DEPENDENCY_VERSION_MISMATCH",
                owner.IsLoaded ? DiagnosticSeverity.Critical : DiagnosticSeverity.Error,
                Loc.T("issue.DEPENDENCY_VERSION_MISMATCH.title", "Dependency version does not satisfy requirement"),
                $"{owner.DisplayName} requires {requirement.Id} {expected}, but {dependency.Version} was found.",
                modIds: [owner.Id, requirement.Id],
                suggestedAction: "Install a compatible dependency version and restart the game."));
        }
    }

    private static void ValidateDuplicateAssemblies(List<ModDescriptor> mods, List<DiagnosticIssue> issues)
    {
        List<(ModDescriptor Mod, string Path, string FileName, string Hash)> dlls = [];
        foreach (ModDescriptor mod in mods.Where(static x => x.IsLoaded))
        {
            foreach (string path in mod.DllFiles)
            {
                dlls.Add((mod, path, Path.GetFileName(path), TryHash(path)));
            }
        }

        foreach (IGrouping<string, (ModDescriptor Mod, string Path, string FileName, string Hash)> group in dlls
                     .GroupBy(static x => x.FileName, StringComparer.OrdinalIgnoreCase)
                     .Where(static x => x.Select(item => item.Mod.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1))
        {
            bool conflicting = group.Select(static x => x.Hash).Where(static x => !string.IsNullOrEmpty(x)).Distinct().Count() > 1;
            issues.Add(DiagnosticIssue.Create(
                "DUPLICATE_ASSEMBLY_FILENAME",
                conflicting ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                conflicting ? "Different DLLs share the same filename" : "The same DLL filename appears in multiple loaded mods",
                group.Key,
                modIds: group.Select(static x => x.Mod.Id),
                evidence: group.Select(static x => $"{x.Mod.Id}: {x.Path} ({(string.IsNullOrEmpty(x.Hash) ? "hash unavailable" : x.Hash[..12])})"),
                suggestedAction: "Remove bundled duplicate libraries or ensure every mod references one shared compatible copy."));
        }
    }

    private static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (names.Any(name => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string GetString(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out JsonElement value, names))
            return string.Empty;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToString(),
            JsonValueKind.Array when names.Contains("authors", StringComparer.OrdinalIgnoreCase) =>
                string.Join(", ", value.EnumerateArray().Where(static x => x.ValueKind == JsonValueKind.String).Select(static x => x.GetString())),
            _ => string.Empty
        };
    }

    private static bool? GetBool(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out JsonElement value, names))
            return null;
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out bool parsed)) return parsed;
        return null;
    }

    private static IEnumerable<string> SafeEnumerateFiles(string directory, string pattern, SearchOption option)
    {
        try
        {
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, pattern, option).ToArray()
                : [];
        }
        catch
        {
            return [];
        }
    }

    private static bool IsLikelyManifestFilename(string path)
    {
        string filename = Path.GetFileName(path);
        string directoryPath = Path.GetDirectoryName(path) ?? string.Empty;
        string directory = Path.GetFileName(directoryPath);
        if (filename.Equals("mod_manifest.json", StringComparison.OrdinalIgnoreCase) ||
            filename.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase) ||
            filename.Equals(directory + ".json", StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            bool hasBinary = Directory.EnumerateFiles(directoryPath, "*.dll", SearchOption.TopDirectoryOnly).Any() ||
                             Directory.EnumerateFiles(directoryPath, "*.pck", SearchOption.TopDirectoryOnly).Any();
            int jsonCount = Directory.EnumerateFiles(directoryPath, "*.json", SearchOption.TopDirectoryOnly).Take(2).Count();
            return hasBinary && jsonCount == 1;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSameOrParent(string parent, string child)
    {
        if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(child))
            return false;
        try
        {
            string normalizedParent = SafeFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normalizedChild = SafeFullPath(child);
            return normalizedChild.Equals(normalizedParent.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
                   normalizedChild.StartsWith(normalizedParent, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch { return path; }
    }

    private static string TryHash(string path)
    {
        try
        {
            using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
