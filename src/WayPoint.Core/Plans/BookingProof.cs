namespace WayPoint.Core.Plans;

/// <summary>Whether a plan is that of a booking that was read as open. Only the first two make it so without asking.</summary>
public enum PlanOfBooking
{
    /// <summary>The booking's page links it.</summary>
    Linked,
    /// <summary>It carries the airline's tag with the booking's number.</summary>
    Numbered,
    /// <summary>The airports are the booking's, and nothing says more.</summary>
    NotProven,
    /// <summary>It is another flight's: never taken.</summary>
    Other,
    /// <summary>A flight in the logbook was made on it: never offered.</summary>
    Flown,
}

/// <summary>The open booking a flight is started with, as its own page said it.</summary>
/// <param name="Number">Never in a view, a log or a notification.</param>
/// <param name="PlanId">The plan its page links to.</param>
public sealed record BookedFlight(string From, string To, string? Number, string? PlanId)
{
    public override string ToString() => nameof(BookedFlight);
}

public static class BookingProof
{
    /// <param name="tag">What the tag of the airline's plans begins with; null when they are not known by one.</param>
    /// <param name="flown">The plans completed flights were made on.</param>
    public static PlanOfBooking Of(PlanSummary plan, BookedFlight booking, string? tag, IReadOnlySet<string> flown)
    {
        if (flown.Contains(plan.RequestId)) return PlanOfBooking.Flown;
        if (plan.Origin.Icao != booking.From || plan.Destination.Icao != booking.To) return PlanOfBooking.Other;
        if (booking.PlanId is { } linked && linked == plan.RequestId) return PlanOfBooking.Linked;
        if (tag is null) return PlanOfBooking.NotProven;
        if (!TonightsPlan.IsAirlinePlan(plan, tag)) return PlanOfBooking.Other;
        return booking.Number is { } number && plan.StaticId == tag + number ? PlanOfBooking.Numbered : PlanOfBooking.NotProven;
    }
}
