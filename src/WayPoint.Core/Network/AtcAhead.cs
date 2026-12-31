using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Network;

/// <param name="DistanceNm">Along the plan route to where it enters the outline; null for a station the aircraft is likely in.</param>
/// <param name="AtArrival">The arrival airport's, which the page shows elsewhere.</param>
public sealed record AtcRow(string Callsign, string? Name, string Frequency, double? DistanceNm, double? Minutes, bool AtArrival);

/// <summary>The ATC online where the aircraft is and on the rest of the plan route. All of it only likely.</summary>
/// <param name="State">ok, none, or cantTell when what is ahead can't be told.</param>
/// <param name="HereKnown">False when not even <paramref name="Here"/> can be told.</param>
/// <param name="NearUnplaced">Online near the aircraft, without an outline to place them by.</param>
/// <param name="Spans">The route ahead from the aircraft to its end, cut by who is online there. Empty when that can't be told.</param>
public sealed record AtcAheadView(
    string State, string? Why, bool HereKnown, IReadOnlyList<AtcRow> Here, IReadOnlyList<AtcRow> Next, IReadOnlyList<string> NearUnplaced,
    IReadOnlyList<AtcSpan> Spans)
{
    public static AtcAheadView CantTell(string why) => new("cantTell", why, false, [], [], [], []);
    /// <param name="network">Its name.</param>
    public static AtcAheadView Unread(string network) => CantTell($"No connection to {network}.");
    public static AtcAheadView WithoutPlaces(string network) => CantTell($"The sectors of {network} are not known.");
}

/// <summary>One look at who is online, from where the aircraft is. Pure.</summary>
public sealed class AtcAhead
{
    private readonly IReadOnlyList<RoutePoint>? _route;
    private readonly PlanSummary? _plan;
    private readonly (double Lat, double Lon)? _at;
    private readonly double? _speedKt, _simRate;
    private readonly bool _beforeTakeOff, _descending;

    /// <param name="areas">Where the network has sectors at all. Without them a stretch with nobody online is unknown.</param>
    /// <param name="airportAt">Where an airport lies, by its ICAO code: an approach without an outline is near it.</param>
    public AtcAhead(IReadOnlyList<Station> stations, PlanSummary? plan, double? lat, double? lon, double? groundSpeedKt, bool beforeTakeOff,
        IReadOnlyList<Outline>? areas = null, Func<string, (double Lat, double Lon)?>? airportAt = null, double? simRate = null, bool descending = false)
    {
        (_plan, _speedKt, _simRate, _beforeTakeOff, _descending, Stations) = (plan, groundSpeedKt, simRate, beforeTakeOff, descending, stations);
        if (lat is not { } y || lon is not { } x)
        {
            View = AtcAheadView.CantTell(PlanRoute.NoPosition);
            return;
        }
        _at = (y, x);
        var rest = plan is null ? new CantTellPlace(PlanRoute.NoRoute) : PlanRoute.Remaining(plan, y, x);
        _route = rest as IReadOnlyList<RoutePoint>;
        AtcRow Row(Station s, double? nm) => new(s.Callsign, s.Name, s.Frequency, nm, nm is { } d ? Minutes(d) : null,
            plan is not null && plan.Destination.Icao.Equals(s.Prefix, StringComparison.OrdinalIgnoreCase));
        // Centres first: without heights, an approach below counts as here too.
        var here = stations.Where(s => s.Holds(y, x)).OrderBy(s => s.Kind).Select(s => Row(s, null)).ToList();
        var next = stations.Where(s => !s.Holds(y, x)).Select(s => (Station: s, Nm: Entry(s))).Where(e => e.Nm is not null)
            .OrderBy(e => e.Nm).Select(e => Row(e.Station, e.Nm)).ToList();
        var lost = UnplacedStation.Of(stations, airportAt);
        var spans = plan is not null && PlanRoute.Remaining(plan, y, x, AtcSpans.StepNm) is IReadOnlyList<RoutePoint> close
            ? new AtcSpans(stations, lost, plan, close, (y, x), areas ?? []) : null;
        Asked = spans?.Asked ?? 0;
        View = new(
            _route is null ? "cantTell" : here.Count + next.Count == 0 ? "none" : "ok",
            (rest as CantTellPlace)?.CantTell switch
            {
                PlanRoute.NoRoute => "The plan has no route to place you on.",
                PlanRoute.OffRoute => "You are more than 50 NM from the planned route.",
                var why => why,
            },
            true, here, next, [.. lost.Where(s => s.ToldAt(y, x)).Select(s => s.Station.Callsign)], spans?.Spans ?? []);
    }

    public AtcAheadView View { get; }
    public IReadOnlyList<Station> Stations { get; }
    /// <summary>How often the spans asked an outline for a place.</summary>
    internal int Asked { get; }

    private double? Minutes(double nm) => _beforeTakeOff || _plan is null ? PlanRoute.Minutes(nm, _speedKt, _simRate)
        : PlanRoute.MinutesAhead(_plan, _at?.Lat, _at?.Lon, nm, _speedKt, _simRate, _descending);

    private double? Entry(Station station)
    {
        if (_route is null || station.Outlines.Count == 0) return null;
        foreach (var p in _route)
            if (station.Holds(p.Lat, p.Lon)) return p.Nm;
        return null;
    }

    /// <summary>What a station is to this flight, in the words of its alert; null when it is of no interest.</summary>
    public (string Place, string? When, bool There)? Concerns(Station station)
    {
        if (station.Airport is { } airport && _plan is { } plan)
        {
            bool Is(string? icao) => icao is { Length: > 0 } && airport.Equals(icao, StringComparison.OrdinalIgnoreCase);
            var role = _beforeTakeOff && Is(plan.Origin.Icao) ? "departure" : Is(plan.Destination.Icao) ? "destination"
                : Is(plan.Alternate) ? "alternate" : null;
            if (role is not null) return ($"at {airport}, your {role}", null, Is(plan.Destination.Icao) || Is(plan.Alternate));
        }
        if (_route is null || Entry(station) is not { } nm) return null;
        return ("on your route", station.Holds(_at!.Value.Lat, _at.Value.Lon) ? "you are likely in it"
            : Minutes(nm) is { } minutes ? $"likely in {Math.Round(minutes):0} min" : null, false);
    }
}
