using System.Net.Http.Headers;
using System.Text;

namespace WayPoint.Core.Weather;

/// <summary>What was read of the real world's weather to come. A null part could not be read.</summary>
/// <param name="Warnings">From one list or both.</param>
/// <param name="AllWarnings">Both lists were read, and every entry of them: only then "no warnings" may be said.</param>
public sealed record RealWeatherRead(IReadOnlyList<Forecast>? Forecasts, IReadOnlyList<AreaWarning>? Warnings, bool AllWarnings, DateTimeOffset At);

public interface IRealWeatherSource
{
    Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct);
}

/// <summary>
/// aviationweather.gov, without a key: three GETs to one fixed host over https. Only the airports' codes are sent; the
/// warnings are fetched as whole lists, so the route is not. No redirect is followed.
/// </summary>
public sealed class HttpRealWeather(HttpClient http, string version, TimeProvider? clock = null) : IRealWeatherSource
{
    public const string Host = "aviationweather.gov";
    private const string Folder = $"https://{Host}/api/data/";
    private const int MostAirports = 3, MostBytes = 4 * 1024 * 1024;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Four letters or digits: nothing else can become part of the address.</summary>
    public static bool Code(string? icao) => icao is { Length: 4 } && icao.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    public async Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct)
    {
        var codes = airports.Where(Code).Distinct().Take(MostAirports).ToList();
        var taf = codes.Count == 0 ? null : await Get($"taf?ids={string.Join(',', codes)}&format=json", ct);
        var world = await Get("isigmet?format=json", ct);
        var states = await Get("airsigmet?format=json", ct);
        var now = _clock.GetUtcNow();
        var (wholeA, wholeB) = (false, false);
        var (a, b) = (world is null ? null : WarningDocument.Parse(world, now, out wholeA), states is null ? null : WarningDocument.Parse(states, now, out wholeB));
        return new(taf is null ? null : ForecastDocument.Parse(taf, codes, now), a is null && b is null ? null : [.. a ?? [], .. b ?? []], wholeA && wholeB, now);
    }

    private async Task<string?> Get(string what, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Folder + what);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("wayPoint", version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            // 204: there is none, which is an answer.
            if ((int)response.StatusCode == 204) return "[]";
            if ((int)response.StatusCode != 200 || response.Content.Headers.ContentLength > MostBytes) return null;
            using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var held = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = await body.ReadAsync(buffer, limit.Token)) > 0;)
            {
                held.Write(buffer, 0, read);
                if (held.Length > MostBytes) return null;
            }
            return Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (Exception e) when (e is HttpRequestException or IOException or Outside.OutsideLimitException) { return null; }
    }
}

/// <summary>Saved answers, for the example flight and the tests.</summary>
public sealed class FixtureRealWeather(string folder, Func<DateTimeOffset> now) : IRealWeatherSource
{
    public Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct)
    {
        string? File(string name) => System.IO.File.Exists(Path.Combine(folder, name)) ? System.IO.File.ReadAllText(Path.Combine(folder, name)) : null;
        var at = now();
        var (taf, world) = (File("taf.json"), File("isigmet.json"));
        var warnings = world is null ? null : WarningDocument.Parse(world, at);
        return Task.FromResult(new RealWeatherRead(taf is null ? null : ForecastDocument.Parse(taf, [.. airports], at), warnings, warnings is not null, at));
    }
}
