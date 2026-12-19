using WayPoint.Core.Aircraft;

namespace WayPoint.Core.Insights;

/// <summary>A route the pilot has completed, by direction.</summary>
/// <param name="BlockMinutes">The median block time of the flights that have one.</param>
public sealed record FlownRoute(string From, string To, int Times, DateOnly Last, int? BlockMinutes);

public static class FlownRoutes
{
    /// <summary>Completed flights, and the imported sessions that name both airports (their online time stands for block time).</summary>
    public static IReadOnlyList<FlownRoute> From(
        IEnumerable<LogbookFlight> rows, string? from, int max = 5, IEnumerable<CountedSession>? imported = null)
    {
        var flown = rows
            .Where(f => f.OnBlocks is not null && f.Departure is { Length: > 0 } && f.Destination is { Length: > 0 })
            .Select(f => (From: f.Departure!, To: f.Destination!, On: f.At.UtcDateTime,
                Minutes: f.OffBlocks is { } off && f.OnBlocks is { } on && on > off ? (on - off).TotalMinutes : (double?)null));
        var brought = (imported ?? []).Where(i => i.From is { Length: > 0 } && i.To is { Length: > 0 })
            .Select(i => (From: i.From!, To: i.To!, On: i.Imported.Session.Start.UtcDateTime, Minutes: (double?)i.Minutes));
        var routes = flown.Concat(brought)
            .GroupBy(f => (f.From, f.To))
            .Select(g => new FlownRoute(g.Key.From, g.Key.To, g.Count(), DateOnly.FromDateTime(g.Max(f => f.On)),
                Median(g.Select(f => f.Minutes))))
            .ToList();
        return routes
            .OrderByDescending(r => from is not null && r.From.Equals(from, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(r => r.Last).ThenBy(r => r.From, StringComparer.Ordinal).ThenBy(r => r.To, StringComparer.Ordinal)
            .Take(max).ToList();
    }

    /// <summary>The airlines each registration was flown for, as the callsigns of the completed flights name them.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Airlines(IEnumerable<LogbookFlight> rows) => rows
        .Select(f => (Registration: FlightPick.ParseRegistration(f.Registration), FlightPick.SplitCallsign(f.Callsign)?.Airline))
        .Where(f => f is { Registration: not null, Airline: not null })
        .GroupBy(f => f.Registration!, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(f => f.Airline!).Distinct().Order(StringComparer.Ordinal)],
            StringComparer.OrdinalIgnoreCase);

    private static int? Median(IEnumerable<double?> minutes)
    {
        var sorted = minutes.OfType<double>().Order().ToList();
        if (sorted.Count == 0) return null;
        var middle = sorted.Count / 2;
        var value = sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
