using System.Text.Json.Serialization;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end.</summary>
public enum EndSaid { SendIt, NoReport }

public sealed record EndAnswer(EndSaid Said, DateTimeOffset At);

/// <summary>Why the pilot is asked how the flight ends: the place first, then what leaves the report in doubt.</summary>
public enum EndWhy
{
    Returned, Diverted, AwayFromAirport,
    LandingUnseen, TrackedBefore, SlewedDown, Slewed, LeftElsewhere, LandedElsewhereFirst, Interrupted, Froze, TrackedLate, TrackerGone,
    PlaceNotKnown,
}

/// <summary>The question at the end of a flight. While it stands nothing is sent or closed by wayPoint itself, and nothing disconnected but by <see cref="DisconnectsFirst"/>.</summary>
/// <param name="AsksReport">It is about the report. False: there is none to send, and "End this flight" is the answer.</param>
/// <param name="Later">"Later" was pressed in this run: it is folded, and waits as before.</param>
public sealed record EndQuestionView(EndWhy Why, bool AsksReport, bool Later)
{
    /// <summary>Set: "Send it" was the answer, and the report is still the pilot's to send.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SendItAt { get; init; }
    /// <summary>Null: not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Landed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Planned { get; init; }
    /// <summary>What the tracker is called; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Tracker { get; init; }
    /// <summary>What the network's client is called; null for a flight without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Client { get; init; }
    /// <summary>The client is connected as this flight. Null: wayPoint doesn't know.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Connected { get; init; }
    /// <summary>"Disconnect now" is taken.</summary>
    public bool CanDisconnect { get; init; }
    /// <summary>Minutes are set for the disconnect after parking, so it may come before the answer: no text promises that nothing is disconnected.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DisconnectsFirst { get; init; }
    /// <summary>What became of "Disconnect now" where the client did not disconnect.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisconnectSaid { get; init; }
}
