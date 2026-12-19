using System.Globalization;
using WayPoint.Core.Plans;

namespace WayPoint.Core.Network;

/// <summary>What wayPoint means the filing form to hold, by field id. A value the plan does not carry is null: it is never guessed.</summary>
public sealed record FiledValues(IReadOnlyDictionary<string, string?> Fields)
{
    public static FiledValues From(FilingText text, PlanSummary plan) => new(new Dictionary<string, string?>
    {
        ["callsign"] = text.Callsign,
        ["type"] = text.Type,
        ["equipment"] = NullIfEmpty(text.Equipment),
        ["transponder"] = NullIfEmpty(text.Transponder),
        ["departure"] = text.Departure,
        ["offBlock"] = text.OffBlock,
        ["speed"] = NullIfEmpty(text.Speed),
        ["level"] = text.Level,
        ["route"] = text.Route,
        ["destination"] = text.Destination,
        ["eet"] = NullIfEmpty(text.Eet),
        ["alternate"] = text.Alternate,
        ["endurance"] = text.Endurance ?? Endurance(plan),
        ["pob"] = plan.PaxCount?.ToString(CultureInfo.InvariantCulture),
        ["remarks"] = text.Remarks,
    });

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static string? Endurance(PlanSummary plan) =>
        plan.Times.EnduranceSeconds is { } seconds
            ? $"{(int)(seconds / 3600):00}{(int)(seconds % 3600 / 60):00}" : null;
}
