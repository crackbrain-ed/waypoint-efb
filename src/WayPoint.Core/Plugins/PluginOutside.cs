using System.Collections.Immutable;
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

    private ImmutableDictionary<string, IOutsideClient> _scripted = ImmutableDictionary<string, IOutsideClient>.Empty;

    /// <summary>For a fake run: what this plugin asks is answered here, and nothing of it goes out.</summary>
    public PluginOutside With(string plugin, IOutsideClient answers)
    {
        var with = (PluginOutside)MemberwiseClone();
        with._scripted = _scripted.SetItem(plugin, answers);
        return with;
    }

    private Func<PluginManifest, SecretKey?>? _keys;

    /// <param name="keys">The saved key a plugin's questions may carry; null for one that has none, or whose questions never may.</param>
    public PluginOutside WithKeys(Func<PluginManifest, SecretKey?> keys)
    {
        var with = (PluginOutside)MemberwiseClone();
        with._keys = keys;
        return with;
    }

    public IOutsideClient For(PluginManifest plugin) => _scripted.GetValueOrDefault(plugin.Id) ?? new Client(this, plugin);

    private sealed class Client(PluginOutside of, PluginManifest plugin) : IOutsideClient
    {
        public async Task<Answer<string>> GetAsync(string address, CancellationToken ct)
        {
            var answer = await of.AskAsync(plugin, address, null, false, false, ct);
            return answer.Is(out var reply) ? Answer.Of(reply.Text) : answer.As<string>();
        }

        public async Task<Answer<string>> GetWithKeyAsync(string address, CancellationToken ct)
        {
            var answer = await of.AskAsync(plugin, address, null, false, true, ct);
            return answer.Is(out var reply) ? Answer.Of(reply.Text) : answer.As<string>();
        }

        public Task<Answer<OutsideReply>> ReplyAsync(string address, CancellationToken ct, TimeSpan? within) => of.AskAsync(plugin, address, within, true, false, ct);

        public string CalledAs => of._through is { Version: var version } ? $"wayPoint-{version}" : "wayPoint";
    }

    /// <param name="refusals">A 400 is an answer too.</param>
    /// <param name="keyed">With the pilot's key for this plugin.</param>
    private async Task<Answer<OutsideReply>> AskAsync(PluginManifest plugin, string address, TimeSpan? within, bool refusals, bool keyed, CancellationToken ct)
    {
        static Answer<OutsideReply> No(string why, NoAnswerReason reason, OutsideHold? held = null, bool asked = false) => Answer.Missed<OutsideReply>(why, new(reason, held, asked));
        if ((_through?.Sites ?? _saved?.Sites) is not { } sites) return No("nothing is asked on a fake run", NoAnswerReason.Unreachable);
        // The site is another's when the host is: neither its allowance nor its answers are to be had.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || sites.Of(to) is not { } site || site.Plugin != plugin.Id)
            return No("not an address of a declared site", NoAnswerReason.Unreachable);
        if (_through is not var (http, _, version))
        {
            var file = Path.Combine(_saved!.Value.Folder, plugin.Id, Path.GetFileName(to.AbsolutePath) + ".json");
            return File.Exists(file) ? Answer.Of(new OutsideReply(false, await File.ReadAllTextAsync(file, ct))) : No("status 404", NoAnswerReason.BadAnswer);
        }
        // Read for this one question. The address is on a declared host of the plugin's own by now.
        var key = keyed && plugin.Capabilities.Contains(Capability.Secret) ? _keys?.Invoke(plugin) : null;
        if (keyed && key is null) return No("no key is saved", NoAnswerReason.NoKey);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // What the site declared is the most, whatever the plugin asks for; without that, twice the usual.
        var longest = site.Limit.LongestWait ?? 2 * Limit;
        limit.CancelAfter(within is not { } wanted ? site.Limit.LongestWait ?? Limit : wanted < longest ? wanted : longest);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, to);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Value);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (OutsideCalls.HeldBy(request) is { } held) return No(held.Words, NoAnswerReason.Refused, held, asked: true);
            var refused = refusals && response.StatusCode == HttpStatusCode.BadRequest;
            if (key is not null && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return No("the key was refused", NoAnswerReason.BadKey);
            if (response.StatusCode != HttpStatusCode.OK && !refused)
                return No(response.StatusCode == HttpStatusCode.NoContent ? IOutsideClient.NoContent : $"status {(int)response.StatusCode}",
                    (int)response.StatusCode is 403 or 429 ? NoAnswerReason.Refused : NoAnswerReason.BadAnswer);
            var most = site.Limit.LongestAnswer ?? MostBytes;
            if (response.Content.Headers.ContentLength > most) return No("too long", NoAnswerReason.BadAnswer);
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            if (await PluginPc.TextAsync(body, most, limit.Token) is not { } text) return No("too long", NoAnswerReason.BadAnswer);
            // A service that says the key back: the plugin does not get to read it.
            return key is not null && text.Contains(key.Value, StringComparison.Ordinal) ? No("the answer held the key", NoAnswerReason.BadAnswer) : Answer.Of(new OutsideReply(refused, text));
        }
        // Not asked at all: the limiter's own sentence says from when it may.
        catch (OutsideLimitException e) { return No(e.Message, NoAnswerReason.Refused, e.Hold); }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return No(e.GetType().Name, e is OperationCanceledException ? NoAnswerReason.Timeout : NoAnswerReason.Unreachable);
        }
    }
}
