using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>What the tracker's log said since the last look.</summary>
/// <param name="Readable">False while the log can't be read, or its lines were not understood.</param>
public sealed record TrackerRead(bool Readable, IReadOnlyList<TrackerSign> Signs)
{
    /// <summary>True: since the tracker itself last started it has followed no flight. False: it has, or its start is not in reach. Null: not looked, or not readable.</summary>
    public bool? NothingHeld { get; init; }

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

    /// <summary>So many lines of the end of the log are heard again.</summary>
    private const int MostBack = 4000;

    private string? _watch;
    /// <summary>Off blocks of a flight taken up later: a report sent since then is still to be looked for.</summary>
    private DateTimeOffset? _sentAfter;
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

    /// <summary>
    /// Whether the newest sign in the log is of a flight that is being followed, for a look before a flight: where a flight is read on from is
    /// not moved. Null when it can't be told.
    /// </summary>
    public async Task<bool?> FollowsAsync(CancellationToken ct)
    {
        List<string> back = [];
        if (await Task.Run(() => log.Back(line => { back.Add(line); return back.Count >= MostBack; }, ct), ct) is null) return null;
        back.Reverse();
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear([.. back])), ct, HearWait);
        if (!said.Is(out var signs) || !signs.All(Enum.IsDefined)) return null;
        return signs.LastOrDefault(s => s != TrackerSign.ProgramStarted, TrackerSign.Completed) is TrackerSign.TrackingStarted or TrackerSign.OnGround or TrackerSign.Flying;
    }

    /// <summary><see cref="TrackerRead.NothingHeld"/>, read back from the end of the log. Where the flight is read on from is not moved.</summary>
    public async Task<bool?> NothingHeldAsync(CancellationToken ct)
    {
        List<string> back = [];
        if (await Task.Run(() => log.Back(line => { back.Add(line); return back.Count >= MostBack; }, ct), ct) is null) return null;
        back.Reverse();
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear([.. back])), ct, HearWait);
        if (!said.Is(out var signs) || signs.Count > back.Count || !signs.All(Enum.IsDefined)) return null;
        var since = signs.LastIndexOf(TrackerSign.ProgramStarted);
        return since >= 0 && signs.Skip(since + 1).All(s => s == TrackerSign.StartFailed);
    }

    /// <param name="watch">The flight. A new one starts at the end of the log.</param>
    /// <param name="awaited">wayPoint's own Submit went out and its answer is not read yet: the plugin says what the lines mean although it is switched off.</param>
    /// <param name="offBlocks">When the flight left its stand; null before. For a new flight the end of the log is then searched for its report.</param>
    public async Task<TrackerRead> ReadAsync(string watch, CancellationToken ct, bool awaited = false, DateTimeOffset? offBlocks = null)
    {
        if (watch != _watch) (_watch, _unheard, _cutShort, _missed, _sentAfter) = (watch, [], false, false, offBlocks);
        if (_unheard.Count == 0)
        {
            var read = await Task.Run(() => log.Since(watch), CancellationToken.None);
            (_unheard, _cutShort) = (read.Lines, !read.Readable);
        }
        var (lines, readable) = (_unheard, !_cutShort);
        if (lines.Count == 0)
        {
            if (!readable) return TrackerRead.Unreadable;
            if (_sentAfter is not { } from || await SentAfterAsync(from, awaited, ct) is not { } sent) return TrackerRead.Nothing;
            _sentAfter = null;
            return sent ? new(true, [TrackerSign.ReportSending]) : TrackerRead.Nothing;
        }
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear(lines)), ct, HearWait, kept: awaited);
        // More signs than lines, or a sign there is not, is no answer to these lines.
        _missed = !said.Is(out var signs) || signs.Count > lines.Count || !signs.All(Enum.IsDefined);
        if (_missed) return TrackerRead.Unreadable;
        _unheard = [];
        return signs!.Count == 0 ? readable ? TrackerRead.Nothing : TrackerRead.Unreadable : new(readable, signs);
    }

    /// <summary>A report was sent after that time, and nothing was tracked since. Null when it can't be told now.</summary>
    private async Task<bool?> SentAfterAsync(DateTimeOffset from, bool awaited, CancellationToken ct)
    {
        List<string> back = [];
        var read = await Task.Run(() => log.Back(line =>
        {
            // A line without a time of its own could be the flight before's.
            if (WrittenAt(line) is not { } at) return false;
            if (at <= from) return true;
            back.Add(line);
            return back.Count >= MostBack;
        }, ct), ct);
        if (read is null) return null;
        if (back.Count == 0) return false;
        back.Reverse();
        var said = await tracker.AskAsync((t, _) => Task.FromResult(t.Hear([.. back])), ct, HearWait, kept: awaited);
        if (!said.Is(out var signs) || signs.Count > back.Count || !signs.All(Enum.IsDefined)) return null;
        return signs.Reverse().TakeWhile(s => s is not (TrackerSign.TrackingStarted or TrackerSign.OnGround or TrackerSign.Flying)).Contains(TrackerSign.ReportSending);
    }

    private static readonly string[] Written = ["yyyy-MM-dd HH:mm:ss.fff zzz", "yyyy-MM-dd HH:mm:ss zzz"];

    /// <summary>The time a line begins with. One without its offset from UTC is not known.</summary>
    private static DateTimeOffset? WrittenAt(string line) =>
        line.Split(' ', 4) is [var day, var time, var offset, _]
        && DateTimeOffset.TryParseExact($"{day} {time} {offset}", Written, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null;
}
