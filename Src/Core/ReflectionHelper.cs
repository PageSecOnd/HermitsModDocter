using System.Collections;
using System.Reflection;

namespace HermitsModDoctor.Core;

internal static class ReflectionHelper
{
    internal static object? GetMemberValue(object? target, params string[] names)
    {
        if (target == null)
            return null;

        Type type = target.GetType();
        foreach (string name in names)
        {
            PropertyInfo? property = type.GetProperty(name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null && property.GetIndexParameters().Length == 0)
            {
                try { return property.GetValue(target); }
                catch { }
            }

            FieldInfo? field = type.GetField(name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (field != null)
            {
                try { return field.GetValue(target); }
                catch { }
            }
        }

        return null;
    }

    internal static string GetString(object? target, params string[] names) =>
        Convert.ToString(GetMemberValue(target, names)) ?? string.Empty;

    internal static bool? GetBool(object? target, params string[] names)
    {
        object? value = GetMemberValue(target, names);
        if (value is bool b) return b;
        if (value != null && bool.TryParse(value.ToString(), out b)) return b;
        return null;
    }

    internal static IEnumerable<object> AsObjects(object? value)
    {
        if (value is null or string)
            yield break;
        if (value is not IEnumerable enumerable)
            yield break;
        foreach (object? item in enumerable)
            if (item != null)
                yield return item;
    }

    internal static string? FindPathLikeValue(object? target)
    {
        if (target == null)
            return null;

        Type type = target.GetType();
        foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            string lower = member.Name.ToLowerInvariant();
            if (!lower.Contains("path") && !lower.Contains("directory") && !lower.Contains("folder") && !lower.Contains("location"))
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

            if (value is string path && !string.IsNullOrWhiteSpace(path))
                return path;
        }

        return null;
    }
}
