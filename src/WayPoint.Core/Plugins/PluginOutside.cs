using System.Net;
using System.Net.Http.Headers;
using WayPoint.Core.Network;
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

    private readonly (string Folder, OutsideSites Sites)? _saved;

    private PluginOutside((HttpClient, OutsideSites, string)? through, (string, OutsideSites)? saved = null) => (_through, _saved) = (through, saved);

    /// <param name="http">Of <see cref="ClientOf"/>: it goes through the limiter, follows no redirect and keeps no cookie.</param>
    public static PluginOutside Through(HttpClient http, OutsideSites sites, string version) => new((http, sites, version));

    /// <summary>For a fake run: nothing is asked.</summary>
    public static PluginOutside Nothing { get; } = new(null);

    /// <summary>For a fake run with answers of its own: the last step of the address is the name of a JSON file in a folder with the plugin's id.</summary>
    public static PluginOutside Saved(string folder, OutsideSites sites) => new(null, (folder, sites));

    public static HttpClient ClientOf(OutsideCalls calls) => calls.Client(redirects: false, cookies: false);

    private (string Plugin, IOutsideClient Client)? _scripted;

    /// <summary>For a fake run: what this plugin asks is answered here, and nothing of it goes out.</summary>
    public PluginOutside With(string plugin, IOutsideClient answers)
    {
        var with = (PluginOutside)MemberwiseClone();
        with._scripted = (plugin, answers);
        return with;
    }

    public IOutsideClient For(PluginManifest plugin) => _scripted is { } own && own.Plugin == plugin.Id ? own.Client : new Client(this, plugin.Id);

    private sealed class Client(PluginOutside of, string plugin) : IOutsideClient
    {
        public Task<Answer<string>> GetAsync(string address, CancellationToken ct) => of.GetAsync(plugin, address, ct);
    }

    private async Task<Answer<string>> GetAsync(string plugin, string address, CancellationToken ct)
    {
        static Answer<string> No(string why, NoAnswerReason reason, OutsideHold? held = null) => Answer.Missed<string>(why, new(reason, held));
        if ((_through?.Sites ?? _saved?.Sites) is not { } sites) return No("nothing is asked on a fake run", NoAnswerReason.Unreachable);
        // The site is another's when the host is: neither its allowance nor its answers are to be had.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || sites.Of(to) is not { } site || site.Plugin != plugin)
            return No("not an address of a declared site", NoAnswerReason.Unreachable);
        if (_through is not var (http, _, version))
        {
            var file = Path.Combine(_saved!.Value.Folder, plugin, Path.GetFileName(to.AbsolutePath) + ".json");
            return File.Exists(file) ? Answer.Of(await File.ReadAllTextAsync(file, ct)) : No("status 404", NoAnswerReason.BadAnswer);
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(site.Limit.LongestWait ?? Limit);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, to);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (OutsideCalls.HeldBy(request) is { } held) return No(held.Words, NoAnswerReason.Refused, held);
            if (response.StatusCode != HttpStatusCode.OK)
                return No(response.StatusCode == HttpStatusCode.NoContent ? IOutsideClient.NoContent : $"status {(int)response.StatusCode}",
                    (int)response.StatusCode is 403 or 429 ? NoAnswerReason.Refused : NoAnswerReason.BadAnswer);
            var most = site.Limit.LongestAnswer ?? MostBytes;
            if (response.Content.Headers.ContentLength > most) return No("too long", NoAnswerReason.BadAnswer);
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            return await PluginPc.TextAsync(body, most, limit.Token) is { } text ? Answer.Of(text) : No("too long", NoAnswerReason.BadAnswer);
        }
        // Not asked at all: the limiter's own sentence says from when it may.
        catch (OutsideLimitException e) { return No(e.Message, NoAnswerReason.Refused, e.Hold); }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return No(e.GetType().Name, e is OperationCanceledException ? NoAnswerReason.Timeout : NoAnswerReason.Unreachable);
        }
    }
}
