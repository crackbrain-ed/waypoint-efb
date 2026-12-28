using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests.Net;

/// <summary>No value shown that is not known.</summary>
internal static class Rule8
{
    // Not the program's own limits: one that grew there must be seen here. A feed counts for four reads of 15 s, and one read may be under way.
    private static readonly TimeSpan Silent = TimeSpan.FromSeconds(10), OldFeed = TimeSpan.FromSeconds(76), Unseen = TimeSpan.FromSeconds(5), Mean = TimeSpan.FromSeconds(5), Behind = TimeSpan.FromSeconds(3);
    // How long the network's list may show one who has left: it is 15 s to 30 s old when it is read.
    private static readonly TimeSpan Lags = OldFeed + TimeSpan.FromSeconds(30);
    private const double SlackNm = 2;

    /// <summary>What a value is read from.</summary>
    private static readonly Dictionary<string, Func<SimSample, object?>> Read = new()
    {
        ["aircraft"] = s => s.AircraftTitle, ["altitude"] = s => s.AltitudeFt, ["pressureAltitude"] = s => s.PressureAltitudeFt, ["heightAboveGround"] = s => s.HeightAboveGroundFt,
        ["indicatedSpeed"] = s => s.IndicatedSpeedKt, ["groundSpeed"] = s => s.GroundSpeedKt, ["heading"] = s => s.HeadingMagneticDeg, ["windFrom"] = s => s.WindFromDeg, ["windSpeed"] = s => s.WindSpeedKt,
        ["temperature"] = s => s.TemperatureC, ["fuel"] = s => s.FuelKg, ["pitchDeg"] = s => s.PitchDeg, ["simTime"] = s => s.SimTimeUtc,
        ["verticalSpeed"] = s => s.VerticalSpeedFpm, ["enginesRunning"] = s => s.EnginesRunning.FirstOrDefault(e => e is not null), ["mach"] = s => s.Mach,
        ["flaps"] = s => s.FlapsIndex, ["flapPositions"] = s => s.FlapPositions, ["flapName"] = s => s.FlapsIndex, ["autopilot"] = s => s.AutopilotMaster ?? s.PilotsFile.AutopilotMaster,
    };

    public static IEnumerable<Break> Breaks(Evening evening)
    {
        HashSet<string> told = [];
        var feeds = Feeds(evening);
        foreach (var (before, m) in evening.Told())
            foreach (var b in Unknown(evening, m, feeds).Concat(Denied(evening, before, m)).Concat(Ahead(evening, m)))
                if (told.Add($"{m.Core} {b.Rule} {b.At} {b.Says}")) yield return b;
    }

    private static bool Hears(Evening evening, DateTimeOffset at) => Rule11.Hears(evening, at);

    /// <summary>Whether one of the newest readings says so: the state may be a moment behind them.</summary>
    private static bool Is(Evening evening, DateTimeOffset at, string name, object? shown)
    {
        var newest = evening.Reading(at)!.At;
        var of = evening.Truth.Readings.Where(r => r.At <= at && newest - r.At <= (name == "verticalSpeed" ? Mean : Behind)).ToList();
        if (shown is System.Text.Json.JsonElement) throw new InvalidOperationException("A state is judged as the core made it, not as it was sent.");
        return name switch
        {
            "verticalSpeed" => shown is double fpm && of.Min(r => r.Sample.VerticalSpeedFpm) - 1 <= fpm && of.Max(r => r.Sample.VerticalSpeedFpm) + 1 >= fpm,
            "enginesRunning" => of.Any(r => r.Sample.EnginesRunning.Any(e => e == true) == (shown as bool?)),
            "autopilot" => of.Any(r => (r.Sample.PilotsFile.AutopilotMaster == true || (r.Sample.AutopilotMaster ?? r.Sample.PilotsFile.AutopilotMaster) == true) == (shown as bool?)),
            // It goes on by itself between two readings.
            "simTime" => shown is DateTimeOffset time && of.Any(r => (r.Sample.SimTimeUtc + (at - r.At) - time)?.Duration() <= Silent),
            // The aircraft's own files name them.
            "flapName" => shown is string,
            _ => of.Any(r => Equals(Read[name](r.Sample), shown)),
        };
    }

