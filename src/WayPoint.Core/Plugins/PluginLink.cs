using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>A link a plugin gave, before the pilot can press it.</summary>
public static class PluginLink
{
    /// <summary>The link as it was given, when it is https on a host the plugin declared for its links; else null.</summary>
    public static string? Of(PluginManifest plugin, string link) => On(plugin.LinkHosts, link);

    /// <summary>The same for the link of its help, which may also lead to a page or a sign-in it declares.</summary>
    public static string? Help(PluginManifest plugin, string link) => On(HostsOf(plugin), link);

    /// <summary>All the hosts a plugin declares by name.</summary>
    public static IReadOnlyList<string> HostsOf(PluginManifest plugin) =>
        [.. plugin.LinkHosts.Concat(plugin.Sites.SelectMany(s => s.Hosts)).Concat(plugin.SignIn?.Hosts ?? []).Distinct()];

    private static string? On(IReadOnlyList<string> hosts, string link) => Uri.IsWellFormedUriString(link, UriKind.Absolute)
        && new Uri(link) is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } to && hosts.Contains(to.Host) ? link : null;
}
