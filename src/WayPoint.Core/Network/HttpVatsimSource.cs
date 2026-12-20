using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>
/// The real client: GETs to VATSIM's four hosts and nothing else. No redirect is followed, and the ID appears in
/// no log line or error text.
/// </summary>
public sealed class HttpVatsimSource(HttpClient http, string version, TimeProvider? clock = null) : IVatsimSource, IVatsimHistorySource, IVatsimEventsSource
{
    private const string StatusHost = "status.vatsim.net";
    private const string DataHost = "data.vatsim.net";
    private const string ApiHost = "api.vatsim.net";
    // The public events feed lives on myVATSIM, the filing page's host.
    private const string EventsHost = FilingAddress.Host;

    /// <summary>The public events feed: no key, no member.</summary>
    public Task<VatsimRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) =>
        Get(new Uri($"https://{EventsHost}/api/v2/events/latest"),
            json => EventsDocument.Parse(json) is { } events ? new NetworkEventsRead(events, _clock.GetUtcNow()) : null, ct);
    private const int MaxBytes = 32 * 1024 * 1024;

    private static readonly int HistoryBytes = new HistoryLimits().AnswerSize;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private Uri? _feed;
    private (DateTimeOffset Asked, VatsimRead<NetworkFeed>.Got Feed)? _kept;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    public async Task<VatsimRead<NetworkFeed>> ReadFeedAsync(CancellationToken ct)
    {
        if (_feed is null)
        {
            var status = await Get(new Uri($"https://{StatusHost}/status.json"), FeedAddress, ct);
            if (status is VatsimRead<Uri>.NoAnswer no) return new VatsimRead<NetworkFeed>.NoAnswer(no.Why, no.Held);
            _feed = ((VatsimRead<Uri>.Got)status).Value;
        }
        // Made anew every 15 seconds: a younger one is the same.
        var asked = _clock.GetUtcNow();
        if (_kept is { } kept && asked - kept.Asked < VatsimPace.Round && asked >= kept.Asked) return kept.Feed;
        var read = await Get(_feed, VatsimDocument.Feed, ct);
        if (read is VatsimRead<NetworkFeed>.Got got) _kept = (asked, got);
        return read;
    }

    /// <summary>status.json lists no ATIS address: the file stands beside the feed.</summary>
    public Task<VatsimRead<AtisList>> ReadAtisAsync(CancellationToken ct) => _feed is { } feed
        ? Get(new Uri(feed, "afv-atis-data.json"), VatsimDocument.Atis, ct)
        : Task.FromResult<VatsimRead<AtisList>>(new VatsimRead<AtisList>.NoAnswer(NoAnswerReason.Unreachable));

    public Task<VatsimRead<FilingList>> ReadFilingsAsync(VatsimId id, CancellationToken ct) =>
        Get(Member(id, "flightplans"), VatsimDocument.Filings, ct);

    public Task<VatsimRead<HistoryFilings>> ReadHistoryFilingsAsync(VatsimId id, CancellationToken ct) =>
        Get(Member(id, "flightplans"), VatsimDocument.HistoryFilings, ct, HistoryBytes);

    public Task<VatsimRead<MemberStats>> ReadStatsAsync(VatsimId id, CancellationToken ct) =>
        Get(Member(id, "stats"), VatsimDocument.Stats, ct, HistoryBytes);

    public Task<VatsimRead<HistoryPage>> ReadHistoryAsync(VatsimId id, int offset, int limit, CancellationToken ct) =>
        Get(Member(id, $"history?limit={limit}&offset={offset}"), VatsimDocument.HistoryPage, ct, HistoryBytes);

    private static Uri Member(VatsimId id, string what) => new($"https://{ApiHost}/v2/members/{id.Value}/{what}");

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

    private async Task<VatsimRead<T>> Get<T>(Uri address, Func<string, T?> parse, CancellationToken ct, int most = MaxBytes) where T : class
    {
        static VatsimRead<T> No(NoAnswerReason why, OutsideHold? by = null) => new VatsimRead<T>.NoAnswer(why, by);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (OutsideCalls.HeldBy(request) is { } by) return No(NoAnswerReason.Refused, by);
            if ((int)response.StatusCode is 403 or 429) return No(NoAnswerReason.Refused);
            if ((int)response.StatusCode != 200 || response.Content.Headers.ContentLength > most) return No(NoAnswerReason.BadAnswer);
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var held = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                held.Write(buffer, 0, read);
                if (held.Length > most) return No(NoAnswerReason.BadAnswer);
            }
            return parse(Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length)) is { } value
                ? new VatsimRead<T>.Got(value, _clock.GetUtcNow()) : No(NoAnswerReason.BadAnswer);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return No(NoAnswerReason.Timeout); }
        // wayPoint's own limit: the readers stay away as after a refusal of VATSIM's, and say whose it is.
        catch (OutsideLimitException e) { return No(NoAnswerReason.Refused, e.Hold); }
        catch (Exception e) when (e is HttpRequestException or IOException) { return No(NoAnswerReason.Unreachable); }
    }
}