    /// <summary>The climb is a mean of five seconds: one reading without it does not make it unknown.</summary>
    private static bool Climbs(Evening evening, DateTimeOffset at) => evening.Truth.Readings.Any(r => r.At <= at && at - r.At <= Mean && r.Sample.VerticalSpeedFpm is not null);

    /// <summary>By step, since when no newer feed could be read; null where there never was one.</summary>
    private static Dictionary<int, DateTimeOffset?> Feeds(Evening evening)
    {
        Dictionary<int, DateTimeOffset?> all = [];
        DateTimeOffset? stamp = null, since = null;
        foreach (var m in evening.Moments)
        {
            if (m.Feed is { } feed && !(feed <= stamp)) (stamp, since) = (feed, m.At);
            all[m.Step] = since;
        }
        return all;
    }

    private static IEnumerable<Break> Unknown(Evening evening, Moment m, Dictionary<int, DateTimeOffset?> feeds)
    {
        var s = m.State!;
        var hears = Hears(evening, m.At);
        if (!hears && s.Sim.State == SimState.Running) yield return new("8a", m.Step, "sim", "it is said to run, and gives no reading");
        foreach (var (name, value) in s.Values.Where(v => v.Value.State == ValueState.Ok))
            if (!hears) yield return new("8a", m.Step, $"value {name}", "it is shown as known, and the sim gives no reading");
            else if (!Read.TryGetValue(name, out var read)) yield return new("8a", m.Step, $"value {name}", "it is shown as known, and nobody has said what it is read from");
            else if (read(evening.Reading(m.At)!.Sample) is null && !(name == "verticalSpeed" && Climbs(evening, m.At))) yield return new("8a", m.Step, $"value {name}", "it is shown as known, and the sim does not tell it");
        foreach (var (name, value) in s.Values.Where(v => hears && v.Value.State == ValueState.Ok && Read.ContainsKey(v.Key)))
            if ((name == "verticalSpeed" ? Climbs(evening, m.At) : Read[name](evening.Reading(m.At)!.Sample) is not null) && !Is(evening, m.At, name, value.Value)) yield return new("8b", m.Step, $"value {name}", "it is not what the sim says");
        if (s.Tracker is not null && evening.Moments.Where(x => x.At <= m.At && m.At - x.At <= Unseen).All(x => x.Unread.Contains("window pegasus")))
            yield return new("8a", m.Step, "tracker", "a press is counted down to, and its window can't be read");
        if (s.Flight is not { } flight) yield break;
        if (flight.Plan is { } plan && !evening.Truth.Plans.Any(p => p.RequestId == plan.RequestId && p.At <= m.At)) yield return new("8a", m.Step, "plan", "values are shown from a plan the planner does not have");
        if (flight.Network is { State: "online" or "notConnected" } && !(m.At - feeds[m.Step] <= OldFeed)) yield return new("8a", m.Step, "network", "the network is shown as known, and its feed is old or can't be read");
    }

