using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The plan's top of descent, told 5 minutes before it to a pilot who is there.</summary>
public sealed partial class FlightSession
{
    private DescentWatch? _descentWatch;

    private RoutePlace? PlaceOnRoute(DateTimeOffset now) => Plan?.Picked is { } plan && LoadedSample(now) is { } sample
        ? PlanRoute.Place(plan, sample.Latitude, sample.Longitude, sample.GroundSpeedKt, now) as RoutePlace : null;

    private void LookAtDescent(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight) return;
        var place = PlaceOnRoute(now);
        // The sim's speed is in its own time, which may run faster or slower than the pilot's. The minutes and the time told are the pilot's:
        // "about" is the real time in UTC, on the clock the pages count their own "about" from.
        var minutes = place?.TodMinutes / (_sample?.SimRate is > 0 and var rate ? rate : 1);
        // Nobody went away when the connection ended by itself.
        (_descentWatch ??= new(Alerts)).Look(Plan?.Picked?.RequestId, minutes, minutes is { } left ? now.AddMinutes(left) : null, _detector?.Stage,
            OffNetworkAway && AwayOf(flight) is { Unasked: false },
            CriticalPhase.Holds(_detector?.Stage, _sample, _departureAltitudeFt, _stageRules), now);
    }
}
