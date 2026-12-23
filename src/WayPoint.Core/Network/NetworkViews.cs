namespace WayPoint.Core.Network;

/// <param name="State">none, seen or skipped.</param>
/// <param name="Reading">A "Check again" press waits for its read.</param>
/// <param name="Same">Airports, alternate, aircraft and route were all read and agree.</param>
public sealed record FilingView(
    string State, bool CanOpen, bool Reading, DateTimeOffset? FiledAt, DateTimeOffset? SeenAt, string? Callsign,
    IReadOnlyList<Difference> Differences, bool Same)
{
    /// <summary>The values to file by hand, while wayPoint's own filing is stopped.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CopyValue>? Copy { get; init; }

    /// <summary>False on an airline flight whose booking has no button that files the plan: then it is filed as without an airline. Else not said.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? OnBooking { get; init; }
}

public sealed record CopyValue(string Name, string Value);

public sealed record SquawkView(string? Assigned, string? Sent);

/// <param name="State">online, none or cantTell.</param>
public sealed record AtisView(string State, string? Letter, IReadOnlyList<string> Landing, IReadOnlyList<string> Departure, DateTimeOffset? ReadAt);

public sealed record OnlineView(string Name, string Frequency);

/// <param name="Online">Null when it can't be told.</param>
/// <param name="SameAsPlan">Null when no runway was read.</param>
public sealed record AirportNetworkView(
    string Icao, AtisView Atis, IReadOnlyList<OnlineView>? Online, string? PlannedRunway, bool? SameAsPlan);

/// <summary>What the page is told of the network. The pilot's ID is never in it.</summary>
/// <param name="State">online, notConnected or unknown.</param>
/// <param name="Briefing">The briefing is to be shown.</param>
public sealed record NetworkView(
    string State, string? Why, DateTimeOffset? ReadAt, string? Callsign, FilingView Filing, ConnectOffer Connect, SquawkView? Squawk,
    AirportNetworkView Departure, AirportNetworkView? Arrival, bool Briefing)
{
    /// <summary>The network shows the pilot online now, under the saved ID, and has a map: their own flight can be opened on it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanTrack { get; init; }
}

public sealed record NetworkAnswer(NetworkRead<NetworkFeed>? Feed = null, NetworkRead<AtisList>? Atis = null, NetworkRead<FilingList>? Filings = null);
