using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>
/// The phases in which wayPoint raises nothing: from lining up to 10,000 ft above the field, and from there down until the
/// runway is left. A level part of a low flight is none from 3,000 ft up.
/// </summary>
public static class CriticalPhase
{
    public const double HighFt = 10_000;
    /// <summary>After a rejected take-off, a go-around and an emergency.</summary>
    public static readonly TimeSpan After = TimeSpan.FromMinutes(5);
    /// <summary>The longest it is held on to while the stage, the height or the speed can't be read, or the sim is silent.</summary>
    public static readonly TimeSpan UnsureFor = TimeSpan.FromMinutes(5);

    /// <param name="fieldFt">Of the departure in the climb, of the destination in the descent. Not known: the height above the ground counts, which begins the quiet no later.</param>
    /// <param name="part">Of the ground; null where none is told.</param>
    /// <param name="runwayLeft">After the landing.</param>
    /// <param name="levelsOff">Level on the way up for minutes.</param>
    /// <returns>Null when it can't be told.</returns>
    public static bool? Holds(FlightStage? stage, SimSample? sample, double? fieldFt, StageRules rules,
        GroundPart? part = null, bool runwayLeft = false, bool levelsOff = false)
    {
        if (sample is null) return false;
        if (sample.Slew == true) return stage is FlightStage.Prepare or FlightStage.OnStand ? false : null;
        if (sample.OnGround == true) return OnGround(stage, sample.GroundSpeedKt, rules, part, runwayLeft);
        if (stage == FlightStage.Approach) return true;

        var above = sample.HeightAboveGroundFt;
        var height = stage is FlightStage.Climb or FlightStage.Descent && sample.AltitudeFt is { } altitude && fieldFt is { } field ? altitude - field : above ?? sample.AltitudeFt;
        if (above < rules.ApproachHeightFt || height < rules.ApproachHeightFt) return true;
        if (height >= HighFt) return false;
        return stage switch
        {
            FlightStage.Cruise => above is null ? null : false,
            FlightStage.Climb when levelsOff => false,
            FlightStage.Climb => height is null ? null : true,
            // Its end is the landing: no height is needed to be sure that it ends.
            FlightStage.Descent => true,
            _ => null,
        };
    }

    private static bool? OnGround(FlightStage? stage, double? speed, StageRules rules, GroundPart? part, bool runwayLeft) => stage switch
    {
        FlightStage.Approach => true,
        FlightStage.Prepare or FlightStage.OnStand => speed >= rules.TakeOffRollKt,
        FlightStage.TaxiIn when runwayLeft && part != GroundPart.TakeOffRoll => false,
        _ when speed is null => null,
        FlightStage.TaxiIn => true,
        // Landed with no way down told: until the taxi in is told it stays as it was, and only for a while.
        FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent => speed >= rules.TakeOffRollKt ? true : null,
        _ when part is GroundPart.LinedUp or GroundPart.TakeOffRoll => true,
        _ => speed >= rules.TakeOffRollKt,
    };
}
