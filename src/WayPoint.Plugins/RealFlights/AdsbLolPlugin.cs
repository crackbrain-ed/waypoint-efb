using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.RealFlights;

/// <summary>What answers without a key: the route of a callsign, the aircraft seen now, its recent track.</summary>
public sealed class AdsbLolPlugin : IPlugin, IKnowsRoutes
{
    /// <summary>What everything fed by it must show.</summary>
    public const string Credit = "Data: adsb.lol (ODbL)";

    internal static PluginManifest Declared { get; } = new("adsblol", "adsb.lol", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "plane", "slate",
        "A free source, which only knows the route.")
    {
        WhenOff = "Not asked. Flightradar24 is not touched by it.",
        Capabilities = [Capability.OutsideHttp],
        // It allows 500 calls a day.
        Sites =
        [
            new("AdsbLol", "adsb.lol", TimeSpan.FromSeconds(1), 500, 500, "asked adsb.lol", "ask")
                { Hosts = ["api.adsb.lol"], LongestAnswer = 8 * 1024 * 1024, LongestWait = TimeSpan.FromSeconds(10) },
        ],
        // Its licence sets no time: the raw answers go after 30 days as every source's do, and what a look-up keeps of them stays.
        Keeps = new(30) { Credit = Credit },
    };

    public PluginManifest Manifest => Declared;

    public Answer<OutsideQuestion> AskRoute(string callsign, double? lat, double? lng)
    {
        var plane = lat is { } la && lng is { } lo ? (object)new { callsign, lat = la, lng = lo } : new { callsign };
        return Answer.Of(new OutsideQuestion("/api/0/routeset") { Posted = JsonSerializer.Serialize(new { planes = new[] { plane } }), Saved = $"route/{Fr24Plugin.Plain(callsign)}" });
    }

    public Answer<OutsideQuestion> AskLive(string callsign) =>
        Answer.Of(new OutsideQuestion("/v2/callsign/" + Uri.EscapeDataString(callsign)) { Saved = $"live/{Fr24Plugin.Plain(callsign)}" });

    public Answer<OutsideQuestion> AskTrack(string id) =>
        Answer.Of(new OutsideQuestion($"/data/traces/{Uri.EscapeDataString(id)}/recent") { Saved = $"trace/{Fr24Plugin.Plain(id)}" });

    public Answer<RealRoute> ReadRoute(string answer, string callsign) => Fr24Plugin.Read(AdsbLolDocument.Route(answer, callsign));

    public Answer<ImmutableList<RealLive>> ReadLive(string answer) =>
        Fr24Plugin.Read<ImmutableList<RealLive>>(!AdsbLolDocument.TryLive(answer, out var live) ? null : live is null ? [] : [live]);

    public Answer<ImmutableList<RealTrackPoint>> ReadTrack(string answer) => Fr24Plugin.Read(AdsbLolDocument.Trace(answer));
}
