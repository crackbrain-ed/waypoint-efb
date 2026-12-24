using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Network;

/// <summary>
/// A stretch of the route ahead, and what is known of the ATC there. Only likely: the outlines come with the network's
/// plugin and have no heights.
/// </summary>
/// <param name="Kind">
/// station; noneSeen, where an area is known and nobody was online in it by the last feed; unknown for everything else.
/// </param>
/// <param name="FromNm">Along the plan route, from the aircraft.</param>
/// <param name="Here">The aircraft itself is likely in it, not only the route beside it.</param>
/// <param name="Callsign">Of a station, as its name and its frequency.</param>
public sealed record AtcSpan(string Kind, double FromNm, double ToNm, bool Here, string? Callsign, string? Name, string? Frequency)
{
    public const string Station = "station", NoneSeen = "noneSeen", Unknown = "unknown";
}

/// <summary>
/// Cuts the route ahead into spans. The stretches without a station lie end to end between those with one; the stations' own
/// may overlap. Whether two that overlap differ in height can't be told, so none is left out for its height. Pure.
/// </summary>
internal sealed class AtcSpans
{
    /// <summary>A corner of an area that is shorter on the route can be missed.</summary>
    public const double StepNm = 1;
    /// <summary>A tower, ground or delivery online leaves the route so near its airport unknown: it has no outline. Placeholder value.</summary>
    public const double AtAirportNm = 10;
    /// <summary>So many points are looked at together: only the outlines around them are asked.</summary>
    private const int Together = 50;

    private readonly (double Lat, double Lon) _at;
    private readonly IReadOnlyList<Outline> _areas;
    private readonly List<Outline> _doubtful;
    private readonly List<(double Lat, double Lon)> _airports = [], _circles;
    /// <summary>A station is online that can't be placed at all: it may be anywhere.</summary>
    private readonly bool _nowhere;

    /// <param name="route">The points ahead, <see cref="StepNm"/> apart.</param>
    /// <param name="areas">Where the network has sectors at all, online or not.</param>
    public AtcSpans(IReadOnlyList<Station> stations, IReadOnlyList<UnplacedStation> unplaced, PlanSummary plan, IReadOnlyList<RoutePoint> route, (double Lat, double Lon) at, IReadOnlyList<Outline> areas)
    {
        (_at, _areas) = (at, areas);
        _nowhere = unplaced.Any(s => s.Nowhere);
        _circles = [.. unplaced.Select(s => s.Airport).OfType<(double, double)>()];
        _doubtful = [.. unplaced.Where(s => s.Airport is null).SelectMany(s => s.Station.Near).Distinct()];
        bool Online(string icao) => stations.Any(s => s.Kind == StationKind.Tower && icao.Equals(s.Airport, StringComparison.OrdinalIgnoreCase));
        if (Online(plan.Origin.Icao)) _airports.Add(plan.Origin is { Lat: { } oy, Lon: { } ox } ? (oy, ox) : (plan.Fixes[0].Lat, plan.Fixes[0].Lon));
        if (Online(plan.Destination.Icao)) _airports.Add((route[^1].Lat, route[^1].Lon));
        Spans = [.. Cut([.. stations.Where(s => s.Outlines.Count > 0)], route)];
    }

    /// <summary>In the order the aircraft meets them; of those that begin together the centres first.</summary>
    public IReadOnlyList<AtcSpan> Spans { get; }

    /// <summary>How often an outline was asked for a place, for the tests: the work of one look.</summary>
    public int Asked { get; private set; }

    private IEnumerable<AtcSpan> Cut(IReadOnlyList<Station> placed, IReadOnlyList<RoutePoint> route)
    {
        List<(AtcSpan Span, StationKind? Kind)> spans = [];
        Dictionary<Station, double> open = new(ReferenceEqualityComparer.Instance);
        // What the stretch without a station is that runs now, and from where.
        (string Kind, double From)? free = null;
        string? before = null;

        void Close(Station s, double to)
        {
            if (open.Remove(s, out var from) && to > from)
                spans.Add((new(AtcSpan.Station, from, to, from == 0 && Holds(s.Outlines, _at.Lat, _at.Lon), s.Callsign, s.Name, s.Frequency), s.Kind));
        }
        void Free(string? kind, double from)
        {
            if (free?.Kind == kind) return;
            if (free is { } was && from > was.From)
                spans.Add((new(was.Kind, was.From, from, was.From == 0 && KindAt(_at.Lat, _at.Lon, placed, _areas, _doubtful) == was.Kind, null, null, null), null));
            free = kind is null ? null : (kind, from);
        }

        for (var first = 0; first < route.Count; first += Together)
        {
            var some = route.Skip(first).Take(Together).ToList();
            var (west, south, east, north) = (some.Min(p => p.Lon), some.Min(p => p.Lat), some.Max(p => p.Lon), some.Max(p => p.Lat));
            bool Meets(Outline o) => o.Meets(west, south, east, north);
            var (stations, areas, doubtful) = (placed.Where(s => s.Outlines.Any(Meets)).ToList(), _areas.Where(Meets).ToList(), _doubtful.Where(Meets).ToList());
            for (var i = 0; i < some.Count; i++)
            {
                var (p, last) = (some[i], first + i == 0 ? 0 : route[first + i - 1].Nm);
                var here = stations.Where(s => Holds(s.Outlines, p.Lat, p.Lon)).ToList();
                // The step across a border is the station's: nobody is said to be missing where one may be.
                foreach (var s in here) open.TryAdd(s, last);
                foreach (var gone in open.Keys.Where(s => !here.Any(h => ReferenceEquals(h, s))).ToList()) Close(gone, p.Nm);
                var kind = here.Count > 0 ? AtcSpan.Station : KindAt(p.Lat, p.Lon, [], areas, doubtful);
                if (before is not null)
                    Free(before == AtcSpan.Station || kind == AtcSpan.Station ? null : before == kind ? kind : AtcSpan.Unknown, last);
                before = kind;
            }
        }
        foreach (var s in open.Keys.ToList()) Close(s, route[^1].Nm);
        Free(null, route[^1].Nm);
        return spans.OrderBy(s => s.Span.FromNm).ThenBy(s => s.Kind).ThenBy(s => s.Span.ToNm).ThenBy(s => s.Span.Callsign, StringComparer.Ordinal).Select(s => s.Span);
    }

    /// <summary>Every doubt is unknown.</summary>
    private string KindAt(double lat, double lon, IEnumerable<Station> stations, IEnumerable<Outline> areas, IEnumerable<Outline> doubtful) =>
        stations.Any(s => Holds(s.Outlines, lat, lon)) ? AtcSpan.Station
            : _nowhere || _airports.Any(a => Geo.DistanceNm(a.Lat, a.Lon, lat, lon) <= AtAirportNm)
                || _circles.Any(a => Geo.DistanceNm(a.Lat, a.Lon, lat, lon) <= UnplacedStation.AirportNm)
                || !Holds(areas, lat, lon) || Holds(doubtful, lat, lon) ? AtcSpan.Unknown : AtcSpan.NoneSeen;

    private bool Holds(IEnumerable<Outline> outlines, double lat, double lon)
    {
        foreach (var outline in outlines)
        {
            Asked++;
            if (outline.Holds(lat, lon)) return true;
        }
        return false;
    }
}
