namespace WayPoint.Core.Setup;

/// <param name="Via">How it was found, or null.</param>
public sealed record DetectedTool(ToolId Id, bool Found, string? Via);

/// <summary>Read-only: which tools are on this PC.</summary>
public interface IProgramDetector
{
    IReadOnlyList<DetectedTool> Detect();

    /// <summary>The Pegasus log folder, or null. It holds the Windows user name, so it is never put in a view.</summary>
    string? PegasusLogs();

    /// <summary>
    /// The full path of a closable tool's program file, read afresh, or null when it can't be derived. It can hold the
    /// Windows user name, so it is never put in a view or a log.
    /// </summary>
    string? Executable(ToolId tool);
}

/// <summary>Read-only: which tools are running. Null means can't tell.</summary>
public interface IProgramWatch
{
    IReadOnlyDictionary<ToolId, bool?> Running(IEnumerable<ToolId> tools);
}

public sealed class FixedProgramDetector : IProgramDetector
{
    public string? PegasusLogs() => null;

    /// <summary>Invented places: nothing is ever there.</summary>
    public string? Executable(ToolId tool) =>
        Tools.Closable.Contains(tool) ? $@"C:\ExampleTools\{Tools.Id(tool)}\{Tools.ProcessName(tool)}.exe" : null;

    public IReadOnlyList<DetectedTool> Detect() =>
    [
        new(ToolId.Msfs2024, true, "Steam"), new(ToolId.Gsx, true, "starts with the sim"),
        new(ToolId.Any2Gsx, true, null), new(ToolId.ActiveSky, true, null), new(ToolId.VPilot, true, null), new(ToolId.Pegasus, true, null),
    ];
}

/// <summary>All running, unless a test says otherwise.</summary>
public sealed class FixedProgramWatch : IProgramWatch
{
    public Dictionary<ToolId, bool?> States { get; } = [];

    public IReadOnlyDictionary<ToolId, bool?> Running(IEnumerable<ToolId> tools) =>
        tools.ToDictionary(t => t, t => States.TryGetValue(t, out var state) ? state : true);
}
