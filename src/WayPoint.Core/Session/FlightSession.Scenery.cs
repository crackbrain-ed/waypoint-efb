using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>
/// Which landings are on a runway whose scenery does not fit the list (<see cref="RunwayMatch.SceneryIsBeside"/>): the one place the logbook
/// and the debrief ask, so a landing has one score on both. All landings of the flight file say it, also those of flights the book has not read yet.
/// </summary>
public sealed partial class FlightSession
{
    /// <summary>The flights that landed on such a runway. None is worked out for it.</summary>
    /// <param name="own">What was worked out just now of one flight, that the file may not hold.</param>
    private HashSet<string> BesideScenery((string Id, IReadOnlyList<Metric> Metrics)? own = null)
    {
        string? EndOf(string id) => (id == own?.Id ? ReadForBook(id, own.Value.Metrics) : FromBook(id)) is { } flight ? Places.EndOf(new(flight)) : null;
        return OnDoubtfulRunways(own).Select(l => (l.Id, l.Runway, l.Off, Airport: EndOf(l.Id))).Where(l => l.Airport is not null)
            .GroupBy(l => (l.Airport, l.Runway)).Where(end => RunwayMatch.SceneryIsBeside(end.Select(l => l.Off).ToList()))
            .SelectMany(end => end.Select(l => l.Id)).ToHashSet();
    }

    /// <summary>The landings on runways of one name, at whatever airport, where enough are that far off to one side. For most books there is none, and no flight is read.</summary>
    private List<(string Id, double Runway, double Off)> OnDoubtfulRunways((string Id, IReadOnlyList<Metric> Metrics)? own = null)
    {
        var landings = _recorder.Store.LoadLandings(_source)
            .Where(l => MetricMethods.Stands(l.Method.Runway, MetricKeys.LandingRunway) && MetricMethods.Stands(l.Method.Centreline, MetricKeys.LandingCentreline))
            .ToDictionary(l => l.FlightId, l => (l.Runway, l.CentrelineFt));
        void Take(string id, IReadOnlyList<Metric> metrics)
        {
            double? Of(string key) => metrics.FirstOrDefault(m => m.Key == key)?.Value;
            if (Of(MetricKeys.LandingRunway) is { } runway && Of(MetricKeys.LandingCentreline) is { } off) landings[id] = (runway, off);
        }
        // Worked out and not kept, for its plan or the file could not be read then.
        foreach (var flight in _book.Values.Where(f => !EndJudge.WasStopped(f.Judged) && !landings.ContainsKey(f.Id))) Take(flight.Id, flight.Metrics);
        if (own is { } o) Take(o.Id, o.Metrics);
        return landings.Where(l => !_unreadableFlights.Contains(l.Key)).GroupBy(l => l.Value.Runway)
            .Where(end => new[] { 1, -1 }.Any(side => RunwayMatch.SceneryIsBeside(
                end.Select(l => l.Value.CentrelineFt).Where(off => Math.Sign(off) == side && RunwayMatch.SceneryMayBeBeside([off])).ToList())))
            .SelectMany(end => end.Select(l => (l.Key, l.Value.Runway, l.Value.CentrelineFt))).ToList();
    }

    /// <summary>
    /// Reads up to <paramref name="max"/> of the flights that landed on those runways, as <see cref="FillBook"/> does. Read: at least one came.
    /// More: there are others, or a plan is still being read.
    /// </summary>
    public (bool Read, bool More) FillLandings(int max)
    {
        try
        {
            var lacked = OnDoubtfulRunways().Select(l => l.Id).Where(BookLacks).ToList();
            var read = false;
            foreach (var id in lacked.Take(max))
            {
                bool? waits = false;
                if (ReadForBook(id, ref waits) is not { } flight) continue;
                InBook(flight);
                read = true;
            }
            return (read, lacked.Any(BookLacks));
        }
        // The look that follows says so itself.
        catch (StoreException) { return (false, false); }
    }
}
