using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

/// <summary>
/// aviationweather.gov, without a key: three GETs to one fixed host. Only the airports' codes are sent; the warnings are
/// fetched as whole lists, so the route is not.
/// </summary>
public sealed class ForecastPlugin : IPlugin, IForecast
{
    private const string Host = "aviationweather.gov", Folder = $"https://{Host}/api/data/";
    private const int MostAirports = 3;

    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("forecast", "Forecast", PluginKind.Network, "1.0.14", PluginManifest.CurrentContract, "cloud", "slate",
        "The forecast and the warnings, from aviationweather.gov.")
    {
        WhenOff = "No forecast at the destination. The reports stay.",
        Capabilities = [Capability.OutsideHttp],
        // Three reads a flight at its plan, and three at the top of descent.
        Sites = [new("RealWeather", Host, TimeSpan.FromSeconds(1), 24, 96, "read the forecast", "read") { Hosts = [Host], LongestAnswer = 4 * 1024 * 1024 }],
    };

    public void Start(IPluginHost host) => _host = host;

    public async Task<Answer<WeatherToCome>> ReadAsync(ImmutableList<string> airports, DateTimeOffset now, CancellationToken ct)
    {
        var codes = airports.Where(IsCode).Distinct().Take(MostAirports).ToList();
        var taf = codes.Count == 0 ? null : await Get($"taf?ids={string.Join(',', codes)}&format=json", ct);
        var world = await Get("isigmet?format=json", ct);
        var states = await Get("airsigmet?format=json", ct);
        var (wholeA, wholeB) = (false, false);
        var (a, b) = (world is null ? null : WarningList.Parse(world, now, out wholeA), states is null ? null : WarningList.Parse(states, now, out wholeB));
        return Answer.Of(new WeatherToCome(taf is null ? null : ForecastList.Parse(taf, codes, now), a is null && b is null ? null : [.. a ?? [], .. b ?? []], wholeA && wholeB));
    }

    /// <summary>Four letters or digits: nothing else can become part of the address.</summary>
    private static bool IsCode(string icao) => icao is { Length: 4 } && icao.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    private async Task<string?> Get(string what, CancellationToken ct)
    {
        var said = await _host!.Get<IOutsideClient>().GetAsync(Folder + what, ct);
        // There is none, which is an answer.
        if (said.CantTell == IOutsideClient.NoContent) return "[]";
        return said.Is(out var text) ? text : null;
    }
}
