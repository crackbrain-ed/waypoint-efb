using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>Which aircraft a flight was flown on: the one rule for the debrief and the logbook.</summary>
internal static class AircraftOf
{
    public static string? Type(StoredFlight flight, PlanSummary? plan) =>
        First(flight.State.Values?.AircraftType.Value, flight.State.Pick?.AircraftType, plan?.AircraftIcao);

    public static string? Registration(StoredFlight flight, PlanSummary? plan) =>
        First(flight.State.Values?.Registration.Value, flight.State.Pick?.Registration, plan?.Registration);

    /// <summary>By code when both have one, else by the sim's title.</summary>
    public static bool SameType(EarlierFlight earlier, string? type, string? title) =>
        type is not null && earlier.Type is not null ? string.Equals(type, earlier.Type, StringComparison.OrdinalIgnoreCase)
            : title is not null && string.Equals(title, earlier.Title, StringComparison.Ordinal);

    private static string? First(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrEmpty(v));
}
