using System.Collections.Immutable;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>What the tracker's log said since the last look.</summary>
/// <param name="Readable">False while the log can't be read, or its lines were not understood.</param>
public sealed record TrackerRead(bool Readable, IReadOnlyList<TrackerSign> Signs)
{
    public static TrackerRead Unreadable { get; } = new(false, []);
    public static TrackerRead Nothing { get; } = new(true, []);
}

/// <summary>
/// Reads on in the tracker's log and has the plugin say what the new lines mean. Lines without an answer are kept and given
/// again, and nothing is read on until then, so no line is lost. One read at a time.
/// </summary>
public sealed class FlightTracking(IProgramLog log, Filled<IFlightTracker> tracker)
{
    private string? _watch;
    private volatile ImmutableList<string> _unheard = [];

    internal IProgramLog Log => log;

    /// <summary>Lines were read that nobody has understood yet: what is known of the report may be out of date.</summary>
    public bool Behind => _unheard.Count > 0;

    /// <param name="watch">The flight. A new one starts at the end of the log.</param>
    public async Task<TrackerRead> ReadAsync(string watch, CancellationToken ct)
    {
        if (watch != _watch) (_watch, _unheard) = (watch, []);
        var readable = true;
        if (_unheard.Count == 0)
        {
            var read = await Task.Run(() => log.Since(watch), CancellationToken.None);
            (_unheard, readable) = (read.Lines, read.Readable);
        }
        var lines = _unheard;
        if (lines.Count == 0) return readable ? TrackerRead.Nothing : TrackerRead.Unreadable;
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear(lines)), ct);
        // More signs than lines, or a sign there is not, is no answer to these lines.
        if (!said.Is(out var signs) || signs.Count > lines.Count || !signs.All(Enum.IsDefined)) return TrackerRead.Unreadable;
        _unheard = [];
        return signs.Count == 0 ? readable ? TrackerRead.Nothing : TrackerRead.Unreadable : new(readable, signs);
    }
}
