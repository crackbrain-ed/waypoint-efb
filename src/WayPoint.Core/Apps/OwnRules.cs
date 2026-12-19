using WayPoint.Core.Setup;

namespace WayPoint.Core.Apps;

/// <summary>
/// What the new code never takes: the programs of the five tools, MSFS and wayPoint itself, by file name, and
/// anything in the folder of a path the detector gives. One rule for a found, running or browsed program.
/// </summary>
public sealed class OwnRules
{
    private readonly HashSet<string> _files;
    private readonly List<string> _folders;

    /// <param name="toolPaths">The detector's program paths.</param>
    public OwnRules(IEnumerable<string?> toolPaths)
    {
        _files = Enum.GetValues<ToolId>().Select(Tools.ProcessName).OfType<string>().Append("WayPoint.App")
            .Select(n => n + ".exe").ToHashSet(StringComparer.OrdinalIgnoreCase);
        _folders = toolPaths.OfType<string>().Select(Folder).Where(f => f.Length > 3).ToList();
    }

    public bool Covers(string path) =>
        _files.Contains(FileName(path)) || _folders.Any(f => Folder(path).StartsWith(f, StringComparison.OrdinalIgnoreCase));

    internal static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>With the last separator, so that one folder is not taken for another that begins alike.</summary>
    private static string Folder(string path) => path[..(path.LastIndexOfAny(['\\', '/']) + 1)].Replace('/', '\\');
}
