using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <summary>GETs of public data, on the declared hosts and nothing else. The member's id is in no reason given.</summary>
public sealed partial class VatsimPlugin
{
    private const string StatusHost = "status.vatsim.net";
    private const string DataHost = "data.vatsim.net";
    private const string ApiHost = "api.vatsim.net";
    // The public events live on myVATSIM, the filing page's host.
    private const string EventsHost = "my.vatsim.net";
    private const string RadarHost = "vatsim-radar.com";

    /// <summary>VATSIM makes its feed anew this often.</summary>
    private static readonly TimeSpan FeedGap = TimeSpan.FromSeconds(15);
    /// <summary>The longest answer to a question about the member that is taken.</summary>
    private const int MemberBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private IPluginHost _host = null!;
    private volatile Uri? _feed;
    private volatile Kept? _kept;

    /// <summary>The feed read last, for those who ask before there is a new one.</summary>
    private sealed record Kept(DateTimeOffset Asked, VatsimFeed Feed);

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<NetworkLook>> LookAsync(string? memberId, DateTimeOffset now, CancellationToken ct)
    {
        // Made anew every 15 seconds: a younger one is the same.
        if (_kept is { } kept && now - kept.Asked < FeedGap && now >= kept.Asked) return Answer.Of(Seen(kept.Feed, memberId));
        if (_feed is not { } address)
        {
            var status = await Get($"https://{StatusHost}/status.json", FeedAddress, ct);
            if (!status.Is(out address)) return status.As<NetworkLook>();
            _feed = address;
        }
        var read = await Get(address.AbsoluteUri, VatsimDocument.Feed, ct);
        if (!read.Is(out var feed)) return read.As<NetworkLook>();
        _kept = new(now, feed);
        return Answer.Of(Seen(feed, memberId));
    }

    /// <summary>What the core is told of a feed: the pilot's own, and of the others their callsigns alone.</summary>
    private static NetworkLook Seen(VatsimFeed feed, string? id) => new(feed.UpdatedAt,
        id is null ? null : feed.Pilots.Find(p => p.Cid == id)?.Connection, id is null ? null : feed.Prefiles.Find(p => p.Cid == id)?.Plan,
        [.. feed.Pilots.Where(p => p.Cid != id).Select(p => p.Connection.Callsign)], feed.Controllers);

    public Task<Answer<ImmutableList<StationPlace>>> PlacesAsync(ImmutableList<NetworkStation> stations, CancellationToken ct)
    {
        var sectors = Sectors.Shipped();
        return Task.FromResult(Answer.Of<ImmutableList<StationPlace>>([.. stations.Select(sectors.Place).OfType<StationPlace>()]));
    }

    /// <summary>status.json lists no ATIS address: the file stands beside the feed.</summary>
    public Task<Answer<ImmutableList<NetworkAtis>>> AtisAsync(CancellationToken ct) => _feed is { } feed
        ? Get(new Uri(feed, "afv-atis-data.json").AbsoluteUri, VatsimDocument.Atis, ct)
        : Task.FromResult(Answer.CantTell<ImmutableList<NetworkAtis>>("The feed's address is not known yet."));

    public Task<Answer<ImmutableList<FiledPlan>>> FiledAsync(string memberId, CancellationToken ct) => Get(Member(memberId, "flightplans"), VatsimDocument.Filings, ct);

    public Task<Answer<PastFilings>> PastFilingsAsync(string memberId, CancellationToken ct) => Get(Member(memberId, "flightplans"), VatsimDocument.HistoryFilings, ct);

    public Task<Answer<PilotTime>> HoursAsync(string memberId, CancellationToken ct) => Get(Member(memberId, "stats"), VatsimDocument.Stats, ct);

    public Task<Answer<NetworkFlights>> HistoryAsync(string memberId, int offset, int count, CancellationToken ct) =>
        Get(Member(memberId, FormattableString.Invariant($"history?limit={count}&offset={offset}")), VatsimDocument.HistoryPage, ct);

    /// <summary>The public events feed: no key, no member.</summary>
    public Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Get($"https://{EventsHost}/api/v2/events/latest", VatsimEvents.Parse, ct);

    /// <summary>A pilot's own flight, as the site's "copy link" gives it.</summary>
    public Answer<string> MapLink(string memberId) => Answer.Of($"https://{RadarHost}/?pilot={memberId}");

    private static string Member(string id, string what) => $"https://{ApiHost}/v2/members/{id}/{what}";

    /// <summary>The feed's address as status.json gives it, taken only on VATSIM's data host.</summary>
    private static Uri? FeedAddress(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var text = doc.RootElement.GetProperty("data").GetProperty("v3")[0].GetString();
            return Uri.TryCreate(text, UriKind.Absolute, out var address)
                && address is { Scheme: "https", Host: DataHost, IsDefaultPort: true, UserInfo: "" } ? address : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private async Task<Answer<T>> Get<T>(string address, Func<string, T?> parse, CancellationToken ct) where T : class
    {
        var answer = await _host.Get<IOutsideClient>().GetAsync(address, ct);
        return !answer.Is(out var text) ? answer.As<T>() : parse(text) is { } read ? Answer.Of(read) : Answer.Unreadable<T>();
    }
}
