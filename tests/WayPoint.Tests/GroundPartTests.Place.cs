using System.Text.Json;
using WayPoint.Core.Places;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using P = WayPoint.Core.Stages.GroundPart;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>What place and movement tell together, and what a place never does.</summary>
public sealed partial class GroundPartTests
{
    private static readonly Place Gate = new(PlaceKind.Stand, "Gate 7", "XEXA"), Next = new(PlaceKind.Stand, "Gate 8", "XEXA"), Way = new(PlaceKind.Taxiway, "Taxiway J", "XEXA"),
        Strip = new(PlaceKind.Runway, "Runway 09", "XEXA", 90), Apron = new(PlaceKind.None, null, "XEXA");

    private static Place? Of(string place) => place switch { "stand" => Gate, "taxiway" => Way, "runway" => Strip, "none" => Apron, _ => null };

    /// <summary>Parked on the stand, then taxiing from second 10 to 30.</summary>
    private static Mover Taxiing()
    {
        var m = new Mover { Place = Gate }.Parked().Go(5, 0);
        m.Place = Way;
        return m.Go(20, 10);
    }

    [Theory]
    [InlineData("example-flight.jsonl", "Prepare:->3 TaxiOut:184>189 taxiout:281>286 takeoffroll:440>445 Climb:466>469 .:->469 Cruise:1191>1311 Descent:1799>1923 Approach:2476>2486 TaxiIn:2655>2658 rollout:2655>2658 taxiin:2687>2692 OnStand:2825>2830 .:->2830")]
    [InlineData("example-flight-approach.jsonl", "Prepare:->3 TaxiOut:184>189 taxiout:281>286 takeoffroll:440>445 Climb:466>469 .:->469 Cruise:1191>1311 Descent:1797>1917 Approach:2449>2459 TaxiIn:2655>2658 rollout:2655>2658 taxiin:2687>2692 OnStand:2825>2830 .:->2830")]
    [InlineData("example-flight-steady.jsonl", "Prepare:->3 TaxiOut:184>189 taxiout:281>286 takeoffroll:440>445 Climb:466>469 .:->469 Cruise:1191>1311 Descent:1797>1917 Approach:2449>2459 TaxiIn:2655>2658 rollout:2655>2658 taxiin:2687>2692 OnStand:2825>2830 .:->2830")]
    [InlineData("example-flight-cant-tell.jsonl", "Prepare:->3")]
    [InlineData("hop.jsonl", "Prepare:->3 TaxiOut:31>36 taxiout:63>68 takeoffroll:131>136 Climb:148>151 .:->151 Descent:351>351 Approach:388>398 TaxiIn:537>540 rollout:537>540 taxiin:553>558 OnStand:592>597 .:->597")]
    [InlineData("returned-flight.jsonl", "Prepare:->3 TaxiOut:2160>2165 pushback:2160>2165 taxiout:2346>2351 takeoffroll:2555>2560 taxiout:2590>2595 takeoffroll:2731>2736 Climb:2753>2756 .:->2756 Descent:2977>2977 Approach:2978>2988 TaxiIn:3046>3049 rollout:3046>3049 taxiin:3066>3071 OnStand:3205>3210 .:->3210")]
    [InlineData("returned-flight-second.jsonl", "Prepare:->3 TaxiOut:2160>2165 pushback:2160>2165 taxiout:2346>2351 takeoffroll:2555>2560 taxiout:2590>2595 takeoffroll:2731>2736 Climb:2753>2756 .:->2756 Cruise:4115>4235 Descent:9701>9837 Approach:10923>10933 TaxiIn:11213>11216 rollout:11213>11216 taxiin:11236>11241 OnStand:11423>11428 .:->11428")]
    public void Without_a_place_every_sample_run_gives_the_stages_and_parts_of_the_speed_alone(string file, string told)
    {
        using var reader = File.OpenText(Path.Combine(AppContext.BaseDirectory, "fixtures", file));
        // The sim's own word on a tug counts for nothing without a place.
        Gives(told, FixtureFlight.Parse(reader, Declared).Signals().Select(s => s is SimSampled { Sample: var sample } seen
            ? seen with { Sample = sample with { PushbackAttached = true, PushbackState = 0, ForwardSpeedKt = -sample.GroundSpeedKt } } : s), _ => null);
    }

    [Theory]
    [InlineData("stand", 0, S.Prepare)]
    [InlineData("taxiway", 0, S.TaxiOut)]
    [InlineData("taxiway", 12, S.TaxiOut)]
    // The parts tell it as a taxi there too.
    [InlineData("stand", 9, S.TaxiOut)]
    [InlineData("stand", 3, null)]
    [InlineData("runway", 0, null)]
    [InlineData("none", 0, null)]
    [InlineData("not read", 0, null)]
    public void Joined_with_its_engines_running_the_place_tells_the_stage(string place, double speed, S? told)
    {
        foreach (var read in new Func<SimSample, SimSample>?[] { null, s => s with { EnginesRunning = [null, null, null, null] } })
        {
            var m = new Mover { Place = Of(place) }.Go(5, speed, read: read);
            Assert.Null(m.Detector.Stage);
            m.Go(60, speed, read: read);
            Assert.Equal(told, m.Detector.Stage);
            Assert.Equal(told is null ? [] : [new StageChange(told, null, StageBasis.Inferred)], m.Changes);
        }
    }

