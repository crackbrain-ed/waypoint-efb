using System.Text.Json.Serialization;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>A part of the way between the plan and the stand, or what is inside one.</summary>
/// <param name="Minutes">Longer than planned is plus. Null: can't tell. It is worked with and not sent: a page has whole minutes.</param>
/// <param name="Shown">In whole minutes, so that all of them add up to what is shown of the whole. Set exactly when <paramref name="Minutes"/> is.</param>
/// <param name="Reason">Why it can't be told: one of <see cref="Reasons"/> or of <see cref="EveningAccount"/>.</param>
public sealed record AccountPart(string Id, [property: JsonIgnore] double? Minutes, int? Shown, string? Reason)
{
    /// <summary>What the plan had for it, in whole minutes. Null: its <see cref="Reason"/> says why. It is not sent with the part.</summary>
    [JsonIgnore] public int? Planned { get; init; }
    /// <summary>What the part took, in whole minutes; null before off blocks and where it can't be told.</summary>
    public int? Took { get; init; }
    /// <summary>Of the air alone: the wind, the rest and, where there was one, the pause. Empty when it is not cut.</summary>
    public IReadOnlyList<AccountPart> Inside { get; init; } = [];
    /// <summary>Of the air alone: why it is told whole.</summary>
    public string? Whole { get; init; }
}

/// <summary>One service at the stand.</summary>
/// <param name="Minutes">All its runs together, each from its start to its end, whatever ran beside it, in whole minutes. Null: can't tell, which is also so for one that was never called.</param>
/// <param name="Runs">How many runs were noticed. Null: can't tell.</param>
/// <param name="Whole">Those seen from start to end. Only their minutes are in the step, so with fewer than <paramref name="Runs"/> it may hold too few.</param>
public sealed record ServiceLength(StandService Service, int? Minutes, int? Runs, int Whole)
{
    /// <summary>At least one of its runs is in the step.</summary>
    public bool Counted => Whole > 0;
}

/// <param name="Parts">The four, in the order they were flown.</param>
/// <param name="AtStand">The difference at the stand in whole minutes. Null when a part can't be told.</param>
/// <param name="Evening">From Dispatch to off blocks, in whole minutes. Null when it can't be told; then there are no steps.</param>
/// <param name="Steps">What is inside <paramref name="Evening"/>: the five, always in the same order. Those with a value add up to it.</param>
/// <param name="Services">Boarding, fuel and catering. They overlap, so their lengths are never added up.</param>
/// <param name="Largest">The step with the most minutes, as they are shown.</param>
/// <param name="Pushback">The minutes of taxi out in which the pushback ran. Null: nothing is said of it.</param>
/// <param name="NewPlanAt">When a newer plan was read, in minutes from Dispatch.</param>
public sealed record AccountView(
    IReadOnlyList<AccountPart> Parts, int? AtStand, int? Evening, IReadOnlyList<AccountPart> Steps, IReadOnlyList<ServiceLength> Services,
    string? Largest, int? Pushback, IReadOnlyList<double> NewPlanAt)
{
    /// <summary>Two of the services with a length ran at the same time.</summary>
    public bool ServicesOverlap { get; init; }
}

/// <summary>
/// The minutes between the plan and the stand, cut into parts that add up, and the time before off blocks cut into its steps.
/// It says what took how long, never why. Pure.
/// </summary>
public static class EveningAccount
{
    public const string BeforeOffBlocks = "beforeOffBlocks", TaxiOut = "taxiOut", Air = "air", TaxiIn = "taxiIn";
    public const string Wind = "wind", Rest = "rest", Paused = "paused";
    /// <summary>The step beside the four kinds of <see cref="Evenings"/>.</summary>
    public const string Services = "services";

    /// <summary>The plan was read after off blocks, so it is not the one the flight left with.</summary>
    public const string PlanReadLate = "planReadLate";
    /// <summary>The plan's off blocks is of another day, or as good as.</summary>
    public const string PlanOfAnotherDay = "planOfAnotherDay";
    /// <summary>There was a go-around: its minutes are neither the wind nor the rest.</summary>
    public const string GoAround = "goAround";
    /// <summary>The flight is from before the times of the services were kept.</summary>
    public const string NotKept = "notKept";
    /// <summary>A service was seen to begin, and none was seen from start to end.</summary>
    public const string NoEnd = "noEnd";

    private const double Second = 1.0 / 60;
    private static readonly string[] StepOrder = [Evenings.WayPoint, Evenings.Tool, Services, Evenings.Pilot, Evenings.Unknown];
    private static readonly StandService[] AtTheStand = [StandService.Boarding, StandService.Fuel, StandService.Catering];

