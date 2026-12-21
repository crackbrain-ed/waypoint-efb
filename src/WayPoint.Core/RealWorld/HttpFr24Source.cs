using System.Net.Http.Headers;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// The real client: GETs to Flightradar24's official API and nothing else. The version rides in a header, no redirect
/// is followed, and neither the token nor an address appears in any answer, error text or log line: a refused or unread
/// answer is logged as the call's name and the status number alone.
/// </summary>
public sealed class HttpFr24Source(HttpClient http, string version, TimeProvider? clock = null, Action<string>? log = null) : IFr24Source
{
    private const string Host = "https://fr24api.flightradar24.com";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
    public int MaxBytes { get; init; } = 8 * 1024 * 1024;

    public Task<RealRead<Fr24Usage>> UsageAsync(Fr24Key key, CancellationToken ct) =>
        Get(key, "usage", "/api/usage?period=30d", t => Fr24Document.Usage(t, _clock.GetUtcNow()), ct);

    public Task<RealRead<IReadOnlyList<RealFlightSummary>>> LightAsync(Fr24Key key, string origin, string destination,
        DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Get(key, "light", $"/api/flight-summary/light?flight_datetime_from={RealHttp.Stamp(from)}&flight_datetime_to={RealHttp.Stamp(to)}"
            + $"&routes={Uri.EscapeDataString(origin + "-" + destination)}&limit={limit}", Fr24Document.Summaries, ct);

    public async Task<RealRead<RealFlightSummary?>> FullAsync(Fr24Key key, string fr24Id, CancellationToken ct)
    {
        var read = await Get(key, "full", $"/api/flight-summary/full?flight_ids={Uri.EscapeDataString(fr24Id)}", Fr24Document.Summaries, ct);
        return read switch
        {
            RealRead<IReadOnlyList<RealFlightSummary>>.Got g => new RealRead<RealFlightSummary?>.Got(g.Value.FirstOrDefault(), g.ReceivedAt),
            RealRead<IReadOnlyList<RealFlightSummary>>.NoAnswer n => new RealRead<RealFlightSummary?>.NoAnswer(n.Why, n.RetryAfter),
            _ => throw new InvalidOperationException(),
        };
    }

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> TrackAsync(Fr24Key key, string fr24Id, CancellationToken ct) =>
        Get(key, "track", $"/api/flight-tracks?flight_id={Uri.EscapeDataString(fr24Id)}", Fr24Document.Track, ct);

    private Task<RealRead<T>> Get<T>(Fr24Key key, string call, string path, Func<string, T?> parse, CancellationToken ct) where T : class =>
        RealHttp.Send(http, _clock, Timeout, MaxBytes, () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, Host + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Value);
            request.Headers.Add("Accept-Version", "v1");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            return request;
        }, parse, ct, what: "Flightradar24 " + call, log: log);
}
