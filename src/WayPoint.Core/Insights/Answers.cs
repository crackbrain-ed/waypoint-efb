using System.Text.Json.Serialization;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>What the pilot's own flights answer: values, never a sentence. The words are built where they are shown.</summary>
/// <param name="Type">The type the flying questions and the plan are answered for: the one flown last. Null when no type is known.</param>
/// <param name="GoesWith">The first page's link. It counts over all types and has to say so.</param>
public sealed record AnswersView(string? Type, IReadOnlyList<AnswerView> Answers, LinkView? GoesWith);

/// <summary>One question with its answer.</summary>
/// <param name="Id">One of <see cref="Answers.Questions"/>.</param>
/// <param name="Group">flying, plan or evening.</param>
/// <param name="State">answered, waiting or cantTell.</param>
/// <param name="Type">The type it counts inside. Null: it counts over all types.</param>
/// <param name="Count">The flights it counts. With <paramref name="Need"/>: what there is of what it needs.</param>
/// <param name="Of">The flights it looked at: the others can't tell, or kept nothing.</param>
/// <param name="Changes">What <see cref="Insights.Changed"/> says of its values, the newest first.</param>
/// <param name="Sources">What of a flight it rests on, by the numbers of the list of what is kept.</param>
public sealed record AnswerView(string Id, string Group, string State, string? Type, int Count, int Of,
    IReadOnlyList<AnswerChange> Changes, IReadOnlyList<string> Sources)
{
    /// <summary>It is that of <see cref="Flight"/> alone: there are too few flights for a middle or a count.</summary>
    public bool Alone { get; init; }
    /// <summary>The newest flight it looked at. Null without an answer.</summary>
    public string? Flight { get; init; }
    /// <summary>Waiting for this many. Null when it does not wait for flights to be flown.</summary>
    public int? Need { get; init; }
    /// <summary>Waiting for this many flights that are still to be read or worked out.</summary>
    public int ToGo { get; init; }
    /// <summary>Why it can't be told: one of <see cref="Reasons"/>, <see cref="Answers.SceneryBeside"/>, or as <see cref="LogRow.ToReason"/> has it.</summary>
    public string? Reason { get; init; }
    /// <summary>Its values. Of a question that waits for two groups they are the counts so far.</summary>
    public AnswerValues? Values { get; init; }
    /// <summary>Something changed since the answer was opened last.</summary>
    public bool Changed => Changes.Any(c => c.New);
    /// <summary>The date of the newest change, seen or not.</summary>
    public DateOnly? ChangedOn => Changes.Count > 0 ? Changes[0].SinceOn : null;
    /// <summary>The ways from its counts to their flights. None for the answer of one flight alone.</summary>
    public CountSets? Sets { get; init; }
}

/// <summary>A change without its flights: see <see cref="ChangedView"/>.</summary>
/// <param name="Since">The flight it began with.</param>
/// <param name="New">That flight ended after the answer was opened last, or it was never opened.</param>
public sealed record AnswerChange(string Measure, bool Over, int Count, bool Gaps, string Since, DateOnly SinceOn, bool New);

/// <summary>One value, over the flights that have it.</summary>
/// <param name="Value">The middle, or the last flight's own when the answer is that of one. Null: too few can tell it, or some are still to come.</param>
/// <param name="ToGo">Flights still to be worked out for it.</param>
public sealed record AnswerFigure(double? Value, int Count, int Of, int ToGo);

[JsonDerivedType(typeof(LandingAnswer)), JsonDerivedType(typeof(RunwayAnswer)), JsonDerivedType(typeof(StableAnswer)), JsonDerivedType(typeof(DescentAnswer)),
 JsonDerivedType(typeof(WindAnswer)), JsonDerivedType(typeof(NightAnswer)), JsonDerivedType(typeof(AirTimeAnswer)), JsonDerivedType(typeof(ToldAnswer)),
 JsonDerivedType(typeof(RouteAnswer)), JsonDerivedType(typeof(EveningAnswer)), JsonDerivedType(typeof(AtcAnswer))]
public abstract record AnswerValues;

/// <param name="Word">Of one landing alone; a middle has no word.</param>
public sealed record LandingAnswer(double G, string? Word) : AnswerValues;

/// <param name="Point">Feet past the threshold.</param>
/// <param name="Centreline">Feet from the centreline, without a side.</param>
/// <param name="About">At least one of the places is worked out and not the sim's own.</param>
/// <param name="SceneryBeside">At least one landing is left out of the centreline, because the scenery there does not fit the runway list.</param>
public sealed record RunwayAnswer(AnswerFigure Point, AnswerFigure Centreline, bool About, bool SceneryBeside) : AnswerValues;

