using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.App;

internal enum SimCopy { None, Steam, Store }

/// <summary>The sim, which wayPoint looks for itself, and the programs the plugins declare. Read-only.</summary>
public sealed class WindowsProgramDetector : IProgramDetector
{
    private readonly PluginRegistry _plugins;
    private readonly ProgramFinder _finder;
    private readonly Func<SimCopy> _sim;

    internal WindowsProgramDetector(PluginRegistry plugins, ProgramFinder finder, Func<SimCopy> sim) =>
        (_plugins, _finder, _sim, Programs) = (plugins, finder, sim, plugins.Programs);

    public ProgramList Programs { get; }

    public IReadOnlyList<DetectedTool> Detect() => Programs.All.Select(tool =>
    {
        if (tool == ProgramList.Sim)
        {
            var copy = _sim();
            return new DetectedTool(tool, copy != SimCopy.None, copy switch { SimCopy.Steam => "Steam", SimCopy.Store => "Microsoft Store", _ => null });
        }
        var program = Declared(tool);
        var found = program is not null && _finder.Found(program);
        return new DetectedTool(tool, found, found ? program!.Via : null) { Version = found ? _finder.Version(program!) : null };
    }).ToList();

    /// <summary>What was declared is data and was checked: it counts also when the plugin's code has failed.</summary>
    private ProgramAccess? Declared(string tool) => _plugins.Find(tool)?.Manifest?.Program;

    /// <summary>From the places the tool's plugin declared, only reading. Null when they give no such file.</summary>
    public string? Executable(string tool) => Declared(tool) is { } program ? _finder.ProgramFile(program) : null;

    /// <summary>Which copy of MSFS 2024 is on this PC: Steam first. The one rule for first run and for starting it.</summary>
    internal static SimCopy Sim() => Sim(new WindowsRegistry(), Environment.GetFolderPath);

    internal static SimCopy Sim(IPcRegistry registry, Func<Environment.SpecialFolder, string> folders)
    {
        if (registry.Read(r => r.Value(RegistryRoot.User, @"Software\Valve\Steam\Apps\2537590", "Installed"), null) is 1) return SimCopy.Steam;
        return Any(Path.Combine(folders(Environment.SpecialFolder.LocalApplicationData), "Packages"), "Microsoft.Limitless*")
            ? SimCopy.Store : SimCopy.None;
    }

    private static bool Any(string folder, string pattern)
    {
        try { return Directory.Exists(folder) && Directory.EnumerateDirectories(folder, pattern).Any(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
