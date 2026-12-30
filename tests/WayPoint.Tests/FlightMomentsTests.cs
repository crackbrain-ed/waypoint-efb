using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>A flight minute by minute, and its wind against the way flown.</summary>
public sealed class FlightMomentsTests
{
    private static DateTimeOffset At(double minutes) => Books.Day0.AddMinutes(minutes);
    private static StageRow Stage(S stage, double minute) => new(0, stage, At(minute), StageBasis.Observed, At(minute), 0);
    private static StoredFlight Flight(double? start, params StageRow[] stages) => new()
    {
        Id = "f0", Source = "real", StartedAt = At(5), Status = FlightStatus.Completed, Stages = [.. stages], Start = start is { } s ? new("justFly", "XEXA", "XEXB", At(s)) : null,
    };
    private static BookRow Row(StoredFlight flight, params ServiceRow[] services)
    {
        var row = Books.Row(0);
        return row with { Flight = row.Flight with { StartAt = flight.Start?.At, OffBlocks = FlightFigures.Times(flight.Stages).OffBlocks, Services = services } };
    }
    private static MomentsView Of(StoredFlight flight, IReadOnlyList<TrackRow>? track, BookRow? row = null) => FlightMoments.Of(row ?? Row(flight), flight, null, false, null, track, []);
    private static IEnumerable<(double, MomentName?)> Named(MomentsView view) => view.Rows.Where(r => r.Name is not null).Select(r => (r.Minute, r.Name));
    private static string Sent(MomentsView view) => JsonSerializer.Serialize(view, Snapshot.Json);

    /// <summary>Two minutes straight on from a place on the equator, <paramref name="way"/> degrees from true north, about 430 kt.</summary>
    private static MomentsView Straight(double way, double from, double kt = 10, double headingOff = 0, double step = 0.002, double startLon = 20)
    {
        var turn = way * Math.PI / 180;
        var rows = Enumerable.Range(0, 121).Select(s => new TrackRow(s, At(0).AddSeconds(s), false, 0, Support.Air(30000, 0) with
        {
            Latitude = s * step * Math.Cos(turn), Longitude = (startLon + s * step * Math.Sin(turn) + 540) % 360 - 180, HeadingMagneticDeg = (way + headingOff) % 360, WindFromDeg = from, WindSpeedKt = kt,
        })).ToList();
        return Of(Flight(null, Stage(S.TaxiOut, 0), Stage(S.Climb, 0.5)), rows);
    }
    private static (double?, double?, double?) Wind(MomentsView view) => (view.Rows[1].Wind, view.Rows[1].Along, view.Rows[1].Across);

    /// <summary>Written by hand before the code: the way goes to true north, the wind has 10 kt.</summary>
    [Theory]
    [InlineData(360, -10, 0)] // ahead
    [InlineData(180, 10, 0)] // behind
    [InlineData(270, 0, 10)] // from the left
    [InlineData(90, 0, -10)] // from the right
    public void Risk_3_a_wind_is_ahead_or_behind_and_from_the_left_or_from_the_right(double from, double along, double across) =>
        Assert.Equal((10d, along, across), Wind(Straight(360, from)));

    [Fact]
    public void Risk_3_turned_with_the_way_flown_each_wind_stays_what_it_is()
    {
        // By hand too, for a wind so many times 22.5 degrees clockwise of the way: 100 kt, so that every one differs.
        double[] along = [-100, -92, -71, -38, 0, 38, 71, 92, 100, 92, 71, 38, 0, -38, -71, -92], across = [0, -38, -71, -92, -100, -92, -71, -38, 0, 38, 71, 92, 100, 92, 71, 38];
        for (var way = 0; way < 360; way += 45)
            for (var turned = 0; turned < 16; turned++)
                Assert.Equal((way, turned, (100d, along[turned], across[turned])), (way, turned, Wind(Straight(way, (way + turned * 22.5) % 360, 100))));
        // East over the date line, at the minute that is asked.
        Assert.Equal((100d, 71d, 71d), Wind(Straight(90, 315, 100, startLon: 179.88)));
        // Too near to say which way: only how strong it is.
        Assert.Equal((100, null, null), Wind(Straight(45, 270, 100, step: 0.00005)));
    }

    [Fact]
    public void Risk_4_the_magnetic_heading_changes_nothing() =>
        Assert.Equal(Sent(Straight(45, 280, 50)), Sent(Straight(45, 280, 50, headingOff: 15)));

