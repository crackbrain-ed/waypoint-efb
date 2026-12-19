using System.Text.Json;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Closing;

/// <summary>
/// For a replay: when the sim "closes" and how each tool answers, as JSON Lines. It stands for the process list and
/// the tools together, so a tool it closed reads as gone afterwards. Nothing real is looked at.
/// </summary>
public sealed class ClosingScript
{
    private sealed record Line(double? At, string? Msfs, string? Tool, bool? Closes, double? After);

    private readonly Func<TimeSpan> _elapsed;
    private readonly double? _simClosesAt;
    private readonly Dictionary<ToolId, Line> _tools = [];
    private readonly HashSet<ToolId> _closed = [];

    public ClosingScript(string path, Func<TimeSpan> elapsed)
    {
        _elapsed = elapsed;
        if (!File.Exists(path)) return;
        foreach (var text in File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var line = JsonSerializer.Deserialize<Line>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            if (line is { Msfs: "closed", At: { } at }) _simClosesAt = at;
            if (line.Tool is { } id && Tools.Parse(id) is { } tool) _tools[tool] = line;
        }
    }

    public bool Running(ToolId tool)
    {
        if (tool == ToolId.Msfs2024) return !(_elapsed().TotalSeconds >= _simClosesAt);
        lock (_closed) return !_closed.Contains(tool);
    }

    /// <summary>Whether the tool closes when asked, and after how long.</summary>
    public (bool Closes, TimeSpan After) Answer(ToolId tool) => _tools.TryGetValue(tool, out var line)
        ? (line.Closes ?? true, TimeSpan.FromSeconds(line.After ?? 0))
        : (true, TimeSpan.Zero);

    public void Close(ToolId tool)
    {
        lock (_closed) _closed.Add(tool);
    }

    /// <summary>Started again.</summary>
    public void Reopen(ToolId tool)
    {
        lock (_closed) _closed.Remove(tool);
    }
}

public sealed class ScriptedProgramWatch(ClosingScript script) : IProgramWatch
{
    public IReadOnlyDictionary<ToolId, bool?> Running(IEnumerable<ToolId> tools) =>
        tools.Distinct().ToDictionary(t => t, t => (bool?)script.Running(t));
}

public sealed class ScriptedToolCloser(ClosingScript script) : IToolCloser
{
    public async Task<ToolClosed> CloseAsync(ToolId tool, string? executable, CancellationToken ct)
    {
        if (!script.Running(tool)) return new(CloseResult.NotRunning);
        var (closes, after) = script.Answer(tool);
        if (after > TimeSpan.Zero) await Task.Delay(after, ct);
        if (!closes) return new(CloseResult.LeftOpen, LeftOpen.StillOpen);
        script.Close(tool);
        return new(CloseResult.Closed);
    }
}
