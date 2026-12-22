using System.Diagnostics;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>Where wayPoint's plugin stands in the client's folder.</summary>
public enum CompanionState
{
    /// <summary>In place, or rightly not there.</summary>
    Ready,
    /// <summary>Just written: the client loads it at its next start.</summary>
    NextStart,
    /// <summary>The client runs, or nothing says whether it does: nothing is written until it has stopped.</summary>
    Waits,
    /// <summary>This build holds no plugin.</summary>
    LeftOut,
    NotFound,
    /// <summary>A file of that name that is not wayPoint's: it is left alone.</summary>
    Foreign,
    Failed,
}

/// <summary>
/// Puts wayPoint's one plugin file into the client's folder for plugins and takes it away again. It writes and removes that
/// file only, and only while the client is not running.
/// </summary>
public sealed class CompanionFolder
{
    private readonly OwnFile _file;
    private readonly KnownProgram _client;
    private readonly string? _source;
    private readonly Func<string?> _program;
    private readonly Func<bool?> _running;
    private readonly Func<string, string?> _product;
    private readonly Action<string>? _log;
    private readonly Func<string, DriveType> _driveType;
    /// <summary>Written, and the client has not been seen running since.</summary>
    private bool _fresh;
    private CompanionState? _said;

    /// <param name="client">The program it goes beside.</param>
    /// <param name="file">As the client's plugin declares it.</param>
    /// <param name="program">The folder the program was found in.</param>
    /// <param name="source">The built plugin, or null when the build left it out.</param>
    /// <param name="product">A file's product name; a test's files have no version data.</param>
    /// <param name="driveType">The kind of a drive; a test's stands for one.</param>
    public CompanionFolder(SimSourceKind sim, KnownProgram client, OwnFile file, string? source, Func<string?> program, Func<bool?> running,
        Func<string, string?>? product = null, Action<string>? log = null, Func<string, DriveType>? driveType = null)
    {
        if (sim != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may write beside another program.");
        (_client, _file, _source, _program, _running, _log) = (client, file, source, program, running, log);
        _driveType = driveType ?? (root => new DriveInfo(root).DriveType);
        _product = product ?? (path => FileVersionInfo.GetVersionInfo(path).ProductName);
    }

    /// <summary>The program it goes beside.</summary>
    public string Tool => _client.Id;

    public CompanionState Apply(bool on)
    {
        CompanionState state;
        try { state = on ? Put() : Take(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (_said != CompanionState.Failed) _log?.Invoke($"wayPoint's {_client.Name} plugin could not be written or removed: {e.GetType().Name}");
            state = CompanionState.Failed;
        }
        _said = state;
        return state;
    }

    /// <summary>A folder of a fixed drive of this PC, written out in full; another is as good as not found.</summary>
    private string? Target() => _program() is { } folder && IsOnADrive(folder) ? Path.Combine(folder, _file.Folder, _file.File) : null;

    private bool IsOnADrive(string folder) => folder.Length > 3 && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && folder[2] is '\\' or '/'
        && !folder[3..].Contains(':') && !folder.Split('\\', '/').Contains("..")
        && _driveType(folder[..3]) == DriveType.Fixed;

    private bool Own(string target) => _product(target) == "wayPoint";

    private CompanionState Put()
    {
        if (_source is null || !File.Exists(_source)) return CompanionState.LeftOut;
        if (Target() is not { } target) return CompanionState.NotFound;
        var there = File.Exists(target);
        if (there && !Own(target)) return CompanionState.Foreign;
        if (there && File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(_source)))
        {
            if (_fresh && _running() == true) _fresh = false;
            return _fresh ? CompanionState.NextStart : CompanionState.Ready;
        }
        if (_running() != false) return CompanionState.Waits;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Never a half-written file under the name the client loads.
        var temporary = target + ".new";
        File.Copy(_source, temporary, true);
        File.Move(temporary, target, true);
        _fresh = true;
        _log?.Invoke($"wayPoint's plugin was put into the {_file.Folder} folder of {_client.Name}.");
        return CompanionState.NextStart;
    }

    private CompanionState Take()
    {
        if (Target() is not { } target || !File.Exists(target)) return CompanionState.Ready;
        if (!Own(target)) return CompanionState.Foreign;
        if (_running() != false) return CompanionState.Waits;
        File.Delete(target);
        _fresh = false;
        _log?.Invoke($"wayPoint's plugin was taken out of the {_file.Folder} folder of {_client.Name}.");
        return CompanionState.Ready;
    }
}
