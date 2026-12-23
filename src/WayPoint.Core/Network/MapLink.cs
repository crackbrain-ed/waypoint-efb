using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>The pilot's own flight on a network's map: the start the network declares with the pilot's id behind it, and nothing else.</summary>
public static class MapLink
{
    /// <returns>Null when the network has no map, or the id is not one of its own.</returns>
    public static Uri? Of(PluginManifest? network, MemberId id) => network?.MapStart is { } start && SettingCheck.IsMember(network, id)
        ? new(start + Uri.EscapeDataString(id.Value)) : null;

    public static bool Is(PluginManifest? network, Uri address) => network?.MapStart is { } start && address.OriginalString is var text
        && text.StartsWith(start, StringComparison.Ordinal) && MemberId.Parse(text[start.Length..]) is { } id && Of(network, id)?.OriginalString == text;
}
