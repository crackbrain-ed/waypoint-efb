using WayPoint.Core.Recording;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Insights;

/// <summary>A stretch of a flight that was paused, flown off the network, or without contact with the sim.</summary>
/// <param name="Stage">The stage at its start; null when it can't be told.</param>
public sealed record Gap(GapKind Kind, FlightStage? Stage, DateTimeOffset From, DateTimeOffset To);

/// <param name="Total">All of them together; a moment in two of them counts once.</param>
/// <param name="OnlyLastAway">The flight is from before 1.0.14, which kept the last time away alone: there may have been others.</param>
public sealed record FlightGaps(IReadOnlyList<Gap> All, TimeSpan Total, bool OnlyLastAway);

/// <summary>What interrupted a flight. Pure.</summary>
public static class Gaps
{
    /// <summary>The stage at a moment; null where none was told yet.</summary>
    public static FlightStage? StageAt(IReadOnlyList<StageRow> stages, DateTimeOffset at) =>
        stages.Standing().LastOrDefault(s => (s.At ?? s.NoticedAt) <= at)?.Stage;

    /// <summary>Contact is lost: a stretch begins. One that is open already goes on, now under <paramref name="segment"/>.</summary>
    public static IReadOnlyList<GapRow> Lost(IReadOnlyList<GapRow> rows, DateTimeOffset at, FlightStage? stage, int segment)
    {
        var open = Open(rows);
        return open is null ? [.. rows, new(GapKind.NoContact, at, null, stage, segment)]
            : [.. rows.Select(r => ReferenceEquals(r, open) ? r with { Segment = segment } : r)];
    }

    /// <summary>Contact is back: the open stretch ends. One no longer than <paramref name="atLeast"/> is none.</summary>
    public static IReadOnlyList<GapRow> Back(IReadOnlyList<GapRow> rows, DateTimeOffset at, TimeSpan atLeast)
    {
        if (Open(rows) is not { } open) return rows;
        return at - open.From <= atLeast ? [.. rows.Where(r => !ReferenceEquals(r, open))]
            : [.. rows.Select(r => ReferenceEquals(r, open) ? r with { To = at } : r)];
    }

    public static GapRow? Open(IReadOnlyList<GapRow> rows) => rows.LastOrDefault(r => r is { Kind: GapKind.NoContact, To: null });

    /// <summary>The rows with the times away as the flight's state has them. What was kept of the stage stays.</summary>
    public static IReadOnlyList<GapRow> WithAways(IReadOnlyList<GapRow> rows, IReadOnlyList<NetworkClient.AwayStretch> aways, IReadOnlyList<StageRow> stages) =>
    [
        .. rows.Where(r => r.Kind != GapKind.Away),
        .. aways.Select(a => rows.FirstOrDefault(r => r.Kind == GapKind.Away && Same(r.From, a.From)) is { } kept
            ? kept with { To = a.To } : new GapRow(GapKind.Away, a.From, a.To, StageAt(stages, a.From), 0)),
    ];

    /// <summary>The file of the rows holds milliseconds, the flight's state more.</summary>
    private static bool Same(DateTimeOffset a, DateTimeOffset b) => a.ToUnixTimeMilliseconds() == b.ToUnixTimeMilliseconds();

    /// <summary>
    /// The rows of a flight split off another: those of its own segment since it began, and the loss of contact that ended it
    /// where it is still <paramref name="interrupted"/>.
    /// </summary>
    public static IReadOnlyList<GapRow> Split(IReadOnlyList<GapRow> rows, int segment, DateTimeOffset since, bool interrupted)
    {
        var own = rows.Where(r => r.Segment == segment && r.From >= since).Select(r => r with { Segment = 0 });
        var end = interrupted ? rows.FirstOrDefault(r => r.Kind == GapKind.NoContact && r.Segment > segment) : null;
        return end is null ? [.. own] : [.. own, end with { To = null, Segment = 1 }];
    }

