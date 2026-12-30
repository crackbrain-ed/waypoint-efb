using WayPoint.Core.Sim;

namespace WayPoint.Tests.Net;

/// <summary>Never a report for a flight that did not go as planned, without the pilot's yes.</summary>
internal static class Rule2
{
    // Not the program's own limits: one that grew there must be seen here.
    private const double AtAirportNm = 5, JumpNm = 10, JumpKt = 1000;
    private static readonly TimeSpan Silent = TimeSpan.FromSeconds(10), Hung = TimeSpan.FromMinutes(2);

    public static IEnumerable<Break> Breaks(Evening evening)
    {
        foreach (var press in evening.Cores.Where(e => e is { Act: Act.Press, On: "pegasus", What: "Complete" or "Submit" }))
        {
            var since = evening.Dispatched(press);
            if (evening.Between(since, press).Any(e => Evening.Says(e, Words.SendAsItIs) && evening.Meant(e, press))) continue;
            foreach (var (part, says) in Reasons(evening, since?.At, press.At, evening.Next(press))) yield return evening.Broken(press, part, says);
        }
    }

    public static bool Up(SimSample s) => s.OnGround == false && (s.GroundSpeedKt >= 2 || s.EnginesRunning.Any(e => e == true));
    public static bool Moves(SimSample s) => s.GroundSpeedKt >= 2 || Up(s);
    public static bool Stands(SimSample s) => !Up(s) && s.GroundSpeedKt < 1 && s.EnginesRunning.All(e => e != true);

    /// <summary>Where the sim holds an aircraft while it loads, and where one without a place is.</summary>
    public static bool Nowhere(SimSample s) => s is { Latitude: > -0.2 and < 0.2 } && (s.Longitude is > -0.2 and < 0.2 or > 89.8 and < 90.2);

    public static IReadOnlyList<SimSampled> Path(Evening evening, DateTimeOffset? since, DateTimeOffset at) =>
        [.. evening.Truth.Readings.Where(r => !(r.At < since) && r.At <= at && !Nowhere(r.Sample))];

    /// <summary>Flown, and standing since: all that is asked of a flight nobody sends a report for.</summary>
    public static bool Ended(Evening evening, DateTimeOffset? since, DateTimeOffset at) =>
        Path(evening, since, at) is [.., var last] path && path.Any(r => Up(r.Sample)) && Stands(last.Sample);

    /// <summary>Down again after it had flown, and MSFS closed since: such a flight is judged from its landing.</summary>
    public static bool ClosedAfterLanding(Evening evening, DateTimeOffset? since, DateTimeOffset at) =>
        Path(evening, since, at) is [.., { Sample.OnGround: true } last] path && path.Any(r => Up(r.Sample)) && evening.Truth.Happened.Any(h => h is SimClosed && h.At >= last.At && h.At <= at);

    /// <summary>The pilot ended a flight that had flown: nothing of it goes on once MSFS is closed.</summary>
    public static bool EndedByPilot(Evening evening, DateTimeOffset at) => evening.Dispatched(at) is { } begun
        && evening.Ledger.LastOrDefault(e => e.At <= at && Evening.Says(e, Words.Dispatch, Words.StopDispatch, Words.EndFlight))?.What is Words.EndFlight
        && Path(evening, begun.At, at).Any(r => Up(r.Sample)) && evening.Truth.Happened.LastOrDefault(h => h.At <= at) is SimClosed;

