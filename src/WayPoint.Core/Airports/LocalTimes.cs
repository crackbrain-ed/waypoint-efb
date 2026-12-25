using System.Collections.Concurrent;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Airports;

/// <summary>The time zones of a country, from the system.</summary>
public interface ICountryZones
{
    /// <param name="country">Two letters.</param>
    /// <returns>All of them, or none: a list with one missing would let a wrong time look certain.</returns>
    IReadOnlyList<TimeZoneInfo> Of(string country);
}

/// <summary>What a plan says of one airport's time.</summary>
/// <param name="At">When the plan has the aircraft there.</param>
/// <param name="CountsSummer">False: it may be the winter's offset or that of the day.</param>
public sealed record PlannedZone(int Minutes, DateTimeOffset? At, bool CountsSummer);

/// <summary>
/// The local time at an airport, as minutes ahead of UTC, only where it is certain: all zones of the airport's country agree at
/// that moment, or those that fit the plan do. Never this PC's zone, and never one worked out from the longitude.
/// </summary>
public sealed class LocalTimes(AirportDirectory airports, ICountryZones zones)
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<TimeZoneInfo>> _read = new(StringComparer.Ordinal);

    /// <param name="moment">The offset is the one in force then, not today's.</param>
    /// <returns>Null when nothing is certain. A plan that fits no zone of the country is against it: then nothing is.</returns>
    public int? Ahead(string icao, DateTimeOffset moment, PlannedZone? plan)
    {
        IReadOnlyList<TimeZoneInfo> all = airports.Find(icao)?.Country is { Length: 2 } country ? _read.GetOrAdd(country, zones.Of) : [];
        // Without the country's zones a plan's offset counts only when it is known what it is.
        if (all.Count == 0) return plan is { CountsSummer: true } sure ? Within(sure.Minutes) : null;
        var fit = plan is null ? all : [.. all.Where(z => Fits(z, moment, plan))];
        if (fit.Count == 0) return null;
        return Agreed(all, moment) ?? Agreed(fit, moment);
    }

    private static bool Fits(TimeZoneInfo zone, DateTimeOffset moment, PlannedZone plan)
    {
        var there = Minutes(zone.GetUtcOffset(plan.At ?? moment));
        // The clocks may change between the plan's time and the moment that is asked for.
        return there == plan.Minutes || !plan.CountsSummer && (Minutes(zone.GetUtcOffset(moment)) == plan.Minutes || Minutes(zone.BaseUtcOffset) == plan.Minutes);
    }

    private static int? Agreed(IReadOnlyList<TimeZoneInfo> zones, DateTimeOffset moment)
    {
        var first = zones[0].GetUtcOffset(moment);
        return zones.All(z => z.GetUtcOffset(moment) == first) ? Within(Minutes(first)) : null;
    }

    private static int? Minutes(TimeSpan offset) => offset.Ticks % TimeSpan.TicksPerMinute == 0 ? (int)offset.TotalMinutes : null;
    private static int? Within(int? minutes) => minutes is >= PlanLimits.LeastZone and <= PlanLimits.MostZone ? minutes : null;
}
