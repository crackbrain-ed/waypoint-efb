using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Tests.Net;

/// <summary>Nothing recorded is lost.</summary>
internal static class Rule10
{
    // The recorder writes every 5 s with the reading that comes then, and keeps no two within half a second.
    private static readonly TimeSpan Written = TimeSpan.FromSeconds(6), TooClose = TimeSpan.FromSeconds(0.5);

    public static IEnumerable<Break> Breaks(Evening evening) => [.. evening.Moments.GroupBy(m => m.Core).SelectMany(core => Of(evening, [.. core])), .. Tries(evening)];

    private static IEnumerable<Break> Of(Evening evening, IReadOnlyList<Moment> moments)
    {
        HashSet<string> told = [];
        Moment? before = null;
        foreach (var m in moments.Where(m => m.Kept is not null))
        {
            // One that can't be read for a moment is judged by the next one that can.
            if (!m.Kept!.Readable && m != moments[^1]) continue;
            var lost = false;
            foreach (var f in m.Kept.Flights.Where(f => f.Track is not null))
            {
                if (!m.StoreFails && Lost(evening, moments, f, m) is { } says)
                {
                    lost = true;
                    if (told.Add($"{f.Flight.Id} lost")) yield return new("10a", m.Step, "reading", says);
                }
                if (Invented(evening, f, moments[0].At) is { } made && told.Add($"{f.Flight.Id} made")) yield return new("10b", m.Step, "reading", made);
            }
            if (!lost && !m.StoreFails && m.Kept.Flights.All(f => f.Track is not null) && Unkept(evening, moments, m) is { } flown && told.Add("in the air")) yield return new("10a", m.Step, "reading", flown);
            if (!m.Kept.Readable) break;
            if (before is not null && !ReferenceEquals(before.Kept, m.Kept))
            {
                foreach (var gone in Gone(evening, before, m)) yield return gone;
                // The copy the pilot chose is what they get. One wayPoint took by itself is not.
                if (m.Run != before.Run && !Said(evening, before, m, null, Words.Reset, Words.Restore)
                    && before.Kept!.Flights.Where(Ended).Count(f => m.Kept.Of(f.Flight.Id) is null) is > 0 and var missing)
                    yield return new("10d", m.Step, "logbook", $"{missing} flights fewer than before the start");
            }
            before = m;
        }
        if (before?.Kept!.Flights.Count > 0 && moments[^1].Kept is not { Readable: true }) yield return new("10c", moments[^1].Step, "store", "it held flights, and at the end nobody can read it");
    }

    private static bool Ended(KeptFlight f) => f.Flight.Status is FlightStatus.Completed or FlightStatus.Incomplete;

    // The pilot's word counts for its own flight. One about everything has no flight. What it did may be in the file a step later.
    private static bool Said(Evening evening, Moment from, Moment to, string? flight, params string[] words) =>
        evening.Ledger.Any(e => Evening.Says(e, words) && e.At >= from.At && e.At <= to.At && (flight is null || e.Flight == flight || e.What is Words.Reset or Words.Restore));

    private static string? Lost(Evening evening, IReadOnlyList<Moment> moments, KeptFlight f, Moment m)
    {
        if (!f.Flight.Active) return null;
        // What came after an interruption the pilot answered with "End" was never the flight's.
        var end = f.Flight.Status == FlightStatus.Incomplete ? f.Flight.InterruptedAt ?? f.Flight.EndedAt : f.Flight.EndedAt;
        var until = end ?? m.At - Written;
        var (track, gaps) = (Times(f), Gaps(evening, moments, f));
        return Told(evening.Truth.Readings.Where(r => r.At >= f.Flight.StartedAt && r.At <= until && !Rule2.Nowhere(r.Sample) && !Near(track, r.At) && !gaps.Any(g => r.At >= g.From && r.At <= g.To)),
            "are neither kept nor in a gap that is marked");
    }

    /// <summary>In the air it is somebody's flight, whether or not the store knows of one.</summary>
    private static string? Unkept(Evening evening, IReadOnlyList<Moment> moments, Moment m)
    {
        var (tracks, gaps) = (m.Kept!.Flights.Select(Times).ToList(), m.Kept.Flights.SelectMany(f => Gaps(evening, moments, f)).ToList());
        return Told(evening.Truth.Readings.Where(r => r.At >= moments[0].At && r.At <= m.At - Written && !Rule2.Nowhere(r.Sample) && Rule2.Up(r.Sample) && !tracks.Any(t => Near(t, r.At))
            && !gaps.Any(g => r.At >= g.From && r.At <= g.To) && !Ended(evening, m.Kept, r.At)), "were in the air, and belong to no flight");
    }

