namespace WayPoint.Core.Insights;

/// <summary>What a page asks of a question beside its id. All null: the answer as the first page has it.</summary>
/// <param name="Type">A type of the book. Null: the one flown last.</param>
/// <param name="Range">One of <see cref="Split.Ranges"/>. Null: the last 20.</param>
/// <param name="By">The key of a set that parts the flights: see <see cref="Split.Keys"/>.</param>
public sealed record AnswerChoice(string? Type = null, string? Range = null, string? By = null)
{
    public static readonly AnswerChoice None = new();
}

/// <summary>What was asked, with what else this question can be asked.</summary>
/// <param name="Range">Null: this question has none.</param>
/// <param name="Flights">All flights on the type. While flights are still to be read, those that were.</param>
/// <param name="Ranges">Those that show different flights.</param>
/// <param name="Splits">Empty under 10 flights in the range.</param>
public sealed record AskedView(string? Type, string? Range, int Flights, IReadOnlyList<string> Ranges, IReadOnlyList<string> Splits, SplitView? Split);

/// <summary>The flights in the range by one condition. The groups, <paramref name="CantTell"/> and <paramref name="ToCome"/> add up to them. No sentence is made from it.</summary>
/// <param name="Groups">Null under 10 flights in the range, and while flights of the book are still to be read.</param>
/// <param name="CantTell">Flights whose group can't be told.</param>
/// <param name="ToCome">Flights whose group is still being worked out.</param>
public sealed record SplitView(string By, IReadOnlyList<SplitGroup>? Groups, int CantTell, int ToCome);

/// <param name="Id">The value as a set has it. Null: all other airports.</param>
/// <param name="Middle">Of G, of feet past the threshold, or of minutes against the plan (plus is late); of the approaches how many were stable. Null under 8 that can be told, and while one is still to come.</param>
/// <param name="Values">What it rests on, oldest first; of an approach 1 for stable and 0 for not.</param>
public sealed record SplitGroup(string? Id, int Count, AnswerFigure Middle, IReadOnlyList<double> Values)
{
    /// <summary>All other airports have no way: no set names them.</summary>
    public CountSets? Sets { get; init; }
}

/// <summary>Which questions can be asked of another type, of more flights and by groups, and the groups themselves.</summary>
public static class Split
{
    public const string All = "all";
    private const string Airport = "to", Airframe = "reg";

    public static IReadOnlyList<string> Ranges { get; } = [.. InsightsRules.SetLasts.Select(n => $"{n}"), All];

    /// <summary>The groups of each key in their order. Null: those found among the flights.</summary>
    private static readonly (string Key, string[]? Values)[] Parted =
        [("wind", ["0", "1", "2"]), (Airport, null), ("down", ["late", "notlate"]), ("len", ["0", "1"]), ("eve", ["0", "1"]), (Airframe, null), ("app", ["stable", "un"])];

    /// <summary>The keys a question can be split by. A question is not split by what it asks itself.</summary>
    public static IReadOnlyList<string> Keys(string id) => id switch
    {
        "landing" or "runway" => Parted.Select(p => p.Key).ToList(),
        "stable" => Parted.Select(p => p.Key).Where(k => k != "app").ToList(),
        "descent" => Parted.Select(p => p.Key).Where(k => k is not ("app" or "down")).ToList(),
        _ => [],
    };

    private static bool HasRange(string id) => id == "plan" || Keys(id).Count > 0;

    /// <summary>The question has each of what is asked. Whether the type is one of the book is not known here.</summary>
    public static bool Fits(string id, AnswerChoice choice) =>
        (choice.Type is null || Answers.IsOfOneType(id)) && (choice.Range is null || (HasRange(id) && Ranges.Contains(choice.Range))) && (choice.By is null || Keys(id).Contains(choice.By));

    /// <summary>The newest of the flights on a type that a range holds.</summary>
    internal static IReadOnlyList<BookRow> In(IReadOnlyList<BookRow> on, string? range) => range == All ? on : on.TakeLast(Last(range)).ToList();

    private static int Last(string? range) => range is null ? InsightsRules.Last : InsightsRules.SetLasts.Single(n => $"{n}" == range);

    /// <summary>The conditions of a set that say the same flights.</summary>
    internal static (string Key, string? Value)[] Conditions(string? type, string? range) => range == All ? [("type", type)] : [("type", type), ("last", $"{Last(range)}")];

    /// <param name="on">The flights on the type, oldest first.</param>
    internal static AskedView Asked(string id, AnswerChoice choice, string? type, IReadOnlyList<BookRow> on, bool unread, SetRules rules)
    {
        var range = HasRange(id) ? choice.Range ?? Ranges[0] : null;
        var rows = In(on, range);
        var ranges = range is null ? [] : Ranges.Where(r => r == Ranges[0] || on.Count > (r == All ? InsightsRules.Last : Last(r))).ToList();
        var enough = !unread && rows.Count >= InsightsRules.SplitFlights;
        return new(type, range, on.Count, ranges, enough ? Keys(id) : [],
            choice.By is not { } by ? null : enough ? By(id, by, rows, Conditions(type, range), rules) : new(by, null, 0, 0));
    }

    private static SplitView By(string id, string key, IReadOnlyList<BookRow> rows, (string Key, string? Value)[] of, SetRules rules)
    {
        var (groups, cantTell, toCome) = FlightSet.Group(rows, rules, key, Parted.Single(p => p.Key == key).Values);
        SplitGroup Group(string? value, IReadOnlyList<BookRow> flights)
        {
            var (middle, values) = Figure(id, flights, rules);
            // The set asks the same flights the same condition, so it needs no second look at the book.
            return new(value, flights.Count, middle, values) { Sets = value is null || flights.Count == 0 ? null : CountSets.Of(("count", FlightSet.Of([.. of, (key, value)])?.Text)) };
        }
        if (key != Airport)
            return new(key, (key == Airframe ? groups.OrderBy(g => g.Value, StringComparer.Ordinal) : groups.AsEnumerable()).Select(g => Group(g.Value, g.Rows)).ToList(), cantTell, toCome);
        var most = groups.OrderByDescending(g => g.Rows.Count).ThenBy(g => g.Value, StringComparer.Ordinal).ToList();
        var named = most.Take(InsightsRules.SplitAirports).ToList();
        var others = most.Skip(named.Count).SelectMany(g => g.Rows).OrderBy(r => r.Flight.At).ToList();
        return new(key, [.. named.Select(g => Group(g.Value, g.Rows)), .. others.Count > 0 ? [Group(null, others)] : Array.Empty<SplitGroup>()], cantTell, toCome);
    }

    private static (AnswerFigure Middle, IReadOnlyList<double> Values) Figure(string id, IReadOnlyList<BookRow> rows, SetRules rules) => id switch
    {
        "landing" => SetSide.Middle(rows, Usual.Touchdown, rules, "landing.g"),
        "runway" => SetSide.Middle(rows, Usual.Point, rules, MetricKeys.LandingPoint),
        "stable" => SetSide.Stables(rows),
        "descent" => SetSide.Middle(rows, Usual.Descent, rules, MetricKeys.Descent),
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };
}
