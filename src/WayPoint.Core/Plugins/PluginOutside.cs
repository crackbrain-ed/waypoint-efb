using System.Net;
using System.Net.Http.Headers;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>
/// Where the <c>outside.http</c> of each plugin comes from: a GET to a host that this plugin declared, when its site has a turn.
/// Whatever goes wrong is "can't tell", in words that hold nothing of the address.
/// </summary>
public sealed class PluginOutside
{
    public const int MostBytes = 32 * 1024 * 1024;
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private readonly (HttpClient Http, OutsideSites Sites, string Version)? _through;

    private PluginOutside((HttpClient, OutsideSites, string)? through) => _through = through;

    /// <param name="http">Of <see cref="ClientOf"/>: it goes through the limiter, follows no redirect and keeps no cookie.</param>
    public static PluginOutside Through(HttpClient http, OutsideSites sites, string version) => new((http, sites, version));

    /// <summary>For a fake run: nothing is asked.</summary>
    public static PluginOutside Nothing { get; } = new(null);

    public static HttpClient ClientOf(OutsideCalls calls) => calls.Client(redirects: false, cookies: false);

    public IOutsideClient For(PluginManifest plugin) => new Client(this, plugin.Id);

    private sealed class Client(PluginOutside of, string plugin) : IOutsideClient
    {
        public Task<Answer<string>> GetAsync(string address, CancellationToken ct) => of.GetAsync(plugin, address, ct);
    }

    private async Task<Answer<string>> GetAsync(string plugin, string address, CancellationToken ct)
    {
        static Answer<string> No(string why) => Answer.CantTell<string>(why);
        if (_through is not var (http, sites, version)) return No("nothing is asked on a fake run");
        // The site is another's when the host is: neither its allowance nor its answers are to be had.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || sites.Of(to)?.Plugin != plugin) return No("not an address of a declared site");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, to);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (OutsideCalls.HeldBy(request) is { } held) return No(held.Words);
            if (response.StatusCode != HttpStatusCode.OK) return No($"status {(int)response.StatusCode}");
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            return await PluginPc.TextAsync(body, MostBytes, limit.Token) is { } text ? Answer.Of(text) : No("too long");
        }
        // Not asked at all: the limiter's own sentence says from when it may.
        catch (OutsideLimitException e) { return No(e.Message); }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return No(e.GetType().Name);
        }
    }
}
