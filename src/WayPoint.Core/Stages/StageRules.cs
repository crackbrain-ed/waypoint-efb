namespace WayPoint.Core.Stages;

/// <summary>Every threshold of the stage detector. Seconds are unpaused seconds.</summary>
public sealed record StageRules
{
    public double GapSeconds { get; init; } = 10;
    public double LongGapSeconds { get; init; } = 30 * 60;
    public double FlewIfMovedNm { get; init; } = 5;

    public double ParkedMaxKt { get; init; } = 1;
    public double TaxiMinKt { get; init; } = 2;
    public double PrepareConfirm { get; init; } = 3;
    public double TaxiOutConfirm { get; init; } = 5;
    public double ReturnedConfirm { get; init; } = 30;
    public double GroundFlipConfirm { get; init; } = 3;
    public double ApproachConfirm { get; init; } = 10;
    public double OnStandConfirm { get; init; } = 5;

    public double TrendSeconds { get; init; } = 30;
    public double InferTrendFpm { get; init; } = 500;
    public double StillTrendFpm { get; init; } = 100;
    public double LevelSeconds { get; init; } = 120;
    public double LevelRangeFt { get; init; } = 300;
    public double InferCruiseHeightFt { get; init; } = 10_000;
    /// <summary>From the climb the first level is the cruise this near to the planned one.</summary>
    public double PlannedLevelFt { get; init; } = 2_000;
    /// <summary>Steady this near to the planned level for the length of the trend, it is the cruise without waiting out <see cref="LevelSeconds"/>.</summary>
    public double SteadyLevelFt { get; init; } = 300;
    /// <summary>Without a plan: after so long in the air and so high above the departure.</summary>
    public double UnplannedCruiseSeconds { get; init; } = 10 * 60;
    public double UnplannedCruiseFt { get; init; } = 10_000;
    /// <summary>Held for so long, any level is the cruise of a short flight.</summary>
    public double LongLevelSeconds { get; init; } = 5 * 60;
    /// <summary>A first level no higher than this over the field and over the ground is no cruise, however long it is held.</summary>
    public double LowLevelFt { get; init; } = 1_000;
    public double CruiseToClimbFt { get; init; } = 4_000;
    public double DescentDropFt { get; init; } = 1_000;
    /// <summary>In cruise, from <see cref="NearDescentNm"/> before the planned top of descent on.</summary>
    public double NearDescentDropFt { get; init; } = 500;
    public double NearDescentNm { get; init; } = 5;
    /// <summary>How far under the highest level held a level still counts as cruise.</summary>
    public double CruiseBandFt { get; init; } = 4_000;
    /// <summary>The largest step climb whose lower level still counts as cruise.</summary>
    public double StepClimbFt { get; init; } = 8_000;
    /// <summary>Twice a normal descent: with more miles to go for each 1,000 ft a way down need not be the descent.</summary>
    public double FarNmPer1000Ft { get; init; } = 6;
    public double ApproachHeightFt { get; init; } = 3_000;
    /// <summary>A placeholder: the ground speed from which the take-off roll counts as a critical phase.</summary>
    public double TakeOffRollKt { get; init; } = 40;
    /// <summary>At or above this ground speed after the landing the aircraft rolls out, below it it taxis.</summary>
    public double RollOutKt { get; init; } = 40;

    /// <summary>Seconds a part must be shown by place and movement together.</summary>
    public double PlaceConfirm { get; init; } = 3;
    /// <summary>Ahead from this speed on it taxis; slower on its stand it only creeps.</summary>
    public double PlaceTaxiMinKt { get; init; } = 5;
    public double LinedUpMaxKt { get; init; } = 5;
    public double LinedUpMaxDeg { get; init; } = 10;
    /// <summary>On a runway a taxi holds up to 50 kt, and its speed wavers by one or two. From here on it is a roll however slowly it gains.</summary>
    public double RollSureKt { get; init; } = 52;
    /// <summary>From the aircraft's own idle to 100 %, the part from which on the thrust is a take-off's. A taxi needs about a fifth.</summary>
    public double TakeOffThrustShare { get; init; } = 0.5;
    /// <summary>Where no place is read a take-off roll gains so much each second of the sim, from <see cref="TakeOffRollKt"/> on and for so long.</summary>
    public double RollGainKt { get; init; } = 3;
    public double RollConfirm { get; init; } = 5;
    /// <summary>A take-off roll that falls under this speed without leaving the ground is rejected.</summary>
    public double RejectedMaxKt { get; init; } = 30;
    public double RejectedConfirm { get; init; } = 5;
    public double GoAroundGainFt { get; init; } = 1_000;
}