/// <param name="Stable">How many were stable at 1,000 ft.</param>
/// <param name="Out">Of one flight alone: what was not as it has to be at 1,000 ft, by the ids of its checks.</param>
/// <param name="NotAt500">Approaches that ended in a landing and were not stable at 500 ft, out of <paramref name="Known500"/>.</param>
/// <param name="GoneAround">Flights with a go-around, out of <paramref name="KnownGoAround"/>. That was an earlier approach than the one that was judged.</param>
public sealed record StableAnswer(int Stable, IReadOnlyList<string> Out, int NotAt500, int Known500, int GoneAround, int KnownGoAround) : AnswerValues;

/// <param name="Minutes">Of one flight alone, against the plan: plus is late.</param>
/// <param name="Within">Within 2 min of the plan. This, <paramref name="Late"/> and <paramref name="Early"/> add up. Null for one flight alone.</param>
/// <param name="Level">Minutes flown level on the way down.</param>
public sealed record DescentAnswer(double? Minutes, int? Within, int? Late, int? Early, AnswerFigure Level) : AnswerValues;

/// <param name="Centreline">With 10 kt and more across, and with under 5.</param>
public sealed record WindAnswer(PairView Centreline) : AnswerValues;

/// <param name="Difference">Of the two pairs the one that says most: see <see cref="Together.There"/>. Null while there are too few.</param>
public sealed record NightAnswer(PairView Touchdown, PairView Centreline, string? Difference) : AnswerValues;

/// <param name="Minutes">In the air against the plan, of one flight alone: plus is longer.</param>
/// <param name="Within">Flights within 5 min of the planned air time. Null for one flight alone.</param>
/// <param name="Wind">Without a value where the wind of the plan and the one met can't be compared.</param>
public sealed record AirTimeAnswer(double? Minutes, int? Within, WithoutWind Wind) : AnswerValues;

/// <summary>The same with the wind taken out, of the flights that passed enough of the plan's points with a wind.</summary>
/// <param name="Minutes">Of one flight alone.</param>
/// <param name="Within">Null for one flight alone, and with too few.</param>
/// <param name="Told">The middle of the plan's average wind along the way, in knots: plus is from behind.</param>
/// <param name="Met">The middle of the one that was flown in, of the same flights.</param>
public sealed record WithoutWind(double? Minutes, int? Within, double? Told, double? Met, int Count, int Of, int ToGo);

public sealed record ToldAnswer(WeatherCounts Storm, WeatherCounts Rough) : AnswerValues;

/// <summary>One kind of weather over the flights counted. The first three of <paramref name="Told"/>, and all of them with <paramref name="NotKnown"/>, add up.</summary>
/// <param name="Told">It was told: <paramref name="Came"/>, <paramref name="DidNotCome"/>, or <paramref name="CantTell"/>.</param>
/// <param name="NoneTold">It was looked for and none was told. Of these it came all the same on <paramref name="CameNotTold"/>, and can't be told on <paramref name="NoneToldCantTell"/>.</param>
/// <param name="NotKnown">It can't be told whether it was told.</param>
public sealed record WeatherCounts(int Told, int Came, int DidNotCome, int CantTell, int NoneTold, int CameNotTold, int NoneToldCantTell, int NotKnown);

/// <param name="Arrival">Where it landed, also when the plan went to another airport.</param>
/// <param name="Times">Null under 5 flights in the book.</param>
/// <param name="Minutes">In the air this time. Null: can't tell.</param>
/// <param name="From">The shortest and the longest air time before, over <paramref name="Before"/> flights that have one. With <see cref="AnswerView.Alone"/> both are of the one before alone.</param>
public sealed record RouteAnswer(string Departure, string Arrival, int? Times, double? Minutes, double? From, double? To, int Before) : AnswerValues;

/// <param name="Step">The step with the most minutes, as <see cref="EveningAccount"/> names it.</param>
/// <param name="Evening">From Dispatch to off blocks.</param>
/// <param name="Middle">Of the same step, over <paramref name="MiddleOf"/> of the last 20 evenings before. Null under 8.</param>
public sealed record EveningAnswer(string Step, int Minutes, int Evening, double? Middle, int? MiddleOf) : AnswerValues;

/// <param name="Middle">Null under 8 evenings.</param>
/// <param name="Of">The evenings among the 20 before on which the step is known.</param>
public sealed record StepMiddle(string Id, double? Middle, int Of);

/// <param name="Of100">Of 100 minutes in the air of which it is known, those with ATC online where the aircraft was. It says nothing of a contact.</param>
public sealed record AtcAnswer(int Of100) : AnswerValues;

/// <summary>The one place that answers the questions of the Insights. Pure, and it reads no track.</summary>
public static class Answers
{
    public const string Answered = "answered", Waiting = "waiting", CantTell = "cantTell";
    /// <summary>Its landings are on runways whose scenery does not fit the list: how far off the centreline can't be told there.</summary>
    public const string SceneryBeside = Reasons.SceneryBeside;
    public const string Flying = "flying", Plan = "plan", Evening = "evening";

