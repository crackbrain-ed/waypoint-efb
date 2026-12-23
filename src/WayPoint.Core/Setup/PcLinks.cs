using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Setup;

/// <summary>
/// The pages the tablet's version may have opened in the PC's browser, by name: the tablet never sends an address. A fixed
/// name has its address here; the others are kinds whose address the program holds. Each goes to its own hosts only.
/// </summary>
public static class PcLinks
{
    /// <summary>The OFP and the charts of the flight whose id is given.</summary>
    public const string Ofp = "ofp", Charts = "charts";
    /// <summary>An event's page, by the event's id.</summary>
    public const string VatsimEvent = "vatsim-event", AirlineEvent = "airline-event";

    /// <summary>Where the pilot finds the id the planner knows them by: the account page there. Its plugin declares the same host for its pages.</summary>
    private const string PlannerHost = "dispatch.simbrief.com";

    /// <summary>Where the pilot finds the id of the flying network. Its plugin declares the same host for its pages.</summary>
    private const string NetworkHost = "my.vatsim.net";

    /// <summary>Where the pilot signs in to choose an airline. Its plugin declares the same host for its pages.</summary>
    private const string AirlineHost = "vamsys.io";

    private const string Repo = "https://github.com/crackbrain-ed/waypoint-efb";

    /// <summary>The same addresses as today's page has as links.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fixed = new Dictionary<string, string>
    {
        ["about-code"] = Repo,
        ["about-releases"] = Repo + "/releases",
        ["about-licences"] = Repo + "/blob/main/THIRD-PARTY-NOTICES.md",
        ["about-page"] = "https://crackbrain-ed.github.io/waypoint-efb/",
        ["about-vatspy"] = "https://github.com/vatsimnetwork/vatspy-data-project",
        ["about-tracon"] = "https://github.com/vatsimnetwork/simaware-tracon-project",
        ["about-cc"] = "https://creativecommons.org/licenses/by-sa/4.0/",
        ["help-vatsim"] = "https://" + NetworkHost,
        ["help-simbrief"] = "https://" + PlannerHost + "/account",
        ["help-vamsys"] = "https://" + AirlineHost + "/select",
        ["help-vpilot"] = "https://vpilot.rosscarlson.dev",
        // The empty form: what the pilot typed stays in the page, as no text may come with a name.
        ["report-problem"] = Repo + "/issues/new?template=problem.yml",
        ["report-idea"] = Repo + "/issues/new?template=idea.yml",
    };

    private static readonly string[] FixedHosts =
        ["github.com", "crackbrain-ed.github.io", "creativecommons.org", NetworkHost, PlannerHost,
            AirlineHost, "vpilot.rosscarlson.dev"];

    /// <summary>The fixed pages, and one for each plugin with a key of the pilot's: where the key is found, which is the first host it declares for its links.</summary>
    public static IReadOnlyDictionary<string, string> Pages(PluginRegistry? plugins) =>
        Fixed.Concat(Keyed(plugins).Select(k => KeyValuePair.Create(k.Name, "https://" + k.Host))).ToDictionary();

    private static IEnumerable<(string Name, string Host)> Keyed(PluginRegistry? plugins) => (plugins?.All ?? []).Select(p => p.Manifest).OfType<PluginManifest>()
        .Where(m => m.LinkHosts.Count > 0 && m.Settings.Any(s => s.Kind == SettingKind.Secret)).Select(m => ("help-" + m.Id, m.LinkHosts[0]))
        .Where(k => !Fixed.ContainsKey(k.Item1));

    /// <summary>Whether the name is one of a kind, which needs an id. A fixed name has none.</summary>
    public static bool IsKind(string name) => name is Ofp or Charts or VatsimEvent or AirlineEvent;

    /// <summary>The address to open, or null when it may not be opened. An event's address came from outside, so every one is checked.</summary>
    public static Uri? Check(string name, string? address, AirlineSite? airline, PluginRegistry? plugins = null)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" }) return null;
        // The airline's own events are on the site the pilot saved, or on a host the airline in use declares for its links.
        if (name == AirlineEvent)
            return airline?.Covers(uri) == true || (plugins?.Filler<IAirline>(plugins.Scenarios.Pilots.Airline) is { Plugin: { Failed: null, Manifest: { } used } } && PluginLink.Of(used, address!) is not null) ? uri : null;
        string[] hosts = name switch
        {
            Ofp => ["www.simbrief.com"],
            Charts => ["charts.navigraph.com"],
            VatsimEvent => [NetworkHost],
            _ => Fixed.ContainsKey(name) ? FixedHosts : [.. Keyed(plugins).Where(k => k.Name == name).Select(k => k.Host)],
        };
        return hosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase) ? uri : null;
    }
}
