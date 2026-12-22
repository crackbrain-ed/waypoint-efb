using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What takes a turn at a site.</summary>
public enum SiteUse
{
    /// <summary>A call to one of its hosts.</summary>
    Calls,
    /// <summary>A page on one of its hosts, opened in a window of wayPoint's own.</summary>
    Pages,
    /// <summary>A page at the address the pilot gave, which may have any name: every page that is on no declared host. One plugin alone can have it.</summary>
    PilotsPages,
    /// <summary>A press, counted by the core when it is made. It has no host.</summary>
    Presses,
}

/// <summary>
/// An online service, or a part of one, with the limits wayPoint keeps to there. It is data: the core counts and holds back,
/// and what is declared can't change while wayPoint runs. The limits are the plugin's own, and no other site shares them.
/// </summary>
/// <param name="Key">The name its counts are kept under: it never changes, or they start afresh.</param>
/// <param name="Name">As it is said to the pilot.</param>
/// <param name="Gap">The shortest time between two turns, a second at the least. Without one the plugin is refused.</param>
/// <param name="Did">What wayPoint did there, as in "wayPoint read Example a moment ago."</param>
/// <param name="Again">What it does again, as in "It can read again at 10:00Z."</param>
public sealed record PluginSite(string Key, string Name, TimeSpan Gap, int PerHour, int PerDay, string Did, string Again)
{
    public SiteUse Use { get; init; }

    /// <summary>Each as in an address, in lower case. No other plugin can have one of them.</summary>
    public ImmutableList<string> Hosts { get; init; } = [];

    /// <summary>For <see cref="SiteUse.Calls"/>: only the addresses with this in their path. The rest of the host is another site's.</summary>
    public string? PathPart { get; init; }

    /// <summary>For <see cref="SiteUse.Calls"/>: the longest answer that is taken, in bytes. Null: the shared limit, which it can't be above.</summary>
    public int? LongestAnswer { get; init; }

    /// <summary>For <see cref="SiteUse.Calls"/>: the longest an answer is waited for. Null: the shared limit, which it can't be above.</summary>
    public TimeSpan? LongestWait { get; init; }

    /// <summary>It is read again by itself; the others wait for a flight or a press.</summary>
    public bool ReadsAgain { get; init; }
}