    /// <summary>What the world, or the record of the path, says otherwise.</summary>
    private static IEnumerable<Break> Denied(Evening evening, Moment? before, Moment m)
    {
        Break Not(string at, string says) => new("8b", m.Step, at, says);
        foreach (var (name, value) in m.State!.Values)
            if (value.State != ValueState.Unavailable && value.At > (evening.Reading(m.At)?.At ?? DateTimeOffset.MinValue)) yield return Not($"value {name}", "it is newer than any reading");

        if (m.State.Flight is not { } flight) yield break;
        var (truth, begun) = (evening.Truth, evening.Dispatched(m.At)?.At);

        (string?, string?) route = flight.Start is { } start ? (start.From, start.To) : (flight.Plan?.From, flight.Plan?.To);
        foreach (var ask in flight.Asks)
        {
            var at = ask.ClosedAt is null ? ask.Activity?.At : null;
            if (ask.Id == AskIds.Shown(AskId.MakePlan) && ask.ClosedAt is null && (ask.Window == "booked" || at is "booked" or "alreadyBooked" or "bookingOpen")
                // An open booking may be of any flight; one that is made is of this one.
                && !truth.Bookings.Any(b => (evening.OpenAt(b, m.At) || b.At == m.At) && (at == "bookingOpen" || (b.From, b.To) == route)))
                yield return Not("ask makePlan", "it is said to be booked, and the airline has no such booking");
            if (ask.Id == AskIds.Shown(AskId.TrackerComplete) && ask.State == "seen" && !truth.Reports.Any(r => r.At <= m.At && !(r.At < begun))) yield return Not("report", "it is said to be sent, and there is none");
            if (ask.Id is "connect" or "disconnect" && at is "connected" or "alreadyConnected" && m.Online is null && before?.Online is null) yield return Not($"ask {ask.Id}", "the client is said to be connected, and is not");
        }
        if (flight.Network?.Filing?.State == "seen" && !truth.Filings.Any(f => f.At <= m.At && f.Route == route)) yield return Not("filing", "it is said to be filed, and there is no filing of this flight");
        if (flight.Network?.State == "online" && !evening.Moments.Any(x => x.Online is not null && x.At <= m.At && m.At - x.At <= Lags)) yield return Not("network", "the pilot is said to be online, and is not");

        // A word that stood before was judged then.
        var same = before?.State?.Flight is { } earlier && earlier.Id == flight.Id ? earlier : null;
        var stages = flight.Stages.Select(s => s.Id).Except(same?.Stages.Select(s => s.Id) ?? []).ToList();
        var path = stages.Count > 0 || flight.Status != same?.Status ? Rule2.Path(evening, begun, m.At) : [];
        if (flight.Status == FlightStatus.Completed && same?.Status != FlightStatus.Completed)
        {
            var to = truth.Trackings.LastOrDefault(t => t.At <= m.At && !(t.At < begun)) is { } tracking && truth.Bookings.FirstOrDefault(b => b.Number == tracking.Booking) is { } booking ? booking.To : flight.Start?.To ?? flight.Plan?.To;
            if (!Rule2.Ended(evening, begun, m.At)) yield return Not("status", "it is said to be completed, and the aircraft has not flown and parked");
            else if (evening.Head is { } head && to is not null && head.Parked != to) yield return Not("status", "it is said to be completed, and the aircraft is parked elsewhere");
            else if (evening.Head is null && to is not null && Rule2.Near(evening, path[^1].Sample, to) != true) yield return Not("status", "it is said to be completed, and the aircraft is parked elsewhere");
        }
        foreach (var stage in stages)
            if (evening.Head?.Stages.Contains(Word(stage)) == false || !Had(path, stage)) yield return Not($"stage {Word(stage)}", "the flight never had it");

        // No way along the route is shorter than the straight one.
        if (flight.Place is RoutePlace place && flight.Plan is { } plan && truth.Airports.TryGetValue(plan.To, out var there) && evening.Reading(m.At)?.Sample is { Latitude: { } lat, Longitude: { } lon }
            && place.ToGoNm < Geo.DistanceNm(lat, lon, there.Lat, there.Lon) - SlackNm) yield return Not("place", "the aircraft is drawn ahead of its newest reading");
    }

    /// <summary>What the readings alone can deny: a stage of the air before it was in the air, and one of the end before it was down again.</summary>
    private static bool Had(IReadOnlyList<SimSampled> path, FlightStage stage)
    {
        if (stage == FlightStage.Prepare) return true;
        if (stage == FlightStage.TaxiOut) return path.Any(r => Rule2.Moves(r.Sample));
        var up = path.TakeWhile(r => !Rule2.Up(r.Sample)).Count();
        if (stage is FlightStage.TaxiIn or FlightStage.OnStand) return path.Skip(up).Any(r => stage == FlightStage.TaxiIn ? !Rule2.Up(r.Sample) : Rule2.Stands(r.Sample));
        return up < path.Count;
    }

    private static string Word(FlightStage stage) => char.ToLowerInvariant(stage.ToString()[0]) + stage.ToString()[1..];

    private static IEnumerable<Break> Ahead(Evening evening, Moment m)
    {
        if (m.State!.Flight?.Place is RoutePlace place && (place.LandingAbout ?? place.TodAbout ?? place.TocAbout) is not null && !Hears(evening, m.At))
            yield return new("8c", m.Step, "place", "a time ahead is shown, and no reading comes");
        if (m.State.Flight?.Place is RoutePlace { LandingAbout: null, TodAbout: null, TocAbout: null } still && (still.ToGoMinutes ?? still.TodMinutes ?? still.TocMinutes ?? still.Next?.Minutes) is not null && !Hears(evening, m.At))
            yield return new("8c", m.Step, "place", "the minutes to go are shown, and no reading comes");
    }
}
