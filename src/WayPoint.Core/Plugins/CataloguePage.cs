using System.Collections.Immutable;
using System.Text.Json.Serialization;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plugins;

/// <summary>Where the pilot finds what a plugin asks for.</summary>
/// <param name="Hosts">Where its link may lead, for the page to hold it to.</param>
public sealed record CatalogueHelp(IReadOnlyList<string> Steps, string Cant,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Link,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Words,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Hosts);

/// <summary>A plugin beyond its row in the catalogue.</summary>
/// <param name="Role">What it is on a flight; left out for one that is none of it.</param>
/// <param name="Called">What a sentence calls it, where that is not its name.</param>
public sealed record CatalogueAbout(string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Role,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Called,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CatalogueHelp? Help);

/// <summary>A tile that is no plugin's own.</summary>
public sealed record CatalogueTile(string Id, string Name, string Icon, string Tint);

/// <param name="Tools">What it uses, in the order of its steps.</param>
/// <param name="Airline">Who it is flown for; it, the planner and the network are left out where there is none.</param>
/// <param name="Asks">The tool each ask is at, by the ask's id.</param>
public sealed record CatalogueScenario(string Id, IReadOnlyList<string> Tools,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Airline,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Planner,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Network, IReadOnlyDictionary<string, string> Asks);

/// <summary>A key that is saved while its plugin can't be used: only that there is one, and the press that takes it away.</summary>
public sealed record CatalogueKept(string Id, string Name, string Label, CatalogueRoute Remove, bool CanChange);

/// <summary>
/// What today's page asks for beside the catalogue (<c>GET /api/plugins?with=page</c>): it draws every tool from it. The plain answer
/// stays as a page of an earlier wayPoint knows it.
/// </summary>
/// <param name="Asks">For a flight without a scenario.</param>
/// <param name="Kept">Null when there is none.</param>
public sealed record CataloguePage(IReadOnlyList<CatalogueAbout> About, IReadOnlyList<CatalogueTile> Tiles, IReadOnlyList<CatalogueScenario> Scenarios,
    IReadOnlyDictionary<string, string> Asks, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CatalogueKept>? Kept)
{
    /// <summary>The step of starting itself, which is wayPoint's.</summary>
    public const string Starting = "starting";

    public static CataloguePage Of(PluginRegistry registry, IReadOnlyList<CatalogueKept>? kept = null)
    {
        var all = registry.Scenarios;
        var roles = RolesOf(all);
        return new([.. registry.All.Select(p => Beside(p, roles.GetValueOrDefault(p.Id))).OfType<CatalogueAbout>()],
            [.. registry.All.Select(p => p.Manifest).OfType<PluginManifest>().Where(m => m.Filing?.Tile is { } t && !registry.All.Any(p => p.Id == t.Id))
                .Select(m => new CatalogueTile(m.Filing!.Tile!.Id, m.Filing.Tile.Name, m.Filing.Tile.Icon, m.Tint))],
            [.. all.Ids.Select(id => (Id: id, On: all.Of(id))).Select(s => new CatalogueScenario(s.Id, ToolsOf(registry, s.On), s.On.Airline, s.On.Planner, s.On.Network, AsksOf(registry, s.On)))],
            AsksOf(registry, FlightPlugins.None), kept is { Count: > 0 } ? kept : null);
    }

    private static CatalogueAbout? Beside(PluginEntry plugin, string? role)
    {
        var help = plugin.Manifest?.Help is { } h
            ? new CatalogueHelp(h.Steps, h.Cant, h.Link, h.Words, h.Link is null ? null : PluginLink.HostsOf(plugin.Manifest)) : null;
        var called = plugin.Manifest?.Program?.Called;
        return role is null && called is null && help is null ? null : new(plugin.Id, role, called, help);
    }

    /// <summary>What each plugin is on the flights of this wayPoint, by the names the page knows the roles by.</summary>
    private static Dictionary<string, string> RolesOf(ScenarioTable all)
    {
        Dictionary<string, string> roles = [];
        foreach (var on in all.Ids.Select(id => all.Of(id)))
            foreach (var (id, role) in new[]
            {
                (on.Airline, "airline"), (on.Planner, "planner"), (on.Network, "network"), (on.Client, "client"), (on.Tracker, "tracker"),
                (on.Handling, "handling"), (on.Loading, "loading"), (on.Weather, "weather"),
            })
                if (id is not null) roles.TryAdd(id, role);
        if (all.RealFlights is { } real) roles.TryAdd(real, "realFlights");
        return roles;
    }

    private static string? FilingAt(PluginRegistry registry, string? network) =>
        network is null ? null : registry.Find(network)?.Manifest?.Filing?.Tile?.Id ?? network;

    private static IReadOnlyList<string> ToolsOf(PluginRegistry registry, FlightPlugins on) => new[]
        { on.Airline, on.Planner, FilingAt(registry, on.Network), on.Weather, ProgramList.Sim, on.Loading, on.Client, on.Tracker }.OfType<string>().ToList();

    private static IReadOnlyDictionary<string, string> AsksOf(PluginRegistry registry, FlightPlugins on)
    {
        var pilots = registry.Scenarios.Pilots;
        return Enum.GetValues<AskId>().Select(id => (Id: AskIds.Shown(id), At: AskIds.At(id, on, pilots, network => FilingAt(registry, network))))
            .Where(a => a.At is not null).ToImmutableSortedDictionary(a => a.Id, a => a.At!, StringComparer.Ordinal);
    }
}
