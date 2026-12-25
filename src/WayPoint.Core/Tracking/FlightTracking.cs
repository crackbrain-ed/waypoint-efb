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
    /// <summary>What hearing the lines may take: it reads nothing, and the round it is asked in has more to do. Placeholder value.</summary>
    internal static readonly TimeSpan HearWait = TimeSpan.FromSeconds(2);

    private string? _watch;
    /// <summary>The log could not be read to its end when the lines that wait were read.</summary>
    private bool _cutShort;
    private volatile bool _missed;
    private volatile ImmutableList<string> _unheard = [];

    internal IProgramLog Log => log;

    /// <summary>Lines were read that nobody has understood yet: what is known of the report may be out of date.</summary>
    public bool Behind => _unheard.Count > 0;

    /// <summary>The plugin gave no proper answer to the last lines, so what the log says of the report can't be told.</summary>
    public bool Missed => _missed;

    /// <summary>The program whose log it is.</summary>
    public string Program => tracker.Plugin.Id;

    /// <param name="watch">The flight. A new one starts at the end of the log.</param>
    /// <param name="awaited">wayPoint's own Submit went out and its answer is not read yet: the plugin says what the lines mean although it is switched off.</param>
    public async Task<TrackerRead> ReadAsync(string watch, CancellationToken ct, bool awaited = false)
    {
        if (watch != _watch) (_watch, _unheard, _cutShort, _missed) = (watch, [], false, false);
        if (_unheard.Count == 0)
        {
            var read = await Task.Run(() => log.Since(watch), CancellationToken.None);
            (_unheard, _cutShort) = (read.Lines, !read.Readable);
        }
        var (lines, readable) = (_unheard, !_cutShort);
        if (lines.Count == 0) return readable ? TrackerRead.Nothing : TrackerRead.Unreadable;
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear(lines)), ct, HearWait, kept: awaited);
        // More signs than lines, or a sign there is not, is no answer to these lines.
        _missed = !said.Is(out var signs) || signs.Count > lines.Count || !signs.All(Enum.IsDefined);
        if (_missed) return TrackerRead.Unreadable;
        _unheard = [];
        return signs!.Count == 0 ? readable ? TrackerRead.Nothing : TrackerRead.Unreadable : new(readable, signs);
    }
}