    /// <summary>The questions in the order they are shown, with what of a flight each rests on: the D and N numbers of the list of what is kept.</summary>
    public static IReadOnlyList<(string Id, string Group, IReadOnlyList<string> Sources)> Questions { get; } =
    [
        ("landing", Flying, ["D6"]),
        ("runway", Flying, ["D1", "N1", "N2"]),
        ("stable", Flying, ["D15", "D16"]),
        ("descent", Flying, ["D1", "D16"]),
        ("wind", Flying, ["D2", "N1", "N2"]),
        ("night", Flying, ["D6", "N1", "N2", "N3"]),
        ("plan", Plan, ["D2", "D8", "D16"]),
        ("told", Plan, ["D6", "D13", "N7"]),
        ("route", Plan, ["D8", "D16"]),
        ("fuel", Plan, ["D3"]),
        ("evening", Evening, ["D9", "D10", "D11", "D12", "N8"]),
        ("atc", Evening, ["N5"]),
    ];

    /// <summary>It is the id of one of the questions, letter for letter.</summary>
    public static bool Has(string id) => Questions.Any(q => q.Id == id);

    /// <summary>It is counted inside one type: the flying questions and the plan's.</summary>
    internal static bool IsOfOneType(string id) => Questions.Any(q => q.Id == id && (q.Group == Flying || q.Id == "plan"));

    /// <summary>The kind of the rows that say when an answer was opened last: one for each question and type.</summary>
    public const string SeenKind = "seen";
    /// <summary>The topic of such a row: the question, and behind a line the type it was answered for.</summary>
    public static string SeenTopic(string id, string? type) => type is null ? id : $"{id}|{type}";

    /// <summary>When each answer was opened last, as <see cref="Of"/> asks it.</summary>
    public static IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset> Seen(IReadOnlyList<CoachingRow> rows) =>
        rows.Where(r => r.Kind == SeenKind).ToDictionary(r => r.Topic.Split('|', 2) is [var id, var type] ? (id, type) : (r.Topic, (string?)null), r => r.At);

    internal static readonly string[] AirTimeKeys = ["flight.airTime", "flight.airTimePlan"];
    private static readonly string[] WindKeys = [MetricKeys.WindPassed, "flight.airTime", "flight.airTimeExpected", "flight.tailwind", "flight.tailwindPlan"];
    private static readonly string[] ToldKeys = [MetricKeys.ToldStorm, MetricKeys.MetStorm, MetricKeys.ToldRough, MetricKeys.MetRough];

    /// <param name="rows">Oldest first.</param>
    /// <param name="unread">Flights of the book that are still to be read. Until they are there is no answer.</param>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    /// <param name="seen">When each answer was opened last, by its id and by its <see cref="AnswerView.Type"/>: opened for one type it says nothing of another.</param>
    /// <param name="asked">The type to answer for. Null: the one flown last.</param>
    public static AnswersView Of(IReadOnlyList<BookRow> rows, int unread, Func<BookRow, bool> centrelineTold,
        IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset> seen, string? asked = null)
    {
        var (type, one) = Asked(rows, unread, centrelineTold, seen, new(asked));
        return new(type, Questions.Select(one).ToList(), unread > 0 ? null : Together.DescentLink(rows, new(rows, new(centrelineTold))));
    }

    /// <summary>One of them, as <see cref="Of"/> gives it. Null: there is no such question.</summary>
    public static AnswerView? One(string id, IReadOnlyList<BookRow> rows, int unread, Func<BookRow, bool> centrelineTold,
        IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset> seen, AnswerChoice? choice = null) =>
        Questions.FirstOrDefault(q => q.Id == id) is { Id: not null } question ? Asked(rows, unread, centrelineTold, seen, choice ?? AnswerChoice.None).One(question) : null;

    /// <summary>The type the flying questions are of, and its flights: the one asked for, or the one flown last.</summary>
    internal static (string? Type, IReadOnlyList<BookRow> On) OnType(IReadOnlyList<BookRow> rows, string? asked = null)
    {
        var type = asked ?? rows.LastOrDefault(r => r.Aircraft is not null)?.Aircraft;
        // Two flights whose type is not known may be of two types: then only the last one is told.
        return (type, type is null ? rows.TakeLast(1).ToList() : rows.Where(r => r.Aircraft == type).ToList());
    }

