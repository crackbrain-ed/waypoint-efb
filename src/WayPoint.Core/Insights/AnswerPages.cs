using System.Text.Json.Serialization;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>When an answer was opened last.</summary>
/// <param name="Type">The type it was answered for. Null: it counts over all types.</param>
public sealed record SeenView(string Id, string? Type, DateTimeOffset At);

/// <summary>What the page of an answer draws.</summary>
/// <param name="Answer">As the first page has it, so both say the same.</param>
/// <param name="Page">Its flights, oldest first. Null while there is no answer; the flights of "stable" are there also while it waits or can't be told.</param>
public sealed record AnswerPageView(AnswerView Answer, AnswerPage? Page)
{
    /// <summary>Only when a type, a range or a split was asked for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AskedView? Asked { get; init; }
}

[JsonDerivedType(typeof(LandingPage)), JsonDerivedType(typeof(RunwayPage)), JsonDerivedType(typeof(StablePage)), JsonDerivedType(typeof(DescentPage)),
 JsonDerivedType(typeof(WindPage)), JsonDerivedType(typeof(NightPage)), JsonDerivedType(typeof(PlanPage)), JsonDerivedType(typeof(ToldPage)),
 JsonDerivedType(typeof(RoutePage)), JsonDerivedType(typeof(EveningPage)), JsonDerivedType(typeof(AtcPage))]
public abstract record AnswerPage;

/// <summary>A flight as a drawing names it. A value of it that is null can't be told, or is still to come.</summary>
public abstract record PageFlight(string Id, DateOnly Date, string? From, string? To);

/// <param name="Landings">Every landing on the type with a G; with a range asked for, those of the range.</param>
/// <param name="Usual">The newest flight's G beside what is usual before it.</param>
/// <param name="Form">The middle of the first ten against the last ten; null under 5.</param>
/// <param name="ToGo">Flights on the type that are still to be worked out for it.</param>
public sealed record LandingPage(IReadOnlyList<TouchdownOn> Landings, MeasureView? Usual, FormRow Form, int ToGo) : AnswerPage;
/// <param name="Middle">Of the ten up to it; null under 5, and while a landing is still to come.</param>
/// <param name="Across">In whole knots, plus from the left.</param>
public sealed record TouchdownOn(string Id, DateOnly Date, string? From, string? To, double G, string? Word, double? Rate, double? Across, double? Middle)
    : PageFlight(Id, Date, From, To);

/// <param name="Landings">The last 20 on the type that have a place.</param>
/// <param name="Beyond">How many of them were more than 2,500 ft past the threshold, of <paramref name="BeyondOf"/>. Null under 10.</param>
/// <param name="Left">How many of them were left of the centreline and how many right. Null under 10.</param>
public sealed record RunwayPage(IReadOnlyList<PlaceOn> Landings, int? Beyond, int BeyondOf, int? Left, int? Right, int SideOf) : AnswerPage;
/// <param name="Point">Feet past the threshold.</param>
/// <param name="Side">Feet from the centreline, plus to the right.</param>
/// <param name="Exact">False: the place is "about".</param>
/// <param name="Across">In whole knots, plus from the left; <paramref name="Ahead"/> along the runway, plus from ahead.</param>
public sealed record PlaceOn(string Id, DateOnly Date, string? From, string? To, string? Runway, double? Point, double? Side, bool? Exact, double? G, string? Word,
    double? Across, double? Ahead) : PageFlight(Id, Date, From, To);

/// <param name="Flights">The last 20 on the type.</param>
/// <param name="Descent">Stable after a late start of the descent, and after all others.</param>
/// <param name="Form">How many of the first ten on the type and of the last ten were stable at 1,000 ft; the last null under 5.</param>
public sealed record StablePage(IReadOnlyList<GatesOn> Flights, PairView Descent, FormRow Form) : AnswerPage;
/// <param name="GoneAround">On an approach before the one that is judged.</param>
public sealed record GatesOn(string Id, DateOnly Date, string? From, string? To, IReadOnlyList<GateView> Gates, bool? GoneAround) : PageFlight(Id, Date, From, To);