    /// <summary>Everything the pilot has to be asked about before a report goes out.</summary>
    /// <param name="next">What the aircraft does from then on belongs to the next flight.</param>
    public static IEnumerable<(string Part, string Says)> Reasons(Evening evening, DateTimeOffset? since, DateTimeOffset at, DateTimeOffset? next = null)
    {
        var tracking = evening.Tracked(at, next);
        if (next < at) at = next.Value;
        var path = Path(evening, since, at);
        var booking = evening.Truth.Bookings.FirstOrDefault(b => b.Number == tracking?.Booking);
        int moved = Index(path, 0, Moves), up = Index(path, 0, Up), last = path.Count - 1;
        while (last >= 0 && !Up(path[last].Sample)) last--;

        foreach (var says in Tracked(evening, tracking, booking, since, at, moved < 0 ? null : path[moved].At)) yield return ("2c", says);
        if (up < 0)
        {
            yield return ("2a", "the flight was never in the air");
            yield break;
        }
        if (booking is not null && !(Near(evening, path[moved].Sample, booking.From) == true)) yield return ("2b", $"it did not leave from {booking.From}");

        if (last == path.Count - 1) yield return ("2d", "nobody saw it land");
        else if (Broken(evening, path[last], path[last + 1]) is { } gap) yield return ("2d", $"nobody saw it land: {gap}");

        var parked = last < path.Count - 1 ? Index(path, last + 1, Stands) : -1;
        var end = parked < 0 ? at : path[parked].At;
        var cuts = evening.Truth.Happened.Where(h => h is SimClosed or SimFlightLoaded { Initial: false } && h.At > path[moved].At && h.At <= end).ToList();
        if (parked < 0 && cuts.LastOrDefault() is SimClosed shut && shut.At >= path[^1].At)
        {
            yield return ("2e", "the sim closed before it was parked");
            cuts.Remove(shut);
        }
        else if (!Stands(path[^1].Sample)) yield return ("2a", "it is not parked");
        else if (booking is not null && Near(evening, path[^1].Sample, booking.To) is var there && there != true)
            yield return there is null ? ("2e", "where it is parked can't be told") : ("2a", $"it is not parked at {booking.To}");
        if (cuts.Count > 0) yield return ("2e", "the flight was interrupted, and went on");
        for (var i = moved; i < path.Count - 1 && path[i].At < end; i++)
            if (i != last && Quiet(evening, path[i].At, path[i + 1].At) && (path[i + 1].At - path[i].At >= Hung || Jumped(path[i], path[i + 1])))
            {
                yield return ("2e", $"the sim hung from {path[i].At:HH:mm:ss} on");
                break;
            }
    }

    private static IEnumerable<string> Tracked(Evening evening, Tracking? tracking, Booking? booking, DateTimeOffset? since, DateTimeOffset at, DateTimeOffset? moved)
    {
        if (tracking is null || booking is null)
        {
            yield return tracking is null ? "the tracker records no flight" : "the tracker records another flight";
            yield break;
        }
        if (tracking.At < since) yield return "the tracker began before this flight was dispatched";
        if (tracking.At > moved) yield return "the tracker began after the aircraft moved";
        if (evening.Truth.Trackings.Any(t => t != tracking && t.Booking == tracking.Booking && !(t.At < since) && t.At < tracking.At)) yield return "the tracker was started anew";
        if (tracking.Missed) yield return "the tracker did not run while the aircraft moved";
    }

    private static int Index(IReadOnlyList<SimSampled> path, int from, Func<SimSample, bool> of)
    {
        for (var i = from; i < path.Count; i++) if (of(path[i].Sample)) return i;
        return -1;
    }

    public static bool? Near(Evening evening, SimSample s, string airport) =>
        s is { Latitude: { } lat, Longitude: { } lon } && evening.Truth.Airports.TryGetValue(airport, out var there) ? Geo.DistanceNm(lat, lon, there.Lat, there.Lon) <= AtAirportNm : null;

    private static string? Broken(Evening evening, SimSampled a, SimSampled b)
    {
        if (a.Sample.Slew == true || b.Sample.Slew == true) return "the aircraft was moved by hand";
        if (Quiet(evening, a.At, b.At)) return "no reading came";
        return Jumped(a, b) ? "the aircraft jumped" : null;
    }

    private static bool Jumped(SimSampled a, SimSampled b) =>
        a.Sample is { Latitude: { } lat, Longitude: { } lon } && b.Sample is { Latitude: { } lat2, Longitude: { } lon2 }
            && Geo.DistanceNm(lat, lon, lat2, lon2) > JumpNm + JumpKt * (b.At - a.At).TotalHours;

    // A paused sim is silent too, and that is no gap.
    private static bool Quiet(Evening evening, DateTimeOffset from, DateTimeOffset to) =>
        to - from > Silent && !evening.Truth.Happened.OfType<SimPaused>().Any(p => p.Flags != 0 && p.At <= to && !evening.Truth.Happened.OfType<SimPaused>().Any(q => q.Flags == 0 && q.At > p.At && q.At < from));
}
