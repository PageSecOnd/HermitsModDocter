using System.Collections;
using System.Reflection;
using HermitsModDoctor.Core;
using HermitsModDoctor.Models;
using MegaCrit.Sts2.Core.Modding;

namespace HermitsModDoctor.Diagnostics;

internal static class LoadedModScanner
{
    internal static List<ModDescriptor> Snapshot(List<string> warnings)
    {
        List<ModDescriptor> result = [];
        try
        {
            Assembly gameAssembly = typeof(ModManager).Assembly;
            Type? managerType = gameAssembly.GetType("MegaCrit.Sts2.Core.Modding.ModManager");
            MethodInfo? getLoaded = managerType?.GetMethod("GetLoadedMods",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);

            if (getLoaded?.Invoke(null, null) is not IEnumerable loadedMods)
            {
                warnings.Add("ModManager.GetLoadedMods() was not available; loaded-state checks were skipped.");
                return result;
            }

            foreach (object mod in loadedMods)
            {
                try
                {
                    object? manifest = ReflectionHelper.GetMemberValue(mod, "manifest", "Manifest", "modManifest");
                    ModDescriptor descriptor = FromRuntimeObjects(mod, manifest);
                    descriptor.IsLoaded = true;
                    descriptor.Source = ModSourceKind.Loaded;
                    result.Add(descriptor);
                }
                catch (Exception e)
                {
                    warnings.Add($"Could not inspect a loaded mod object of type {mod.GetType().FullName}: {e.Message}");
                }
            }
        }
        catch (Exception e)
        {
            warnings.Add($"Loaded mod enumeration failed: {e.Message}");
        }

        return result;
    }

    private static ModDescriptor FromRuntimeObjects(object mod, object? manifest)
    {
        ModDescriptor descriptor = new()
        {
            Id = ReflectionHelper.GetString(manifest, "id", "Id", "modId", "ModId"),
            Name = ReflectionHelper.GetString(manifest, "name", "Name"),
            Author = ReflectionHelper.GetString(manifest, "author", "Author"),
            Version = ReflectionHelper.GetString(manifest, "version", "Version"),
            MinimumGameVersion = NullIfEmpty(ReflectionHelper.GetString(manifest,
                "min_game_version", "minGameVersion", "MinimumGameVersion")),
            DeclaresDll = ReflectionHelper.GetBool(manifest, "has_dll", "hasDll", "HasDll"),
            DeclaresPck = ReflectionHelper.GetBool(manifest, "has_pck", "hasPck", "HasPck"),
            AffectsGameplay = ReflectionHelper.GetBool(manifest,
                "affects_gameplay", "affectsGameplay", "AffectsGameplay"),
            DirectoryPath = ReflectionHelper.FindPathLikeValue(mod)
                            ?? ReflectionHelper.FindPathLikeValue(manifest)
                            ?? string.Empty,
            ManifestPath = string.Empty
        };

        object? dependencies = ReflectionHelper.GetMemberValue(manifest, "dependencies", "Dependencies");
        foreach (object dependency in ReflectionHelper.AsObjects(dependencies))
        {
            if (dependency is string id)
            {
                descriptor.Dependencies.Add(new HermitsModDoctor.Models.ModDependency { Id = id });
                continue;
            }

            string dependencyId = ReflectionHelper.GetString(dependency, "id", "Id", "modId", "ModId");
            if (string.IsNullOrWhiteSpace(dependencyId))
                continue;
            descriptor.Dependencies.Add(new HermitsModDoctor.Models.ModDependency
            {
                Id = dependencyId,
                MinimumVersion = NullIfEmpty(ReflectionHelper.GetString(dependency, "min_version", "minVersion", "MinimumVersion")),
                MaximumVersion = NullIfEmpty(ReflectionHelper.GetString(dependency, "max_version", "maxVersion", "MaximumVersion")),
                ExactVersion = NullIfEmpty(ReflectionHelper.GetString(dependency, "version", "Version", "exactVersion"))
            });
        }

        CollectAssemblies(mod, descriptor.AssemblyNames);
        if (manifest != null)
            CollectAssemblies(manifest, descriptor.AssemblyNames);

        if (string.IsNullOrWhiteSpace(descriptor.Id))
            descriptor.Id = descriptor.AssemblyNames.FirstOrDefault() ?? mod.GetType().Assembly.GetName().Name ?? "unknown-loaded-mod";
        if (string.IsNullOrWhiteSpace(descriptor.Name))
            descriptor.Name = descriptor.Id;

        return descriptor;
    }

    private static void CollectAssemblies(object target, List<string> destination)
    {
        Type type = target.GetType();
        foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (!member.Name.Contains("assembl", StringComparison.OrdinalIgnoreCase) &&
                !member.Name.Contains("dll", StringComparison.OrdinalIgnoreCase))
                continue;

            object? value = null;
            try
            {
                value = member switch
                {
                    PropertyInfo p when p.GetIndexParameters().Length == 0 => p.GetValue(target),
                    FieldInfo f => f.GetValue(target),
                    _ => null
                };
            }
            catch
            {
                // ignored
            }

            if (value is Assembly assembly)
                AddAssembly(assembly, destination);
            else
                foreach (object item in ReflectionHelper.AsObjects(value))
                    if (item is Assembly itemAssembly)
                        AddAssembly(itemAssembly, destination);
        }
    }

    private static void AddAssembly(Assembly assembly, List<string> destination)
    {
        string? name = assembly.GetName().Name;
        if (!string.IsNullOrWhiteSpace(name) && !destination.Contains(name, StringComparer.OrdinalIgnoreCase))
            destination.Add(name);
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
