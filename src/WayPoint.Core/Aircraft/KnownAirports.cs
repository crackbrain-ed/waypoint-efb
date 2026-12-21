using System.Text.RegularExpressions;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Aircraft;

/// <summary>
/// Where the airports are that wayPoint has met in stored plans. The shipped file's airports are in the directory; a plan
/// places an airport the file lacks.
/// </summary>
public sealed partial class KnownAirports
{
    [GeneratedRegex(@"^[A-Z]{4}\z")]
    private static partial Regex Shape();

    /// <summary>The rule Start itself has for a code: a plan's airport can be any text.</summary>
    public static bool IsCode(string? icao) => icao is not null && Shape().IsMatch(icao);

    private readonly Dictionary<string, AirportSeen> _seen = [];

    /// <summary>One position per code, that of the plan made last, in whatever order they are added.</summary>
    public void Add(IEnumerable<AirportSeen> seen)
    {
        foreach (var a in seen)
            if (IsCode(a.Icao) && (!_seen.TryGetValue(a.Icao, out var held) || a.PlanMadeAt > held.PlanMadeAt))
                _seen[a.Icao] = a;
    }

    public (double Lat, double Lon)? PositionOf(string icao) =>
        _seen.TryGetValue(icao, out var a) ? (a.Lat, a.Lon) : null;

    /// <summary>The codes of the airports within the distance that counts as being at it.</summary>
    public IEnumerable<string> Near(double lat, double lon) =>
        _seen.Values.Where(a => Geo.DistanceNm(lat, lon, a.Lat, a.Lon) <= PlanFlow.AtOriginNm).Select(a => a.Icao);

    /// <summary>
    /// The airport within the distance that counts as being at it, when there is exactly one: two that near are not
    /// guessed between.
    /// </summary>
    public string? At(double lat, double lon) => Near(lat, lon).Take(2).ToList() is [var one] ? one : null;
}