    private static (string? Type, Func<(string Id, string Group, IReadOnlyList<string> Sources), AnswerView> One) Asked(IReadOnlyList<BookRow> rows, int unread,
        Func<BookRow, bool> centrelineTold, IReadOnlyDictionary<(string Id, string? Type), DateTimeOffset> seen, AnswerChoice choice)
    {
        var (type, on) = OnType(rows, choice.Type);
        var ranged = Split.In(on, choice.Range);
        var ways = new SetWays(rows, new(centrelineTold));
        var these = Split.Conditions(type, choice.Range);
        return (type, One);

        AnswerView One((string Id, string Group, IReadOnlyList<string> Sources) q)
        {
            var typed = IsOfOneType(q.Id);
            var none = new AnswerView(q.Id, q.Group, Waiting, typed ? type : null, 0, typed ? on.Count : rows.Count, [], q.Sources);
            if (q.Id == "fuel" && rows.Count > 0) return Not(none, rows[^1].Flight.Metrics.FirstOrDefault(m => m.Key == "flight.fuelBurn")?.Reason ?? Reasons.FuelUnproven);
            if (unread > 0) return none with { ToGo = unread };
            if (rows.Count == 0) return none with { Need = 1 };
            var answer = q.Id switch
            {
                "landing" => Landing(none, ranged, To),
                "runway" => Runway(none, ranged, centrelineTold, To),
                "stable" => Stable(none, ranged, To),
                "descent" => Descent(none, ranged, To),
                "wind" => Wind(none, on, type, centrelineTold, ways),
                "night" => Night(none, on, type, centrelineTold),
                "plan" => AgainstPlan(none, ranged, To),
                "told" => Told(none, rows, (_, _) => null),
                "route" => Route(none, rows, ways),
                "evening" => LastEvening(none, rows),
                "atc" => Atc(none, rows),
                _ => throw new ArgumentOutOfRangeException(nameof(q), q.Id, null),
            };
            return answer.State == Answered ? answer with { Changes = Changes(q.Id, rows, type, centrelineTold, seen.TryGetValue((q.Id, answer.Type), out var opened) ? opened : null) } : answer;
        }

        string? To(IEnumerable<BookRow> counted, (string, string?)? more) => ways.To(counted, more is { } m ? [.. these, m] : these);
    }

    /// <summary>
    /// The frame most answers have: the last flights of the type, or under 5 that can be told the last one alone. It waits while one of
    /// them is still to be worked out, for one that is left out would make the rest look like all.
    /// </summary>
    /// <param name="values">Of the flights that can be told, and whether they are the last one alone.</param>
    /// <param name="to">The way to some of the rows, by a condition beside what the rows are.</param>
    /// <param name="sets">The ways of its values, out of the flights that can be told.</param>
    private static AnswerView Over(AnswerView none, IReadOnlyList<BookRow> rows, IReadOnlyList<string> keys, Func<BookRow, bool> told,
        Func<BookRow, string> why, Func<IReadOnlyList<BookRow>, bool, AnswerValues> values,
        Way to, Func<IReadOnlyList<BookRow>, IEnumerable<(string, string?)>>? sets = null)
    {
        if (ToGo(rows, keys) is > 0 and var toGo) return none with { Of = rows.Count, ToGo = toGo };
        var counted = rows.Where(told).ToList();
        var alone = counted.Count < InsightsRules.AnswerFlights;
        if (alone)
        {
            if (!told(rows[^1])) return Not(none, why(rows[^1]));
            counted = [rows[^1]];
        }
        return none with
        {
            State = Answered, Count = counted.Count, Of = alone ? 1 : rows.Count, Alone = alone, Flight = counted[^1].Flight.Id, Values = values(counted, alone),
            Sets = alone ? null : CountSets.Of([("count", to(counted, null)), ("of", to(rows, null)), .. sets?.Invoke(counted) ?? []]),
        };
    }

    private delegate string? Way(IEnumerable<BookRow> counted, (string Key, string? Value)? more);

    /// <summary>It went around before the approach that was judged. Null: can't tell.</summary>
    internal static bool? GoneAround(BookRow row) => row.Flight.Metric(FlightMetrics.GoArounds) is { } times ? times > 0 : null;

    private static AnswerView Landing(AnswerView none, IReadOnlyList<BookRow> rows, Way to) =>
        Over(none, rows, ["landing.g"], r => r.Touchdown.G is not null, r => r.Touchdown.Reason ?? Reasons.NotRecorded, (told, alone) => alone
            ? new LandingAnswer(told[0].Touchdown.G!.Value, told[0].Touchdown.Word)
            : new LandingAnswer(Usual.Middle(told.Select(r => r.Touchdown.G!.Value), Usual.Touchdown)!.Value, null), to);

