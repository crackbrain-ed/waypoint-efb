using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>The presses that bring a plan in, as the pilot makes them: nothing is read without one.</summary>
internal static class PlanPresses
{
    /// <summary>"I've booked it" or "I've generated it": the ticket of its one read.</summary>
    public static ReadTicket PressedTicket(this FlightSession session)
    {
        // A plan chosen on Fly is read by the Dispatch press itself.
        if (session.TakeWantedRead() is { } start) return start;
        var (result, ticket) = session.PlanRead(session.FlightId!, ReadReason.MadeThePlan);
        Assert.Equal(CommandResult.Ok, result);
        return ticket!;
    }

    /// <summary>The read, then "Use this plan" on what it found.</summary>
    public static void ReadAndUse(this PlanFlow flow, SimBriefRead.Got got, DateTimeOffset at)
    {
        flow.Read(got, at);
        flow.UseOffered(got.Plan.RequestId, at);
    }
}