    /// <summary>
    /// Dispatch at 0, the first sample at 5, off blocks at 8, up at 10, down at 22 and on stand at 24. No sample from 13:50 to 16:30. A sample
    /// each second; it flies east from the take-off to the landing.
    /// </summary>
    private static (StoredFlight Flight, List<TrackRow> Rows, BookRow Row) Evening()
    {
        var flight = Flight(0, Stage(S.Prepare, 5), Stage(S.TaxiOut, 8), Stage(S.Climb, 10), Stage(S.Cruise, 12), Stage(S.Descent, 18), Stage(S.Approach, 20), Stage(S.TaxiIn, 22), Stage(S.OnStand, 24));
        flight.Atc =
        [
            new(AtcKind.Tower, "XEXA_TWR", "Example Tower", true, At(8), At(12)), new(AtcKind.Centre, "XEXX_CTR", null, false, At(9), At(17)), new(AtcKind.Approach, "XEXX_APP", null, false, At(11), At(13)),
            new(AtcKind.Unknown, null, null, false, At(17), At(20)), new(AtcKind.NoneSeen, null, null, false, At(20), At(24)),
        ];
        List<TrackRow> rows = [];
        for (var s = 5 * 60; s <= 24 * 60; s++)
        {
            if (s is > 830 and < 990) continue;
            var (m, east) = (s / 60d, Math.Clamp(s, 600, 1320) * 0.002);
            var feet = Math.Min(Math.Min(500 + Math.Max(0, m - 10) * 5000, 10540), 500 + Math.Max(0, 22 - m) * 2500);
            var up = s is > 600 and < 1320;
            rows.Add(new(s, At(m), false, 0, (up ? Support.Air(feet, 0, feet - 500) : Support.Ground()) with { Latitude = 0, Longitude = east, GroundSpeedKt = up ? 432.4 : 0, WindFromDeg = 300, WindSpeedKt = 40 }));
        }
        var row = Row(flight, new ServiceRow(ServiceSource.Handling, StandService.Boarding, At(1), At(4)));
        return (flight, rows, row with { Flight = row.Flight with { Metrics = [Books.Told("landing.windSpeed", 14.4), Books.Told(MetricKeys.LandingHeadwind, 7.6), Books.Told(MetricKeys.LandingCrosswind, -12.2)] } });
    }

    [Fact]
    public void Every_minute_from_dispatch_to_the_stand_has_its_stage_its_step_its_sample_and_its_ATC()
    {
        var (flight, rows, row) = Evening();
        var view = Of(flight, rows, row);
        Assert.Equal((At(0), At(24), 1, null), (view.From, view.To, view.Every, view.Reason));
        Assert.Equal(Enumerable.Range(0, 25).Select(m => (double)m), view.Rows.Select(r => r.Minute));
        Assert.Equal([.. Enumerable.Repeat<S?>(S.Prepare, 8), S.TaxiOut, S.TaxiOut, S.Climb, S.Climb, S.Cruise, S.Cruise, S.Cruise, S.Cruise, S.Cruise, S.Cruise, S.Descent, S.Descent, S.Approach, S.Approach, S.TaxiIn, S.TaxiIn, S.OnStand],
            view.Rows.Select(r => view.Phases[r.Phase].Stage));
        Assert.Equal(["unknown", "services", "services", "services", "unknown", "unknown", "unknown", "unknown", .. Enumerable.Repeat<string?>(null, 17)], view.Rows.Select(r => view.Phases[r.Phase].Step));

        // Before the sim is loaded there is no sample. On the ground it stands: only the strength of the wind.
        Assert.All(view.Rows.Take(5), r => Assert.Equal((null, null, null, null), (r.Height, r.Ground, r.Speed, r.Wind)));
        Assert.Equal((500d, true, 0d, 40d, null, null), view.Rows[8] is var stands ? (stands.Height, stands.Ground, stands.Speed, stands.Wind, stands.Along, stands.Across) : default);
        // East, with 40 kt from 300: behind and from the left, half of it across.
        Assert.Equal((10500d, false, 432d, 40d, 35d, 20d), view.Rows[13] is var flies ? (flies.Height, flies.Ground, flies.Speed, flies.Wind, flies.Along, flies.Across) : default);

        // The most local position, else what is known of nobody. Before off blocks it was not kept.
        string Atc(int minute) => view.Atc[view.Rows[minute].Atc] is var a ? a.Callsign ?? a.State : "";
        Assert.Equal(["notKept", "XEXA_TWR", "XEXA_TWR", "XEXX_APP", "XEXX_CTR", "XEXX_CTR", "unknown", "noneSeen", "noneSeen"], new[] { 7, 8, 11, 12, 13, 16, 17, 20, 24 }.Select(Atc));
        Assert.Equal(new AtcMoment("station", AtcKind.Tower, "XEXA_TWR", "Example Tower"), view.Atc[view.Rows[8].Atc]);
        // One that kept none, offline or older, has none seen nowhere.
        flight.Atc = [];
        Assert.Equal([new AtcMoment("notKept", null, null, null)], Of(flight, rows, row).Atc);

        Assert.Equal((8d, 10d, 22d, 24d), (view.Marks.OffBlocks, view.Marks.TakeOff, view.Marks.Touchdown, view.Marks.OnBlocks));
        // A moment on a whole minute is that row, and not one more.
        Assert.Equal([(8, MomentName.OffBlocks), (10, MomentName.TakeOff), (22, MomentName.Touchdown), (24, MomentName.OnStand)], Named(view));
        // Along is plus from behind here, and the runway's wind is plus from ahead.
        Assert.Equal(new TouchdownWind(14, -8, -12, null), view.Touchdown);
        StageSnapshotTests.Matches("insights-pages", "moments-evening", JsonNode.Parse(Sent(view))!);
    }

