using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Plans;

/// <summary>Whether the aircraft can still be taken to fly to the booked destination. A time of arrival there is told only while it can.</summary>
public sealed class HeadingWatch
{
    /// <summary>A flight back to where it began is never shorter than <see cref="NearNm"/> to this rule, and flies away from there first.</summary>
    private const double FarNm = 100, ShortFlightNm = 200, NearNm = 20, LowFt = 10_000, GrownNm = 50;
    private static readonly TimeSpan Grown = TimeSpan.FromMinutes(10), Between = TimeSpan.FromMinutes(1);

    private (DateTimeOffset At, double Nm)? _nearest, _last;

    /// <summary>Low and far from it, or farther from it for ten minutes on end.</summary>
    public bool NotThere { get; private set; }

    /// <param name="sample">Null while nothing is read: what was seen last still holds.</param>
    /// <param name="fieldFt">The height of the departure field; null when it is not known.</param>
    public void Look(PlanSummary? plan, SimSample? sample, FlightStage? stage, double? fieldFt, DateTimeOffset now)
    {
        if (plan is null || stage is not (FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach))
        {
            (_nearest, _last, NotThere) = (null, null, false);
            return;
        }
        if (sample is not { Latitude: { } lat, Longitude: { } lon } || plan.Destination is not { Lat: { } toLat, Lon: { } toLon }) return;
        var nm = Geo.DistanceNm(lat, lon, toLat, toLon);
        if (_last is not { } last || now - last.At >= Between)
        {
            if (_last is not { } before || nm < before.Nm) _nearest = (now, nm);
            _last = (now, nm);
        }
        var whole = plan.Origin is { Lat: { } fromLat, Lon: { } fromLon } ? Geo.DistanceNm(fromLat, fromLon, toLat, toLon) : ShortFlightNm;
        var low = stage == FlightStage.Approach || stage == FlightStage.Descent && sample.AltitudeFt < fieldFt + LowFt;
        NotThere = low && nm > (whole < ShortFlightNm ? Math.Max(whole / 2, NearNm) : FarNm)
            || whole >= NearNm && stage is FlightStage.Cruise or FlightStage.Descent && _nearest is { } nearest && now - nearest.At >= Grown && nm - nearest.Nm >= GrownNm;
    }
}
