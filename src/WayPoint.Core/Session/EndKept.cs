using System.Text.Json.Serialization;

namespace WayPoint.Core.Session;

/// <summary>Kept in the file by its number: a new one goes to the end. Open: MSFS was seen gone, and the round is not over.</summary>
public enum AppsAt { Open, Closed, KeptOpen }

/// <param name="Asked">The programs that were asked to close. Written before they are asked.</param>
public sealed record AppsKept(AppsAt Is, DateTimeOffset At, IReadOnlyList<string> Asked)
{
    /// <summary>What still runs after it was asked to close.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<LeftKept>? Left { get; init; }
}

/// <param name="App">One of the pilot's own apps, with the run that wayPoint started.</param>
public sealed record LeftKept(string Id, string Why, bool Administrator, bool App = false, Apps.AppRun? Run = null);

/// <summary>A run of one of the pilot's own apps that wayPoint started and is to close once MSFS has closed.</summary>
public sealed record RunKept(string Id, Apps.AppRun Run);

/// <param name="OnStand">Finished, and its page still stands: the pilot did not fly on, and no other flight began.</param>
/// <param name="Apps">Null while MSFS has not closed since.</param>
public sealed record EndKept(bool OnStand, AppsKept? Apps = null)
{
    /// <summary>"Stay connected" was pressed: wayPoint disconnects nothing by itself after this flight.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? StayedAt { get; init; }
    /// <summary>The time after parking was over, and the disconnect was asked for. Written before it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? TimerAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<RunKept>? Runs { get; init; }
    /// <summary>Nothing of it was open any more, and wayPoint put it away by itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? OverAt { get; init; }
}
