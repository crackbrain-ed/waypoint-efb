using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>A flight plan on the network, from whichever of its shapes. What could not be read is null.</summary>
/// <param name="Alternate">Empty when it was filed without one; null when that is not told.</param>
public sealed record Filing(
    string? Callsign, string? Departure, string? Arrival, string? Alternate, string? Altitude, string? Aircraft, string? Route,
    DateTimeOffset? FiledAt)
{
    /// <summary>The off-block time it was filed with, UTC, as "1005"; null when it was not told.</summary>
    public string? OffBlock { get; init; }

    /// <summary>The plan it was found standing for, though it was filed before that plan was made.</summary>
    public string? StoodFor { get; init; }

    public bool CountsFor(Plans.PlanSummary plan, DateTimeOffset since) => FiledAt > since || (FiledAt is not null && StoodFor == plan.RequestId);

    /// <summary>A filing stands for a plan made after it until its off blocks is so long past.</summary>
    private static readonly TimeSpan StandsFor = TimeSpan.FromHours(2);

    /// <summary>It is this plan's in all that is compared, and nothing of it is untold: then it counts though the plan was made after it.</summary>
    public bool Stands(Plans.PlanSummary plan, DateTimeOffset now) => Leaves is { } leaves && now - leaves <= StandsFor
        // To the minute, with the seconds dropped or rounded.
        && new[] { plan.Times.EstOut, plan.Times.SchedOut }.Any(t => t - leaves is { TotalSeconds: >= -30 and < 60 })
        && Callsign?.Trim() is { Length: > 0 } callsign && callsign.Equals(plan.Callsign?.Trim(), StringComparison.OrdinalIgnoreCase)
        && FilingComparison.Judge(plan, this).State == "matches";

    public bool SameAirports(Plans.PlanSummary plan) => !Other(Departure, plan.Origin.Icao) && !Other(Arrival, plan.Destination.Icao);

    /// <summary>
    /// Nothing it says makes it another flight's: the airports, the callsign, or the day it leaves. The level, the route and a time moved
    /// a little are the pilot's to change, and what is not told speaks for no other flight.
    /// </summary>
    /// <param name="pressed">wayPoint filed this plan: what then shows with its time is that filing, however far ahead it leaves.</param>
    public bool CanBeOf(Plans.PlanSummary plan, bool pressed) => SameAirports(plan) && !Other(Callsign, plan.Callsign) && !(AnotherDay(plan) is { } time && !(pressed && time));

    private static bool Other(string? a, string? b) => a?.Trim() is { Length: > 0 } x && b?.Trim() is { Length: > 0 } y && !x.Equals(y, StringComparison.OrdinalIgnoreCase);

    /// <summary>Its off blocks, told without a date: the next such time after it was filed, or one that had just passed.</summary>
    private DateTimeOffset? Leaves
    {
        get
        {
            if (FiledAt is not { } filed || !TimeOnly.TryParseExact(OffBlock?.Trim() is { Length: 3 } early ? "0" + early : OffBlock?.Trim(), "HHmm", out var clock)) return null;
            var from = filed.ToUniversalTime() - TimeSpan.FromHours(2);
            var leaves = new DateTimeOffset(from.Date + clock.ToTimeSpan(), TimeSpan.Zero);
            return leaves < from ? leaves + TimeSpan.FromDays(1) : leaves;
        }
    }

    /// <summary>Null when it can leave on the plan's day; else whether it has the plan's time.</summary>
    private bool? AnotherDay(Plans.PlanSummary plan)
    {
        if (plan.Times.EstOut is not { } planned || Leaves is not { } leaves) return null;
        // The filing link carries the one or the other.
        var same = new[] { planned, plan.Times.SchedOut }.Any(t => t is { } its && (its.UtcDateTime.Hour, its.UtcDateTime.Minute) == (leaves.Hour, leaves.Minute));
        // Filed late, a plan still has the time that has passed.
        return (leaves - planned).Duration() < TimeSpan.FromHours(12) || (same && planned < leaves) ? null : same;
    }
}

