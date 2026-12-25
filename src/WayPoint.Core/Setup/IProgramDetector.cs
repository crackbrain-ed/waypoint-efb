namespace WayPoint.Core.Setup;

/// <param name="Via">How it was found, or null.</param>
public sealed record DetectedTool(string Id, bool Found, string? Via)
{
    /// <summary>What its program file says of its own version, on one short line; null when it says none.</summary>
    public string? Version { get; init; }
}

/// <summary>Read-only: which tools are on this PC.</summary>
public interface IProgramDetector
{
    /// <summary>The programs that are looked for.</summary>
    ProgramList Programs { get; }

    IReadOnlyList<DetectedTool> Detect();

    /// <summary>
    /// The full path of a closable tool's program file, read afresh, or null when it can't be derived. It can hold the
    /// Windows user name, so it is never put in a view or a log.
    /// </summary>
    string? Executable(string tool);
}

/// <summary>Read-only: which tools are running. Null means can't tell.</summary>
public interface IProgramWatch
{
    IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools);
}

public sealed class FixedProgramDetector(ProgramList programs) : IProgramDetector
{
    public ProgramList Programs => programs;

    /// <summary>Invented places: nothing is ever there.</summary>
    public string? Executable(string tool) =>
        programs.Closable.Contains(tool) ? $@"C:\ExampleTools\{tool}\{programs.ProcessName(tool)}.exe" : null;

    /// <summary>All of them, the sim as one of its two copies and the others with an invented version.</summary>
    public IReadOnlyList<DetectedTool> Detect() =>
        programs.All.Select(p => new DetectedTool(p, true, p == ProgramList.Sim ? "Steam" : programs.Find(p)!.Via) { Version = p == ProgramList.Sim ? null : "1.2.3" }).ToList();
}

/// <summary>All running, unless a test says otherwise.</summary>
public sealed class FixedProgramWatch : IProgramWatch
{
    public Dictionary<string, bool?> States { get; } = [];

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools) =>
        tools.ToDictionary(t => t, t => States.TryGetValue(t, out var state) ? state : true);
}