    [Fact]
    public void Joined_in_a_taxi_past_stands_it_is_never_at_the_gate()
    {
        var m = new Mover();
        foreach (var (place, seconds, speed) in new[] { (Gate, 3, 9d), (Next, 2, 4), (Gate, 4, 0), (Apron, 4, 9), (Next, 4, 3), (Gate, 4, 0), (Way, 20, 9), (Gate, 30, 0), (Way, 20, 9) })
        {
            m.Place = place;
            m.Go(seconds, speed);
        }
        Assert.Equal([S.TaxiOut], m.Changes.Select(c => c.Stage!.Value));
        // Parked on a taxiway with its engines off it is as before, and one that has flown is not before its take-off.
        var cold = new Mover { Place = Way, Engines = false }.Go(5, 0);
        Assert.Equal(S.Prepare, cold.Detector.Stage);
        foreach (var place in new[] { Gate, Way })
        {
            var flown = new StageDetector(new StageRules());
            for (var t = 0; t < 60; t++) flown.Process(At(t), Ground(0, true), false, place: place, flown: true);
            Assert.Null(flown.Stage);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_way_that_was_flown_is_told_by_place_and_movement(bool tug)
    {
        // Without a word on its tug the push is told on the stand too, by the course against the heading for 5 s.
        var told = $"Prepare:->3 TaxiOut:101>106 pushback:{(tug ? "101>106" : "102>107")} taxiout:254>257 takeoffroll:392>395 taxiout:447>452 Prepare:600>630 .:->630";
        var detector = Gives(told, Second().Select(s => new SimSampled(s.At, s.Sample with { PushbackAttached = tug && s.Sample.ForwardSpeedKt < 0 })), s => PlaceFinder.Find([PlaceTests.Flown.Map], s));
        Assert.Equal(("Stand 4", At(579)), (detector.Stand!.Stand.Name, detector.Stand.For.Since));
    }

    // The kept way has no row where the aircraft stood; each second between two rows is drawn from them.
    internal static IEnumerable<SimSampled> Second()
    {
        var track = PlaceTests.Flown.Track;
        for (int t = 0, i = 0; t <= 640; t++)
        {
            while (i < track.Count - 1 && track[i + 1].At <= t) i++;
            var (from, a) = track[i];
            var (to, b) = track[Math.Min(i + 1, track.Count - 1)];
            var part = to > from ? (t - from) / (to - from) : 0;
            double Heading() => a.HeadingTrueDeg!.Value + Geo.TurnDeg(a.HeadingTrueDeg.Value, b.HeadingTrueDeg!.Value) * part;
            double Between(double? x, double? y) => x!.Value + (y!.Value - x.Value) * part;
            var speed = part == 0 ? a.GroundSpeedKt!.Value : to - from > 6 ? Math.Min(a.GroundSpeedKt!.Value, b.GroundSpeedKt!.Value) : Between(a.GroundSpeedKt, b.GroundSpeedKt);
            yield return new(At(t), a with
            {
                Latitude = Between(a.Latitude, b.Latitude), Longitude = Between(a.Longitude, b.Longitude), GroundSpeedKt = speed, ForwardSpeedKt = t < 199 ? -speed : speed,
                HeadingTrueDeg = Heading(), HeadingMagneticDeg = Heading(), PushbackState = 3, EnginesRunning = [t is >= 200 and < 600, false, null, null],
            });
        }
    }

    /// <summary>Each stage and, in small letters, each part: since when it is told, and the second it was.</summary>
    private static StageDetector Gives(string told, IEnumerable<SimSignal> signals, Func<SimSample, Place?> place)
    {
        var (detector, paused, rows) = (new StageDetector(new StageRules()), false, new List<string>());
        DateTimeOffset? began = null;
        P? part = null;
        foreach (var signal in signals)
        {
            if (signal is SimPaused p) paused = p.Flags != 0;
            if (signal is not SimSampled { At: var at, Sample: var sample }) continue;
            string Second(DateTimeOffset? t) => t is { } seen ? $"{(seen - began!.Value).TotalSeconds:0}" : "-";
            began ??= at;
            rows.AddRange(detector.Process(at, sample, paused, place: place(sample)).Select(c => $"{c.Stage?.ToString() ?? "?"}:{Second(c.At)}>{Second(at)}"));
            var now = detector.Save().Ground?.Now;
            if (now?.Part != part) rows.Add($"{now?.Part.ToString().ToLowerInvariant() ?? "."}:{Second(now?.Since)}>{Second(at)}");
            part = now?.Part;
        }
        var got = string.Join(' ', rows);
        Assert.True(told == got, got);
        return detector;
    }

    // ---- a place ends no flight and stops no end

    [Theory]
    [InlineData("stand")]
    [InlineData("taxiway")]
    [InlineData("runway")]
    [InlineData("none")]
    public void Risk1_after_off_blocks_every_stage_comes_as_without_a_place(string at)
    {
        static Mover Evening(Place? place, bool tug)
        {
            var m = new Mover().Parked().Go(20, 10);
            (m.Place, m.Tug) = (place, tug);
            // Each state on the ground with the engines running, before the flight, after it and moved to another stand.
            m.Go(120, 0).Go(20, 3, 180).Go(20, 10).Go(10, 45).Go(10, 10).Go(20, 0).Fly(20).Go(10, 90).Go(20, 10).Go(300, 0);
            Assert.DoesNotContain(m.Changes, c => c.Stage == S.OnStand);
            m.Engines = false;
            // A tow with the engines off is no departure.
            m.Go(10, 0).Go(20, 3);
            Assert.Equal(S.OnStand, m.Detector.Stage);
            m.Engines = true;
            m.Go(20, 10).Go(60, 0);
            Assert.Equal(S.TaxiOut, m.Detector.Stage);
            m.Engines = false;
            m.Go(10, 0);
            Assert.Equal(S.OnStand, m.Detector.Stage);
            // Taken up where only a flight can have brought it.
            m.Detector = new(new StageRules());
            m.Detector.MarkAirborne();
            (m.FlewHere, m.Engines) = (true, true);
            m.Go(10, 0);
            Assert.Equal(S.TaxiIn, m.Detector.Stage);
            return m;
        }
        foreach (var tug in new[] { false, true }) Assert.Equal(Evening(null, tug).Changes, Evening(Of(at), tug).Changes);
    }

    // ---- off blocks

    [Theory]
    [InlineData("stand", true, 1.5, 6, 10)]
    [InlineData("none", false, 1.5, 6, 10)]
    [InlineData("taxiway", false, 1, 6, 10)]
    [InlineData("stand", true, 1.5, 5, null)]
    [InlineData("stand", true, 0.9, 60, null)]
    [InlineData("stand", false, 1.5, 60, null)]
    [InlineData("next stand", false, 1.5, 60, null)]
    [InlineData("none", false, 0.9, 60, null)]
    [InlineData("not read", true, 1.5, 60, null)]
    public void Risk2_a_slow_push_is_off_blocks_only_with_its_tug_or_off_the_stand(string at, bool tug, double speed, int seconds, int? since)
    {
        var m = new Mover { Place = Gate }.Parked().Go(5, 0);
        (m.Place, m.Tug) = (at == "next stand" ? Next : Of(at), tug);
        m.Go(seconds, speed, 180);
        Assert.Equal(since is null ? S.Prepare : S.TaxiOut, m.Detector.Stage);
        if (since is { } s) Assert.Equal(At(s), m.Changes[^1].At);
    }

    [Theory]
    [InlineData("stand")]
    [InlineData("taxiway")]
    [InlineData("none")]
    public void Risk2_off_blocks_is_never_later_than_by_the_speed(string at)
    {
        static (DateTimeOffset?, int) Off(Place? place, bool tug)
        {
            var m = new Mover { Place = place is null ? null : Gate }.Parked().Go(5, 0);
            (m.Place, m.Tug) = (place, tug);
            // A stop of the tug and a second without a place in between.
            m.Go(3, 1.5, 180).Go(1, 0).Go(3, 2, 180);
            if (place is not null) m.Place = null;
            m.Go(1, 2, 180);
            m.Place = place;
            while (m.Detector.Stage != S.TaxiOut) m.Go(1, 2, 180);
            return (m.Changes[^1].At, m.T);
        }
        foreach (var tug in new[] { false, true }) Assert.Equal(Off(null, tug), Off(Of(at), tug));
        // Moved by hand it has not left its stand.
        var m = new Mover { Place = Gate }.Parked().Go(5, 0).Go(5, 0, read: s => s with { Slew = true });
        m.Place = Way;
        Assert.Equal(S.Prepare, m.Go(20, 1.5).Detector.Stage);
    }

    // ---- pushback and taxi

    [Fact]
    public void A_tug_that_pulls_ahead_pushes_still_and_the_taxi_begins_on_the_taxiway()
    {
        var m = new Mover { Place = Gate, Tug = true }.Parked().Go(20, 2.5, 180);
        m.Place = Apron;
        m.Go(30, 0).Go(20, 6);
        Assert.Equal(Of(P.Pushback, 5), m.Now);
        m.Tug = false;
        m.Place = Way;
        var taxi = m.Go(20, 4).T;
        Assert.Equal(P.Pushback, m.Go(3, 5).Now!.Part);
        Assert.Equal(Of(P.TaxiOut, taxi), m.Go(1, 5).Now);
        // Creeping ahead on its stand is no taxi.
        m = new Mover { Place = Gate }.Parked().Go(60, 4);
        Assert.Equal((S.TaxiOut, null), (m.Detector.Stage, m.Now));
        m.Place = Way;
        Assert.Equal(P.TaxiOut, m.Go(4, 6).Now!.Part);
    }

    [Fact]
    public void Risk8_a_queue_is_no_parking_and_a_stand_rolled_over_is_not_stood_on()
    {
        var m = Taxiing().Go(600, 0);
        m.Place = Apron;
        m.Go(600, 0);
        Assert.Equal((S.TaxiOut, Of(P.TaxiOut, 10), null), (m.Detector.Stage, m.Now, m.Detector.Stand));
        m.Place = Gate;
        m.Go(3, 9).Go(4, 0).Go(3, 9);
        Assert.Equal((P.TaxiOut, null), (m.Now!.Part, m.Detector.Stand));
        var stands = m.T;
        m.Go(5, 0);
        Assert.Null(m.Detector.Stand);
        Assert.Equal((Gate, At(stands)), (m.Go(1, 0).Detector.Stand!.Stand, m.Detector.Stand.For.Since));
        // Another stand, or none, is not named after the one before.
        m.Place = Next;
        Assert.Null(m.Go(1, 0).Detector.Stand);
    }

    // ---- the runway

    [Theory]
    [InlineData("runway", 90, 15)]
    [InlineData("runway", 34, 15)]
    [InlineData("runway", 34, 3)]
    [InlineData("runway", 34, 45)]
    [InlineData("taxiway", 90, 45)]
    [InlineData("taxiway", 90, 0)]
    public void Risk9_a_backtrack_a_crossing_and_a_fast_taxi_stay_the_taxi(string at, double heading, double speed)
    {
        var m = Taxiing();
        (m.Place, m.Heading) = (Of(at), heading);
        m.Go(30, speed).Go(10, 20);
        Tells(m, (15, P.TaxiOut));
        Assert.Null(m.Detector.Save().Ground!.Rejected);
    }

    [Fact]
    public void Lined_up_then_rolling_then_rejected_is_told_with_its_times()
    {
        var m = Taxiing();
        m.Place = Strip;
        var stands = m.T;
        Assert.Equal(P.TaxiOut, m.Go(3, 0).Now!.Part);
        Assert.Equal(Of(P.LinedUp, stands), m.Go(1, 0).Now);
        // Speeding up it is no taxi.
        var rolls = m.Go(8, 25).T;
        Assert.Equal(Of(P.LinedUp, stands), m.Go(3, 60).Now);
        Assert.Equal(Of(P.TakeOffRoll, rolls), m.Go(1, 90).Now);
        // Slower is not rejected yet, and its end needs no place.
        Assert.Equal(P.TakeOffRoll, m.Go(30, 35).Now!.Part);
        m.Place = null;
        var slow = m.T;
        Assert.Equal(P.TakeOffRoll, m.Go(5, 29).Now!.Part);
        Assert.Equal(Of(P.TaxiOut, slow), m.Go(1, 29).Now);
        Assert.Equal(new RejectedTakeOff(At(rolls), At(slow)), m.Detector.Save().Ground!.Rejected);
        // Standing where it stopped is no other line-up; back on the runway is.
        m.Place = Strip;
        Assert.Equal(P.TaxiOut, m.Go(30, 0).Now!.Part);
        m.Place = Way;
        m.Go(10, 10);
        m.Place = Strip;
        Assert.Equal(P.LinedUp, m.Go(4, 0).Now!.Part);
        // Airborne, the second roll was a take-off.
        Assert.Equal(P.TakeOffRoll, m.Go(10, 120).Now!.Part);
        Assert.Equal((S.Climb, null), (m.Fly(5).Detector.Stage, m.Now));
    }

    // ---- a fast taxi on the runway and a roll

    /// <summary>Knots, one reading a second; at -1 the speed is not read, below it the heading.</summary>
    private static Mover Along(Mover m, string knots, double rate = 1)
    {
        foreach (var kt in knots.Split(' ').Select(k => double.Parse(k, System.Globalization.CultureInfo.InvariantCulture)))
            m.Go(1, Math.Abs(kt), read: s => s with { SimRate = rate, GroundSpeedKt = kt == -1 ? null : Math.Abs(kt), HeadingTrueDeg = kt < -1 ? null : s.HeadingTrueDeg });
        return m;
    }

    [Fact]
    public void A_fast_taxi_after_a_rejected_take_off_is_no_second_one_and_a_second_roll_is()
    {
        var m = Taxiing();
        m.Place = Strip;
        var from = m.T;
        Along(m, "22.7 23.5 24.6 25.8 27.2 29.0 31.6 35.9 42.6 51.1 59.7 68.3 76.7 84.3 89.5 90.6 83.7 74.0 62.3 52.0 41.8 31.7 21.6 13.0 6.8 8.3 11.1 15.2 20.7 26.2 30.5 33.8 36.4 38.2 "
            + "39.3 40.0 40.5 40.8 41.0 41.0 41.0 40.8 40.8 40.8 40.7 40.7 40.7 40.6 40.5 40.5 40.4 40.4 40.3 40.2 40.2 40.1 40.1 40.1 40.1 40.0 40.0 40.0 38.4 36.0 31.3 24.3 17.1");
        var once = new RejectedTakeOff(At(from + 8), At(from + 22));
        m.Go(10, 10);
        Tells(m, (15, P.TaxiOut), (from + 11, P.TakeOffRoll), (from + 27, P.TaxiOut));
        Assert.Equal(once, m.Detector.Save().Ground!.Rejected);
        // From where it stands, without having left the runway.
        var again = m.Go(10, 0).T;
        m.Gain(20, 40, 3).Go(6, 10);
        Assert.Equal(new RejectedTakeOff(At(again), At(again + 20)), m.Detector.Save().Ground!.Rejected);
    }

    [Theory]
    [InlineData("holds 45", 1, "20 25 30 35 40 45")]
    [InlineData("holds 50", 1, "20 25 30 35 40 45 50")]
    [InlineData("eases to 50", 1, "20.3 24.8 30.3 35.8 40.1 43.4 46 47.8 48.9 49.6 50")]
    [InlineData("a second not read", 1, "20 30 40 42 -1 44 45")]
    [InlineData("a fast sim", 4, "10 21 32 43 50")]
    [InlineData("seconds without a speed", 1, "20 30 40 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 50 50.2 50.4 50.5 50.6")]
    [InlineData("seconds without a heading", 1, "20 30 40 -42 -45 -48 -49 50 50.2 50.4 50.5 50.6")]
    [InlineData("a sprint, slow again, then 45", 1, "20 30 40 46 53 35 30 38 45")]
    public void Risk9_a_fast_taxi_along_the_runway_is_no_roll(string what, double rate, string knots)
    {
        foreach (var stands in new[] { 0, 10 })
        {
            var m = Taxiing();
            m.Place = Strip;
            m.Go(stands, 0);
            var last = knots[(knots.LastIndexOf(' ') + 1)..];
            Along(m, knots + string.Concat(Enumerable.Repeat($" {last}", 60)), rate).Go(10, 10);
            Assert.False(m.Told.Any(t => t.Part == P.TakeOffRoll), what);
            Assert.Null(m.Detector.Save().Ground!.Rejected);
        }
    }

    /// <param name="after">Seconds from its beginning at 40 kt until it is told.</param>
    [Theory]
    [InlineData("gains 5", 3, 1, "40 45 50 55")]
    [InlineData("gains 3 and is rejected at 49", 3, 1, "40 43 46 49 44 38")]
    [InlineData("gains 2", 6, 1, "40 42 44 46 48 50 52")]
    [InlineData("gains 1.5", 8, 1, "40 41.5 43 44.5 46 47.5 49 50.5 52")]
    [InlineData("gains 2 at twice the time", 3, 2, "40 44 48 52")]
    [InlineData("gains 2 at four times the time", 3, 4, "40 48 56 64")]
    [InlineData("rejected before it is told", 3, 1, "42 47 52 47")]
    [InlineData("a second not read", 4, 1, "40 43 -1 49 51 45")]
    [InlineData("hovers and goes on", 9, 1, "40 42 45 43 41 44 42 45 48 51")]
    public void A_roll_is_told_soon_and_from_its_beginning(string what, int after, double rate, string knots)
    {
        var m = Taxiing();
        m.Place = Strip;
        var rolls = m.Go(10, 0).Go(3, 30).T;
        Along(m, knots, rate);
        Assert.True((rolls + after, P.TakeOffRoll) == m.Told[^1], $"{what}: {m.Told[^1]}");
        Assert.Equal(Of(P.TakeOffRoll, rolls), m.Now);
    }

    /// <param name="after">Null where no roll is told.</param>
    [Theory]
    [InlineData("low and steady", "24 24", "24 24", "40 41 41 41 41 41 41", null)]
    [InlineData("low and the speed gains", "24 24", "24 24", "40 45 50 55", 3)]
    [InlineData("high and it gains slowly", "24 24", "76 78", "40 40.5 41 41.5 42", 0)]
    [InlineData("a turboprop's, high", "65 66", "95 95", "40 40.5 41 41.5 42", 0)]
    [InlineData("a turboprop's taxi", "65 66", "74 75", "40 41 41 41 41 41 41", null)]
    [InlineData("not read, steady", "- -", "- -", "40 41 41 41 41 41 41", null)]
    [InlineData("not read, gaining", "- -", "- -", "40 45 50 55", 3)]
    [InlineData("not read in the taxi", "- -", "76 78", "40 41 41 41 41 41 41", null)]
    [InlineData("0 with the engines running, steady", "0 0", "0 0", "40 41 41 41 41 41 41", null)]
    [InlineData("0 with the engines running, gaining", "0 0", "0 0", "40 45 50 55", 3)]
    [InlineData("0 in the taxi, then high and steady", "0 0", "76 78", "40 41 41 41 41 41 41", null)]
    [InlineData("one engine at 0", "24 0", "78 0", "40 45 50 55", 3)]
    [InlineData("one engine at idle, steady", "24 24", "78 24", "40 41 41 41 41 41 41", null)]
    [InlineData("one engine at idle, gaining", "24 24", "78 24", "40 45 50 55", 3)]
    [InlineData("one engine started in the taxi", "40 5", "60 60", "40 41 41 41 41 41 41", null)]
    public void The_thrust_only_adds_to_what_tells_a_roll(string what, string taxi, string along, string knots, int? after)
    {
        static Func<SimSample, SimSample> Reads(string engines, double? kt = null) => s => s with
        {
            GroundSpeedKt = kt ?? s.GroundSpeedKt, EnginesRunning = [true, true, false, false],
            ThrustPct = [.. engines.Split(' ').Select(n => n == "-" ? (double?)null : int.Parse(n)), 0, 0],
        };
        var m = Taxiing().Go(10, 10, read: Reads(taxi));
        m.Place = Strip;
        var rolls = m.Go(5, 30, read: Reads(along)).T;
        foreach (var kt in knots.Split(' ').Select(k => double.Parse(k, System.Globalization.CultureInfo.InvariantCulture))) m.Go(1, kt, read: Reads(along, kt));
        Assert.True((after is { } s ? (rolls + s, P.TakeOffRoll) : (15, P.TaxiOut)) == m.Told[^1], $"{what}: {m.Told[^1]}");
        if (after is not null) Assert.Equal(Of(P.TakeOffRoll, rolls), m.Now);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_roll_seen_from_its_middle_is_told_without_its_beginning(bool restart)
    {
        var m = Taxiing();
        m.Place = Strip;
        m.Go(10, 0).Go(2, 45);
        if (restart) m.Detector = StageDetector.Restore(JsonSerializer.Deserialize<DetectorState>(JsonSerializer.Serialize(m.Detector.Save()))!, new StageRules());
        else m.T += 60;
        Assert.Equal(Of(P.TakeOffRoll, null), m.Go(4, 70).Now);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_roll_told_before_a_gap_is_still_rejected_after_it(bool restart)
    {
        var m = Taxiing();
        m.Place = Strip;
        Along(m.Go(10, 0), "40 45 50 51");
        Assert.Equal(P.TakeOffRoll, m.Now!.Part);
        if (restart) m.Detector = StageDetector.Restore(JsonSerializer.Deserialize<DetectorState>(JsonSerializer.Serialize(m.Detector.Save()))!, new StageRules());
        else m.T += 60;
        var slow = Along(m, "51 50 49 46 43 41 36").T;
        Along(m, "28 20 20 20 20 20");
        Assert.Equal(new RejectedTakeOff(null, At(slow)), m.Detector.Save().Ground!.Rejected);
    }

    // ---- another take-off after a landing

    /// <summary>Landed on the runway, or where no place is read, and slowed down to 30 kt: the roll-out is over.</summary>
    private static Mover Landed(bool read = true, int slow = 10)
    {
        var m = Taxiing();
        m.Place = read ? Strip : null;
        m.Go(20, 140).Fly(60).Go(10, 90);
        return m.Go(slow, 30);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_take_off_after_a_landing_without_parking_has_its_roll(bool read)
    {
        var m = Landed(read);
        Assert.Equal((S.TaxiIn, P.TaxiIn), (m.Detector.Stage, m.Now?.Part));
        // Standing on the runway after the landing is no line-up.
        var rolls = m.Go(30, 0).Gain(4, 0, 10).T;
        Assert.Equal(P.TaxiIn, m.Now!.Part);
        m.Gain(20, 40, 5);
        Assert.Equal((S.TaxiIn, Of(P.TakeOffRoll, rolls)), (m.Detector.Stage, m.Now));
        Assert.Equal((S.Climb, null), (m.Fly(5).Detector.Stage, m.Now));
        Assert.DoesNotContain(m.Told, t => t.Part == P.LinedUp);
    }

    [Fact]
    public void A_roll_after_a_landing_that_ends_slow_is_the_taxi_in_again_and_a_gap_forgets_its_beginning()
    {
        var m = Landed().Gain(10, 40, 5);
        Assert.Equal(P.TakeOffRoll, m.Now!.Part);
        var slow = m.T;
        Assert.Equal(Of(P.TaxiIn, slow), m.Go(6, 20).Now);
        // The rejected ones are those before the flight.
        Assert.Null(m.Detector.Save().RejectedAt);
        Assert.Equal(P.TakeOffRoll, m.Gain(10, 40, 5).Now!.Part);
        m.T += 60;
        Assert.Equal(Of(P.TaxiIn, null), m.Go(1, 100).Now);
        Assert.Equal(Of(P.TakeOffRoll, null), m.Go(4, 100).Now);
        m.T += 60;
        Assert.Equal(Of(P.TaxiIn, null), m.Go(10, 0).Now);
    }

    [Theory]
    [InlineData("a fast taxi in", "20 25 30 35 40 45 48 48 48 48 48 48")]
    [InlineData("along the runway to its last exit", "30 33 36 39 41 43 45 46 47 48 49 50 50 50 50 50")]
    [InlineData("a sprint, slow again", "30 40 46 53 35 30")]
    public void Risk1_a_fast_taxi_in_is_no_roll(string what, string knots)
    {
        foreach (var read in new[] { true, false })
        {
            var m = Along(Landed(read), knots).Go(20, 10);
            Assert.False(m.Told[2..].Any(t => t.Part == P.TakeOffRoll), what);
            Assert.Equal(P.TaxiIn, m.Now!.Part);
        }
    }

    [Theory]
    [InlineData("beside the runway")]
    [InlineData("across the runway")]
    [InlineData("on no runway")]
    [InlineData("across every runway")]
    public void Risk1_only_along_a_runway_it_is_a_roll_after_the_landing(string what)
    {
        var m = Landed(what is "beside the runway" or "across the runway");
        if (what == "beside the runway") m.Place = Apron;
        if (what == "across the runway") m.Heading = 34;
        if (what == "across every runway") m.Along = false;
        m.Gain(20, 30, 5, read: s => s with { OnRunway = what == "on no runway" ? false : s.OnRunway });
        Assert.Equal((S.TaxiIn, P.TaxiIn), (m.Detector.Stage, m.Now?.Part));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Risk1_a_touch_and_go_a_bounce_and_a_roll_out_that_speeds_up_again_are_no_roll(bool read)
    {
        // Not slow for long enough for the taxi, then with the power of a take-off.
        foreach (var slow in new[] { 0, 4 })
        {
            var m = Landed(read, slow).Gain(20, 41, 5);
            Assert.Equal((S.TaxiIn, P.RollOut), (m.Detector.Stage, m.Now?.Part));
            Assert.Equal((S.Climb, null), (m.Fly(5).Detector.Stage, m.Now));
        }
        var bounces = Landed(read, 0).Fly(2).Go(2, 100).Fly(1).Gain(10, 60, 5);
        Assert.Equal((S.TaxiIn, P.RollOut), (bounces.Detector.Stage, bounces.Now?.Part));
    }

    [Theory]
    [InlineData("76 78", true)]
    [InlineData("30 30", false)]
    [InlineData("78 24", false)]
    public void After_the_landing_the_thrust_tells_a_roll_only_when_all_engines_have_that_of_a_take_off(string along, bool rolls)
    {
        static Func<SimSample, SimSample> Reads(string engines) => s => s with { EnginesRunning = [true, true, false, false], ThrustPct = [.. engines.Split(' ').Select(n => (double?)int.Parse(n)), 0, 0] };
        var m = Landed().Go(10, 20, read: Reads("24 24")).Go(5, 41, read: Reads(along));
        Assert.Equal(rolls ? P.TakeOffRoll : P.TaxiIn, m.Now!.Part);
    }

    // ---- the roll where no place is read

    [Fact]
    public void Without_a_place_a_roll_and_its_end_are_told_by_the_speed_and_a_second_roll_is_another()
    {
        var m = Taxiing();
        m.Place = null;
        var rolls = m.Gain(6, 10, 5).T;
        Assert.Equal(P.TaxiOut, m.Gain(5, 40, 5).Now!.Part);
        Assert.Equal(Of(P.TakeOffRoll, rolls), m.Go(1, 65).Now);
        // A pause holds it, and slower is not rejected yet.
        Assert.Equal(P.TakeOffRoll, m.Go(20, 100).Go(60, 0, paused: true).Go(30, 35).Now!.Part);
        var slow = m.T;
        Assert.Equal(P.TakeOffRoll, m.Go(5, 29).Now!.Part);
        Assert.Equal(Of(P.TaxiOut, slow), m.Go(1, 29).Now);
        Assert.Equal((new RejectedTakeOff(At(rolls), At(slow)), At(slow)), (m.Detector.Save().Ground!.Rejected, m.Detector.Save().RejectedAt));
        Assert.Equal((S.TaxiOut, 2), (m.Detector.Stage, m.Changes.Count));
        var again = m.Go(60, 15).T;
        Assert.Equal(Of(P.TakeOffRoll, again), m.Gain(20, 41, 5).Now);
        Assert.Equal((S.Climb, At(slow)), (m.Fly(5).Detector.Stage, m.Detector.Save().RejectedAt));
    }

    [Theory]
    [InlineData("a fast taxi")]
    [InlineData("a fast taxi that gains slowly")]
    [InlineData("a short sprint")]
    [InlineData("a taxi in a fast sim")]
    [InlineData("slew")]
    [InlineData("a pause")]
    [InlineData("a silence")]
    [InlineData("a second not read")]
    [InlineData("off the runway")]
    [InlineData("across every runway")]
    [InlineData("on a taxiway")]
    [InlineData("a restart")]
    public void Risk9_without_a_place_no_roll_and_no_rejection_comes_of(string what)
    {
        var m = Taxiing();
        m.Place = null;
        Func<int, double, Mover> gains = (seconds, from) => m.Gain(seconds, from, 5);
        switch (what)
        {
            case "a fast taxi": m.Gain(8, 10, 5).Go(60, 48); break;
            case "a fast taxi that gains slowly": m.Gain(20, 10, 2.9).Go(20, 67); break;
            case "a short sprint": gains(11, 10).Go(20, 60); break;
            case "a taxi in a fast sim": m.Gain(15, 10, 11, read: s => s with { SimRate = 4 }); break;
            case "slew": m.Gain(20, 10, 5, read: s => s with { Slew = true }); break;
            case "a pause": gains(8, 10).Gain(20, 50, 5, paused: true).Go(3, 50); break;
            case "a silence": gains(9, 10); m.T += 60; gains(5, 100); break;
            case "a second not read": gains(10, 10).Go(1, 60, read: s => s with { GroundSpeedKt = null }); gains(5, 65); break;
            case "off the runway": m.Gain(20, 10, 5, read: s => s with { OnRunway = false }); break;
            case "across every runway": m.Along = false; gains(20, 10); break;
            case "on a taxiway": m.Place = Apron; gains(20, 10); break;
            case "a restart":
                gains(9, 10);
                m.Detector = StageDetector.Restore(JsonSerializer.Deserialize<DetectorState>(JsonSerializer.Serialize(m.Detector.Save()))!, new StageRules());
                gains(5, 55);
                break;
        }
        m.Go(30, 10);
        Assert.DoesNotContain(m.Told, t => t.Part == P.TakeOffRoll);
        Assert.Null(m.Detector.Save().RejectedAt);
    }

    [Theory]
    [InlineData("taxiway", 4)]
    [InlineData("taxiway", 0)]
    [InlineData("none", 4)]
    [InlineData("none", 0)]
    public void Off_the_runway_it_is_lined_up_no_more_and_a_moment_without_a_place_changes_nothing(string at, double speed)
    {
        var m = Taxiing();
        m.Place = Strip;
        var stands = m.T;
        m.Go(10, 0);
        m.Place = null;
        Assert.Equal(Of(P.LinedUp, stands), m.Go(4, speed).Now);
        m.Place = Strip;
        Assert.Equal(Of(P.LinedUp, stands), m.Go(10, speed).Now);
        m.Place = Of(at);
        var left = m.T;
        Assert.Equal(Of(P.LinedUp, stands), m.Go(3, speed).Now);
        Assert.Equal(Of(P.TaxiOut, left), m.Go(1, speed).Now);
        Assert.Equal(Of(P.TaxiOut, left), m.Go(60, 0).Now);
    }

    [Fact]
    public void A_pause_holds_the_count_and_slew_and_silence_begin_it_again()
    {
        static Mover Lined(Action<Mover> between)
        {
            var m = Taxiing();
            m.Place = Strip;
            m.Go(3, 0);
            between(m);
            return m.Go(1, 0);
        }
        Assert.Equal(P.LinedUp, Lined(_ => { }).Now!.Part);
        Assert.Equal(P.LinedUp, Lined(m => Assert.Equal(P.TaxiOut, m.Go(60, 0, paused: true).Now!.Part)).Now!.Part);
        foreach (var between in new Action<Mover>[] { m => m.Go(60, 0, read: s => s with { Slew = true }), m => m.T += 60 })
        {
            var m = Lined(between);
            Assert.Equal(P.TaxiOut, m.Go(2, 0).Now!.Part);
            Assert.Equal(P.LinedUp, m.Go(1, 0).Now!.Part);
        }
        // What became of a roll nobody watched is not known.
        var rolls = Taxiing();
        rolls.Place = Strip;
        rolls.Go(10, 80);
        rolls.T += 60;
        Assert.Null(rolls.Go(10, 0).Detector.Save().Ground!.Rejected);
    }

    [Fact]
    public void A_restart_keeps_the_rejected_take_off_and_without_a_place_nothing_new_is_kept()
    {
        var m = Taxiing();
        m.Place = Strip;
        var kept = m.Go(10, 80).Go(10, 20).Detector.Save();
        var again = JsonSerializer.Deserialize<DetectorState>(JsonSerializer.Serialize(kept))!;
        Assert.Equal(new RejectedTakeOff(At(30), At(40)), again.Ground!.Rejected);
        Assert.Equal((kept.Ground, kept.Stand), (again.Ground, again.Stand));

        var alone = JsonSerializer.SerializeToNode(new Mover().Parked().Go(20, 10).Go(10, 80).Go(10, 0).Detector.Save())!.AsObject();
        Assert.False(alone.ContainsKey("Stand"));
        foreach (var name in new[] { "Shown", "ShownFor", "Told", "Slow", "Rejected", "InLine" }) Assert.False(alone["Ground"]!.AsObject().ContainsKey(name), name);
    }

    [Theory]
    [InlineData("taxiway", 39, 3)]
    [InlineData("runway", 39, 5)]
    [InlineData("none", 39, 5)]
    [InlineData("not read", 39, 5)]
    [InlineData("taxiway", 45, null)]
    public void After_the_landing_the_taxi_begins_sooner_off_the_runway(string at, double speed, int? held)
    {
        var m = new Mover().Parked().Go(20, 30).Fly(20);
        m.Place = Strip;
        var from = m.Go(10, 90).T;
        m.Place = Of(at);
        Assert.Equal(P.RollOut, m.Go(held ?? 60, speed).Now!.Part);
        if (held is not null) Assert.Equal(Of(P.TaxiIn, from), m.Go(1, speed).Now);
    }
}
