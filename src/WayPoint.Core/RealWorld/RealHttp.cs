using System.Net;
using System.Net.Http.Headers;
using System.Text;
using WayPoint.Core.Outside;

namespace WayPoint.Core.RealWorld;

/// <summary>
/// The one GET/POST shape both real clients share. Nothing it returns, throws or logs carries a header, an address or a
/// callsign: a refused or unread answer is logged as the call's name and the status number alone.
/// </summary>
internal static class RealHttp
{
    public static async Task<RealRead<T>> Send<T>(HttpClient http, TimeProvider clock, TimeSpan timeout, int most, Func<HttpRequestMessage> make,
        Func<string, T?> parse, CancellationToken ct, bool keyed = true, string what = "", Action<string>? log = null) where T : class
    {
        static RealRead<T> No(RealReason why, TimeSpan? after = null, OutsideHold? by = null) => new RealRead<T>.NoAnswer(why, after, by);
        RealRead<T> Unread() { log?.Invoke($"{what}: answer not read"); return No(RealReason.BadAnswer); }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            using var request = make();
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var status = (int)response.StatusCode;
            // A 429 is said once, by the caller that holds the source (RealWorldCalls), not again here.
            if (status is not 200 and not 429) log?.Invoke($"{what}: status {status}");
            switch (status)
            {
                case 401 or 403 when keyed: return No(RealReason.BadKey);
                case 402 when keyed: return No(RealReason.NoCredits);
                case 429: return No(RealReason.RateLimited, RetryAfter(response.Headers.RetryAfter, clock), OutsideCalls.HeldBy(request));
                case not 200: return No(RealReason.BadAnswer);
            }
            if (response.Content.Headers.ContentLength > most) return Unread();
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var held = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                held.Write(buffer, 0, read);
                if (held.Length > most) return Unread();
            }
            return parse(Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length)) is { } value
                ? new RealRead<T>.Got(value, clock.GetUtcNow()) : Unread();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return No(RealReason.Timeout); }
        // Not asked at all: the gate says whose limit that is.
        catch (OutsideLimitException e) when (e.Hold is { } by) { return No(RealReason.RateLimited, by.In, by); }
        catch (Exception e) when (e is HttpRequestException or IOException) { return No(RealReason.Unreachable); }
    }

    /// <summary>Delta-seconds or an HTTP date; null when absent or already past.</summary>
    private static TimeSpan? RetryAfter(RetryConditionHeaderValue? h, TimeProvider clock)
    {
        if (h?.Delta is { } d) return d < TimeSpan.Zero ? null : d;
        if (h?.Date is { } at) return at - clock.GetUtcNow() is { } left && left > TimeSpan.Zero ? left : null;
        return null;
    }

    public static string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
}
