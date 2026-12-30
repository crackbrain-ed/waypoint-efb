namespace WayPoint.Core.Insights;

/// <summary>
/// The names of a flight's values that are counted over many flights. <see cref="FlightMetrics"/> does not work out
/// all of them yet. A flight without the value counts as one that can't be told.
/// </summary>
public static class MetricKeys
{
    /// <summary>
    /// Stands beside the rows a flight had before, with the method that could not work it out. Until the next method it is not tried
    /// again, and until then none of its values is told.
    /// </summary>
    public const string Failed = "failed";
    /// <summary>What a landing's word goes by.</summary>
    public static readonly string[] Touchdown = ["landing.rate", "landing.g"];
    /// <summary>What says how a flight went against the way to its planned destination.</summary>
    private static readonly HashSet<string> AgainstPlan = ["flight.airTimePlan", "flight.airTimeExpected", "flight.topOfClimbPlan", "flight.topOfDescentPlan", "flight.levelPlan", "flight.onBlocksLate"];

    /// <summary>The metrics as they may be told: a flight that didn't end as planned is not held against the plan. What is kept stays.</summary>
    public static IReadOnlyList<Metric> AsEnded(IReadOnlyList<Metric> metrics, Session.FlightEnd? end) => Session.EndJudge.NotAsPlanned(end) is null ? metrics
        : metrics.Select(m => AgainstPlan.Contains(m.Key) ? m with { Value = null, Confidence = Confidence.CantTell, Reason = Reasons.NotAsPlanned } : m).ToList();

    /// <summary>The start of the descent against the plan.</summary>
    public static readonly string[] Descent = ["flight.topOfDescent", "flight.topOfDescentPlan"];
    /// <summary>What a gate is judged by.</summary>
    public static readonly string[] Stable = Gate(1000), Stable500 = Gate(500);
    /// <summary>What a landing is scored by, but for its place on the runway.</summary>
    public static readonly string[] Score = [.. Touchdown, "landing.pitch", "landing.bank", .. Stable, .. Stable500];
    public static readonly string[] Place = [LandingPoint, LandingCentreline, LandingExact];

    internal static string[] Gate(int feet) => new[] { "speed", "speedChange", "speedSpread", "sink", "sinkSpread", "flapsOff", "gear", "glideSlope", "localiser" }
        .Select(n => $"gate{feet}.{n}").ToArray();

    /// <summary>The runway end landed on, as <see cref="RunwayMatch.Code"/> has it.</summary>
    public const string LandingRunway = "landing.runway";
    /// <summary>Feet past the threshold.</summary>
    public const string LandingPoint = "landing.point";
    /// <summary>Feet from the centreline, plus to the right of it.</summary>
    public const string LandingCentreline = "landing.centreline";
    /// <summary>The wind across the runway in knots, plus from the left, and along it, plus from ahead.</summary>
    public const string LandingCrosswind = "landing.crosswind", LandingHeadwind = "landing.headwind";
    /// <summary>1: the place is the sim's own. 0: it is worked out from the track, so it is "about".</summary>
    public const string LandingExact = "landing.exact";
    /// <summary>The sun over the horizon at the landing in degrees, from the sim's own time.</summary>
    public const string LandingSunHeight = "landing.sunHeight";
    /// <summary>The altimeter setting in hPa at 1,000 ft over the field, only where the aircraft was seen to pass it on.</summary>
    public const string GateAltimeter = "gate1000.altimeter";
    /// <summary>The indicated speed at the wheel contact, in knots.</summary>
    public const string LandingSpeed = "landing.speed";
    /// <summary>Minutes flown level on the way down: <see cref="LevelInDescent"/>.</summary>
    public const string DescentLevel = "descent.level";
    /// <summary>Storms at the landing and rough air on the way, 1 or 0: told or not, came or not. See <see cref="ToldAndMet"/>.</summary>
    public const string ToldStorm = "told.storm", MetStorm = "met.storm", ToldRough = "told.rough", MetRough = "met.rough";
    /// <summary>
    /// The share of the plan's points with a wind that were passed, 0 to 1. The plan's average wind is of its whole route and the
    /// one met of what was flown: they are of the same way only from <see cref="InsightsRules.WindPassedShare"/> on.
    /// </summary>
    public const string WindPassed = "flight.windPassed";
}