    private static AnswerView Runway(AnswerView none, IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold, Way to)
    {
        double? Point(BookRow r) => Usual.Value(r, Usual.Point, centrelineTold);
        double? Centreline(BookRow r) => Usual.Value(r, Usual.Centreline, centrelineTold);
        return Over(none, rows, MetricKeys.Place, r => (Point(r) ?? Centreline(r)) is not null, r => Why(r, MetricKeys.LandingPoint), (told, alone) =>
        {
            var looked = alone ? told : rows;
            return new RunwayAnswer(Figure(looked, alone, Point, Usual.Point), Figure(looked, alone, Centreline, Usual.Centreline),
                told.Any(r => r.Flight.Metric(MetricKeys.LandingExact) != 1),
                looked.Any(r => r.Flight.Metric(MetricKeys.LandingCentreline) is not null && !centrelineTold(r)));
        }, to);
    }

    private static AnswerView Stable(AnswerView none, IReadOnlyList<BookRow> rows, Way to) =>
        Over(none, rows, [.. MetricKeys.Stable, .. MetricKeys.Stable500, FlightMetrics.GoArounds], r => r.Stable1000 is not null,
            r => r.Flight.Gates.FirstOrDefault(g => g.Feet == 1000)?.Reason ?? Reasons.NotRecorded, (told, alone) =>
            {
                var looked = alone ? told : rows;
                return new StableAnswer(told.Count(r => r.Stable1000 == true),
                    alone ? told[0].Flight.Gates.First(g => g.Feet == 1000).Checks.Where(c => c.Ok == false).Select(c => c.Id).ToList() : [],
                    looked.Count(r => r.Stable500 == false), looked.Count(r => r.Stable500 is not null), looked.Count(r => GoneAround(r) == true), looked.Count(r => GoneAround(r) is not null));
            }, to, told =>
            [
                ("values.stable", to(told.Where(r => r.Stable1000 == true), ("app", "stable"))), ("values.notAt500", to(rows.Where(r => r.Stable500 == false), ("app", "un5"))),
                ("values.goneAround", to(rows.Where(r => GoneAround(r) == true), ("app", "ga"))),
            ]);

    /// <summary>The start of the descent against the plan, plus is late: in the minutes before they are rounded, as it is judged. Null: can't tell, or still to come.</summary>
    internal static double? DescentOff(BookRow r) =>
        r.Flight.WaitsFor(MetricKeys.Descent) ? null : r.Flight.Metric("flight.topOfDescent") - r.Flight.Metric("flight.topOfDescentPlan");

    private static AnswerView Descent(AnswerView none, IReadOnlyList<BookRow> rows, Way to)
    {
        return Over(none, rows, MetricKeys.Descent, r => DescentOff(r) is not null, r => Why(r, MetricKeys.Descent), (told, alone) =>
        {
            var level = Figure(alone ? told : rows, alone, r => r.Flight.Metric(MetricKeys.DescentLevel) is { } m ? Whole(m) : null, null, MetricKeys.DescentLevel);
            if (alone) return new DescentAnswer(Whole(DescentOff(told[0])!.Value), null, null, null, level);
            var late = told.Count(r => Together.IsLate(r) == true);
            var early = told.Count(r => Together.IsEarly(r) == true);
            return new DescentAnswer(null, told.Count - late - early, late, early, level);
        }, to, told =>
        [
            ("values.within", to(told.Where(r => Together.IsLate(r) == false && Together.IsEarly(r) == false), ("down", "on"))),
            ("values.late", to(told.Where(r => Together.IsLate(r) == true), ("down", "late"))), ("values.early", to(told.Where(r => Together.IsEarly(r) == true), ("down", "early"))),
        ]);
    }

    private static AnswerView Wind(AnswerView none, IReadOnlyList<BookRow> on, string? type, Func<BookRow, bool> centrelineTold, SetWays ways)
    {
        var pair = Together.CrosswindAndCentreline(on, type, centrelineTold, ways);
        // Without the wind of any landing no group ever fills: it would wait for ever.
        if (type is not null && on.Count >= InsightsRules.GroupFlights && ToGo(on, [MetricKeys.LandingCrosswind]) == 0 && on.All(r => Together.WindAcross(r) is null))
            return Not(none, Why(on[^1], MetricKeys.LandingCrosswind));
        return Pair(none, on, pair, [MetricKeys.LandingCentreline, MetricKeys.LandingCrosswind], new WindAnswer(pair),
            r => Together.WindAcross(r) is not { } wind || (wind < InsightsRules.CrosswindFrom && wind >= InsightsRules.CrosswindUnder) ? null : wind >= InsightsRules.CrosswindFrom,
            r => Usual.Value(r, Usual.Centreline, centrelineTold) is not null ? null
                : r.Flight.Metric(MetricKeys.LandingCentreline) is null ? Why(r, MetricKeys.LandingCentreline) : SceneryBeside);
    }