/// <param name="Cid">Whose it is; empty for everybody but the pilot.</param>
public sealed record NetworkPilot(string Cid, string Callsign, string? Transponder, string? AssignedTransponder, Filing? Plan)
{
    /// <summary>When the connection began, by the network's clock; null when it is not told, and for everybody but the pilot.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>Without whose it is.</summary>
    public override string ToString() => Callsign;
}

public sealed record NetworkPrefile(string Cid, Filing Plan)
{
    /// <summary>Without whose it is.</summary>
    public override string ToString() => $"{Plan}";
}

/// <param name="UpdatedAt">The feed's own stamp: a feed that stops moving is old.</param>
public sealed record NetworkFeed(
    DateTimeOffset? UpdatedAt, IReadOnlyList<NetworkPilot> Pilots, IReadOnlyList<NetworkStation> Controllers,
    IReadOnlyList<NetworkPrefile> Prefiles)
{
    /// <summary>The ATC among them, each with its place.</summary>
    public IReadOnlyList<Station> Atc { get; init; } = [];
    public PlacesTold Places { get; init; } = PlacesTold.Known;
    /// <summary>Where it can be told that nobody is online: nowhere while a station is online that can't be read, for it may be anywhere.</summary>
    public IReadOnlyList<Outline> Areas { get; init; } = [];
    /// <summary>A plan of the pilot's that is not here is not on the network. False proves nothing.</summary>
    public bool PlansWhole { get; init; }
}

/// <summary>Whether it is known where the stations are: the network may not give that, or could not tell now.</summary>
public enum PlacesTold { Known, NotGiven, CantTell }

public sealed record AtisList(IReadOnlyList<NetworkAtis> Stations);

/// <summary>The member's own filings.</summary>
public sealed record FilingList(IReadOnlyList<Filing> Filings);

/// <summary>Why there is no answer. The last two are the plugin's: it failed, or does not have the part.</summary>
public enum NoAnswerReason { Timeout, Refused, BadAnswer, Unreachable, Failed, NotGiven, NoKey, BadKey }

public abstract record NetworkRead<T>
{
    public sealed record Got(T Value, DateTimeOffset ReceivedAt) : NetworkRead<T>;
    /// <param name="Held">With Refused: whose limit it is, and from when the network is asked again.</param>
    public sealed record NoAnswer(NoAnswerReason Why, Outside.OutsideHold? Held = null) : NetworkRead<T>;

    public bool Refused => this is NoAnswer { Why: NoAnswerReason.Refused };
}

/// <summary>A network's public data, read and nothing else. A source throws only when cancelled.</summary>
public interface INetworkSource
{
    /// <summary>How often its feed may be read.</summary>
    TimeSpan ReadEvery => NetworkPace.Round;

    /// <param name="id">Null asks who is online and nothing of the pilot; then no station has a place.</param>
    Task<NetworkRead<NetworkFeed>> ReadFeedAsync(MemberId? id, CancellationToken ct);
    Task<NetworkRead<AtisList>> ReadAtisAsync(CancellationToken ct);
    Task<NetworkRead<FilingList>> ReadFilingsAsync(MemberId id, CancellationToken ct);
}

/// <summary>For a wayPoint whose network's plugin is not in use: nothing is read.</summary>
public sealed class NoNetwork : INetworkHistorySource, Events.INetworkEventsSource
{
    private static Task<NetworkRead<T>> None<T>() => Task.FromResult<NetworkRead<T>>(new NetworkRead<T>.NoAnswer(NoAnswerReason.Failed));

    public Task<NetworkRead<HistoryFilings>> ReadHistoryFilingsAsync(MemberId id, CancellationToken ct) => None<HistoryFilings>();
    public Task<NetworkRead<MemberStats>> ReadStatsAsync(MemberId id, CancellationToken ct) => None<MemberStats>();
    public Task<NetworkRead<HistoryPage>> ReadHistoryAsync(MemberId id, int offset, int limit, CancellationToken ct) => None<HistoryPage>();
    public Task<NetworkRead<Events.NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) => None<Events.NetworkEventsRead>();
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