    public static AccountView Of(BookRow row)
    {
        var flight = row.Flight;
        var parts = PartsOf(row);
        // The four times of the plan and of the flight are the same ones in each part, so their sum is the difference at the stand.
        int? atStand = null;
        if (parts.All(p => p.Minutes is not null))
        {
            atStand = Round(parts.Sum(p => p.Minutes!.Value));
            parts = InWhole(parts, atStand.Value);
        }
        parts = parts.Select(p => p is { Id: Air, Inside.Count: > 0, Shown: { } shown } ? p with { Inside = InWhole(p.Inside, shown) } : p).ToList();

        var evening = Evenings.Minutes(flight) is { } minutes ? Round(minutes) : (int?)null;
        var steps = evening is { } all ? StepsOf(flight, all) : [];
        return new(parts, atStand, evening, steps, AtTheStand.Select(s => LengthOf(flight, s)).ToList(),
            steps.Where(s => s.Shown > 0).MaxBy(s => s.Shown)?.Id, PushbackOf(flight), Evenings.NewPlans(flight)) { ServicesOverlap = Overlap(flight) };
    }

    /// <summary>The pieces of <see cref="Evenings.Split"/>, with the services cut out of the time not told apart. No other piece changes.</summary>
    public static IReadOnlyList<Piece> Split(LogbookFlight flight)
    {
        var pieces = Evenings.Split(flight);
        if (pieces.Count == 0) return pieces;
        var ran = Ran(flight);
        List<Piece> cut = [];
        foreach (var piece in pieces)
        {
            if (piece.Kind != Evenings.Unknown) { cut.Add(piece); continue; }
            var at = piece.From;
            foreach (var (from, to) in ran)
            {
                var (a, b) = (Math.Max(from, at), Math.Min(to, piece.To));
                if (b <= a) continue;
                if (a > at) cut.Add(piece with { From = at, To = a });
                cut.Add(new(Services, a, b));
                at = b;
            }
            if (piece.To > at) cut.Add(piece with { From = at });
        }
        return cut;
    }

    /// <summary>When at least one service ran, in minutes from Dispatch: in order, and no moment twice.</summary>
    private static List<(double From, double To)> Ran(LogbookFlight flight)
    {
        List<(double From, double To)> ran = [];
        foreach (var (from, to) in AtTheStand.SelectMany(s => RunsOf(flight, s)).Where(r => r.Length is not null)
            .Select(r => ((r.From!.Value - flight.StartAt!.Value).TotalMinutes, (r.To!.Value - flight.StartAt!.Value).TotalMinutes)).Order())
            if (ran is [.., var last] && from <= last.To) ran[^1] = (last.From, Math.Max(last.To, to));
            else ran.Add((from, to));
        return ran;
    }

    /// <summary>What the loading program says of its phases is no service.</summary>
    private static List<ServiceRow> RunsOf(LogbookFlight flight, StandService service) =>
        flight.Services.Where(r => r.Source == ServiceSource.Handling && r.Service == service).ToList();

    private static bool Overlap(LogbookFlight flight)
    {
        var runs = AtTheStand.Where(s => LengthOf(flight, s).Minutes is not null).SelectMany(s => RunsOf(flight, s)).ToList();
        return runs.Any(a => runs.Any(b => a.Service != b.Service && a.From < b.To && b.From < a.To));
    }

    private static ServiceLength LengthOf(LogbookFlight flight, StandService service)
    {
        var runs = RunsOf(flight, service);
        var whole = runs.Count(r => r.Length is not null);
        return new(service, whole > 0 && whole == runs.Count ? Round(runs.Sum(r => r.Length!.Value.TotalMinutes)) : null,
            runs.Count == 0 || runs.Any(r => r.Run > ServiceWatch.MaxRuns) ? null : runs.Count, whole);
    }

    private static IReadOnlyList<AccountPart> StepsOf(LogbookFlight flight, int all)
    {
        var minutes = Split(flight).GroupBy(p => p.Kind).ToDictionary(g => g.Key, g => g.Sum(p => p.To - p.From));
        var runs = AtTheStand.SelectMany(s => RunsOf(flight, s)).ToList();
        var read = runs.Any(r => r.Length is not null);
        var why = flight.ServicesNotKept ? NotKept : runs.Any(r => r is { From: not null, To: null }) ? NoEnd : runs.Count > 0 ? Reasons.NoTimes : Reasons.NotRecorded;
        var steps = StepOrder.Select(id => id == Services && !read
            ? CantTell(id, why)
            : Told(id, minutes.GetValueOrDefault(id))).ToList();
        var whole = InWhole(steps.Where(s => s.Minutes is not null).ToList(), all).ToDictionary(s => s.Id);
        return steps.Select(s => whole.GetValueOrDefault(s.Id, s)).ToList();
    }

