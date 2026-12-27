namespace WayPoint.Core.Insights;

/// <summary>
/// "draft 3": every number of the scores and notes, in one place. Those marked S are from the specification's 8.5,
/// those marked D were added here for the owner to settle. Metrics read the gate window, the lowest height, the
/// go-around climb and the wind coverage too: changing one of those needs a new <see cref="FlightMetrics.Method"/>.
/// </summary>
public sealed record ScoreDraft
{
    public static ScoreDraft Current { get; } = new();

    public string Name { get; init; } = "draft 3";

    // Landing weights (S).
    public double StableWeight { get; init; } = 35;
    public double TouchdownWeight { get; init; } = 25;
    public double AttitudeWeight { get; init; } = 15;
    public double AimingWeight { get; init; } = 15;
    public double CentrelineWeight { get; init; } = 10;

    // Flight weights (S).
    public double PlanWeight { get; init; } = 40;
    public double AirTimeWeight { get; init; } = 30;
    public double OnTimeWeight { get; init; } = 15;
    public double FuelWeight { get; init; } = 15;

    /// <summary>The healthy band of the touchdown rate, ft/min (S).</summary>
    public double BandFromFpm { get; init; } = 100;
    public double BandToFpm { get; init; } = 300;
    /// <summary>Earlier flights on the type before a score (S).</summary>
    public int FlightsBeforeScore { get; init; } = 3;

    /// <summary>Speed steady at a gate: its change and its spread at most, kt (D).</summary>
    public double SpeedChangeKt { get; init; } = 5;
    public double SpeedSpreadKt { get; init; } = 10;
    /// <summary>Sink rate at most, and its spread, ft/min (D).</summary>
    public double SinkFpm { get; init; } = 1000;
    public double SinkSpreadFpm { get; init; } = 400;
    /// <summary>Both needles within this share of their full travel (D).</summary>
    public double NeedleShare { get; init; } = 0.5;
    /// <summary>A gate's window, the shortest one, and the height it is cut at (D).</summary>
    public double GateWindowSeconds { get; init; } = 30;
    public double GateShortestSeconds { get; init; } = 15;
    public double GateFloorFt { get; init; } = 100;
    /// <summary>A climb that ends an earlier approach, ft (D).</summary>
    public double GoAroundClimbFt { get; init; } = 300;

    /// <summary>A landing without a G is judged by its rate. Outside the band its points fall evenly to zero over this, on both sides (D).</summary>
    public double RateFalloffFpm { get; init; } = 300;
    /// <summary>Pitch and bank limits, half of the part each (D). The G limits are in <see cref="Touchdown"/>.</summary>
    public double PitchMinDeg { get; init; } = 0;
    public double PitchMaxDeg { get; init; } = 10;
    public double BankMaxDeg { get; init; } = 5;

    /// <summary>
    /// Feet past the threshold: full between the second and the third, evenly down to none at the first and the last (D). A place that
    /// is only "about" widens each limit by its own error: <see cref="RunwayMatch.AboutAlongFt"/>.
    /// </summary>
    public double AimingNoneFromFt { get; init; } = 500;
    public double AimingFullFromFt { get; init; } = 1000;
    public double AimingFullToFt { get; init; } = 2000;
    public double AimingNoneToFt { get; init; } = 3500;
    /// <summary>Feet off the centreline: full within, none from; widened by <see cref="RunwayMatch.AboutAcrossFt"/> in the same way (D).</summary>
    public double CentrelineFullFt { get; init; } = 15;
    public double CentrelineNoneFt { get; init; } = 60;

    /// <summary>Flew the plan: climb, descent and level a third each; this many must be tellable (D).</summary>
    public int PlanThirdsNeeded { get; init; } = 2;
    /// <summary>A top loses this share of its third per whole minute from the plan (D).</summary>
    public double TopLossPerMinute { get; init; } = 0.15;
    /// <summary>A level is as planned within this; beyond it loses the share per 1,000 ft begun (D).</summary>
    public double LevelAsPlannedFt { get; init; } = 500;
    public double LevelLossPer1000Ft { get; init; } = 0.15;

    /// <summary>Air time: full within this share or these minutes, whichever is more; zero at the share below (D).</summary>
    public double AirTimeFullShare { get; init; } = 0.05;
    public double AirTimeFullMinutes { get; init; } = 2;
    public double AirTimeZeroShare { get; init; } = 0.25;
    /// <summary>On time: full within, zero at, in minutes; off and on blocks half each (D).</summary>
    public double OnTimeFullMinutes { get; init; } = 15;
    public double OnTimeZeroMinutes { get; init; } = 60;
    /// <summary>The share of each air time that must have wind (D).</summary>
    public double WindCoverage { get; init; } = 0.8;

    /// <summary>"Top of descent late" is noted from this many whole minutes (D).</summary>
    public int LateDescentMinutes { get; init; } = 3;
    /// <summary>Flights, tonight's included, before words about a trend (S).</summary>
    public int TrendFlights { get; init; } = 5;
    /// <summary>Flights looked back on, tonight's included (D).</summary>
    public int LookBackFlights { get; init; } = 10;
}
