using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

public enum PluginGroup { Networks, Apps, Aircraft }

public enum PluginState { On, Failed }

/// <summary>One plugin as the page gets it. All of it is text the page draws as text.</summary>
/// <param name="Reason">Why it failed, in plain words; null while it has not.</param>
public sealed record CataloguePlugin(string Id, string Name, PluginGroup? Group, string? Icon, string? Tint, string? Benefit, PluginState State, string? Reason);

/// <summary>What <c>GET /api/plugins</c> answers: how each plugin is shown and how it stands, and nothing of what it may do or reach.</summary>
public sealed record PluginCatalogue(IReadOnlyList<CataloguePlugin> Plugins)
{
    public static PluginCatalogue Of(PluginRegistry registry) => new(registry.All.Select(p => (Plugin: p, p.Manifest, p.Trouble)).Select(p =>
        new CataloguePlugin(p.Plugin.Id, p.Plugin.Name, p.Manifest is { } m ? GroupOf(m.Kind) : null, p.Manifest?.Icon, p.Manifest?.Tint, p.Manifest?.Benefit,
            p.Trouble is null ? PluginState.On : PluginState.Failed, p.Trouble)).ToList());

    /// <summary>The kind decides it; a plugin has no say.</summary>
    public static PluginGroup GroupOf(PluginKind kind) => kind switch
    {
        PluginKind.App => PluginGroup.Apps,
        PluginKind.Aircraft => PluginGroup.Aircraft,
        _ => PluginGroup.Networks,
    };
}
