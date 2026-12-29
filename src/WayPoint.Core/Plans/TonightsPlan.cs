using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

public abstract record Verdict
{
    public sealed record Tonights : Verdict;
    /// <summary>Tonight's by its time or id, with another airport. Only the differing side is set.</summary>
    public sealed record Differs(string? From, string? To) : Verdict;
    public sealed record NotTonights(TimeSpan Age) : Verdict;
    /// <summary>On an airline flight: the plan does not carry the airline's tag, so it is not the airline's.</summary>
    public sealed record NoAirlineTag : Verdict;
    /// <summary>On an airline flight whose airline's plugin was not taken: nobody can tell whether the plan is the booking's.</summary>
    public sealed record Unsure : Verdict;
    /// <summary>The plan of a cancelled flight, or on an airline flight one that could be.</summary>
    public sealed record Cancelled : Verdict;
    /// <summary>On a flight started with an open booking: the plan of another flight. Never taken.</summary>
    public sealed record AnotherFlights : Verdict;

    public string Word => this switch { Tonights => "tonights", Differs => "differs", NoAirlineTag => "notAirline", Unsure => "cantTell", Cancelled => "cancelled", AnotherFlights => "another", _ => "notTonights" };
}

/// <summary>Tonight's plan: made after Start or carrying this flight's static_id, with the typed airports. Of a planner that keeps no tag, <see cref="PlanMatch"/> found it first.</summary>
public static class TonightsPlan
{
    /// <summary>An older plan "Use this plan" may take, up to this long before Start.</summary>
    public static readonly TimeSpan OlderThanStart = TimeSpan.FromHours(12);

    /// <summary>
    /// A booking can't be told from the one a cancelled flight never read, so on an airline flight only a plan made after
    /// the newest cancel of an airline flight counts.
    /// </summary>
    public static bool OfCancelled(PlanSummary plan, bool airline, IReadOnlyList<CancelledFlight> cancelled) =>
        cancelled.Any(c => c.StaticId == plan.StaticId || c.RequestIds.Contains(plan.RequestId)
            || (airline && c.Airline && plan.MadeAt <= c.At));

    /// <summary>The number is never read: only the tag shows the plan was made by the airline.</summary>
    /// <param name="tag">What the airline's plugin says such a tag begins with. Digits and nothing else follow it.</param>
    public static bool IsAirlinePlan(PlanSummary plan, string tag) => plan.StaticId is { } id && id.Length > tag.Length
        && id.StartsWith(tag, StringComparison.Ordinal) && id.AsSpan(tag.Length).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <param name="start">With the flight's plugins, which say whether it is an airline's.</param>
    /// <param name="accepted">The request id of an older plan the pilot chose with "Use this plan". It
    /// counts even when it was a cancelled flight's: choosing it says so.</param>
    /// <param name="tag">On an airline flight: what the tag of its plans begins with. Null when they are not known by one, because the pilot
    /// makes them, they are matched by their values, or the planner keeps no tag.</param>
    /// <param name="unsure">Nothing says how the airline's plans are known: none counts but the one the pilot chose.</param>
    public static Verdict Judge(PlanSummary plan, StartInfo start, string staticId, IReadOnlyList<CancelledFlight> cancelled,
        string? accepted = null, string? tag = null, bool unsure = false)
    {
        var airline = start.Plugins is { Booked: true };
        if (airline && tag is not null && !IsAirlinePlan(plan, tag)) return new Verdict.NoAirlineTag();
        var chosen = plan.RequestId == accepted;
        if (!chosen && OfCancelled(plan, airline, cancelled)) return new Verdict.Cancelled();
        if (unsure && !chosen) return new Verdict.Unsure();
        var own = chosen || (!airline && plan.StaticId == staticId);
        if (plan.MadeAt <= start.At && !own) return new Verdict.NotTonights(start.At - plan.MadeAt);
        // The flight is picked at the airline: until its plan is there, no airport is known that it could differ from.
        if (airline && start.From == "") return new Verdict.Tonights();
        var from = plan.Origin.Icao == start.From ? null : plan.Origin.Icao;
        var to = plan.Destination.Icao == start.To ? null : plan.Destination.Icao;
        return from is null && to is null ? new Verdict.Tonights() : new Verdict.Differs(from, to);
    }

    /// <summary>
    /// The same on a flight started with an open booking. The booking was read as open for this very press, so neither the time of the plan
    /// nor a stop before it says anything against a plan that is proven, or that the pilot said yes to.
    /// </summary>
    public static Verdict Judge(PlanSummary plan, BookedFlight booking, string? accepted, string? tag, IReadOnlySet<string> flown) =>
        BookingProof.Of(plan, booking, tag, flown) switch
        {
            PlanOfBooking.Linked or PlanOfBooking.Numbered => new Verdict.Tonights(),
            PlanOfBooking.NotProven => plan.RequestId == accepted ? new Verdict.Tonights() : new Verdict.Unsure(),
            _ => new Verdict.AnotherFlights(),
        };

    /// <summary>
    /// A plan "Use this plan" may take though it was made before Start: the airline's own on an airline flight, with the flight's
    /// airports if it has any, under 12 h older than Start, and not one a completed flight already used. A cancelled flight's may be taken: its booking can still be open.
    /// </summary>
    public static bool Acceptable(PlanSummary plan, StartInfo start, IReadOnlySet<string> flown, string? tag = null) =>
        (start.Plugins is not { Booked: true } || tag is null || IsAirlinePlan(plan, tag))
        && (start.From == "" || (plan.Origin.Icao == start.From && plan.Destination.Icao == start.To))
        && start.At - plan.MadeAt < OlderThanStart && !flown.Contains(plan.RequestId);
}
