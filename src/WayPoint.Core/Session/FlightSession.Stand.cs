using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>Boarding and fuelling are done, told once at the stand.</summary>
public sealed partial class FlightSession
{
    private StandWatch? _standWatch;

    private void LookAtStand(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || Plan is not { } plan || LoadedSample(now) is not { } sample) return;
        (_standWatch ??= new(Alerts)).Look(flight.Id, plan.Ready(flight.Services, now), BeforeOffBlocks(flight) && !FlightPresence.Moves(sample), now);
    }
}