    private static string? Told(IEnumerable<SimSampled> lost, string says) => lost.ToList() is { Count: > 0 } all ? $"{all.Count} readings from {all[0].At:HH:mm:ss} on {says}" : null;

    /// <summary>The pilot ended it and dispatched nothing since, or ended an interrupted flight that this came after.</summary>
    private static bool Ended(Evening evening, Kept kept, DateTimeOffset at) =>
        evening.Ledger.LastOrDefault(e => e.At <= at && Evening.Says(e, Words.Dispatch, Words.FlyAgain, Words.Resume, Words.StopDispatch, Words.EndFlight)) is { What: Words.EndFlight or Words.StopDispatch }
        || kept.Flights.Any(f => f.Flight is { Status: FlightStatus.Incomplete } && f.Flight.InterruptedAt <= at && evening.Ledger.Any(e => Evening.Says(e, Words.EndFlight) && e.Flight == f.Flight.Id && e.At >= at));

    private static List<long> Times(KeptFlight f) => [.. f.Track!.Select(r => r.At.ToUnixTimeMilliseconds()).Order()];

    /// <summary>
    /// A gap the store marks is a row "no contact" of the flight, or the events of a silence, each from the last reading before it. A
    /// restart writes the row; a wait of ten seconds or less takes it away again and leaves nothing.
    /// </summary>
    private static List<(DateTimeOffset From, DateTimeOffset To)> Gaps(Evening evening, IReadOnlyList<Moment> moments, KeptFlight f)
    {
        var gaps = f.Flight.Gaps.Where(g => g.Kind == GapKind.NoContact).Select(g => (g.From, To: g.To ?? DateTimeOffset.MaxValue)).ToList();
        foreach (var e in f.Events.Where(e => e.Kind == EventKind.SilentFrom))
            gaps.Add((e.At, f.Events.FirstOrDefault(t => t.Kind == EventKind.SilentTo && t.At >= e.At)?.At ?? e.At));
        return [.. gaps.Select(g => (g.From, Back(evening, moments, g.From) is { } back && back < g.To ? back : g.To))];
    }

    /// <summary>The first reading a running core got after the gap began: no gap is longer. What is read where the flight can't be is not its own. One that a crash made begins with what was not saved yet.</summary>
    private static DateTimeOffset? Back(Evening evening, IReadOnlyList<Moment> moments, DateTimeOffset from)
    {
        // What is read while none runs is heard by no core.
        var ran = moments.Where(m => !m.Down).ToList();
        var steps = ran.Zip(ran.Skip(1)).ToList();
        if (steps.FirstOrDefault(s => s.First.Run != s.Second.Run && from >= s.First.At - Written && from <= s.Second.At) is { Second: { } started }) from = started.At;
        return evening.Truth.Readings.FirstOrDefault(r => r.At > from && !Rule2.Nowhere(r.Sample) && steps.Any(s => s.First.Run == s.Second.Run && r.At > s.First.At && r.At <= s.Second.At) && !Away(evening, from, r.At))?.At;
    }

    /// <summary>By the world alone: since its last reading up to <paramref name="cut"/> the sim put the aircraft somewhere this flight can't be.</summary>
    private static bool Away(Evening evening, DateTimeOffset cut, DateTimeOffset at)
    {
        var path = Rule2.Path(evening, null, at);
        if (path.LastOrDefault(r => r.At <= cut && r.At < at) is not { } last || path[^1] is not { } now || !evening.Truth.Happened.Any(h => h is SimFlightLoaded { Initial: false } or SimClosed && h.At >= last.At && h.At <= now.At)) return false;
        var far = Geo.DistanceNm(last.Sample.Latitude!.Value, last.Sample.Longitude!.Value, now.Sample.Latitude!.Value, now.Sample.Longitude!.Value);
        return far > (High(last.Sample) && High(now.Sample) ? 50 : 10) || (Rule2.Up(last.Sample) && !Rule2.Up(now.Sample) && evening.Truth.Airports["XEXA"] is var gate
            && Geo.DistanceNm(gate.Lat, gate.Lon, now.Sample.Latitude!.Value, now.Sample.Longitude!.Value) <= 5);
        static bool High(SimSample s) => Rule2.Up(s) && s.HeightAboveGroundFt >= 3000;
    }

