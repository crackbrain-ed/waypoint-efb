using WayPoint.Tests.Plugins;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The points kept of one approach, and the last ten of them on one axis.</summary>
public sealed class ApproachesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    /// <summary>A sample a second at 144 kt, so 0.04 nm apart, ending on the ground at <paramref name="seconds"/>.</summary>
    private static List<TrackRow> Down(int seconds, Func<int, double>? height = null) => Enumerable.Range(0, seconds + 1).Select(i =>
        new TrackRow(i, At(i), false, 0, new SimSample
        {
            Latitude = 0, Longitude = i * 0.04 / 60.04, AltitudeFt = height?.Invoke(seconds - i) ?? (seconds - i) * 12.7,
            IndicatedSpeedKt = 138 + (seconds - i) * 0.1, VerticalSpeedFpm = -760, FlapsIndex = i < 60 ? 2 : 4, GearDown = i > 80,
        })).ToList();

    private static ApproachRecord Of(List<TrackRow> rows) => FinalApproach.Record(rows, rows[^1].At, Reasons.TouchdownUnseen);

    [Fact]
    public void An_approach_is_kept_on_fixed_distances_down_to_the_touchdown()
    {
        var kept = Of(Down(400));
        Assert.Equal((41, 10d, 0d), (kept.Points.Count, kept.Points[0].DistanceNm, kept.Points[^1].DistanceNm));
        Assert.Equal((138d, 0d), (kept.TouchdownSpeedKt, kept.Points[^1].HeightFt));
        Assert.Equal((4, true), (kept.Points[^1].Flaps, kept.Points[^1].GearDown));
        Assert.All(kept.Points, p => Assert.NotNull(p.HeightFt));
        // A mile out is 25 seconds before the touchdown.
        Assert.Equal(25 * 12.7, kept.Points.Single(p => p.DistanceNm == 1).HeightFt!.Value, 15.0);
    }

    [Fact]
    public void A_gap_is_a_gap()
    {
        var rows = Down(400).Where(r => r.Seq is < 250 or > 290).ToList();
        var kept = Of(rows);
        Assert.Contains(kept.Points, p => p.HeightFt is null && p.SpeedKt is null);
        Assert.NotNull(kept.Points[0].HeightFt);
        Assert.NotNull(kept.Points[^1].HeightFt);
    }

    [Fact]
    public void A_short_recording_starts_where_it_starts()
    {
        var kept = Of(Down(100));
        Assert.Equal(4, kept.Points[0].DistanceNm);
    }

    [Fact]
    public void After_a_go_around_only_the_last_approach_is_kept()
    {
        // Down to 200 ft, up to 2,000 ft, and down again over the last 5 nm.
        var kept = Of(Down(400, left => left > 275 ? 200 + (left - 275) * 12 : left > 150 ? 200 + (275 - left) * 14 : left * 13));
        Assert.True(kept.Points[0].DistanceNm < 6.5, $"{kept.Points[0].DistanceNm}");
        Assert.True(kept.Points[0].HeightFt > 1500);
    }

    [Fact]
    public void Nothing_to_draw_says_why()
    {
        Assert.Equal((Reasons.NoTouchdown, 0), (FinalApproach.Record(Down(50), null, Reasons.NoTouchdown).Reason,
            FinalApproach.Record(Down(50), null, Reasons.NoTouchdown).Points.Count));
        Assert.Equal(Reasons.NotRecorded, FinalApproach.Record([], At(5), Reasons.NoTouchdown).Reason);
    }

    private static FlightSession Session(IFlightStore store, List<string>? log = null) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), log: log is null ? null : log.Add, plugins: SimBriefPlugged.Quiet);

    private static ApproachesView Read(FlightSession session, string? type = null, int count = InsightsRules.Approaches)
    {
        session.WorkOutBook();
        var on = type is null ? null : session.FlightsOn(type, TimeZoneInfo.Utc).Ids;
        for (var turns = 0; ; turns++)
        {
            Assert.True(turns < 30 || count == int.MaxValue);
            var (result, more) = session.FillApproaches(2, on, count);
            Assert.Equal(CommandResult.Ok, result);
            if (!more) break;
        }
        var (told, view) = session.Approaches(TimeZoneInfo.Utc, type, count);
        Assert.Equal(CommandResult.Ok, told);
        return view!;
    }

    [Fact]
    public void The_last_ten_are_shown_the_newest_first_and_kept_with_their_flights()
    {
        using var store = FlightStore.Open(_folder.Db);
        Assert.Empty(Read(Session(store)).Approaches);
        for (var i = 0; i < 12; i++) DebriefSessionTests.Store(store, $"f{i}", i);
        var view = Read(Session(store));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => $"f{i}"), view.Approaches.Select(a => a.Id));
        Assert.Equal(0, view.LeftOut);
        Assert.All(view.Approaches, a => Assert.True(a.Points.Count > 10));
        // The flights of before were worked out from their samples, and are kept; the ones past the tenth are not read.
        Assert.NotNull(store.LoadApproach("f9"));
        Assert.Null(store.LoadApproach("f11"));
        Assert.Equal(view.Approaches[3].Points, Read(Session(store)).Approaches[3].Points);
    }

    [Fact]
    public void The_approaches_of_one_type_are_the_newest_of_it_as_many_as_asked()
    {
        using var store = QuickStore.Open(_folder.Db);
        for (var i = 0; i < 25; i++) DebriefSessionTests.Store(store, $"f{i}", i, title: i % 2 == 0 ? "Example Twin" : "Example Jet", type: i % 2 == 0 ? "XTWN" : "XJET");
        var session = Session(store);
        Assert.Equal(Enumerable.Range(0, 10).Select(i => $"f{i * 2}"), Read(session, "XTWN").Approaches.Select(a => a.Id));
        // The others of the ten newest flights were not read for it.
        Assert.Null(store.LoadApproach("f1"));
        Assert.Equal(Enumerable.Range(0, 12).Select(i => $"f{i * 2 + 1}"), Read(session, "XJET", 20).Approaches.Select(a => a.Id));
        Assert.Equal(20, Read(session, count: 20).Approaches.Count);
        Assert.Equal((CommandResult.UnknownType, null), session.FlightsOn("xtwn", TimeZoneInfo.Utc));
        // While flights are still to be read a type may be theirs: nothing is refused, and it is said that there may be more.
        var fresh = Session(store);
        Assert.Equal(CommandResult.Ok, fresh.FlightsOn("XNOT", TimeZoneInfo.Utc).Result);
        Assert.Equal(5, Session(store).Approaches(TimeZoneInfo.Utc, "XTWN").View!.Unread);
    }

    [Fact]
    public void The_band_of_a_range_is_that_of_a_second_way_over_every_approach_of_random_books()
    {
        var random = new Random(116);
        double? Maybe(double value) => random.Next(12) == 0 ? null : value;
        foreach (var n in new[] { 1, 9, 10, 11, 19, 20, 21, 60, 178, 400 })
        {
            var book = Enumerable.Range(0, n).Select(_ => new ApproachRecord(FinalApproach.Method, null, Maybe(135 + random.Next(20)), null, null,
                Enumerable.Range(0, random.Next(9) == 0 ? random.Next(3) : random.Next(20, 42)).Select(i => i * 0.25).Reverse()
                    .Select(nm => new ApproachPoint(nm, Maybe(nm * 318 + random.Next(-300, 300)), Maybe(140 + nm * 6 + random.Next(-9, 9)), null, null, null)).ToList())).ToList();
            var band = ApproachBand.Of("all", book.Select(a => (true, (ApproachRecord?)a)).Append((true, null)).Append((false, null)));
            Assert.Equal(("all", n + 2, 1), (band.Range, band.Flights, band.ToGo));
            // Each distance for itself, and how many lie outside of it on either side.
            void Check(BandLane lane, List<List<(double Nm, double Value)>> lines)
            {
                lines = lines.Where(l => l.Count > 1).ToList();
                Assert.Equal((lines.Count, lines.Count >= 10), (lane.Approaches, lane.Points.Count > 0));
                Assert.Equal(lane.Points.Select(p => p.Nm).OrderDescending(), lane.Points.Select(p => p.Nm));
                foreach (var nm in lane.Points.Count == 0 ? [] : lines.SelectMany(l => l.Select(p => p.Nm)).Distinct())
                {
                    var (point, there) = (lane.Points.Single(p => p.Nm == nm), lines.SelectMany(l => l.Where(p => p.Nm == nm)).Select(p => Math.Round(p.Value, 1)).ToList());
                    Assert.Equal(there.Count < 10, point.From is null);
                    if (point is not { From: { } from, To: { } to }) continue;
                    var out1 = there.Count < 20 ? 1 : 2;
                    Assert.Contains(from, there);
                    Assert.Contains(to, there);
                    Assert.True(there.Count(v => v < from) <= out1 && there.Count(v => v <= from) > out1, $"{n}, {nm}, from {from}");
                    Assert.True(there.Count(v => v > to) <= out1 && there.Count(v => v >= to) > out1, $"{n}, {nm}, to {to}");
                }
            }
            Check(band.Height, book.Select(a => a.Points.Where(p => p.HeightFt is not null).Select(p => (p.DistanceNm, p.HeightFt!.Value - p.DistanceNm * Math.Tan(Math.PI / 60) * 6076.12)).ToList()).ToList());
            Check(band.Speed, book.Where(a => a.TouchdownSpeedKt is not null && a.Points.Any(p => p.SpeedKt is not null))
                .Select(a => a.Points.Where(p => p.DistanceNm > 0 && p.SpeedKt is not null).Select(p => (p.DistanceNm, p.SpeedKt!.Value - a.TouchdownSpeedKt!.Value)).Append((0, 0)).ToList()).ToList());
        }
    }

    [Fact]
    public void Risk_4_a_band_counts_only_the_approaches_that_are_read_and_a_thousand_are_a_small_answer()
    {
        using var store = QuickStore.Open(_folder.Db);
        var points = Enumerable.Range(0, 41).Select(i => new ApproachPoint(10 - i * 0.25, 3000 - i * 75, 200 - i, -700, 2, true)).ToList();
        for (var i = 0; i < 60; i++)
        {
            DebriefSessionTests.Store(store, $"f{i}", i, title: "Example Twin", type: "XTWN");
            store.SaveApproach($"f{i}", new(FinalApproach.Method, null, 140, null, null, points));
        }
        var session = Session(store);
        Read(session, "XTWN", 21);
        ApproachesView Told(string range) => session.Approaches(TimeZoneInfo.Utc, "XTWN", 21, range).View!;
        Assert.Equal((21, 60, 39, 21), (Told("all").Approaches.Count, Told("all").Band!.Flights, Told("all").Band!.ToGo, Told("all").Band!.Height.Approaches));
        Assert.Equal((50, 29), (Told("50").Band!.Flights, Told("50").Band!.ToGo));
        Read(session, "XTWN", int.MaxValue);
        var view = Told("all");
        Assert.Equal((0, 60, 60), (view.Band!.ToGo, view.Band.Height.Approaches, view.Band.Speed.Approaches));
        StageSnapshotTests.Matches("insights-pages", "approaches-band", System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(view with { Approaches = [.. view.Approaches.Take(1)] }, WayPoint.Core.Session.Snapshot.Json))!);
        Assert.InRange(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(view with { Band = ApproachBand.Of("all", Enumerable.Repeat((true, store.LoadApproach("f1")), 1000)) }).Length, 1000, 300_000);
        Assert.Null(session.Approaches(TimeZoneInfo.Utc, "XTWN").View!.Band);
    }

    /// <summary>One flight whose samples can't be read.</summary>
    private sealed class OneUnreadable(IFlightStore inner, string id) : Wrapped(inner)
    {
        public override IReadOnlyList<TrackRow> LoadTrack(string flight) =>
            flight == id ? throw new StoreException("store-unreadable", "damaged") : base.LoadTrack(flight);
    }

    /// <summary>A file that gives nothing, or one flight on a damaged page.</summary>
    private sealed class Failing(IFlightStore inner, string? id, int error) : Wrapped(inner)
    {
        public override IReadOnlyList<TrackRow> LoadTrack(string flight) => id is null || flight == id
            ? throw new StoreException("store-unavailable", "no", new Microsoft.Data.Sqlite.SqliteException("no", error)) : base.LoadTrack(flight);
    }

    [Fact]
    public void A_damaged_page_costs_one_flight_and_a_locked_file_is_said()
    {
        using var store = FlightStore.Open(_folder.Db);
        for (var i = 0; i < 3; i++) DebriefSessionTests.Store(store, $"f{i}", i);
        Session(store).WorkOutBook();
        Assert.Equal(CommandResult.StoreUnavailable, Session(new Failing(store, "f0", 5)).FillApproaches(2).Result);
        var view = Read(Session(new Failing(store, "f0", 11)));
        Assert.Equal((2, 1), (view.Approaches.Count, view.LeftOut));
    }

    [Fact]
    public void A_flight_that_cannot_be_read_is_left_out_and_counted_and_the_others_stay()
    {
        using var store = FlightStore.Open(_folder.Db);
        for (var i = 0; i < 3; i++) DebriefSessionTests.Store(store, $"f{i}", i);
        var samples = store.LoadTrack("f1").Count;
        // The metrics are there already, so only the approach needs the samples.
        Session(store).WorkOutBook();
        var view = Read(Session(new OneUnreadable(store, "f1")));
        Assert.Equal(["f0", "f2"], view.Approaches.Select(a => a.Id));
        Assert.Equal(1, view.LeftOut);
        Assert.NotNull(store.LoadApproach("f2"));
        Assert.Equal(samples, store.LoadTrack("f1").Count);
    }
}
