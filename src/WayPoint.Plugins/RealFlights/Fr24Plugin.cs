using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.RealFlights;

/// <summary>
/// Flightradar24's official API and nothing else of theirs, with the pilot's own key. The plugin says what to ask and reads
/// what came; wayPoint makes the call, puts the key on it and counts the credits. The plugin never sees the key.
/// </summary>
public sealed class Fr24Plugin : IPlugin, IFindsFlights
{
    private const string Host = "fr24api.flightradar24.com";
    private const string KeyOnThePc = "The Flightradar24 key is changed on the PC.";

    internal static PluginManifest Declared { get; } = new("fr24", "Flightradar24", PluginKind.Network, "1.0.14", PluginManifest.CurrentContract, "plane", "azure",
        "The real flight on your route, for the debrief.")
    {
        WhenOff = "Not asked for the real flight. adsb.lol is not touched by it.",
        Capabilities = [Capability.OutsideHttp, Capability.Secret],
        // Its credits and its monthly limit are counted in wayPoint's budget; this keeps the calls apart.
        Sites =
        [
            new("Flightradar24", "Flightradar24", TimeSpan.FromSeconds(1), 600, 4000, "asked Flightradar24", "ask")
                { Hosts = [Host], LongestAnswer = 8 * 1024 * 1024 },
        ],
        // Where the pilot finds the key.
        LinkHosts = [Host],
        Help = new(
        [
            "Sign in at the Flightradar24 API site and open key management. An Explorer plan or higher gives a key.",
            "Copy the key as soon as it is shown: it may be shown only once.",
        ], "No key? It is optional: wayPoint uses adsb.lol, which needs none. The key's page shows only after sign-in, so its exact wording is unchecked.")
            { Link = $"https://{Host}", Words = Host },
        // "Should not be stored for more than 30 days from the date it was first received" (integrations.md, "Storage"). Of its
        // answer a look-up keeps the number, the type and the day.
        Keeps = new(30) { Cleared = ["number", "type", "day"] },
        Routes =
        [
            new("key", RouteMethod.Post, "/api/setup/fr24") { OnThePc = KeyOnThePc },
            new("removeKey", RouteMethod.Post, "/api/setup/fr24/remove") { OnThePc = KeyOnThePc },
            new("usage", RouteMethod.Post, "/api/setup/fr24/usage"),
            new("ceiling", RouteMethod.Post, "/api/setup/fr24-ceiling"),
            new("compare", RouteMethod.Post, "/api/flights/{id}/real/compare"),
        ],
        Settings =
        [
            new("key", SettingKind.Secret, "Flightradar24 API token")
            {
                Help = "Without a key wayPoint uses a free source, adsb.lol, which only knows the route. The token stays on this PC.",
                Saved = "fr24Key", SavedBy = "key", RemovedBy = "removeKey", Shapes = [new(ShapeKind.Token, 16, 1024)], ShowsEnding = true,
            },
            new("ceiling", SettingKind.Number, "Monthly credit ceiling") { Saved = "fr24Ceiling", SavedBy = "ceiling", Min = 0, Max = 100_000 },
        ],
    };

    public PluginManifest Manifest => Declared;

    private static Answer<OutsideQuestion> Ask(string path, string saved) =>
        Answer.Of(new OutsideQuestion(path) { WithKey = true, Accept = "application/json", AcceptVersion = "v1", Saved = saved });

    /// <summary>For the name of a saved answer.</summary>
    internal static string Plain(string id) => string.Concat(id.Where(char.IsLetterOrDigit));

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    public Answer<OutsideQuestion> AskUsage() => Ask("/api/usage?period=30d", "usage");

    public Answer<OutsideQuestion> AskFlights(string origin, string destination, DateTimeOffset from, DateTimeOffset to, int most) =>
        Ask($"/api/flight-summary/light?flight_datetime_from={Stamp(from)}&flight_datetime_to={Stamp(to)}"
            + $"&routes={Uri.EscapeDataString(origin + "-" + destination)}&limit={most}", $"light/{origin}-{destination}");

    public Answer<OutsideQuestion> AskSummary(string id) => Ask($"/api/flight-summary/full?flight_ids={Uri.EscapeDataString(id)}", $"full/{Plain(id)}");

    public Answer<OutsideQuestion> AskTrack(string id) => Ask($"/api/flight-tracks?flight_id={Uri.EscapeDataString(id)}", $"tracks/{Plain(id)}");

    public Answer<RealUsage> ReadUsage(string answer) => Read(Fr24Document.Usage(answer));
    public Answer<ImmutableList<RealFlightSummary>> ReadFlights(string answer) => Read(Fr24Document.Summaries(answer));
    public Answer<ImmutableList<RealFlightSummary>> ReadSummary(string answer) => Read(Fr24Document.Summaries(answer));
    public Answer<ImmutableList<RealTrackPoint>> ReadTrack(string answer) => Read(Fr24Document.Track(answer));

    internal static Answer<T> Read<T>(T? value) where T : class => value is null ? Answer.CantTell<T>("the answer was not read") : Answer.Of(value);
}
