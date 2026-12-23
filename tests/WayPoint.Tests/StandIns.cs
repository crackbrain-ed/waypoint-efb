using System.Net;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Weather;

namespace WayPoint.Tests;

/// <summary>The reset as the program has it, with what the plugins it was built with declare.</summary>
internal sealed class FolderReset(string folder) : WayPoint.Core.Reset.FolderReset(folder, WayPoint.Plugins.BuiltIn.All)
{
    private static readonly WayPoint.Core.Reset.FolderReset Built = new("", WayPoint.Plugins.BuiltIn.All);
    public static new IReadOnlyList<string> SettingsParts => Built.SettingsParts;
    public static new WayPoint.Core.Reset.ResetOutline Outline(WayPoint.Core.Reset.ResetKind kind) => Built.Outline(kind);
}

/// <summary>What may pass into a report, as the program has it.</summary>
internal static class ReportWords
{
    public static string Clean(string text, bool numbers = true) => Services.ReportWords.Clean(text, numbers);
}

/// <summary>The weather to come, for a flight that is driven without the program.</summary>
internal interface IRealWeatherSource
{
    Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct);
}

/// <summary>The forecast's plugin as the worker asks it, on this client.</summary>
internal sealed class HttpRealWeather(HttpClient http, string version, TimeProvider clock) : IRealWeatherSource
{
    private readonly Filled<IForecast> _plugin = StandIns.Forecast(http, version);

    public async Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return RealWeatherRead.Of(await _plugin.AskAsync((p, stop) => p.ReadAsync([.. airports], now, stop), ct, outsideCalls: IForecast.MostCalls), airports, now, now);
    }
}

/// <summary>The same on the fake run's saved answers.</summary>
internal sealed class FixtureRealWeather(string folder, Func<DateTimeOffset> now) : IRealWeatherSource
{
    private readonly Filled<IForecast> _plugin = StandIns.Forecast(PluginOutside.Saved(folder, OutsideLimits.Sites));

    public async Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct) =>
        RealWeatherRead.Of(await _plugin.AskAsync((p, stop) => p.ReadAsync([.. airports], now(), stop), ct), airports, now(), now());
}

internal static class StandIns
{
    public static Filled<IForecast> Forecast(HttpClient http, string version) => Forecast(PluginOutside.Through(http, OutsideLimits.Sites, version));

    public static Filled<IForecast> Forecast(PluginOutside outside) => Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { },
        Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), outside, PluginPages.Nothing), new() { Elsewhere = TimeSpan.FromSeconds(30) }).Filler<IForecast>()!;

    private sealed class Says(string? taf, string? world, string? states) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var said = request.RequestUri!.Segments[^1] switch { "taf" => taf, "isigmet" => world, _ => states };
            return Task.FromResult(said is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) { Content = new StringContent(said) });
        }
    }

    private static RealWeatherRead Read(string? taf, string? world, string? states, string airport, DateTimeOffset now)
    {
        var clock = new ManualClock();
        clock.SetWall(now);
        return new HttpRealWeather(new(new Says(taf, world, states)), "1.0.13", clock).ReadAsync([airport], default).Result;
    }

    /// <summary>What wayPoint has of this answer about the airport.</summary>
    public static IReadOnlyList<Forecast>? Forecasts(string json, string airport, DateTimeOffset now) => Read(json, null, null, airport, now).Forecasts;

    public static IReadOnlyList<AreaWarning>? Warnings(string json, DateTimeOffset now) => Warnings(json, now, out _);

    public static IReadOnlyList<AreaWarning>? Warnings(string json, DateTimeOffset now, out bool whole)
    {
        // With the other list there and empty, the two together are whole when this one is.
        whole = Read(null, json, "[]", "XEXB", now).AllWarnings;
        return Read(null, json, null, "XEXB", now).Warnings;
    }

    private static readonly Filled<ICharts> Charts = Support.BuiltIns().Filler<ICharts>()!;

    /// <summary>The link of the program's own charts plugin.</summary>
    public static string? ChartsOf(PlanSummary plan) => ChartsLink.Of(plan, Charts, out _);
}
