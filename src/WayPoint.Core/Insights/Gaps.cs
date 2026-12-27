using WayPoint.Core.Recording;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Insights;

/// <summary>A stretch of a flight that was paused, flown off the network, or without contact with the sim.</summary>
/// <param name="Stage">The stage at its start; null when it can't be told.</param>
public sealed record Gap(GapKind Kind, FlightStage? Stage, DateTimeOffset From, DateTimeOffset To);

/// <param name="Total">All of them together; a moment in two of them counts once.</param>
/// <param name="OnlyLastAway">The flight began before each stretch was kept: of its times away the last alone is told, and no lost contact.</param>
public sealed record FlightGaps(IReadOnlyList<Gap> All, TimeSpan Total, bool OnlyLastAway);

/// <summary>What interrupted a flight. Pure.</summary>
public static class Gaps
{
    /// <summary>The stage at a moment; null where none was told yet.</summary>
    public static FlightStage? StageAt(IEnumerable<StageRow> stages, DateTimeOffset at) =>
        stages.LastOrDefault(s => (s.At ?? s.NoticedAt) <= at)?.Stage;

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
        .. aways.Select(a => rows.FirstOrDefault(r => r.Kind == GapKind.Away && r.From == a.From) is { } kept
            ? kept with { To = a.To } : new GapRow(GapKind.Away, a.From, a.To, StageAt(stages, a.From), 0)),
    ];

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
    /// <param name="since">When this book began to keep each stretch; null when it does not.</param>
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
        var pauses = Pauses(track, told, [.. lost.Select(g => g.From), .. told.Where(e => e.Kind == EventKind.Interrupted).Select(e => e.At)], last)
            .Select(p => new Gap(GapKind.Paused, StageAt(stages, p.From), p.From, p.To)).ToList();
        var aways = kept.Where(g => g.Kind == GapKind.Away).Select(g => new Gap(g.Kind, g.Stage, g.From, g.To ?? last)).ToList();
        if (old && aways.Count == 0 && LastAway(flight, stages, last) is { } away) aways.Add(away);

        // The sim sends nothing while it is paused: that silence is the pause.
        lost.RemoveAll(g => (g.To - g.From) - Covered([.. pauses.Select(p => Cut(p, g))]) <= Silence);
        var all = lost.Concat(pauses).Concat(aways).Where(g => g.To > g.From).OrderBy(g => g.From).ToList();
        return new(all, Covered(all), old);
    }

    /// <summary>As long a silence as is noted as one, and no contact at all.</summary>
    private static readonly TimeSpan Silence = new Session.SessionRules().NoDataAfter;

    private static Gap? LastAway(StoredFlight flight, IReadOnlyList<StageRow> stages, DateTimeOffset last)
    {
        var (from, to) = flight.State switch
        {
            { Aways: [.., var stretch] } => (stretch.From, stretch.To),
            { Away: { GoneAt: { } gone } away } => (gone, away.BackAt ?? away.EndedAt),
            _ => ((DateTimeOffset?)null, (DateTimeOffset?)null),
        };
        if (from is not { } began) return null;
        var end = to ?? last;
        return new(GapKind.Away, StageAt(stages, began), began, flight.EndedAt is { } ended && end > ended ? ended : end);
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
