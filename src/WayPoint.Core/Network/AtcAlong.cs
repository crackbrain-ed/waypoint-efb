using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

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
    /// <summary>The longest name that is kept.</summary>
    public const int LongestText = 40;
    /// <summary>Under this height above the ground a tower nearby counts as online where the aircraft is. Placeholder value.</summary>
    public const double LowFt = 5000;
    /// <summary>The airports this near say which part of the world it is, by the first letters of their codes.</summary>
    public const double RegionNm = 60;
    /// <summary>How the codes begin where they share one letter only.</summary>
    private const string OneLetter = "KCY";
    private const int LongestPrefix = 8;
    /// <summary>What the callsign of a position ends with.</summary>
    private static readonly string[] Suffixes = ["CTR", "FSS", "APP", "DEP", "TWR", "GND", "DEL"];
    /// <summary>Longer than this without a look, and nothing is known of the time between.</summary>
    public static readonly TimeSpan Silence = 4 * NetworkPace.Round;

    /// <summary>What one look shows, each as a row that begins now: the positions, or else one row that says none was seen or not known.</summary>
    /// <param name="online">The ATC of the feed; null while that can't be read.</param>
    /// <param name="areas">Where the network has sectors at all: outside them, or where they are not known, nobody can be said to be missing.</param>
    /// <param name="at">Where the aircraft is, or null.</param>
    /// <param name="low">On the ground, under <see cref="LowFt"/>, or at a height that can't be told.</param>
    /// <param name="near">Of the departure, the destination and the place it landed at, those the aircraft is near.</param>
    /// <param name="codes">Of the airports in this part of the world: a tower whose place is not known may be here only when its code fits one of them (<see cref="SamePart"/>).</param>
    /// <param name="airportAt">As <see cref="AtcAhead"/> takes it.</param>
    public static IReadOnlyList<AtcSpanRow> Seen(IReadOnlyList<Station>? online, IReadOnlyList<Outline> areas, (double Lat, double Lon)? at, bool low, IReadOnlyList<string> near, IReadOnlyList<string> codes,
        Func<string, (double Lat, double Lon)?>? airportAt, DateTimeOffset now)
    {
        if (online is null || at is not { } a) return [Free(AtcKind.Unknown, now)];
        var there = online.Where(s => s.Kind != StationKind.Tower && s.Holds(a.Lat, a.Lon)).Select(s => (Station: s, AtAirport: false))
            .Concat(online.Where(s => s is { Kind: StationKind.Tower, Airport: { } own } && near.Contains(own, StringComparer.OrdinalIgnoreCase))
                .Select(s => (Station: s, AtAirport: true))).ToList();
        if (there.Count > 0)
        {
            var rows = there.OrderBy(t => t.Station.Kind).Select(t => new AtcSpanRow(KindOf(t.Station.Kind), CallsignOf(t.Station), NameOf(t.Station), t.AtAirport, now, null))
                .Where(r => r.Callsign is not null).DistinctBy(r => r.Callsign).ToList();
            // Somebody is online whose callsign is not kept: that is not "none seen".
            return rows.Count > 0 ? rows : [Free(AtcKind.Unknown, now)];
        }
        // As the spans of the route ahead have it, and also off the route, at its end and without one.
        var none = areas.Any(o => o.Holds(a.Lat, a.Lon)) && !UnplacedStation.Of(online, airportAt).Any(s => s.Nowhere || s.MayCover(a.Lat, a.Lon))
            && !(low && online.Any(TowerHere));
        return [Free(none ? AtcKind.NoneSeen : AtcKind.Unknown, now)];

        // One of another airport is not kept, but where it may be close it can't be said that nobody was online either.
        bool TowerHere(Station s) => s.Kind == StationKind.Tower && ((s.Airport is { } icao ? airportAt?.Invoke(icao) : null) is { } p
            ? Geo.DistanceNm(p.Lat, p.Lon, a.Lat, a.Lon) <= AtcSpans.AtAirportNm
            : (s.Airport ?? s.Prefix) is not { } code || codes.Any(c => SamePart(code.ToUpperInvariant(), c)));
    }

    /// <summary>
    /// Whether an airport of this code may be in the part of the world of that one. Towers of the United States and Canada are often named
    /// by three letters, which say nothing more of where they are. In the United States, Canada and Australia the codes share one letter
    /// only, elsewhere two.
    /// </summary>
    internal static bool SamePart(string code, string around) => code.Length < 2 || (code.Length == 3 ? Airports.AirportDirectory.NamedByThree(around)
        : around.StartsWith(code.Length == 4 && OneLetter.Contains(code[0]) ? code[..1] : code[..2], StringComparison.Ordinal));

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
    public static double? Share(IReadOnlyList<AtcSpanRow> rows) => Times(rows) is var (online, known) && known > TimeSpan.Zero ? online / known : null;

    /// <summary>How long a position was online, and how long it is known whether one was.</summary>
    public static (TimeSpan Online, TimeSpan Known) Times(IReadOnlyList<AtcSpanRow> rows)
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
        return (online, none + online);
    }

    /// <summary>
    /// The position's callsign without its middle part: a controller may choose that freely, and could write a name there. So XEXX_N_CTR
    /// is XEXX_CTR. Null when it does not begin with the station's own code and end as a position's does.
    /// </summary>
    internal static string? CallsignOf(Station station)
    {
        var parts = station.Callsign.Split('_');
        var (code, suffix) = (parts[0], parts[^1]);
        return parts.Length > 1 && code == station.Prefix && code.Length is > 1 and <= LongestPrefix
            && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-') && Suffixes.Contains(suffix) ? $"{code}_{suffix}" : null;
    }

    /// <summary>
    /// The position's own name, from the network's data: the letters A to Z, figures, space, "_" and "-", and not too long. Null for any
    /// other: it is refused, not mended.
    /// </summary>
    internal static string? NameOf(Station station) =>
        station.Name is { Length: <= LongestText } name && !string.IsNullOrWhiteSpace(name) && name.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '_' or '-') ? name : null;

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
