using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>
/// The phases of product-spec 5.1 rule 8, in which wayPoint raises nothing: from the take-off roll to 3,000 ft above the
/// field, and below 3,000 ft on approach until the runway is left. The runway can't be seen, so taxi in counts to its end.
/// </summary>
public static class CriticalPhase
{
    public static readonly TimeSpan AfterRejected = TimeSpan.FromMinutes(5);

    public static bool Holds(FlightStage? stage, SimSample? sample, double? departureAltitudeFt, StageRules rules)
    {
        if (stage is FlightStage.Approach or FlightStage.TaxiIn) return true;
        if (sample is null) return false;
        if (sample.OnGround == true) return sample.GroundSpeedKt is not { } speed || speed >= rules.TakeOffRollKt;
        // Airborne or can't tell where the aircraft is: height can't be told, so the quiet side.
        var height = sample.HeightAboveGroundFt;
        if (stage == FlightStage.Climb && sample.AltitudeFt is { } altitude && departureAltitudeFt is { } field)
            height = height is { } agl ? Math.Min(agl, altitude - field) : altitude - field;
        return height is not { } h || h < rules.ApproachHeightFt;
    }
}
