using System.Text.RegularExpressions;

namespace WayPoint.Core.Setup;

/// <summary>Picks a tool's program file from what its install record says.</summary>
public static partial class ToolExecutable
{
    [GeneratedRegex(@",\s*-?[0-9]+\z")]
    private static partial Regex IconIndex();

    /// <summary>
    /// The first candidate that is a full path on a local drive to a file named after the process, and that exists.
    /// Quotes and an icon's ",0" are taken off.
    /// </summary>
    public static string? Pick(string processName, IEnumerable<string?> candidates, Func<string, bool> exists)
    {
        foreach (var candidate in candidates)
        {
            if (candidate is null) continue;
            var path = IconIndex().Replace(candidate.Trim(), "").Trim().Trim('"');
            if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/')) continue;
            if (!Path.GetFileName(path).Equals(processName + ".exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (exists(path)) return path;
        }
        return null;
    }
}
