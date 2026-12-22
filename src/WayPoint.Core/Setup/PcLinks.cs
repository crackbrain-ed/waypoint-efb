using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.RealWorld;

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

    private const string Repo = "https://github.com/crackbrain-ed/waypoint-efb";

    /// <summary>The same addresses as today's page has as links.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fixed = new Dictionary<string, string>
    {
        ["download"] = Repo + "/releases/latest",
        ["about-code"] = Repo,
        ["about-releases"] = Repo + "/releases",
        ["about-licences"] = Repo + "/blob/main/THIRD-PARTY-NOTICES.md",
        ["about-page"] = "https://crackbrain-ed.github.io/waypoint-efb/",
        ["about-vatspy"] = "https://github.com/vatsimnetwork/vatspy-data-project",
        ["about-tracon"] = "https://github.com/vatsimnetwork/simaware-tracon-project",
        ["about-cc"] = "https://creativecommons.org/licenses/by-sa/4.0/",
        ["help-vatsim"] = "https://" + FilingAddress.Host,
        ["help-simbrief"] = SimBriefAddress.Account.AbsoluteUri,
        ["help-vamsys"] = "https://" + BookingAddress.SignInHost + "/select",
        ["help-fr24"] = HttpFr24Source.Host,
        ["help-vpilot"] = "https://vpilot.rosscarlson.dev",
        // The empty form: what the pilot typed stays in the page, as no text may come with a name.
        ["report-problem"] = Repo + "/issues/new?template=problem.yml",
        ["report-idea"] = Repo + "/issues/new?template=idea.yml",
    };

    private static readonly string[] FixedHosts =
        ["github.com", "crackbrain-ed.github.io", "creativecommons.org", FilingAddress.Host, SimBriefAddress.Account.Host,
            BookingAddress.SignInHost, new Uri(HttpFr24Source.Host).Host, "vpilot.rosscarlson.dev"];

    /// <summary>Whether the name is one of a kind, which needs an id. A fixed name has none.</summary>
    public static bool IsKind(string name) => name is Ofp or Charts or VatsimEvent or AirlineEvent;

    /// <summary>The address to open, or null when it may not be opened. An event's address came from outside, so every one is checked.</summary>
    public static Uri? Check(string name, string? address, AirlineSite? airline)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" }) return null;
        // The airline's own events are on the site the pilot saved, and nowhere else.
        if (name == AirlineEvent) return airline?.Covers(uri) == true ? uri : null;
        string[] hosts = name switch
        {
            Ofp => ["www.simbrief.com"],
            Charts => ["charts.navigraph.com"],
            VatsimEvent => [FilingAddress.Host],
            _ => Fixed.ContainsKey(name) ? FixedHosts : [],
        };
        return hosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase) ? uri : null;
    }
}