/// <param name="Flights">The last 20 on the type.</param>
/// <param name="Stable">As <see cref="StablePage.Descent"/>.</param>
/// <param name="Form">The middle of how far off the plan the first ten on the type were, and the last ten; the last null under 5.</param>
public sealed record DescentPage(IReadOnlyList<DescentOn> Flights, PairView Stable, FormRow Form) : AnswerPage;
/// <param name="Minutes">Against the plan: plus is late. Not rounded, so it lies where it is judged.</param>
/// <param name="Level">Minutes flown level on the way down.</param>
public sealed record DescentOn(string Id, DateOnly Date, string? From, string? To, double? Minutes, double? Level, bool? Stable1000) : PageFlight(Id, Date, From, To);

/// <param name="Landings">The last 60 on the type with a wind.</param>
/// <param name="Touchdown">The G of the two groups the answer has. No difference is said of it.</param>
public sealed record WindPage(IReadOnlyList<PlaceOn> Landings, PairView Touchdown) : AnswerPage;

/// <param name="Landings">The last 60 on the type with the sim's time.</param>
public sealed record NightPage(IReadOnlyList<NightOn> Landings) : AnswerPage;
public sealed record NightOn(string Id, DateOnly Date, string? From, string? To, bool Night, double? G, string? Word, double? Rate, double? Side, bool? Exact)
    : PageFlight(Id, Date, From, To);

/// <summary>Minutes against the plan, plus is longer or later: the last 20 on the type, and the middle of each.</summary>
/// <param name="Form">How far the air time was off the plan, either way: the middle of the first ten on the type and of the last ten.</param>
public sealed record PlanPage(IReadOnlyList<PlanOn> Flights, AnswerFigure Air, AnswerFigure TaxiOut, AnswerFigure TaxiIn, AnswerFigure OffBlocks, AnswerFigure Stand,
    FormRow Form) : AnswerPage;
/// <param name="Calm">The air time with the wind taken out, where the plan's wind and the one met compare.</param>
public sealed record PlanOn(string Id, DateOnly Date, string? From, string? To, double? Air, double? Calm, double? TaxiOut, double? TaxiIn, double? OffBlocks, double? Stand)
    : PageFlight(Id, Date, From, To);

/// <param name="Newest">The flight whose wind is drawn: its two lines are in its own page.</param>
/// <param name="Flights">Those of the last <paramref name="Of"/> with a storm or rough air, told or met.</param>
public sealed record ToldPage(string Newest, IReadOnlyList<ToldOn> Flights, int Of) : AnswerPage;
public sealed record ToldOn(string Id, DateOnly Date, string? From, string? To, WeatherSides Weather) : PageFlight(Id, Date, From, To);
/// <summary>1 for yes, 0 for no. Null with a reason: can't tell; without one: still to come.</summary>
public sealed record WeatherSides(ToldSide StormTold, ToldSide StormMet, ToldSide RoughTold, ToldSide RoughMet)
{
    public static WeatherSides Of(BookRow row) =>
        new(Side(row, MetricKeys.ToldStorm), Side(row, MetricKeys.MetStorm), Side(row, MetricKeys.ToldRough), Side(row, MetricKeys.MetRough));

    internal static ToldSide Side(BookRow row, string key) =>
        row.Flight.WaitsFor(key) ? new(null, null) : row.Flight.Metric(key) is { } value ? new(value, null) : new(null, Answers.Why(row, key));
}

public sealed record RoutePage(IReadOnlyList<RouteOn> Flights) : AnswerPage;
/// <param name="Air">Whole minutes in the air, and what the plan had: null, as the other two against it, where the plan went to another airport.</param>
/// <param name="Wind">Along the way in knots: plus is from behind.</param>
/// <param name="Descent">Minutes against the plan: plus is late.</param>
/// <param name="Stand">On stand against the plan: plus is late.</param>
public sealed record RouteOn(string Id, DateOnly Date, string? From, string? To, double? Air, double? AirPlan, double? Wind, double? Descent, double? G, string? Word, double? Stand)
    : PageFlight(Id, Date, From, To);

