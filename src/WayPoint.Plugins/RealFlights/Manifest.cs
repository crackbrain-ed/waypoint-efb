using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.RealFlights;

public sealed class Fr24Plugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("fr24", "Flightradar24", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "plane", "azure",
        "The real flight on your route, for the debrief.")
    {
        Capabilities = [Capability.OutsideHttp],
        // Its credits and its monthly limit are counted in wayPoint's budget; this keeps the calls apart.
        Sites = [new("Flightradar24", "Flightradar24", TimeSpan.FromSeconds(1), 600, 4000, "asked Flightradar24", "ask") { Hosts = ["fr24api.flightradar24.com"] }],
        Settings =
        [
            new("key", SettingKind.Secret, "Flightradar24 API token")
            {
                Help = "Without a key wayPoint uses a free source, adsb.lol, which only knows the route. The token stays on this PC.",
                Saved = "fr24Key", Shapes = [new(ShapeKind.Token, 16, 1024)], ShowsEnding = true,
            },
            new("ceiling", SettingKind.Number, "Monthly credit ceiling") { Saved = "fr24Ceiling", Min = 0, Max = 100_000 },
        ],
    };
}

/// <summary>What answers without a key.</summary>
public sealed class AdsbLolPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("adsblol", "adsb.lol", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "plane", "slate",
        "A free source, which only knows the route.")
    {
        Capabilities = [Capability.OutsideHttp],
        // It allows 500 calls a day.
        Sites = [new("AdsbLol", "adsb.lol", TimeSpan.FromSeconds(1), 500, 500, "asked adsb.lol", "ask") { Hosts = ["api.adsb.lol"] }],
    };
}
