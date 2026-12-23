using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// "Where do I find it?", for the value the plugin asks the pilot for, or for its program: one or two plain steps, the official page
/// and a line for when it isn't there. The page draws all of it as text.
/// </summary>
public sealed record PluginHelp(ImmutableList<string> Steps, string Cant)
{
    /// <summary>The official page, over https and on a host the plugin declares for its pages, its sign-in or its links; it opens in the pilot's own browser. Null where there is none for everybody.</summary>
    public string? Link { get; init; }

    /// <summary>What the link is called; with a link, and only then.</summary>
    public string? Words { get; init; }
}