/// <param name="Account">Of the newest evening.</param>
/// <param name="Steps">The middle of each of its steps, over the evenings before it.</param>
/// <param name="Evenings">The last 20.</param>
public sealed record EveningPage(AccountView Account, IReadOnlyList<StepMiddle> Steps, IReadOnlyList<EveningOn> Evenings) : AnswerPage;
/// <param name="Minutes">From Dispatch to off blocks.</param>
/// <param name="Middle">Of the five up to it.</param>
public sealed record EveningOn(string Id, DateOnly Date, string? From, string? To, double Minutes, double? Middle) : PageFlight(Id, Date, From, To);

/// <param name="Flights">The last 20 that kept it.</param>
/// <param name="Positions">Of the newest of them, by when it was seen first.</param>
public sealed record AtcPage(IReadOnlyList<AtcOn> Flights, IReadOnlyList<PositionOn> Positions) : AnswerPage;
/// <param name="Along">From take-off to landing without a hole.</param>
public sealed record AtcOn(string Id, DateOnly Date, string? From, string? To, IReadOnlyList<AtcStretch> Along) : PageFlight(Id, Date, From, To);
/// <param name="State">online, noneSeen or unknown.</param>
public sealed record AtcStretch(string State, DateTimeOffset From, DateTimeOffset To);
/// <summary>A position that was online where the aircraft was. It says nothing of a contact, and names no person.</summary>
public sealed record PositionOn(AtcKind Kind, string? Callsign, string? Name, DateTimeOffset From, DateTimeOffset To);

