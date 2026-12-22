using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>A flight plan on VATSIM, from whichever of its shapes. What could not be read is null.</summary>
public sealed record Filing(
    string? Callsign, string? Departure, string? Arrival, string? Alternate, string? Altitude, string? Aircraft, string? Route,
    DateTimeOffset? FiledAt);

public sealed record NetworkPilot(string Cid, string Callsign, string? Transponder, string? AssignedTransponder, Filing? Plan);
public sealed record NetworkPrefile(string Cid, Filing Plan);
/// <param name="Facility">VATSIM's number for the kind of position: 0 observes, 1 to 6 control.</param>
public sealed record NetworkController(string Callsign, string Frequency, int? Facility = null);
public sealed record NetworkAtis(string Callsign, string? Letter, string Text);

/// <param name="UpdatedAt">The feed's own stamp: a feed that stops moving is old.</param>
public sealed record NetworkFeed(
    DateTimeOffset? UpdatedAt, IReadOnlyList<NetworkPilot> Pilots, IReadOnlyList<NetworkController> Controllers,
    IReadOnlyList<NetworkPrefile> Prefiles);

public sealed record AtisList(IReadOnlyList<NetworkAtis> Stations);

/// <summary>The member's own filings.</summary>
public sealed record FilingList(IReadOnlyList<Filing> Filings);

public enum NoAnswerReason { Timeout, Refused, BadAnswer, Unreachable }

public abstract record VatsimRead<T>
{
    public sealed record Got(T Value, DateTimeOffset ReceivedAt) : VatsimRead<T>;
    /// <param name="Held">With Refused: whose limit it is, and from when VATSIM is asked again.</param>
    public sealed record NoAnswer(NoAnswerReason Why, Outside.OutsideHold? Held = null) : VatsimRead<T>;

    public bool Refused => this is NoAnswer { Why: NoAnswerReason.Refused };
}

/// <summary>VATSIM's public data, read and nothing else. A source throws only when cancelled.</summary>
public interface IVatsimSource
{
    Task<VatsimRead<NetworkFeed>> ReadFeedAsync(CancellationToken ct);
    Task<VatsimRead<AtisList>> ReadAtisAsync(CancellationToken ct);
    Task<VatsimRead<FilingList>> ReadFilingsAsync(VatsimId id, CancellationToken ct);
}

public sealed record ConnectOffer(string? Callsign, string? Type);

/// <summary>How the pilot gets connected. Only the ask is built: the pilot copies the two values into the client.</summary>
public interface INetworkConnector
{
    ConnectOffer Offer(Plans.PlanSummary? plan);
}

public sealed class AskConnector : INetworkConnector
{
    public ConnectOffer Offer(Plans.PlanSummary? plan) => new(plan?.Callsign, plan?.AircraftIcao);
}
