using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>A link a plugin gave, before the pilot can press it.</summary>
public static class PluginLink
{
    /// <summary>The link as it was given, when it is https on a host the plugin declared for its links; else null.</summary>
    public static string? Of(PluginManifest plugin, string link) => Uri.IsWellFormedUriString(link, UriKind.Absolute)
        && new Uri(link) is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } to && plugin.LinkHosts.Contains(to.Host) ? link : null;
}
