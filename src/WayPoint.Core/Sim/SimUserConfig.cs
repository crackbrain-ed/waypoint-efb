using System.Text.RegularExpressions;

namespace WayPoint.Core.Sim;

/// <summary>The one line wayPoint needs of the sim's own <c>UserCfg.opt</c>: where its packages are. Only read.</summary>
public static class SimUserConfig
{
    private static readonly Regex Line = new(@"^\s*InstalledPackagesPath\s+""([^""]*)""", RegexOptions.CultureInvariant);

    /// <summary>The packages folder the file names, or null when it names none, no full path, or one that is not there.
    /// A file that can't be read throws.</summary>
    public static string? PackagesPath(string file, CancellationToken ct = default)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            if (Line.Match(line) is { Success: true } m)
                return m.Groups[1].Value is var path && Path.IsPathFullyQualified(path) && Directory.Exists(path) ? path : null;
        }
        return null;
    }
}