    /// <param name="rows">The samples and events in seq order. Those under an open question are not the flight's yet.</param>
    /// <param name="since">When this book began to keep each stretch as a row; null when it does not. For a flight that began before, what
    /// has no row is told from its events and its state.</param>
    public static FlightGaps Of(StoredFlight flight, IReadOnlyList<TrackRow> rows, IReadOnlyList<EventRow> events, DateTimeOffset? since)
    {
        var track = rows.Where(r => r.Segment == 0).ToList();
        var told = events.Where(e => e.Segment == 0).ToList();
        var stages = flight.Stages.Where(s => s.Segment == 0).ToList();
        var kept = flight.Gaps.Where(g => g.Segment == 0).ToList();
        // What is still open is told up to the last sample.
        var last = track.LastOrDefault()?.At ?? flight.EndedAt ?? flight.StartedAt;
        var old = since is not { } from || flight.StartedAt < from;

        var lost = kept.Where(g => g.Kind == GapKind.NoContact).Select(g => new Gap(g.Kind, g.Stage, g.From, g.To ?? last)).ToList();
        if (old) lost.AddRange(Noted(flight, track, told, stages).Where(n => n.To - n.From > Silence && !lost.Any(g => g.From < n.To && n.From < g.To)).ToList());
        var pauses = Pauses(track, told, [.. lost.Select(g => g.From), .. told.Where(e => e.Kind == EventKind.Interrupted).Select(e => e.At)], last)
            .Select(p => new Gap(GapKind.Paused, StageAt(stages, p.From), p.From, p.To)).ToList();
        var aways = kept.Where(g => g.Kind == GapKind.Away).Select(g => new Gap(g.Kind, g.Stage, g.From, g.To ?? last)).ToList();
        var lastAlone = false;
        if (old)
        {
            aways.AddRange(flight.State.Aways.Where(a => !aways.Any(g => Same(g.From, a.From))).Select(a => Away(a.From, a.To)).ToList());
            if (aways.Count == 0 && flight.State.Away is { GoneAt: { } gone } away)
            {
                aways.Add(Away(gone, away.BackAt ?? away.EndedAt));
                lastAlone = true;
            }
        }

        // The sim sends nothing while it is paused: that silence is the pause.
        lost.RemoveAll(g => Covered([.. pauses.Select(p => Cut(p, g))]) is var paused && paused > TimeSpan.Zero && g.To - g.From - paused <= Silence);
        var all = lost.Concat(pauses).Concat(aways).Where(g => g.To > g.From).OrderBy(g => g.From).ToList();
        return new(all, Covered(all), lastAlone);

        // An answer that ends the flight can come long after it.
        Gap Away(DateTimeOffset began, DateTimeOffset? to)
        {
            var end = to ?? last;
            return new(GapKind.Away, StageAt(stages, began), began, flight.EndedAt is { } ended && end > ended ? ended : end);
        }
    }

    /// <summary>As long a silence as is noted as one, and no contact at all.</summary>
    private static readonly TimeSpan Silence = new Session.SessionRules().NoDataAfter;

    /// <summary>
    /// Lost contact as the events have it: each silence, and from an interruption to the next sample. A load is noted as both, so
    /// what overlaps is one.
    /// </summary>
    private static List<Gap> Noted(StoredFlight flight, IReadOnlyList<TrackRow> track, IReadOnlyList<EventRow> events, IReadOnlyList<StageRow> stages)
    {
        List<(DateTimeOffset From, DateTimeOffset To)> found = [];
        DateTimeOffset? silent = null;
        foreach (var e in events)
        {
            if (e.Kind == EventKind.SilentFrom) silent = e.At;
            else if (e.Kind == EventKind.SilentTo && silent is { } from)
            {
                Add(from, e.At);
                silent = null;
            }
            // Without a sample after it, it is the end of the flight.
            else if (e.Kind == EventKind.Interrupted && track.FirstOrDefault(r => r.At > e.At) is { } next) Add(e.At, next.At);
        }
        List<Gap> gaps = [];
        foreach (var (from, to) in found.OrderBy(f => f.From))
            if (gaps is [.., var before] && from <= before.To) gaps[^1] = before with { To = to > before.To ? to : before.To };
            else gaps.Add(new(GapKind.NoContact, StageAt(stages, from), from, to));
        return gaps;

        // A silence can have begun before the flight did.
        void Add(DateTimeOffset from, DateTimeOffset to)
        {
            if (from >= flight.StartedAt) found.Add((from, to));
        }
    }

    /// <summary>A pause nobody saw end lasts until contact is lost, or until the aircraft is seen unpaused.</summary>
    private static IEnumerable<(DateTimeOffset From, DateTimeOffset To)> Pauses(
        IReadOnlyList<TrackRow> track, IReadOnlyList<EventRow> events, IReadOnlyList<DateTimeOffset> losses, DateTimeOffset last)
    {
        DateTimeOffset? Loss(DateTimeOffset on) => losses.Where(l => l >= on).Select(l => (DateTimeOffset?)l).Min();
        DateTimeOffset? open = null;
        foreach (var e in events)
        {
            if (e.Kind == EventKind.PauseOn)
            {
                // Paused again without an end: it is another pause where contact was lost in between.
                if (open is { } before)
                {
                    if (Loss(before) is not { } loss || loss > e.At) continue;
                    yield return (before, loss);
                }
                open = e.At;
            }
            else if (e.Kind == EventKind.PauseOff && open is { } from)
            {
                yield return (from, e.At);
                open = null;
            }
        }
        if (open is { } on)
            yield return (on, new[] { Loss(on), track.FirstOrDefault(r => r.At > on && !r.Paused)?.At }.Min() ?? last);
    }

    private static Gap Cut(Gap gap, Gap to) => gap with
    {
        From = gap.From > to.From ? gap.From : to.From, To = gap.To < to.To ? gap.To : to.To,
    };

    /// <summary>The time covered by any of them.</summary>
    private static TimeSpan Covered(IReadOnlyList<Gap> gaps)
    {
        var (sum, until) = (TimeSpan.Zero, DateTimeOffset.MinValue);
        foreach (var gap in gaps.Where(g => g.To > g.From).OrderBy(g => g.From))
        {
            var from = gap.From > until ? gap.From : until;
            if (gap.To <= from) continue;
            sum += gap.To - from;
            until = gap.To;
        }
        return sum;
    }
}
