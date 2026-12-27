using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Updates;

namespace WayPoint.Core.Outside;

/// <param name="Plugin">The id of the one that declared it; null for wayPoint's own.</param>
public sealed record OutsideSite(string? Plugin, PluginSite Limit);

/// <summary>
/// Every site wayPoint may ask, by its key, each with its own limit: those the plugins declared, and wayPoint's own four. It
/// is made once, of manifests that were checked, and nothing in it changes afterwards.
/// </summary>
public sealed class OutsideSites
{
    /// <summary>Which wayPoint is the latest; GitHub sends each read on to the file itself.</summary>
    public const string Latest = "WayPoint", LatestFile = "WayPointFile";

    /// <summary>The list of the apps' newest versions.</summary>
    public const string AppVersions = "AppVersions";

    /// <summary>The latest release of a project the pilot named for an app.</summary>
    public const string AppProject = "AppProject";

    /// <summary>In place of a key when no plugin is in use that would have a site. Nobody can declare it.</summary>
    public const string NotDeclared = "not declared";

    private static readonly OutsideSite[] Own =
    [
        new(null, new(Latest, "GitHub", TimeSpan.FromMinutes(1), 6, 24, "checked for a new version", "check")),
        new(null, new(LatestFile, "GitHub", TimeSpan.FromSeconds(1), 24, 96, "checked for a new version", "check")),
        new(null, new(AppVersions, "GitHub", TimeSpan.FromMinutes(1), 2, 8, "read the list of app versions", "read")),
        new(null, new(AppProject, "GitHub", TimeSpan.FromSeconds(5), 12, 24, "asked GitHub about the projects of your apps", "ask")),
    ];

    private readonly Dictionary<string, OutsideSite> _all;

    internal OutsideSites(IEnumerable<PluginManifest> plugins) =>
        _all = plugins.SelectMany(p => p.Sites.Select(s => new OutsideSite(p.Id, s))).Concat(Own).ToDictionary(s => s.Limit.Key);

    public IReadOnlyCollection<OutsideSite> All => _all.Values;

    public OutsideSite this[string key] => _all[key];

    /// <summary>Null for a key nobody declared.</summary>
    public OutsideSite? Find(string key) => _all.GetValueOrDefault(key);

    /// <summary>The site a call to this address belongs to; null for one wayPoint has no business with. Https and nothing else.</summary>
    public OutsideSite? Of(Uri address)
    {
        if (address is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }) return null;
        if (address == Updates.LatestFile.Address) return _all[Latest];
        // Whole and exactly: every other address there counts as wayPoint's own update.
        if (address == Updates.AppVersionsFile.Address) return _all[AppVersions];
        if (Apps.AppProject.IsAddress(address)) return _all[AppProject];
        if (Updates.LatestFile.Allowed(address)) return _all[LatestFile];
        var here = _all.Values.Where(s => s.Limit.Use == SiteUse.Calls && s.Limit.Hosts.Contains(address.Host)).ToList();
        return here.Find(s => s.Limit.PathPart is { } part && address.AbsolutePath.Contains(part, StringComparison.Ordinal))
            ?? here.Find(s => s.Limit.PathPart is null);
    }

    /// <summary>The site a page in a window of wayPoint's own belongs to; null when no plugin opens such pages.</summary>
    public OutsideSite? OfPage(Uri address) =>
        _all.Values.FirstOrDefault(s => s.Limit.Use == SiteUse.Pages && s.Limit.Hosts.Contains(address.Host))
        ?? _all.Values.FirstOrDefault(s => s.Limit.Use == SiteUse.PilotsPages);

    /// <summary>The same for a page that this plugin opens: a site of its own, and never one that another plugin declared.</summary>
    public OutsideSite? OfPage(Uri address, string plugin) => OfPage(address) is { } site && site.Plugin == plugin ? site : null;

    /// <summary>What no plugin may declare.</summary>
    internal static bool IsOwnKey(string key) => Own.Any(s => s.Limit.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    internal static bool IsOwnHost(string host) => new Uri("https://" + host) is var at && (Updates.LatestFile.Allowed(at) || at.Host == Apps.AppProject.Host);
}
