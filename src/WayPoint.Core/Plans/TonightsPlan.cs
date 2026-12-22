using System.Text.RegularExpressions;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

public abstract record Verdict
{
    public sealed record Tonights : Verdict;
    /// <summary>Tonight's by its time or id, with another airport. Only the differing side is set.</summary>
    public sealed record Differs(string? From, string? To) : Verdict;
    public sealed record NotTonights(TimeSpan Age) : Verdict;
    /// <summary>On an airline flight: the plan does not carry vAMSYS's tag, so it is not the airline's.</summary>
    public sealed record NoAirlineTag : Verdict;
    /// <summary>The plan of a cancelled flight, or on an airline flight one that could be.</summary>
    public sealed record Cancelled : Verdict;

    public string Word => this switch { Tonights => "tonights", Differs => "differs", NoAirlineTag => "notAirline", Cancelled => "cancelled", _ => "notTonights" };
}

/// <summary>Tonight's plan: made after Start or carrying this flight's static_id, with the typed airports. Of a planner that keeps no tag, <see cref="PlanMatch"/> found it first.</summary>
public static partial class TonightsPlan
{
    /// <summary>An older plan "Use this plan" may take, up to this long before Start.</summary>
    public static readonly TimeSpan OlderThanStart = TimeSpan.FromHours(12);

    [GeneratedRegex(@"^vamsys-[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AirlineTag();

    /// <summary>
    /// A booking can't be told from the one a cancelled flight never read, so on an airline flight only a plan made after
    /// the newest cancel of an airline flight counts.
    /// </summary>
    public static bool OfCancelled(PlanSummary plan, bool airline, IReadOnlyList<CancelledFlight> cancelled) =>
        cancelled.Any(c => c.StaticId == plan.StaticId || c.RequestIds.Contains(plan.RequestId)
            || (airline && c.Airline && plan.MadeAt <= c.At));

    /// <summary>The number is never read: only the tag shows the plan was made by vAMSYS.</summary>
    public static bool IsAirlinePlan(PlanSummary plan) => plan.StaticId is { } id && AirlineTag().IsMatch(id);

    /// <param name="accepted">The request id of an older plan the pilot chose with "Use this plan". On a SimBrief flight it
    /// counts even when it was a cancelled flight's: choosing it again says so.</param>
    /// <param name="tags">False for a planner that keeps no tag: an airline's plan can then show none.</param>
    public static Verdict Judge(PlanSummary plan, StartInfo start, string staticId, IReadOnlyList<CancelledFlight> cancelled,
        string? accepted = null, bool tags = true)
    {
        var airline = Setup.Tools.Airline(start.Scenario);
        if (airline && tags && !IsAirlinePlan(plan)) return new Verdict.NoAirlineTag();
        var chosen = plan.RequestId == accepted;
        if (!(chosen && !airline) && OfCancelled(plan, airline, cancelled)) return new Verdict.Cancelled();
        var own = chosen || (!airline && plan.StaticId == staticId);
        if (plan.MadeAt <= start.At && !own) return new Verdict.NotTonights(start.At - plan.MadeAt);
        // The flight is picked in vAMSYS: until its plan is there, no airport is known that it could differ from.
        if (airline && start.From == "") return new Verdict.Tonights();
        var from = plan.Origin.Icao == start.From ? null : plan.Origin.Icao;
        var to = plan.Destination.Icao == start.To ? null : plan.Destination.Icao;
        return from is null && to is null ? new Verdict.Tonights() : new Verdict.Differs(from, to);
    }

    /// <summary>
    /// A plan "Use this plan" may take though it was made before Start: vAMSYS's own on an airline flight, with the flight's
    /// airports if it has any, under 12 h older than Start, and not one a completed or cancelled flight already used.
    /// </summary>
    public static bool Acceptable(PlanSummary plan, StartInfo start, IReadOnlySet<string> flown, IReadOnlyList<CancelledFlight> cancelled, bool tags = true) =>
        (!Setup.Tools.Airline(start.Scenario) || !tags || IsAirlinePlan(plan)) && !OfCancelled(plan, Setup.Tools.Airline(start.Scenario), cancelled)
        && (start.From == "" || (plan.Origin.Icao == start.From && plan.Destination.Icao == start.To))
        && start.At - plan.MadeAt < OlderThanStart && !flown.Contains(plan.RequestId);
}