    private static AnswerView Night(AnswerView none, IReadOnlyList<BookRow> on, string? type, Func<BookRow, bool> centrelineTold)
    {
        var (touchdown, centreline) = (Together.NightAndTouchdown(on, type), Together.NightAndCentreline(on, type, centrelineTold));
        // No landing before 1.0.16 has the sim's time. Where those since then have none either, no group ever fills: it would wait for ever.
        var since = on.Where(r => !r.FromEarlierVersion && Why(r, MetricKeys.LandingSunHeight) is not (Reasons.NoTouchdown or Reasons.TouchdownUnseen)).ToList();
        if (type is not null && since.Count >= InsightsRules.GroupFlights && ToGo(on, [MetricKeys.LandingSunHeight]) == 0 && on.All(r => Together.AtNight(r) is null))
            return Not(none, Why(since[^1], MetricKeys.LandingSunHeight));
        string?[] said = [touchdown.Difference, centreline.Difference];
        return Pair(none, on, touchdown, ["landing.g", MetricKeys.LandingCentreline, MetricKeys.LandingSunHeight], new NightAnswer(touchdown, centreline,
            new[] { Together.There, Together.MayBeChance, Together.Not }.FirstOrDefault(said.Contains)),
            Together.AtNight, r => r.Touchdown.G is null ? r.Touchdown.Reason ?? Reasons.NotRecorded : null);
    }

    /// <summary>Two groups side by side: until both are large enough it waits, with the count of the one that lacks more.</summary>
    /// <param name="first">In the first group, or in the second. Null: in neither.</param>
    /// <param name="untold">Why its value can't be told; null when it can.</param>
    private static AnswerView Pair(AnswerView none, IReadOnlyList<BookRow> on, PairView pair, string[] keys, AnswerValues values,
        Func<BookRow, bool?> first, Func<BookRow, string?> untold)
    {
        if (ToGo(on, keys) is > 0 and var toGo) return none with { ToGo = toGo };
        // Without a type no flight is in a group. With a group's flights there and the value of none, it would wait for ever.
        if (none.Type is null) return Not(none, Reasons.NotRecorded);
        foreach (var group in new[] { true, false })
        {
            var why = on.Where(r => first(r) == group).Select(untold).ToList();
            if (why.Count >= InsightsRules.GroupFlights && !why.Contains(null)) return Not(none, why.Contains(SceneryBeside) ? SceneryBeside : why[^1]!);
        }
        return !pair.Enough ? none with { Count = Math.Min(pair.First.Count, pair.Second.Count), Need = InsightsRules.GroupFlights, Values = values }
        : none with { State = Answered, Count = pair.First.Count + pair.Second.Count, Flight = on[^1].Flight.Id, Values = values };
    }

    /// <summary>The air time against the plan's in whole minutes, as it is shown. Null also where it did not end where the plan went: its minutes are of another way.</summary>
    internal static double? OffPlan(BookRow r, string flown = "flight.airTime", string plan = "flight.airTimePlan") =>
        r.To is not null && r.Flight.Metric(flown) - r.Flight.Metric(plan) is { } off ? Whole(off) : null;

    /// <summary>The plan's wind is of its whole route and the one met of what was flown. Null: still to come, or can't tell.</summary>
    internal static bool WindCompares(BookRow r) => r.To is not null && r.Flight.Metric(MetricKeys.WindPassed) >= InsightsRules.WindPassedShare;

    private static AnswerView AgainstPlan(AnswerView none, IReadOnlyList<BookRow> rows, Way to) =>
        Over(none, rows, AirTimeKeys, r => OffPlan(r) is not null, r => r.To is null && AirTimeKeys.All(k => r.Flight.Metric(k) is not null) ? r.ToReason ?? Reasons.NotRecorded : Why(r, AirTimeKeys), (told, alone) =>
        {
            int Within(IEnumerable<double> off) => off.Count(o => Math.Abs(o) <= InsightsRules.PlanMinutes);
            double? CalmOff(BookRow r) => OffPlan(r, plan: "flight.airTimeExpected");
            var toGo = ToGo(told, WindKeys);
            var winds = toGo > 0 ? [] : told.Where(r => WindCompares(r) && CalmOff(r) is not null).ToList();
            var enough = winds.Count >= (alone ? 1 : InsightsRules.AnswerFlights);
            double? Middle(string key) => enough && LogbookQueries.Median(winds.Select(r => r.Flight.Metric(key)).OfType<double>()) is { } kt ? Whole(kt) : null;
            var wind = new WithoutWind(alone && enough ? CalmOff(winds[0]) : null, !alone && enough ? Within(winds.Select(r => CalmOff(r)!.Value)) : null,
                Middle("flight.tailwindPlan"), Middle("flight.tailwind"), winds.Count, told.Count, toGo);
            return new AirTimeAnswer(alone ? OffPlan(told[0]) : null, alone ? null : Within(told.Select(r => OffPlan(r)!.Value)), wind);
        }, to);

