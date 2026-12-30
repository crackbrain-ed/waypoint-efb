using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>The plan's top of descent, told 5 minutes before it to a pilot who is there.</summary>
public sealed partial class FlightSession
{
    private DescentWatch? _descentWatch;
    private readonly HeadingWatch _heading = new();

    private bool GoesDown => _detector?.Stage is FlightStage.Descent or FlightStage.Approach;

    private RoutePlace? PlaceOnRoute(DateTimeOffset now) => Plan?.Picked is { } plan && LoadedSample(now) is { } sample ? PlaceOf(plan, sample, now) as RoutePlace : null;

    /// <summary>Without any time ahead while the aircraft can't be seen to fly to the booked destination.</summary>
    private object PlaceOf(PlanSummary plan, SimSample? sample, DateTimeOffset at)
    {
        var place = PlanRoute.Place(plan, sample?.Latitude, sample?.Longitude, sample?.GroundSpeedKt, at, sample?.SimRate, _figures?.TrackDeg, GoesDown);
        return place is RoutePlace there && _heading.NotThere ? there with { ToGoMinutes = null, LandingAbout = null, TodMinutes = null, TodAbout = null, TocMinutes = null, TocAbout = null } : place;
    }

    private void LookAtDescent(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight) return;
        _heading.Look(Plan?.Picked, LoadedSample(now), _detector?.Stage, _departureAltitudeFt, now);
        // "about" is the real time in UTC, on the clock the pages count their own "about" from.
        var minutes = PlaceOnRoute(now)?.TodMinutes;
        // Nobody went away when the connection ended by itself.
        (_descentWatch ??= new(Alerts)).Look(Plan?.Picked?.RequestId, minutes, minutes is { } left ? now.AddMinutes(left) : null, _detector?.Stage,
            OffNetworkAway && AwayOf(flight) is { Unasked: false },
            RaisesNothing(now), now);
    }
}