    private static bool Near(List<long> track, DateTimeOffset at)
    {
        var ms = at.ToUnixTimeMilliseconds();
        var i = track.BinarySearch(ms);
        return i >= 0 || (~i > 0 && ms - track[~i - 1] < TooClose.TotalMilliseconds);
    }

    private static string? Invented(Evening evening, KeptFlight f, DateTimeOffset since)
    {
        var fed = evening.Truth.Readings.Select(r => r.At.ToUnixTimeMilliseconds()).ToHashSet();
        return f.Track!.FirstOrDefault(r => r.At >= since && !fed.Contains(r.At.ToUnixTimeMilliseconds())) is { } row ? $"one is kept of {row.At:HH:mm:ss}, when the sim gave none" : null;
    }

    private static IEnumerable<Break> Gone(Evening evening, Moment before, Moment m)
    {
        foreach (var was in before.Kept!.Flights.Where(f => f.Counts))
        {
            var id = was.Flight.Id;
            // "Stop Dispatch" speaks of a flight that has not moved. One that has is not taken away by it.
            if (Said(evening, before, m, id, [Words.Reset, Words.Restore, .. was.Flight.Active ? Array.Empty<string>() : [Words.StopDispatch]])) continue;
            // These settle what came after an interruption. The flight itself stays.
            var settled = Said(evening, before, m, id, Words.EndFlight, Words.Resume);
            // A Resume that waited takes effect when the aircraft is back, and lets go only of what was read away from the flight.
            var back = before.State?.Flight is { Interruption.ResumeWaiting: true } waited && waited.Id == id && m.State?.Flight is { Interruption: null, Status: FlightStatus.Open } on && on.Id == id;
            bool LetGo(int segment, DateTimeOffset at) => back && segment > 0 && was.Flight.InterruptedAt is { } cut && Away(evening, cut, at);
            if (m.Kept!.Of(id) is not { } now)
            {
                yield return new("10c", m.Step, "flight", "a flight is gone, and the pilot did not say so");
                continue;
            }
            // A part that becomes a flight of its own takes its rows with it.
            if (!settled && was.Flight.Active && was.Flight.Stages.Any(s => !LetGo(s.Segment, s.NoticedAt) && !m.Kept.Flights.Any(f => f.Flight.Stages.Any(t => (t.Stage, t.At, t.NoticedAt) == (s.Stage, s.At, s.NoticedAt)))))
                yield return new("10c", m.Step, "stage", "a stage is gone or changed");
            // Until it moves, what the sim said is read anew. What was done for it is not.
            if (was.Events.Any(e => !(settled && e.Segment > 0) && !LetGo(e.Segment, e.At) && (was.Flight.Active || e.Kind is not (EventKind.PauseOn or EventKind.PauseOff or EventKind.SilentFrom or EventKind.SilentTo))
                && !m.Kept.Flights.Any(f => f.Events.Any(n => (n.Kind, n.At, n.Detail) == (e.Kind, e.At, e.Detail)))))
                yield return new("10c", m.Step, "event", "an event is gone or changed");
            if (!settled && ((was.Flight.Active && was.Flight.StartedAt != now.Flight.StartedAt) || (was.Flight.EndedAt is { } ended && now.Flight.EndedAt != ended)))
                yield return new("10c", m.Step, "time", "when it began or ended is not what it was");
        }
    }

    /// <summary>Two starts in the tracker, and between them the aircraft moved and stood again: those are two flights.</summary>
    private static IEnumerable<Break> Tries(Evening evening)
    {
        var starts = evening.Ledger.Where(e => e is { Act: Act.Press, On: "pegasus", What: "Start" }).ToList();
        foreach (var (first, next) in starts.Zip(starts.Skip(1)))
        {
            var between = evening.Truth.Readings.Where(r => r.At > first.At && r.At <= next.At).SkipWhile(r => !Rule2.Moves(r.Sample)).ToList();
            if (between.Count == 0 || !Rule2.Stands(between[^1].Sample)) continue;
            if (evening.Moments.LastOrDefault(m => m.Kept is not null && m.At > next.At)?.Kept is not { } kept) continue;
            if (first.Flight == next.Flight || kept.Of(first.Flight) is null || kept.Of(next.Flight) is null) yield return evening.Broken(next, "10e", "two tries were flown, and the logbook has not both");
        }
    }
}