    private static IReadOnlyList<AccountPart> PartsOf(BookRow row)
    {
        var flight = row.Flight;
        var plan = flight.PlanTimes;
        var none = flight.PlanUnread ? Reasons.PlanUnread : plan is null ? flight.HasPlan ? Reasons.NoPlanTimes : Reasons.NoPlan
            : plan.PickedAt > flight.OffBlocks ? PlanReadLate : null;
        // Ended elsewhere, or it can't be told where: the plan's way there says nothing about the one flown.
        var elsewhere = none ?? (row.To is null ? row.ToReason ?? Reasons.NotRecorded : null);

        AccountPart Part(string id, string? why, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset? planFrom, DateTimeOffset? planTo)
        {
            var took = Minutes(from, to);
            var planned = Minutes(planFrom, planTo);
            why ??= planned is null ? Reasons.NoPlanTimes : null;
            var plan = why is null ? Round(planned!.Value) : (int?)null;
            why ??= took is null ? Reasons.NoTimes : null;
            return (why is null ? Told(id, took!.Value - planned!.Value) : CantTell(id, why)) with { Planned = plan, Took = took is { } t ? Round(t) : null };
        }

        AccountPart before;
        if (none is not null) before = CantTell(BeforeOffBlocks, none);
        else if (plan!.OffBlocks is not { } planned) before = CantTell(BeforeOffBlocks, Reasons.NoPlanTimes);
        else if (flight.OffBlocks is not { } left) before = CantTell(BeforeOffBlocks, Reasons.NoTimes);
        else if ((left - planned).Duration() > TimeSpan.FromHours(InsightsRules.SamePlanHours)) before = CantTell(BeforeOffBlocks, PlanOfAnotherDay);
        else before = Told(BeforeOffBlocks, (left - planned).TotalMinutes);

        return
        [
            before,
            Part(TaxiOut, none, flight.OffBlocks, flight.TakeOff, plan?.OffBlocks, plan?.TakeOff),
            Cut(flight, Part(Air, elsewhere, flight.TakeOff, flight.Landed, plan?.TakeOff, plan?.Landing)),
            Part(TaxiIn, elsewhere, flight.Landed, flight.OnBlocks, plan?.Landing, plan?.OnBlocks),
        ];
    }

    /// <summary>The air as the wind and the rest. The air time leaves the pauses out, so they stand beside the two: with them it adds up.</summary>
    private static AccountPart Cut(LogbookFlight flight, AccountPart air)
    {
        if (air.Minutes is not { } minutes) return air;
        double? Of(string key) => flight.Metric(key);
        string? Why(string key) => flight.Metrics.FirstOrDefault(m => m.Key == key) is { } m ? m.Reason : Reasons.NotRecorded;
        if (Of(FlightMetrics.GoArounds) > 0) return air with { Whole = GoAround };
        foreach (var key in new[] { FlightMetrics.GoArounds, "flight.airTime", "flight.airTimePlan", "flight.airTimeExpected" })
            if (Why(key) is { } reason) return air with { Whole = reason };

        var (flown, planned, expected) = (Of("flight.airTime")!.Value, Of("flight.airTimePlan")!.Value, Of("flight.airTimeExpected")!.Value);
        // The values are kept from an earlier look: they must be of the plan that is here.
        if (Math.Abs(planned - Minutes(flight.PlanTimes!.TakeOff, flight.PlanTimes.Landing)!.Value) > Second) return air with { Whole = Reasons.NoPlanTimes };
        var paused = minutes - (flown - planned);
        // Under a second is only how finely the times are kept.
        if (paused < -Second) return air with { Whole = Reasons.NoTimes };
        List<AccountPart> inside = [Told(Wind, expected - planned), Told(Rest, flown - expected)];
        if (paused > Second) inside.Add(Told(Paused, paused));
        return air with { Inside = inside };
    }

    /// <summary>From off blocks or its own start, whichever is later, to its end; of more than one run the minutes together. Nothing is said unless each was seen from start to end.</summary>
    private static int? PushbackOf(LogbookFlight flight)
    {
        var runs = RunsOf(flight, StandService.Pushback);
        if (runs.Any(r => r.Length is null) || flight is not { OffBlocks: { } off, TakeOff: { } up }) return null;
        var pushed = runs.Sum(r => Math.Max(0, ((r.To < up ? r.To.Value : up) - (r.From > off ? r.From.Value : off)).TotalMinutes));
        return Round(pushed) is > 0 and var minutes ? minutes : null;
    }

    private static double? Minutes(DateTimeOffset? from, DateTimeOffset? to) => from is { } a && to is { } b && b >= a ? (b - a).TotalMinutes : null;

    private static AccountPart Told(string id, double minutes) => new(id, minutes, Round(minutes), null);
    private static AccountPart CantTell(string id, string reason) => new(id, null, null, reason);

    /// <summary>A half goes away from zero, also a half that adding up left a hair short.</summary>
    private static int Round(double minutes) => (int)Math.Round(Math.Round(minutes, 6), MidpointRounding.AwayFromZero);

    /// <summary>The parts in whole minutes that add up to <paramref name="total"/>. What rounding leaves over goes to the largest.</summary>
    private static IReadOnlyList<AccountPart> InWhole(IReadOnlyList<AccountPart> parts, int total)
    {
        var shown = parts.Select(p => Round(p.Minutes!.Value)).ToArray();
        for (var over = total - shown.Sum(); over != 0; over -= Math.Sign(over))
        {
            // Minute by minute, so that no part passes zero. Where all are zero it goes to one that points the same way.
            var largest = Enumerable.Range(0, shown.Length).MaxBy(i =>
                (Math.Abs(shown[i]), Math.Sign(parts[i].Minutes!.Value) == Math.Sign(over), Math.Abs(parts[i].Minutes!.Value)));
            shown[largest] += Math.Sign(over);
        }
        return parts.Select((p, i) => p with { Shown = shown[i] }).ToList();
    }
}
