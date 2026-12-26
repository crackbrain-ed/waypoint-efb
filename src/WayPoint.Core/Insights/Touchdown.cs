namespace WayPoint.Core.Insights;

/// <summary>From which G a landing on a type is hard, and where the figure is from.</summary>
/// <param name="Quality">How good the source is: official, good, medium, weak or general.</param>
/// <param name="General">There is no figure for the type: this one is for any large airliner.</param>
public sealed record TouchdownLimit(double G, string Source, string Quality, bool General);

/// <summary>The G of a landing as the pages show it, and its word: soft, good, firm or hard.</summary>
/// <param name="G">With two decimals. Null together with the word, and then <paramref name="Reason"/> says why.</param>
/// <param name="Reason">One of <see cref="Reasons"/>.</param>
public sealed record TouchdownG(double? G, string? Word, string? Reason);

/// <summary>The one place that gives a landing its word. The word is about the touchdown, not about the aircraft's state.</summary>
public static class Touchdown
{
    public const string Soft = "soft", Good = "good", Firm = "firm", Hard = "hard";
    /// <summary>Soft is under the first; good is up to and with the second.</summary>
    public const double GoodFrom = 1.2, GoodTo = 1.5;
    /// <summary>A reading outside of these is a fault of the sim, not a landing.</summary>
    public const double LeastG = 0.5, MostG = 6;
    /// <summary>The Dash 8-300 has a lower limit above this landing weight.</summary>
    public const double Dash8HeavyLb = 42000;

    private const string Digest = "Flight Safety Digest 2004-08", Forum = "Maintenance manual, as quoted on a forum",
        Dash8 = "TSB report A22C0093";

    private static readonly TouchdownLimit AnyType =
        new(1.75, "The Aeronautical Journal: a typical limit for a large airliner", "general", true);
    private static readonly TouchdownLimit Dash8Heavy = new(1.4, Dash8, "official", false);

    private static readonly Dictionary<string, TouchdownLimit> Types = new (string[] Codes, TouchdownLimit Limit)[]
    {
        (["B736", "B737", "B738", "B739"], new(2.2, Digest + "; maintenance manual 05-51, as quoted by b737.org.uk", "good", false)),
        (["B741", "B742", "B743", "B744", "B748"], new(1.8, Digest, "good", false)),
        (["B762", "B763", "B764"], new(1.9, Forum, "weak", false)),
        (["B772", "B773", "B77L", "B77W"], new(1.9, Forum, "weak", false)),
        (["A318", "A319", "A320", "A321", "A20N", "A21N"], new(2.6, Forum + "; fearoflanding.com", "medium", false)),
        (["A343"], new(1.75, Digest, "good", false)),
        (["DH8C"], new(2.2, Dash8, "official", false)),
    }.SelectMany(row => row.Codes.Select(code => (code, row.Limit))).ToDictionary(t => t.code, t => t.Limit, StringComparer.OrdinalIgnoreCase);

    /// <param name="landingWeightLb">Only as recorded on that landing. Without it a type has its usual limit.</param>
    public static TouchdownLimit LimitOf(string? type, double? landingWeightLb = null) =>
        type is null || !Types.TryGetValue(type, out var limit) ? AnyType
            : landingWeightLb > Dash8HeavyLb && type.Equals("DH8C", StringComparison.OrdinalIgnoreCase) ? Dash8Heavy : limit;

    /// <summary>The landings a run and the goal count, soft and good alike. Null without a word.</summary>
    public static bool? IsSoftOrGood(string? word) => word is null ? null : word is Soft or Good;

    /// <summary>The same for a reading. No type's limit asked for here is under the end of good (the heavy Dash 8's 1.4 needs a weight nobody gives yet), so it needs no type.</summary>
    public static bool? IsSoftOrGood(double? reading) => IsSoftOrGood(Judge(reading, null).Word);

    /// <summary>The share of its points a landing keeps in the score: all while soft or good, alike, then evenly down to none at the limit.</summary>
    /// <param name="g">As <see cref="Judge"/> gives it.</param>
    public static double Share(double g, TouchdownLimit limit) =>
        g >= limit.G ? 0 : g <= GoodTo ? 1 : (limit.G - g) / (limit.G - GoodTo);

    /// <param name="reason">Why there is no reading, where that is known.</param>
    public static TouchdownG Judge(double? reading, string? type, double? landingWeightLb = null, string? reason = null)
    {
        if (reading is not { } read) return new(null, null, reason ?? Reasons.NotRecorded);
        if (read is not (>= LeastG and <= MostG)) return new(null, null, Reasons.NotRecorded);
        // Judged as it is shown: the word and the figure beside it must agree.
        var g = Math.Round(read, 2, MidpointRounding.AwayFromZero);
        return new(g, g >= LimitOf(type, landingWeightLb).G ? Hard : g > GoodTo ? Firm : g >= GoodFrom ? Good : Soft, null);
    }
}
