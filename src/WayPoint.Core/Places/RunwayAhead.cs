using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Places;

/// <summary>The runway the take-off begins on, as read from the airport's map: ahead of the taxi near its beginning, then the one the aircraft is on. For the eye only, no stage reads it.</summary>
public static class RunwayAhead
{
    /// <summary>In metres from the centreline: nearer than most parallel taxiways, so that only the way in counts.</summary>
    private const double NearM = 180;
    /// <summary>In metres before and behind the runway's beginning, where the heading has to lead. Farther on it may be an intersection, or only a crossing.</summary>
    private const double BeforeM = 60, BehindM = 150;
    /// <summary>Another runway that begins so near ahead may be the one: then neither is named.</summary>
    private const double OtherM = 600, OtherDeg = 45;
    private const double TowardDeg = 30;
    /// <summary>What is named stays within wider limits, so that no turn or wavering on the way in takes it away.</summary>
    private const double KeptM = 250, KeptBeforeM = 150, KeptBehindM = 300, KeptTowardDeg = 5, EntersDeg = 120;
    /// <summary>A take-off may roll so far before it is told as one; a longer way along the runway leads to its other end.</summary>
    private const double AlongM = 600, AlongDeg = 20;

    /// <param name="airport">Where the flight leaves from; null while that is not known.</param>
    /// <param name="now">The place read now; null, not read.</param>
    public static PlaceHold Next(PlaceHold was, DateTimeOffset at, GroundState? ground, IReadOnlyList<AirportMap> maps, string? airport, Place? now, SimSample sample)
    {
        if (ground is not { Stage: FlightStage.TaxiOut, Now.Part: var part }) return PlaceHold.Empty;
        if (part is GroundPart.LinedUp or GroundPart.TakeOffRoll)
            return now is null ? was : now is { Kind: PlaceKind.Runway, Name: not null } && (airport is null || now.Airport == airport)
                && (part == GroundPart.TakeOffRoll || InFirstHalf(maps, now, sample)) ? PlaceHold.Of(at, now) : PlaceHold.Empty;
        // In the line of a rejected take-off the runway is behind the aircraft, not ahead.
        if (part != GroundPart.TaxiOut || ground.InLine || now is null or { Kind: PlaceKind.Stand }
            || sample is not { Latitude: { } lat, Longitude: { } lon, HeadingTrueDeg: { } heading }) return PlaceHold.Empty;
        var ends = Ends(maps, airport, lat, lon, heading).ToList();
        if (was.Shown is { } shown) return ends.Any(e => e.Place == shown && e.Stays) ? PlaceHold.Of(at, shown) : PlaceHold.Empty;
        return now.Kind != PlaceKind.Runway && ends.Where(e => e.LeadsIn).ToList() is [var end] && !ends.Any(e => e.Runway != end.Runway && e.IsAhead)
            && end.Place.Name is not null ? was.Next(at, end.Place) : PlaceHold.Empty;
    }

    /// <summary>With more of it behind, the aircraft may be rolling back to where the take-off begins: its heading then names the wrong end.</summary>
    private static bool InFirstHalf(IReadOnlyList<AirportMap> maps, Place on, SimSample sample) => sample is { Latitude: { } lat, Longitude: { } lon, HeadingTrueDeg: { } heading }
        && Ends(maps, on.Airport, lat, lon, heading).Any(e => e.Place == on && e.InFirstHalf);

    private static IEnumerable<End> Ends(IReadOnlyList<AirportMap> maps, string? airport, double lat, double lon, double heading) => maps.Where(m => airport is null || m.Ident == airport)
        .SelectMany(m => m.Runways.SelectMany(r => new[] { new End(m, r, true, lat, lon, heading), new End(m, r, false, lat, lon, heading) }));

    /// <summary>One end of a runway, seen from the aircraft.</summary>
    private readonly struct End
    {
        private readonly double _along, _right, _off;
        public AirportRunway Runway { get; }
        public Place Place { get; }

        public End(AirportMap map, AirportRunway runway, bool first, double lat, double lon, double heading)
        {
            var deg = first ? runway.HeadingDeg : (runway.HeadingDeg + 180) % 360;
            (Runway, Place) = (runway, new(PlaceKind.Runway, PlaceName.Runway(first ? runway.First : runway.Second), map.Ident, deg));
            (_along, _right) = PlaceFinder.FromEnd(runway, first, lat, lon);
            _off = Geo.TurnDeg(deg, heading);
        }

        /// <summary>Of each metre on the heading, the part that leads to the centreline; less than 0 leads away.</summary>
        private double Toward => -Math.Sign(_right) * Sin(_off);

        public bool LeadsIn => Math.Abs(_right) <= NearM && Toward >= Sin(TowardDeg)
            && _along + Math.Abs(_right) / Toward * Sin(90 - _off) is >= -BeforeM and <= BehindM;

        public bool InFirstHalf => _along < Runway.LengthM / 2;

        public bool IsAhead => Math.Sqrt(_along * _along + _right * _right) is var far && far <= OtherM && -(_along * Sin(90 - _off) + _right * Sin(_off)) >= far * Sin(90 - OtherDeg);

        public bool Stays => _along >= -KeptBeforeM && (Math.Abs(_right) <= Runway.WidthM / 2
            ? (Math.Abs(_off) <= AlongDeg && _along <= AlongM) || (Math.Abs(_off) <= EntersDeg && _along <= KeptBehindM)
            : Math.Abs(_right) <= KeptM && Toward >= Sin(KeptTowardDeg) && _along <= KeptBehindM);

        private static double Sin(double deg) => Math.Sin(deg * Math.PI / 180);
    }
}
