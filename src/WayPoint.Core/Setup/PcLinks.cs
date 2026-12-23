using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Setup;

/// <summary>
/// The pages the tablet's version may have opened in the PC's browser, by name: the tablet never sends an address. A page of wayPoint's
/// own has its address here, the help of a plugin has it from its declaration, and the others are kinds whose address the program holds.
/// Each goes to its own hosts only. The names stay: a page of an earlier wayPoint sends them.
/// </summary>
public static class PcLinks
{
    /// <summary>The OFP and the charts of the flight whose id is given.</summary>
    public const string Ofp = "ofp", Charts = "charts";
    /// <summary>An event's page, by the event's id: the flying network's, and the airline's own.</summary>
    public const string NetworkEvent = "vatsim-event", AirlineEvent = "airline-event";

    private const string HelpStart = "help-";

    private const string Repo = "https://github.com/crackbrain-ed/waypoint-efb";

    /// <summary>The same addresses as today's page has as links: wayPoint's own, and the credits for what it is built with.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fixed = new Dictionary<string, string>
    {
        ["about-code"] = Repo,
        ["about-releases"] = Repo + "/releases",
        ["about-licences"] = Repo + "/blob/main/THIRD-PARTY-NOTICES.md",
        ["about-page"] = "https://crackbrain-ed.github.io/waypoint-efb/",
        ["about-vatspy"] = "https://github.com/vatsimnetwork/vatspy-data-project",
        ["about-tracon"] = "https://github.com/vatsimnetwork/simaware-tracon-project",
        ["about-cc"] = "https://creativecommons.org/licenses/by-sa/4.0/",
        // The empty form: what the pilot typed stays in the page, as no text may come with a name.
        ["report-problem"] = Repo + "/issues/new?template=problem.yml",
        ["report-idea"] = Repo + "/issues/new?template=idea.yml",
    };

    private static readonly string[] FixedHosts = ["github.com", "crackbrain-ed.github.io", "creativecommons.org"];

    /// <summary>The fixed pages, and one for each plugin whose help has a link.</summary>
    public static IReadOnlyDictionary<string, string> Pages(PluginRegistry? plugins) =>
        Fixed.Concat(Helps(plugins).Select(m => KeyValuePair.Create(HelpStart + m.Id, m.Help!.Link!))).ToDictionary();

    private static IEnumerable<PluginManifest> Helps(PluginRegistry? plugins) =>
        (plugins?.All ?? []).Select(p => p.Manifest).OfType<PluginManifest>().Where(m => m.Help?.Link is not null);

    /// <summary>Whether the name is one of a kind, which needs an id. A fixed name has none.</summary>
    public static bool IsKind(string name) => name is Ofp or Charts or NetworkEvent or AirlineEvent;

    /// <summary>The address to open, or null when it may not be opened. An event's address came from outside, so every one is checked.</summary>
    /// <param name="on">The plugins of the flight whose page it is; for a role it has not, the pilot's.</param>
    public static Uri? Check(string name, string? address, AirlineSite? airline, PluginRegistry? plugins = null, FlightPlugins? on = null)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" }) return null;
        // The airline's own events are on the site the pilot saved, or on a host the airline in use declares for its links.
        if (name == AirlineEvent)
            return airline?.Covers(uri) == true || (plugins?.Filler<IAirline>(plugins.Scenarios.Pilots.Airline) is { Plugin: { Failed: null, Manifest: { } used } } && PluginLink.Of(used, address!) is not null) ? uri : null;
        var pilots = plugins?.Scenarios.Pilots;
        PluginManifest? Its(string? id) => id is null ? null : plugins?.Find(id)?.Manifest;
        IReadOnlyList<string> hosts = name switch
        {
            Ofp => Its(on?.Planner ?? pilots?.Planner)?.LinkHosts,
            Charts => Its(on?.Charts ?? pilots?.Charts)?.LinkHosts,
            NetworkEvent => Its(pilots?.Network)?.Sites.Where(s => s.Use == SiteUse.Pages).SelectMany(s => s.Hosts).ToList(),
            _ when Fixed.ContainsKey(name) => FixedHosts,
            _ => Helps(plugins).FirstOrDefault(m => HelpStart + m.Id == name) is { } help ? PluginLink.HostsOf(help) : null,
        } ?? [];
        return hosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase) ? uri : null;
    }
}
