using System.Globalization;
using System.Text.RegularExpressions;

namespace HermitsModDoctor.Core;

internal readonly record struct SemVersion(int Major, int Minor, int Patch, int Revision) : IComparable<SemVersion>
{
    internal static bool TryParse(string? input, out SemVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        Match match = Regex.Match(input.Trim(), @"(?i)(?:^|[^0-9])v?(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
        if (!match.Success)
            return false;

        int[] parts = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            Group group = match.Groups[i + 1];
            if (group.Success && !int.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out parts[i]))
                return false;
        }

        version = new SemVersion(parts[0], parts[1], parts[2], parts[3]);
        return true;
    }

    public int CompareTo(SemVersion other)
    {
        int value = Major.CompareTo(other.Major);
        if (value != 0) return value;
        value = Minor.CompareTo(other.Minor);
        if (value != 0) return value;
        value = Patch.CompareTo(other.Patch);
        if (value != 0) return value;
        return Revision.CompareTo(other.Revision);
    }

    public override string ToString() => Revision > 0
        ? $"{Major}.{Minor}.{Patch}.{Revision}"
        : $"{Major}.{Minor}.{Patch}";
}
