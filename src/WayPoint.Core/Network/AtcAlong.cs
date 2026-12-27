using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Network;

/// <summary>
/// The ATC online where the aircraft was, kept with the flight from off blocks to the stand. Which outline the aircraft is in is
/// only likely: the outlines have no heights. Of a position only its callsign, its own name and its kind are kept, never who sat
/// there. Pure.
/// </summary>
public static class AtcAlong
{
    /// <summary>No flight has more rows: the last of so many is not known, to the end.</summary>
    public const int Most = 200;
    /// <summary>The longest callsign or name that is kept.</summary>
    public const int LongestText = 40;
    /// <summary>Longer than this without a look, and nothing is known of the time between.</summary>
    public static readonly TimeSpan Silence = 4 * NetworkPace.Round;

    /// <summary>What one look shows, each as a row that begins now: the positions, or else one row that says none was seen or not known.</summary>
    /// <param name="online">The ATC of the feed; null while that can't be read.</param>
    /// <param name="areas">Where the network has sectors at all: outside them, or where they are not known, nobody can be said to be missing.</param>
    /// <param name="at">Where the aircraft is, or null.</param>
    /// <param name="near">Of the departure and the destination, those the aircraft is near.</param>
    /// <param name="airportAt">As <see cref="AtcAhead"/> takes it.</param>
    public static IReadOnlyList<AtcSpanRow> Seen(IReadOnlyList<Station>? online, IReadOnlyList<Outline> areas, (double Lat, double Lon)? at, IReadOnlyList<string> near,
        Func<string, (double Lat, double Lon)?>? airportAt, DateTimeOffset now)
    {
        if (online is null || at is not { } a) return [Free(AtcKind.Unknown, now)];
        var there = online.Where(s => s.Kind != StationKind.Tower && s.Holds(a.Lat, a.Lon)).Select(s => (Station: s, AtAirport: false))
            .Concat(online.Where(s => s is { Kind: StationKind.Tower, Airport: { } own } && near.Contains(own, StringComparer.OrdinalIgnoreCase))
                .Select(s => (Station: s, AtAirport: true))).ToList();
        if (there.Count > 0)
        {
            var rows = there.Where(t => Kept(t.Station.Callsign) is not null).OrderBy(t => t.Station.Kind).DistinctBy(t => t.Station.Callsign)
                .Select(t => new AtcSpanRow(KindOf(t.Station.Kind), t.Station.Callsign, Kept(t.Station.Name), t.AtAirport, now, null)).ToList();
            // Somebody is online whose callsign is not kept: that is not "none seen".
            return rows.Count > 0 ? rows : [Free(AtcKind.Unknown, now)];
        }
        // As the spans of the route ahead have it, and also off the route, at its end and without one.
        var none = areas.Any(o => o.Holds(a.Lat, a.Lon)) && !UnplacedStation.Of(online, airportAt).Any(s => s.Nowhere || s.MayCover(a.Lat, a.Lon));
        return [Free(none ? AtcKind.NoneSeen : AtcKind.Unknown, now)];
    }

    /// <summary>The rows with this look. The same list when nothing changed, so that it is written only at a change.</summary>
    /// <param name="last">The look before; null when there was none since wayPoint was started.</param>
    public static IReadOnlyList<AtcSpanRow> Look(IReadOnlyList<AtcSpanRow> rows, IReadOnlyList<AtcSpanRow> seen, DateTimeOffset at, DateTimeOffset? last)
    {
        if (last is { } l && at - l > Silence) rows = Cut(rows, l);
        rows = Unwatched(rows, at);
        if (Full(rows)) return rows;
        List<AtcSpanRow> all = [.. rows.Select(r => r.To is null && !seen.Any(s => Same(s, r)) ? r with { To = at } : r).Where(r => r.To is null || r.To > r.From)];
        all.AddRange(seen.Where(s => !rows.Any(r => r.To is null && Same(s, r))));
        if (all.Count >= Most) return [.. Cut(rows, at), Free(AtcKind.Unknown, at)];
        return all.SequenceEqual(rows) ? rows : all;
    }

    /// <summary>The flight is over or was interrupted then: what was not looked at up to there is not known.</summary>
    public static IReadOnlyList<AtcSpanRow> End(IReadOnlyList<AtcSpanRow> rows, DateTimeOffset at, DateTimeOffset? last)
    {
        if (rows.Count == 0) return rows;
        if (last is not { } l || at - l > Silence) rows = Look(rows, [Free(AtcKind.Unknown, at)], at, last);
        return Cut(rows, at);
    }

    /// <summary>Nothing is known after this moment: what was open ends there.</summary>
    public static IReadOnlyList<AtcSpanRow> Cut(IReadOnlyList<AtcSpanRow> rows, DateTimeOffset at) =>
        rows.All(r => r.To <= at) ? rows : [.. rows.Where(r => r.From < at).Select(r => r.To <= at ? r : r with { To = at })];

    /// <summary>
    /// Of the time that is known, how much had a position online, from 0 to 1. Null when nothing is known: the flight is left out
    /// then. An open row has no length yet.
    /// </summary>
    public static double? Share(IReadOnlyList<AtcSpanRow> rows)
    {
        TimeSpan none = TimeSpan.Zero, online = TimeSpan.Zero;
        DateTimeOffset? until = null;
        foreach (var row in rows.OrderBy(r => r.From))
        {
            if (row.To is not { } to || row.Kind == AtcKind.Unknown) continue;
            if (row.Kind == AtcKind.NoneSeen) { none += to - row.From; continue; }
            // Two at once count once.
            var from = until > row.From ? until.Value : row.From;
            if (to <= from) continue;
            online += to - from;
            until = to;
        }
        return none + online > TimeSpan.Zero ? online / (none + online) : null;
    }

    /// <summary>A text of the feed: letters, figures, space, "_" and "-", and not too long. Null for any other: it is refused, not mended.</summary>
    internal static string? Kept(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= LongestText && text.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-') ? text : null;

    /// <summary>With nothing open there was a time without a look, a restart say: it is not known from the last row on.</summary>
    private static IReadOnlyList<AtcSpanRow> Unwatched(IReadOnlyList<AtcSpanRow> rows, DateTimeOffset at)
    {
        if (rows.Count == 0 || rows.Any(r => r.To is null)) return rows;
        var until = rows.Max(r => r.To!.Value);
        if (until >= at) return rows;
        return rows[^1] is { Kind: AtcKind.Unknown } unknown && unknown.To == until ? [.. rows.SkipLast(1), unknown with { To = null }]
            : [.. rows, Free(AtcKind.Unknown, until)];
    }

    private static bool Full(IReadOnlyList<AtcSpanRow> rows) => rows.Count >= Most;

    private static bool Same(AtcSpanRow a, AtcSpanRow b) => (a.Kind, a.Callsign, a.AtAirport) == (b.Kind, b.Callsign, b.AtAirport);

    private static AtcSpanRow Free(AtcKind kind, DateTimeOffset from) => new(kind, null, null, false, from, null);

    private static AtcKind KindOf(StationKind kind) => kind switch
    {
        StationKind.Centre => AtcKind.Centre, StationKind.Approach => AtcKind.Approach, _ => AtcKind.Tower,
    };
}
