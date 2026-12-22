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

    private static ApproachesView Read(FlightSession session)
    {
        for (var turns = 0; ; turns++)
        {
            Assert.True(turns < 30);
            var (result, more) = session.FillApproaches(2);
            Assert.Equal(CommandResult.Ok, result);
            if (!more) break;
        }
        session.FillBook(100);
        var (told, view) = session.Approaches(TimeZoneInfo.Utc);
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
        Session(store).FillBook(100);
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
        Session(store).FillBook(100);
        var view = Read(Session(new OneUnreadable(store, "f1")));
        Assert.Equal(["f0", "f2"], view.Approaches.Select(a => a.Id));
        Assert.Equal(1, view.LeftOut);
        Assert.NotNull(store.LoadApproach("f2"));
        Assert.Equal(samples, store.LoadTrack("f1").Count);
    }
}