    [Fact]
    public void Risk_2_over_a_gap_nothing_is_told_but_the_stage_and_the_ATC()
    {
        var (flight, rows, row) = Evening();
        var view = Of(flight, rows, row);
        // The last sample is of 13:50: ten seconds later it still says something.
        Assert.Equal([10500d, null, null, 10500d], view.Rows.Skip(14).Take(4).Select(r => r.Height));
        Assert.All(view.Rows.Skip(15).Take(2), r => Assert.Equal((new Moment(r.Minute, r.Phase, null, null, null, null, null, null, null, r.Atc), new MomentPhase(S.Cruise, null)), (r, view.Phases[r.Phase])));
        rows.RemoveAll(r => r.At == At(14).AddSeconds(-10));
        Assert.Null(Of(flight, rows, row).Rows[14].Height);

        // A recording that can't be read is one gap.
        var lost = Of(flight, null, row);
        Assert.Equal((Reasons.Unreadable, Reasons.Unreadable, 25), (lost.Reason, lost.Rough.Came.Reason, lost.Rows.Count));
        Assert.Equal(view.Rows.Select(r => (view.Phases[r.Phase], view.Atc[r.Atc])), lost.Rows.Select(r => (lost.Phases[r.Phase], lost.Atc[r.Atc])));
        Assert.All(lost.Rows, r => Assert.Null(r.Height));
    }

    [Fact]
    public void Each_moment_has_a_row_of_its_own_with_the_readings_of_that_moment()
    {
        var (flight, rows, row) = Evening();
        flight = Flight(0, Stage(S.Prepare, 5), Stage(S.TaxiOut, 8.25), Stage(S.Climb, 10.55), Stage(S.Cruise, 12), Stage(S.Approach, 20), Stage(S.TaxiIn, 22.35), Stage(S.OnStand, 23.75));
        var view = Of(flight, rows, row);
        Assert.Equal([(8.3, MomentName.OffBlocks), (10.6, MomentName.TakeOff), (22.4, MomentName.Touchdown), (23.8, MomentName.OnStand)], Named(view));
        Assert.Equal([10, 10.6, 11, 12], view.Rows.Select(r => r.Minute).Where(m => m is >= 10 and <= 12));
        Assert.Equal(28, view.Rows.Count);
        // 33 s after the wheels left at 500 ft, 5,000 ft a minute: 3,250 ft, and not the 500 or the 5,500 of the minutes beside it.
        Assert.Equal((3300d, 432d, S.Climb), view.Rows.Single(r => r.Name == MomentName.TakeOff) is var up ? (up.Height, up.Speed, view.Phases[up.Phase].Stage) : default);
        Assert.Equal((true, 0d, S.TaxiIn), view.Rows.Single(r => r.Name == MomentName.Touchdown) is var down ? (down.Ground, down.Speed, view.Phases[down.Phase].Stage) : default);
        // Without a reading of the last ten seconds the row stands, and has no value.
        rows.RemoveAll(r => r.At >= At(22.1) && r.At <= At(22.35));
        Assert.Equal((null, null, null, null), Of(flight, rows, row).Rows.Single(r => r.Name == MomentName.Touchdown) is var bare ? (bare.Height, bare.Ground, bare.Speed, bare.Wind) : (0d, null, null, null));
    }

    [Fact]
    public void Risk_2_no_two_rows_have_the_same_minute_and_the_moments_are_inside_of_the_limit()
    {
        MomentsView Times(double off, double up, double down, double on) => Of(Flight(0, Stage(S.TaxiOut, off), Stage(S.Climb, up), Stage(S.TaxiIn, down), Stage(S.OnStand, on)), []);
        Assert.Equal([(0, null), (0.2, MomentName.OffBlocks), (0.4, MomentName.TakeOff), (0.6, MomentName.Touchdown), (0.8, MomentName.OnStand)], Times(0.2, 0.4, 0.6, 0.8).Rows.Select(r => (r.Minute, r.Name)));
        // Within six seconds the later one is said.
        Assert.Equal([(0, MomentName.OffBlocks), (0.3, MomentName.Touchdown), (0.4, MomentName.OnStand)], Times(0.01, 0.26, 0.31, 0.4).Rows.Select(r => (r.Minute, r.Name)));
        foreach (var (minutes, every, count) in new[] { (994.9, 1, 999), (997.9, 2, 503), (17 * 60 + 0.9, 2, 515) })
        {
            var view = Times(0.3, 5.3, minutes - 5.2, minutes);
            Assert.Equal((every, count, 4, count), (view.Every, view.Rows.Count, Named(view).Count(), view.Rows.Select(r => r.Minute).Distinct().Count()));
            Assert.InRange(view.Rows.Count, 1, InsightsRules.MomentRows);
        }
    }

