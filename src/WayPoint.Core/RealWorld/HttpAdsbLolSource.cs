using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WayPoint.Core.RealWorld;

/// <summary>What every answer fed by the free source must show.</summary>
public static class AdsbLol
{
    public const string Attribution = "Data: adsb.lol (ODbL)";
}

/// <summary>The real client for the free source: no key, no redirect, a generic user agent. A refused or unread answer is logged by its status alone.</summary>
public sealed class HttpAdsbLolSource(HttpClient http, string version, TimeProvider? clock = null, Action<string>? log = null) : IAdsbLolSource
{
    private const string Host = "https://api.adsb.lol";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
    public int MaxBytes { get; init; } = 8 * 1024 * 1024;

    public async Task<RealRead<RealRoute?>> RouteAsync(string callsign, double? lat, double? lng, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { planes = new[] { lat is { } la && lng is { } lo ? (object)new { callsign, lat = la, lng = lo } : new { callsign } } });
        var read = await RealHttp.Send(http, _clock, Timeout, MaxBytes, () => Request(HttpMethod.Post, "/api/0/routeset",
            new StringContent(body, Encoding.UTF8, "application/json")), t => AdsbLolDocument.Route(t, callsign), ct, keyed: false, "adsb.lol route", log);
        return read switch
        {
            RealRead<RealRoute>.Got g => new RealRead<RealRoute?>.Got(g.Value.Origin is null ? null : g.Value, g.ReceivedAt),
            RealRead<RealRoute>.NoAnswer n => new RealRead<RealRoute?>.NoAnswer(n.Why, n.RetryAfter),
            _ => throw new InvalidOperationException(),
        };
    }

    public async Task<RealRead<AdsbLive?>> LiveAsync(string callsign, CancellationToken ct)
    {
        var read = await RealHttp.Send<Box<AdsbLive>>(http, _clock, Timeout, MaxBytes,
            () => Request(HttpMethod.Get, "/v2/callsign/" + Uri.EscapeDataString(callsign)),
            t => AdsbLolDocument.TryLive(t, out var live) ? new Box<AdsbLive>(live) : null, ct, keyed: false, "adsb.lol live", log);
        return read switch
        {
            RealRead<Box<AdsbLive>>.Got g => new RealRead<AdsbLive?>.Got(g.Value.Value, g.ReceivedAt),
            RealRead<Box<AdsbLive>>.NoAnswer n => new RealRead<AdsbLive?>.NoAnswer(n.Why, n.RetryAfter),
            _ => throw new InvalidOperationException(),
        };
    }

    public Task<RealRead<IReadOnlyList<RealTrackPoint>>> RecentTraceAsync(string hex, CancellationToken ct) =>
        RealHttp.Send(http, _clock, Timeout, MaxBytes, () => Request(HttpMethod.Get, $"/data/traces/{Uri.EscapeDataString(hex)}/recent"),
            AdsbLolDocument.Trace, ct, keyed: false, "adsb.lol trace", log);

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, Host + path) { Content = content };
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
        return request;
    }

    private sealed record Box<T>(T? Value) where T : class;
}