    private static AnswerView Told(AnswerView none, IReadOnlyList<BookRow> rows, Way to) =>
        Over(none, rows, ToldKeys, r => (r.Flight.Metric(MetricKeys.ToldStorm) ?? r.Flight.Metric(MetricKeys.ToldRough)) is not null,
            r => Why(r, MetricKeys.ToldStorm), (told, _) => new ToldAnswer(
                Weather(told, MetricKeys.ToldStorm, MetricKeys.MetStorm), Weather(told, MetricKeys.ToldRough, MetricKeys.MetRough)), to);

    private static WeatherCounts Weather(IReadOnlyList<BookRow> rows, string told, string met)
    {
        int Count(double? wasTold, double? came) => rows.Count(r => r.Flight.Metric(told) == wasTold && r.Flight.Metric(met) == came);
        int All(double? wasTold) => rows.Count(r => r.Flight.Metric(told) == wasTold);
        return new(All(1), Count(1, 1), Count(1, 0), Count(1, null), All(0), Count(0, 1), Count(0, null), All(null));
    }

    private static AnswerView Route(AnswerView none, IReadOnlyList<BookRow> rows, SetWays ways)
    {
        var last = rows[^1];
        var same = SameRoute.UpTo(rows, last);
        if (same.Count == 0) return Not(none, last.End is null ? last.ToReason ?? Reasons.NotRecorded : last.Flight.Departure is null ? "noAirport" : Reasons.NotRecorded);
        none = none with { Type = last.Aircraft, Count = same.Count };
        if (same.Count < 2) return none with { Need = 2 };
        if (ToGo(same, ["flight.airTime"]) is > 0 and var toGo) return none with { ToGo = toGo };

        static double? Minutes(BookRow r) => r.Flight.Metric("flight.airTime") is { } m ? Whole(m) : null;
        // Few flights are told one by one: this one and the one before it.
        var alone = rows.Count < InsightsRules.AnswerFlights;
        var before = same.SkipLast(1).TakeLast(alone ? 1 : same.Count).Select(Minutes).OfType<double>().ToList();
        if (Minutes(last) is null && before.Count == 0) return Not(none, Why(last, "flight.airTime"));
        var way = alone ? null : ways.To(same, ("type", last.Aircraft), ("from", last.Flight.Departure), ("to", last.End));
        return none with
        {
            Sets = CountSets.Of(("count", way), ("values.times", way)),
            State = Answered, Alone = alone, Flight = last.Flight.Id, Count = alone ? 1 : same.Count, Of = alone ? 1 : rows.Count,
            Values = new RouteAnswer(last.Flight.Departure!, last.End!, alone ? null : same.Count, Minutes(last),
                before.Count == 0 ? null : before.Min(), before.Count == 0 ? null : before.Max(), before.Count),
        };
    }

    private static AnswerView LastEvening(AnswerView none, IReadOnlyList<BookRow> rows)
    {
        if (StepsOf(rows) is not ({ } row, { } last, { } steps) || last is not { Largest: { } largest, Evening: { } minutes }) return Not(none, Reasons.NoTimes);
        var before = steps.Single(s => s.Id == largest);
        var enough = before.Middle is not null;
        return none with
        {
            State = Answered, Alone = !enough, Flight = row.Flight.Id, Count = enough ? before.Of : 1,
            Values = new EveningAnswer(largest, last.Steps.Single(s => s.Id == largest).Shown!.Value, minutes, before.Middle, enough ? before.Of : null),
        };
    }

    /// <summary>The newest evening, and each of its steps over the 20 evenings before it. Null: no flight has an evening. For an older one the rows end with it.</summary>
    internal static (BookRow Row, AccountView Account, IReadOnlyList<StepMiddle> Steps)? StepsOf(IReadOnlyList<BookRow> rows)
    {
        // Only a flight with a Dispatch and an off blocks after it has an evening.
        var evenings = rows.Where(r => Evenings.Minutes(r.Flight) is not null).TakeLast(InsightsRules.Last + 1).ToList();
        if (evenings.Count == 0) return null;
        static int? Shown(AccountView account, string id) => account.Steps.Single(s => s.Id == id).Shown;
        var last = EveningAccount.Of(evenings[^1]);
        // What is not told apart is another thing on an evening whose services were read.
        var served = Shown(last, EveningAccount.Services) is not null;
        var before = evenings.SkipLast(1).Select(EveningAccount.Of).ToList();
        return (evenings[^1], last, last.Steps.Select(s =>
        {
            var told = before.Where(a => !served || s.Id is not (EveningAccount.Services or Evenings.Unknown) || Shown(a, EveningAccount.Services) is not null)
                .Select(a => (double?)Shown(a, s.Id)).OfType<double>().ToList();
            return new StepMiddle(s.Id, told.Count >= InsightsRules.StepEvenings ? Whole(LogbookQueries.Median(told)!.Value) : null, told.Count);
        }).ToList());
    }

