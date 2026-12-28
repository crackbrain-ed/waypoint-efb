namespace WayPoint.Core.Insights;

/// <summary>
/// What each method of <see cref="FlightMetrics"/> has. A value of a method before this one's stands as it is, unless a later
/// method names its key again: then the key means something else now, and all that rests on it waits for the new value.
/// </summary>
public static class MetricMethods
{
    /// <summary>The oldest first. A new method names the keys that are new with it and the ones it works out in another way.</summary>
    public static IReadOnlyList<(string Method, IReadOnlyList<string> Keys)> All { get; } =
    [
        ("metrics 1",
        [
            "landing.rate", "landing.pitch", "landing.bank", "landing.g", "landing.windFrom", "landing.windSpeed", "landing.point", "landing.centreline", "landing.crosswind",
            .. MetricKeys.Gate(1000), .. MetricKeys.Gate(500), "approach.goArounds",
            "flight.airTime", "flight.airTimePlan", "flight.airTimeExpected", "flight.goAroundTime", "flight.tailwind", "flight.tailwindPlan",
            "flight.topOfClimb", "flight.topOfClimbPlan", "flight.topOfDescent", "flight.topOfDescentPlan", "flight.level", "flight.levelPlan",
            "flight.offBlocksLate", "flight.onBlocksLate", "flight.fuelBurn",
        ]),
        ("metrics 2",
        [
            // These three were there before, and never had a value: no runway was known.
            MetricKeys.LandingPoint, MetricKeys.LandingCentreline, MetricKeys.LandingCrosswind,
            MetricKeys.LandingRunway, MetricKeys.LandingHeadwind, MetricKeys.LandingExact, MetricKeys.LandingSpeed, MetricKeys.DescentLevel,
            MetricKeys.WindPassed, MetricKeys.ToldStorm, MetricKeys.MetStorm, MetricKeys.ToldRough, MetricKeys.MetRough,
        ]),
        // The place is the sim's own where a flight kept one. No flight worked out before did, so what it has stands.
        ("metrics 3", []),
        ("metrics 4", [MetricKeys.LandingSunHeight, MetricKeys.GateAltimeter]),
    ];

    private static readonly Dictionary<string, int> At = All.Select((m, i) => (m.Method, i)).ToDictionary(m => m.Method, m => m.i);
    /// <summary>By key, the last method that names it.</summary>
    private static readonly Dictionary<string, int> Named =
        All.SelectMany((m, i) => m.Keys.Select(k => (Key: k, i))).GroupBy(k => k.Key).ToDictionary(g => g.Key, g => g.Max(k => k.i));

    /// <summary>Some method has the key.</summary>
    public static bool Has(string key) => Named.ContainsKey(key);

    /// <summary>A value of this method is as good as one of the method there is now.</summary>
    public static bool Stands(string method, string key) =>
        method == FlightMetrics.Method || (At.TryGetValue(method, out var at) && Named.TryGetValue(key, out var named) && named <= at);
}
