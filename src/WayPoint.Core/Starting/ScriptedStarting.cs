using System.Text.Json;
using WayPoint.Core.Closing;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>
/// For a replay: which programs run already and what becomes of one that is started, as JSON Lines, on real time.
/// A program without a line comes a second after its start. Nothing real is looked at or started.
/// </summary>
public sealed class StartingScript
{
    public static IReadOnlyList<string> Names { get; } = ["all-start", "already-running", "doesnt-come", "needs-admin", "sim-slow", "running"];

    private sealed record Line(string? Tool, bool? Running, double? After, bool? Comes, bool? NeedsAdmin);

    private readonly Func<TimeSpan> _elapsed;
    private readonly Dictionary<string, Line> _tools = [];
    private readonly Dictionary<string, TimeSpan> _started = [];

    public StartingScript(string path, Func<TimeSpan> elapsed)
    {
        _elapsed = elapsed;
        if (!File.Exists(path)) return;
        foreach (var text in File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var line = JsonSerializer.Deserialize<Line>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            if (line.Tool is { } tool) _tools[tool] = line;
        }
    }

    /// <summary>Whether it was running at the outset, or was started and has come.</summary>
    public bool Came(string tool)
    {
        var line = _tools.GetValueOrDefault(tool);
        if (line?.Running == true) return true;
        lock (_started)
            return line?.Comes != false && _started.TryGetValue(tool, out var at)
                && _elapsed() - at >= TimeSpan.FromSeconds(line?.After ?? 1);
    }

    public StartResult Start(string tool)
    {
        if (_tools.GetValueOrDefault(tool)?.NeedsAdmin == true) return StartResult.NeedsAdmin;
        lock (_started) _started[tool] = _elapsed();
        return StartResult.Started;
    }
}

/// <summary>Joins the two scripts, so a tool runs if it came and has not been closed.</summary>
public sealed class ScriptedToolWatch(StartingScript starting, ClosingScript closing, Func<ProgramList> programs) : IProgramWatch
{
    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools) =>
        tools.Distinct().ToDictionary(t => t, t => (bool?)Runs(t));

    // Some come and go with the sim.
    private bool Runs(string tool) => programs().Find(tool)?.WithSim == true
        ? closing.Running(tool) && Runs(ProgramList.Sim)
        : closing.Running(tool) && starting.Came(tool);
}

public sealed class ScriptedToolStarter(StartingScript starting, ClosingScript closing, ProgramList programs) : IToolStarter
{
    public Task<StartResult> StartAsync(string tool, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!programs.Startable.Contains(tool)) return Task.FromResult(StartResult.NoFile);
        var result = starting.Start(tool);
        if (result == StartResult.Started) closing.Reopen(tool);
        return Task.FromResult(result);
    }
}
