using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>Asks a plugin's question at the plugin's own service.</summary>
public interface IRealAsk
{
    /// <summary>The answers come from a folder, where one file holds a route's flights of every day.</summary>
    bool Invented { get; }

    /// <param name="key">The pilot's key for this plugin. It goes on the request when the question asks for it, and nowhere else.</param>
    /// <param name="what">The call's name for the log.</param>
    Task<RealRead<string>> AskAsync(PluginManifest plugin, OutsideQuestion question, SecretKey? key, string what, CancellationToken ct);
}

/// <summary>
/// The one GET/POST shape of every source. The address is on the host the plugin declared, no redirect is followed, and nothing
/// it returns, throws or logs carries a header, an address or a callsign: a refused or unread answer is logged as the call's
/// name and the status number alone.
/// </summary>
/// <param name="http">Of <see cref="PluginOutside.ClientOf"/>: through the limiter, without redirects.</param>
public sealed partial class RealHttp(HttpClient http, string version, TimeProvider? clock = null, Action<string>? log = null) : IRealAsk
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>What an escaped address is made of, and nothing else.</summary>
    [GeneratedRegex(@"^/[A-Za-z0-9/._~%?&=:,+-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PathShape();

    [GeneratedRegex(@"^[A-Za-z0-9./+-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HeaderShape();

    public bool Invented => false;

    /// <summary>Null for a question that is not in order.</summary>
    private static Uri? AddressOf(PluginSite site, OutsideQuestion question) =>
        question is { Path: { Length: <= RealLimits.LongestPath } path, Posted: null or { Length: <= RealLimits.LongestPost } } && PathShape().IsMatch(path)
        && new[] { question.Accept, question.AcceptVersion }.All(h => h is null || HeaderShape().IsMatch(h))
        && Uri.TryCreate($"https://{site.Hosts[0]}{path}", UriKind.Absolute, out var address)
        && address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && address.Host == site.Hosts[0] ? address : null;

    public async Task<RealRead<string>> AskAsync(PluginManifest plugin, OutsideQuestion question, SecretKey? key, string what, CancellationToken ct)
    {
        static RealRead<string> No(RealReason why, TimeSpan? after = null, OutsideHold? by = null) => new RealRead<string>.NoAnswer(why, after, by);
        RealRead<string> Unread() { log?.Invoke($"{what}: answer not read"); return No(RealReason.BadAnswer); }
        if (plugin.Sites.FirstOrDefault(s => s.Use == SiteUse.Calls) is not { } site || AddressOf(site, question) is not { } address) return No(RealReason.NotInUse);
        var keyed = question.WithKey;
        if (keyed && !plugin.Capabilities.Contains(Capability.Secret)) return No(RealReason.NotInUse);
        if (keyed && key is null) return No(RealReason.NoKey);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(site.LongestWait ?? PluginOutside.Limit);
        try
        {
            using var request = new HttpRequestMessage(question.Posted is null ? HttpMethod.Get : HttpMethod.Post, address);
            if (question.Posted is { } posted) request.Content = new StringContent(posted, Encoding.UTF8, "application/json");
            if (keyed) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key!.Value);
            if (question.AcceptVersion is { } wanted) request.Headers.Add("Accept-Version", wanted);
            if (question.Accept is { } accept) request.Headers.TryAddWithoutValidation("Accept", accept);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var status = (int)response.StatusCode;
            // A 429 is said once, by the caller that holds the source (RealWorldCalls), not again here.
            if (status is not 200 and not 429) log?.Invoke($"{what}: status {status}");
            switch (status)
            {
                case 401 or 403 when keyed: return No(RealReason.BadKey);
                case 402 when keyed: return No(RealReason.NoCredits);
                case 429: return No(RealReason.RateLimited, RetryAfter(response.Headers.RetryAfter), OutsideCalls.HeldBy(request));
                case not 200: return No(RealReason.BadAnswer);
            }
            var most = site.LongestAnswer ?? PluginOutside.MostBytes;
            if (response.Content.Headers.ContentLength > most) return Unread();
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var held = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                held.Write(buffer, 0, read);
                if (held.Length > most) return Unread();
            }
            return new RealRead<string>.Got(Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length), _clock.GetUtcNow());
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return No(RealReason.Timeout); }
        // Not asked at all: the gate says whose limit that is.
        catch (OutsideLimitException e) when (e.Hold is { } by) { return No(RealReason.RateLimited, by.In, by); }
        catch (Exception e) when (e is HttpRequestException or IOException) { return No(RealReason.Unreachable); }
    }

    /// <summary>Delta-seconds or an HTTP date; null when absent or already past.</summary>
    private TimeSpan? RetryAfter(RetryConditionHeaderValue? h)
    {
        if (h?.Delta is { } d) return d < TimeSpan.Zero ? null : d;
        if (h?.Date is { } at) return at - _clock.GetUtcNow() is { } left && left > TimeSpan.Zero ? left : null;
        return null;
    }
}