/// <summary>What stands on the page of each answer, from the same values as the answer. Pure, and it reads no track.</summary>
public static class AnswerPages
{
    /// <param name="answer">Of these rows.</param>
    /// <param name="rows">Oldest first.</param>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    /// <param name="choice">What the answer was asked with. What is usual, what changed and the first ten do not follow its range.</param>
    public static AnswerPageView Of(AnswerView answer, IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold, AnswerChoice? choice = null, int unread = 0)
    {
        choice ??= AnswerChoice.None;
        var (type, on) = Answers.OnType(rows, choice.Type);
        var asked = choice == AnswerChoice.None ? null : Split.Asked(answer.Id, choice, type, on, unread > 0, new(centrelineTold));
        if (answer.State != Answers.Answered && answer.Id != "stable") return new(answer, null) { Asked = asked };
        var ranged = Split.In(on, choice.Range);
        var ways = new SetWays(rows, new(centrelineTold));
        return new(answer, answer.Id switch
        {
            "landing" => Landing(on, choice.Range is null ? on : ranged, centrelineTold),
            "runway" => Runway(ranged, centrelineTold),
            // A flight that is still to be worked out is left out: its gates would read as not recorded.
            "stable" => new StablePage(ranged.Where(r => !r.Flight.WaitsFor(MetricKeys.Stable)).Select(r => new GatesOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, r.Flight.Gates,
                Answers.GoneAround(r))).ToList(), Together.DescentAndStable(on, type, ways), FromFive(LogbookQueries.Approaches(on))),
            "descent" => new DescentPage(ranged.Select(r => new DescentOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, Answers.DescentOff(r),
                Told(r, MetricKeys.DescentLevel), r.Stable1000)).ToList(), Together.DescentAndStable(on, type, ways), FromFive(LogbookQueries.Descents(on))),
            "wind" => new WindPage(on.Where(r => Told(r, MetricKeys.LandingCrosswind) is not null).TakeLast(InsightsRules.DrawnLandings)
                .Select(r => Place(r, centrelineTold)).ToList(), Together.CrosswindAndTouchdown(on, type, ways)),
            "night" => new NightPage(on.Where(r => Together.AtNight(r) is not null).TakeLast(InsightsRules.DrawnLandings).Select(r => new NightOn(r.Flight.Id, r.Date,
                r.Flight.Departure, r.To, Together.AtNight(r)!.Value, G(r, centrelineTold), r.Touchdown.Word, Told(r, "landing.rate"),
                LogbookQueries.SideOf(r, centrelineTold), LogbookQueries.ExactOf(r))).ToList()),
            "plan" => Plan(ranged, LogbookQueries.AirTimes(on)),
            "told" => Weather(rows),
            // A plan for another airport is no plan for this route.
            "route" => new RoutePage(SameRoute.UpTo(rows, rows[^1]).Select(r => new RouteOn(r.Flight.Id, r.Date, r.Flight.Departure, r.End, Told(r, "flight.airTime"),
                r.To is null ? null : Told(r, "flight.airTimePlan"), Told(r, "flight.tailwind"), r.To is null ? null : Usual.Value(r, Usual.Descent, centrelineTold), G(r, centrelineTold), r.Touchdown.Word,
                EveningAccount.Of(r).AtStand)).ToList()),
            "evening" => Evening(rows),
            "atc" => Atc(rows),
            _ => null,
        }) { Asked = asked };
    }

    private static double? G(BookRow r, Func<BookRow, bool> centrelineTold) => Usual.Value(r, Usual.Touchdown, centrelineTold);

    /// <summary>A value in whole numbers. Null: can't tell, or still to come.</summary>
    internal static double? Told(BookRow row, string key) => !row.Flight.WaitsFor(key) && row.Flight.Metric(key) is { } value ? Answers.Whole(value) : null;

    /// <summary>Under five the flights stand alone, without a middle.</summary>
    private static FormRow FromFive(FormRow form) =>
        form.Last10.Counted < InsightsRules.AnswerFlights ? form with { Last10 = form.Last10 with { Value = null } } : form;

    /// <param name="drawn">The newest of them, or all.</param>
    private static LandingPage Landing(IReadOnlyList<BookRow> on, IReadOnlyList<BookRow> drawn, Func<BookRow, bool> centrelineTold)
    {
        var told = on.Where(r => G(r, centrelineTold) is not null).ToList();
        var toGo = Answers.ToGo(on, ["landing.g"]);
        var form = FromFive(LogbookQueries.Touchdowns(on));
        var middles = toGo == 0 ? LogbookQueries.Rolling(told.Select(r => G(r, centrelineTold)!.Value).ToList(), InsightsRules.Window) : new double?[told.Count];
        return new(told.Select((r, i) => new TouchdownOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, G(r, centrelineTold)!.Value, r.Touchdown.Word, Told(r, "landing.rate"),
                Told(r, MetricKeys.LandingCrosswind), middles[i])).TakeLast(drawn.Count(r => G(r, centrelineTold) is not null)).ToList(),
            Usual.Of(on, centrelineTold)[^1].Measures.Single(m => m.Id == Usual.Touchdown), form, drawn.Count == on.Count ? toGo : Answers.ToGo(drawn, ["landing.g"]));
    }

    private static PlaceOn Place(BookRow r, Func<BookRow, bool> centrelineTold) => new(r.Flight.Id, r.Date, r.Flight.Departure, r.To, BeforeYouGo.RunwayOf(r),
        Usual.Value(r, Usual.Point, centrelineTold), LogbookQueries.SideOf(r, centrelineTold), LogbookQueries.ExactOf(r), G(r, centrelineTold), r.Touchdown.Word,
        Told(r, MetricKeys.LandingCrosswind), Told(r, MetricKeys.LandingHeadwind));

    private static RunwayPage Runway(IReadOnlyList<BookRow> last20, Func<BookRow, bool> centrelineTold)
    {
        var places = last20.Select(r => Place(r, centrelineTold)).Where(p => (p.Point ?? p.Side) is not null).ToList();
        var points = places.Select(p => p.Point).OfType<double>().ToList();
        var sides = places.Select(p => p.Side).OfType<double>().ToList();
        int? From10(int count, int of) => of >= InsightsRules.PlaceLandings ? count : null;
        return new(places, From10(points.Count(p => p > InsightsRules.GoalPointFeet), points.Count), points.Count,
            From10(sides.Count(s => s < 0), sides.Count), From10(sides.Count(s => s > 0), sides.Count), sides.Count);
    }

    private static PlanPage Plan(IReadOnlyList<BookRow> last20, FormRow form)
    {
        var flights = last20.Select(r =>
        {
            var account = EveningAccount.Of(r);
            double? Part(string id) => account.Parts.Single(p => p.Id == id).Shown;
            var calm = r.Flight.WaitsFor(MetricKeys.WindPassed, "flight.airTime", "flight.airTimeExpected") || !Answers.WindCompares(r) ? null : Answers.OffPlan(r, plan: "flight.airTimeExpected");
            return new PlanOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, Answers.OffPlan(r), calm, Part(EveningAccount.TaxiOut), Part(EveningAccount.TaxiIn),
                Part(EveningAccount.BeforeOffBlocks), account.AtStand);
        }).ToList();
        AnswerFigure Middle(Func<PlanOn, double?> of)
        {
            var told = flights.Select(of).OfType<double>().ToList();
            return new(told.Count < InsightsRules.AnswerFlights ? null : Answers.Whole(LogbookQueries.Median(told)!.Value), told.Count, flights.Count, 0);
        }
        return new(flights, Middle(f => f.Air), Middle(f => f.TaxiOut), Middle(f => f.TaxiIn), Middle(f => f.OffBlocks), Middle(f => f.Stand), form);
    }

    private static ToldPage Weather(IReadOnlyList<BookRow> rows)
    {
        var last = rows.TakeLast(InsightsRules.Last).ToList();
        return new(rows[^1].Flight.Id, last.Select(r => new ToldOn(r.Flight.Id, r.Date, r.Flight.Departure, r.End, WeatherSides.Of(r)))
            .Where(f => f.Weather is { StormTold.Value: 1 } or { StormMet.Value: 1 } or { RoughTold.Value: 1 } or { RoughMet.Value: 1 }).ToList(), last.Count);
    }

    private static EveningPage? Evening(IReadOnlyList<BookRow> rows)
    {
        if (Answers.StepsOf(rows) is not ({ }, { } account, { } steps)) return null;
        var evenings = rows.Where(r => Insights.Evenings.Minutes(r.Flight) is not null).TakeLast(InsightsRules.Last).ToList();
        var minutes = evenings.Select(r => Answers.Whole(Insights.Evenings.Minutes(r.Flight)!.Value)).ToList();
        var middles = LogbookQueries.Rolling(minutes, InsightsRules.ShortWindow);
        return new(LogbookQueries.Account(account), steps,
            evenings.Select((r, i) => new EveningOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, minutes[i], middles[i])).ToList());
    }

    private static AtcPage Atc(IReadOnlyList<BookRow> rows)
    {
        var kept = rows.Where(r => Answers.InTheAir(r.Flight).Known > TimeSpan.Zero).TakeLast(InsightsRules.Last).ToList();
        return new(kept.Select(r => new AtcOn(r.Flight.Id, r.Date, r.Flight.Departure, r.To, Along(r.Flight))).ToList(),
            kept[^1].Flight.Atc.Where(s => s is { Kind: not (AtcKind.NoneSeen or AtcKind.Unknown), To: not null }).OrderBy(s => s.From)
                .Select(s => new PositionOn(s.Kind, s.Callsign, s.Name, s.From, s.To!.Value)).ToList());
    }

    /// <summary>The air time cut where something changes. What nothing is kept of is not known.</summary>
    private static IReadOnlyList<AtcStretch> Along(LogbookFlight flight)
    {
        if (flight is not { TakeOff: { } off, Landed: { } on }) return [];
        var spans = flight.Atc.Where(s => s.To > off && s.From < on).ToList();
        var cuts = spans.SelectMany(s => new[] { s.From, s.To!.Value }).Where(t => t > off && t < on).Append(off).Append(on).Distinct().Order().ToList();
        List<AtcStretch> along = [];
        for (var i = 1; i < cuts.Count; i++)
        {
            var (from, to) = (cuts[i - 1], cuts[i]);
            var there = spans.Where(s => s.From <= from && s.To >= to).ToList();
            var state = there.Any(s => s.Kind is not (AtcKind.NoneSeen or AtcKind.Unknown)) ? "online" : there.Any(s => s.Kind == AtcKind.NoneSeen) ? "noneSeen" : "unknown";
            if (along.Count > 0 && along[^1].State == state) along[^1] = along[^1] with { To = to };
            else along.Add(new(state, from, to));
        }
        return along;
    }
}
