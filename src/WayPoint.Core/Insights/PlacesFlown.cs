using WayPoint.Core.Aircraft;
using WayPoint.Core.Airports;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>What is known of the pilot's own flights when the next one is looked at.</summary>
/// <param name="Rows">Oldest first.</param>
/// <param name="ToCome">Completed flights the book has not read yet. Until it is 0 nothing is said of what is usual or longest ago.</param>
/// <param name="Unreadable">Completed flights whose rows can't be read.</param>
/// <param name="Unfinished">When each recorded flight began that moved and was never recorded to its end.</param>
/// <param name="Sessions">The sessions brought in, without those that are recorded flights.</param>
public sealed record OwnFlights(
    IReadOnlyList<BookRow> Rows, int ToCome, int Unreadable, IReadOnlyList<DateTimeOffset> Unfinished, IReadOnlyList<CountedSession> Sessions)
{
    /// <summary>The flights that can't be read and are not known to lie before that moment. Each row says only that one follows it.</summary>
    public int UnreadableSince(DateTimeOffset at) =>
        Math.Max(0, Unreadable - Rows.Zip(Rows.Skip(1)).Count(r => r.First.UnreadableAfter && r.Second.Flight.At <= at));
}

/// <summary>
/// Where flights began and ended, by the place and not only by the plan: a diverted flight ended where it landed, and an airport
/// known by two codes is one place.
/// </summary>
public sealed class PlacesFlown(AirportDirectory directory, KnownAirports airports)
{
    /// <summary>
    /// Two codes this near are one airport. The file has an airport under two codes at the same spot, and separate fields from about
    /// 0.2 nm apart. A plan places an old code the file lacks a little beside it.
    /// </summary>
    private const double SameInFileNm = 0.1, SameNm = 0.5;

    private readonly Dictionary<(double, double), string?> _at = [];
    private readonly Dictionary<string, (double Lat, double Lon)?> _placed = [];

    public bool Knows(string? code) => directory.Find(code) is not null;

    /// <summary>The shipped file has it, and not only a plan.</summary>
    internal bool InFile(string code) => directory.Find(code) is { Lat: not null, Lon: not null };

    /// <summary>Null: nobody knows where it is.</summary>
    public (double Lat, double Lon)? PositionOf(string code)
    {
        if (!_placed.TryGetValue(code, out var held))
            _placed[code] = held = directory.Find(code) is { Lat: { } lat, Lon: { } lon } && (lat, lon) != (0, 0) ? (lat, lon) : airports.PositionOf(code);
        return held;
    }

    public bool Same(string a, string b) => a == b || (PositionOf(a) is { } at && PositionOf(b) is { } there
        && Geo.DistanceNm(at.Lat, at.Lon, there.Lat, there.Lon) <= (InFile(a) && InFile(b) ? SameInFileNm : SameNm));

    /// <summary>The one airport a position is at. Null: none is near, or two are, which are not guessed between.</summary>
    public string? At(double lat, double lon, IEnumerable<string>? scanned = null)
    {
        if (_at.TryGetValue((lat, lon), out var held)) return held;
        var near = (scanned ?? directory.Near(lat, lon, PlanFlow.AtOriginNm).Concat(airports.Near(lat, lon))).Distinct()
            .OrderByDescending(InFile).ThenBy(c => c, StringComparer.Ordinal).ToList();
        return _at[(lat, lon)] = near.Count > 0 && near.All(c => Same(near[0], c)) ? near[0] : null;
    }

    /// <summary>Where it landed. Null: it was never seen to land, or it can't be told where that was.</summary>
    public string? EndOf(BookRow row) => row.Flight.Judged is { AirportBy: SaidBy.Pilot, Airport: { } said } ? said : !Landed(row) ? null
        : row.Flight.Judged is { } end && (end.Kind == EndKind.EndedAt || EndJudge.NotAsPlanned(end) is not null) ? end.Airport : Told(row.Flight.Destination, row.Flight.DestinationPlan, row.Flight.LastPlace);

    /// <summary>Where it began. Null: it can't be told.</summary>
    public string? StartOf(BookRow row) => Told(row.Flight.Departure, null, row.Flight.FromPlace);

    /// <summary>It may have landed there, and nobody can say. One that was cut off in the air may have landed anywhere.</summary>
    public bool MayHaveLandedAt(BookRow row, string code) => !Landed(row) || May(EndOf(row), row.Flight.LastPlace, code);

    public bool MayHaveStartedAt(BookRow row, string code) => May(StartOf(row), row.Flight.FromPlace, code);

    private static bool Landed(BookRow row) => row.Flight.Landed is not null || row.Flight.OnBlocks is not null;

    /// <summary>The code as planned or typed, unless the recording shows another place. With nothing to compare it is taken on trust.</summary>
    private string? Told(string? code, (double Lat, double Lon)? planned, TrackPlace? place)
    {
        if (code is not null && ((planned ?? PositionOf(code)) is not { } there || place is null
            || Geo.DistanceNm(place.Lat, place.Lon, there.Lat, there.Lon) <= InsightsRules.ArrivedNm)) return code;
        return place is null ? null : At(place.Lat, place.Lon);
    }

    private bool May(string? told, TrackPlace? place, string code)
    {
        // A code nobody can place may be another name of this airport.
        if (told is not null && (Same(told, code) || PositionOf(told) is not null)) return false;
        return place is null || PositionOf(code) is not { } there || Geo.DistanceNm(place.Lat, place.Lon, there.Lat, there.Lon) <= InsightsRules.ArrivedNm;
    }
}
