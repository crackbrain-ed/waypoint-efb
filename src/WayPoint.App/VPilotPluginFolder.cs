using System.Diagnostics;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>Where wayPoint's plugin stands in vPilot's folder.</summary>
public enum PluginState
{
    /// <summary>In place, or rightly not there.</summary>
    Ready,
    /// <summary>Just written: vPilot loads it at its next start.</summary>
    NextStart,
    /// <summary>vPilot runs, or nothing says whether it does: nothing is written until it has stopped.</summary>
    Waits,
    /// <summary>This build holds no plugin.</summary>
    LeftOut,
    NotFound,
    /// <summary>A file of that name that is not wayPoint's: it is left alone.</summary>
    Foreign,
    Failed,
}

/// <summary>
/// Puts wayPoint's one plugin file into vPilot's <c>Plugins</c> folder and takes it away again. It writes and removes that
/// file only, and only while vPilot is not running.
/// </summary>
public sealed class VPilotPluginFolder
{
    public const string FileName = "WayPoint.VPilotPlugin.dll";
    private readonly string? _source;
    private readonly Func<string?> _vPilotFolder;
    private readonly Func<bool?> _running;
    private readonly Func<string, string?> _product;
    private readonly Action<string>? _log;
    /// <summary>Written, and vPilot has not been seen running since.</summary>
    private bool _fresh;
    private PluginState? _said;

    /// <param name="source">The built plugin, or null when the build left it out.</param>
    /// <param name="product">A file's product name; a test's files have no version data.</param>
    public VPilotPluginFolder(SimSourceKind sim, string? source, Func<string?> vPilotFolder, Func<bool?> running,
        Func<string, string?>? product = null, Action<string>? log = null)
    {
        if (sim != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may write beside vPilot.");
        (_source, _vPilotFolder, _running, _log) = (source, vPilotFolder, running, log);
        _product = product ?? (path => FileVersionInfo.GetVersionInfo(path).ProductName);
    }

    public PluginState Apply(bool on)
    {
        PluginState state;
        try { state = on ? Put() : Take(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (_said != PluginState.Failed) _log?.Invoke($"wayPoint's vPilot plugin could not be written or removed: {e.GetType().Name}");
            state = PluginState.Failed;
        }
        _said = state;
        return state;
    }

    private string? Target() => _vPilotFolder() is { } folder ? Path.Combine(folder, "Plugins", FileName) : null;

    private bool Own(string target) => _product(target) == "wayPoint";

    private PluginState Put()
    {
        if (_source is null || !File.Exists(_source)) return PluginState.LeftOut;
        if (Target() is not { } target) return PluginState.NotFound;
        var there = File.Exists(target);
        if (there && !Own(target)) return PluginState.Foreign;
        if (there && File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(_source)))
        {
            if (_fresh && _running() == true) _fresh = false;
            return _fresh ? PluginState.NextStart : PluginState.Ready;
        }
        if (_running() != false) return PluginState.Waits;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Never a half-written file under the name vPilot loads.
        var temporary = target + ".new";
        File.Copy(_source, temporary, true);
        File.Move(temporary, target, true);
        _fresh = true;
        _log?.Invoke("wayPoint's plugin was put into vPilot's Plugins folder.");
        return PluginState.NextStart;
    }

    private PluginState Take()
    {
        if (Target() is not { } target || !File.Exists(target)) return PluginState.Ready;
        if (!Own(target)) return PluginState.Foreign;
        if (_running() != false) return PluginState.Waits;
        File.Delete(target);
        _fresh = false;
        _log?.Invoke("wayPoint's plugin was taken out of vPilot's Plugins folder.");
        return PluginState.Ready;
    }
}