    [Fact]
    public void Risk_3_a_moment_that_was_not_seen_has_no_row()
    {
        var (flight, rows, _) = Evening();
        // Stopped in the air, picked up in the air, and back on the stand without a take-off.
        Assert.Equal([(8, MomentName.OffBlocks), (10, MomentName.TakeOff)], Named(Of(Flight(0, [.. flight.Stages.Take(5)]), [.. rows.Where(r => r.At <= At(18.5))])));
        Assert.Equal([(22, MomentName.Touchdown), (24, MomentName.OnStand)], Named(Of(Flight(0, [.. flight.Stages.Skip(3)]), rows)));
        Assert.Equal([(8, MomentName.OffBlocks), (12, MomentName.OnStand)], Named(Of(Flight(0, Stage(S.TaxiOut, 8), Stage(S.OnStand, 12)), rows)));
        // The recording ends before the landing, and so do the rows.
        Assert.Equal([(8, MomentName.OffBlocks), (10, MomentName.TakeOff)], Named(Of(Flight(0, [.. flight.Stages.Take(7)]), [.. rows.Where(r => r.At <= At(21))])));
        // A landing that was noticed later has no time.
        Assert.Equal([(8, MomentName.OffBlocks), (10, MomentName.TakeOff)], Named(Of(Flight(0, [.. flight.Stages.Take(6), Stage(S.TaxiIn, 22) with { At = null, Basis = StageBasis.Inferred }]), rows)));
    }

    [Fact]
    public void Without_a_start_it_begins_at_off_blocks_and_without_a_stand_it_ends_with_the_last_sample()
    {
        var (flight, rows, _) = Evening();
        rows.RemoveAll(r => r.At > At(20.5));
        var open = Flight(null, [.. flight.Stages.Where(s => s.Stage is not (S.TaxiIn or S.OnStand))]);
        var view = Of(open, rows);
        Assert.Equal((At(8), At(20.5), 12.5, S.TaxiOut, null), (view.From, view.To, view.Rows[^1].Minute, view.Phases[view.Rows[0].Phase].Stage, view.Marks.Touchdown));
        // A second after a whole minute the end is that minute, and not one more row of it.
        rows.RemoveAll(r => r.At > At(20).AddSeconds(1));
        var close = Of(open, rows);
        Assert.Equal((rows[^1].At, 13), (close.To, close.Rows.Count));
        Assert.Equal([11d, 12d], close.Rows.TakeLast(2).Select(r => r.Minute));
        // Picked up in the air: nobody knows what was before.
        Assert.Null(Of(Flight(0, Stage(S.Cruise, 5)), rows).Phases[0].Stage);
    }

    [Theory]
    [InlineData(16 * 60, 1, 1, 961)]
    [InlineData(3 * 24 * 60, 10, 5, 865)]
    public void Risk_1_a_long_flight_stays_small_and_says_how_many_minutes_a_row_is(int minutes, int seconds, int every, int count)
    {
        var flight = Flight(0, Stage(S.TaxiOut, 0), Stage(S.Climb, 5), Stage(S.Cruise, 20), Stage(S.Approach, minutes - 20), Stage(S.TaxiIn, minutes - 5), Stage(S.OnStand, minutes));
        flight.Atc = Enumerable.Range(0, 200).Select(i => new AtcSpanRow(AtcKind.Centre, $"XEXX{i}_CTR", "Example Control of the longest name", false, At(minutes * i / 200d), At(minutes * (i + 1) / 200d))).ToList();
        var rows = Enumerable.Range(0, minutes * 60 / seconds + 1).Select(i => new TrackRow(i, At(i * seconds / 60d), false, 0,
            Support.Air(35000, 0) with { Latitude = -35, Longitude = i * seconds * 0.0001, GroundSpeedKt = 455, WindFromDeg = 240, WindSpeedKt = 130 })).ToList();
        var view = Of(flight, rows);
        Assert.Equal((every, count, (double)minutes), (view.Every, view.Rows.Count, view.Rows[^1].Minute));
        Assert.InRange(view.Rows.Count, 1, InsightsRules.MomentRows);
        Assert.InRange(Encoding.UTF8.GetByteCount(Sent(view)), 50_000, 150_000);
    }
}
