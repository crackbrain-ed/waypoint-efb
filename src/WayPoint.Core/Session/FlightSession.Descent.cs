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
        // Nobody went away when the connection ended by itself.
        (_descentWatch ??= new(Alerts)).Look(Plan?.Picked?.RequestId, place?.TodMinutes, place?.TodAbout, _detector?.Stage,
            OffNetworkAway && AwayOf(flight) is { Unasked: false },
            CriticalPhase.Holds(_detector?.Stage, _sample, _departureAltitudeFt, _stageRules), now);
    }
}
