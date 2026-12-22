using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>
/// What the core and its sentences need to know of the airline in use. It is looked up: nothing is asked of the plugin. Every part an
/// airline does not have is null, and then the pilot does it.
/// </summary>
public sealed record FlightAirline
{
    public static FlightAirline None { get; } = new();

    /// <summary>What sentences call its site.</summary>
    public string Name { get; private init; } = "your airline";

    /// <summary>
    /// The airline said how the plan of a booking is known, or that the pilot makes it. False when no airline's plugin was taken: then
    /// nobody can tell whether a plan is the booking's.
    /// </summary>
    public bool SaysOfPlans { get; private init; }

    /// <summary>How the plan of a booking is known; null when the pilot makes it, or nothing is known.</summary>
    public PlanMatch? PlanOfBooking { get; private init; }

    /// <summary>It is found among the planner's plans by its route, aircraft and time.</summary>
    public bool PlanByValues => PlanOfBooking == PlanMatch.Values;

    /// <summary>What the tag of such a plan begins with; null when it is not known by one.</summary>
    public string? PlanTag { get; private init; }

    /// <summary>How it books on its pages; null when it does not.</summary>
    public PluginBooks? Books { get; private init; }

    /// <summary>The site with the limit of its jumpseat; null when it moves nobody.</summary>
    public string? JumpseatSite { get; private init; }

    // The first that works, until a flight chooses its own (K24). With none, the one that failed: what it declared still holds, and it does nothing.
    public static FlightAirline Of(PluginRegistry? plugins)
    {
        var airlines = plugins?.Filling<IAirline>() ?? [];
        if ((airlines.FirstOrDefault(a => a.Plugin.Failed is null) ?? airlines.FirstOrDefault())?.Plugin is not { Manifest: { } manifest } entry) return None;
        var plugin = entry.Failed is null ? entry.Plugin : null;
        var facts = plugins!.AirlineFactsOf(entry);
        return new()
        {
            Name = manifest.Sites.FirstOrDefault(s => s.Use == SiteUse.PilotsPages)?.Name ?? manifest.Name, SaysOfPlans = facts is not null, PlanOfBooking = facts?.PlanOfBooking, PlanTag = facts?.PlanTag,
            Books = plugin is IBooksFlights and IBookingPage ? manifest.Airline?.Books : null,
            JumpseatSite = plugin is IJumpseats and IJumpseatPage ? manifest.Airline?.Jumpseats?.Site : null,
        };
    }

    /// <summary>What its form calls the network a flight is flown on.</summary>
    /// <param name="network">The network's name; null for a flight on none.</param>
    public string NetworkWord(string? network) => network ?? Books?.Offline ?? "none";
}
