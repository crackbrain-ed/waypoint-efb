using System.Text.Json.Serialization;

namespace WayPoint.Core.Session;

/// <summary>The ends a pilot can say. Never an emergency, and never that the flight goes back: both are of a flight in the air.</summary>
public enum EndAs { Arrived, Returned, Diverted, Stopped }

/// <summary>What the pilot said against what wayPoint saw, which stays beside it. For words and counts only: nothing that acts reads it.</summary>
/// <param name="Kind">Null: the end is right as it was seen, and so is its airport.</param>
/// <param name="Airport">With <paramref name="Kind"/>. Null: not known.</param>
/// <param name="Report">Null: the report is right as it was seen.</param>
public sealed record EndCorrection(EndKind? Kind, string? Airport, ReportIs? Report, DateTimeOffset At);

/// <summary>What the pilot chose. Null in it: as it was seen.</summary>
public sealed record EndTyped(EndAs? End, string? Airport, ReportIs? Report);

/// <param name="Report">Null: it has none, or nobody knows of it.</param>
/// <param name="ReportBy">Who told of the report. Null with it.</param>
public sealed record EndSeen(EndKind Kind, string? Airport, ReportIs? Report, SaidBy? ReportBy);

/// <summary>How the flight ended, as wayPoint saw it and as the pilot corrected it.</summary>
/// <param name="To">Where it was going; null without a destination.</param>
/// <param name="ReportToo">What became of the report can be corrected too.</param>
public sealed record EndTold(EndSeen Seen, string? To, bool ReportToo)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndCorrection? Said { get; init; }
}
