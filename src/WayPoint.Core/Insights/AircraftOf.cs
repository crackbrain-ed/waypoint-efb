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

    /// <summary>The code of each title, from the flights that have both.</summary>
    public static IReadOnlyDictionary<string, string> Codes(IReadOnlyList<EarlierFlight> completed)
    {
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in completed)
            if (f is { Type: { Length: > 0 } code, Title: { } title }) codes[title] = code.ToUpperInvariant();
        return codes;
    }

    /// <summary>The type a flight is counted under: its code, else the code of its title, else the title.</summary>
    /// <param name="type">As <see cref="Type"/> has it, for a flight that is listed with neither.</param>
    public static string? Group(EarlierFlight flight, IReadOnlyDictionary<string, string> codes, string? type) =>
        flight.Type?.ToUpperInvariant() ?? (flight.Title is { } title ? codes.GetValueOrDefault(title, title) : type?.ToUpperInvariant());

    private static string? First(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrEmpty(v));
}