    private static AnswerView Atc(AnswerView none, IReadOnlyList<BookRow> rows)
    {
        var known = rows.Select(r => (Row: r, Time: InTheAir(r.Flight))).Where(f => f.Time.Known > TimeSpan.Zero).ToList();
        if (known.Count == 0) return Not(none, Reasons.NotKept);
        var alone = known.Count < InsightsRules.AnswerFlights;
        if (alone) known = [known[^1]];
        // By the minutes, so a long flight counts for more than a short one.
        var share = known.Sum(f => f.Time.Online.TotalMinutes) / known.Sum(f => f.Time.Known.TotalMinutes);
        return none with
        {
            State = Answered, Alone = alone, Flight = known[^1].Row.Flight.Id, Count = known.Count, Values = new AtcAnswer((int)Whole(100 * share)),
        };
    }

    /// <summary>The spans from take-off to landing alone.</summary>
    internal static (TimeSpan Online, TimeSpan Known) InTheAir(LogbookFlight flight) =>
        flight is not { TakeOff: { } off, Landed: { } on, Atc.Count: > 0 } ? default
            : AtcAlong.Times([.. flight.Atc.Where(s => s.To > off && s.From < on).Select(s => s with { From = s.From > off ? s.From : off, To = s.To < on ? s.To : on })]);

    private static IReadOnlyList<AnswerChange> Changes(string id, IReadOnlyList<BookRow> rows, string? type, Func<BookRow, bool> centrelineTold, DateTimeOffset? opened)
    {
        ChangedView? Of(string measure) => Insights.Changed.Of(rows, measure, type, centrelineTold);
        ChangedView?[] changed = id switch
        {
            "landing" => [Of(Usual.Touchdown)],
            "runway" => [Of(Usual.Point), Of(Usual.Centreline)],
            "descent" => [Of(Usual.Descent)],
            "plan" => [type is null ? null : Insights.Changed.Of(WindTold(rows, type), Usual.AirTime, type, centrelineTold)],
            "evening" => [Of(Usual.Pushback)],
            _ => [],
        };
        return changed.OfType<ChangedView>().OrderByDescending(c => c.Since.Flight.At).Select(c =>
        {
            var flight = c.Since.Flight;
            var ended = flight.OnBlocks ?? flight.Landed ?? flight.At;
            return new AnswerChange(c.Measure, c.Over, c.Count, c.Gaps, flight.Id, c.Since.Date, !(ended <= opened));
        }).ToList();
    }

    /// <summary>
    /// The flights of the type, for the air time without the wind: one whose winds can't be compared has none, and one that may still
    /// be compared is still to come. <see cref="Usual.AirTime"/> itself is over all types, and the answer is of one.
    /// </summary>
    private static List<BookRow> WindTold(IReadOnlyList<BookRow> rows, string type)
    {
        List<BookRow> on = [];
        foreach (var row in rows)
        {
            if (row.Aircraft == type)
                on.Add(WindCompares(row) ? row : row with { Flight = row.Flight with { Metrics = row.Flight.Metrics.Where(m => m.Key != "flight.airTimeExpected").ToList() } });
            // The one after it can't be read and may have been of the type.
            else if (row.UnreadableAfter && on.Count > 0) on[^1] = on[^1] with { UnreadableAfter = true };
        }
        return on;
    }

    /// <param name="measure">Whose steps the middle is shown in. Null: in whole numbers.</param>
    internal static AnswerFigure Figure(IReadOnlyList<BookRow> rows, bool alone, Func<BookRow, double?> of, string? measure, params string[] keys)
    {
        var toGo = ToGo(rows, keys);
        var values = rows.Where(r => !r.Flight.WaitsFor(keys)).Select(of).OfType<double>().ToList();
        double? Middle() => measure is null ? Whole(LogbookQueries.Median(values)!.Value) : Usual.Middle(values, measure);
        return new(toGo > 0 || values.Count < (alone ? 1 : InsightsRules.AnswerFlights) ? null : Middle(), values.Count, rows.Count, toGo);
    }

    private static AnswerView Not(AnswerView none, string reason) => none with { State = CantTell, Reason = reason };

    internal static int ToGo(IReadOnlyList<BookRow> rows, IReadOnlyList<string> keys) => rows.Count(r => r.Flight.WaitsFor(keys));

    internal static string Why(BookRow row, params IReadOnlyList<string> keys) =>
        keys.Select(k => row.Flight.Metrics.FirstOrDefault(m => m.Key == k)).FirstOrDefault(m => m?.Value is null)?.Reason ?? Reasons.NotRecorded;

    // Adding zero turns a minus zero into zero.
    internal static double Whole(double value) => Math.Round(value, MidpointRounding.AwayFromZero) + 0.0;
}
