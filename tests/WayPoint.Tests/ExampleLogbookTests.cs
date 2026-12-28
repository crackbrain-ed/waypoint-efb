using WayPoint.Tests.Plugins;
using WayPoint.App;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests;

public sealed class ExampleLogbookTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight-approach.jsonl");

    [Theory]
    [InlineData("full", 40, 1)]
    [InlineData("one", 1, 0)]
    public void Both_sets_seed_once_and_every_flight_opens(string set, int counted, int incomplete)
    {
        using var store = QuickStore.Open(_folder.Db);
        List<string> log = [];
        ExampleLogbook.Seed(store, FixturePath, set, Support.Declared, log.Add);
        ExampleLogbook.Seed(store, FixturePath, set, Support.Declared, log.Add);

        Assert.Empty(log);
        var completed = store.LoadCompleted("replay");
        var all = store.LoadNewest("replay", 100);
        Assert.Equal((counted, incomplete), (completed.Count, all.Count(f => f.Status == FlightStatus.Incomplete)));
        Assert.All(all, f => Assert.StartsWith("example-logbook-", f.Id));
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet);
        Assert.All(completed, f => Assert.Equal((f.Id, CommandResult.Ok), (f.Id, session.Debrief(f.Id, DateTimeOffset.UnixEpoch).Result)));
    }

    [Fact]
    public void The_full_set_fills_every_page()
    {
        using var store = QuickStore.Open(_folder.Db);
        ExampleLogbook.Seed(store, FixturePath, "full", Support.Declared);
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet);
        var now = new DateTimeOffset(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

        session.WorkOutBook();
        var view = session.Insights(now, TimeZoneInfo.Utc).View!;

        Assert.Equal((40, 0), (view.Flights, view.Unreadable));
        Assert.Equal(new DateOnly(2026, 1, 9), view.Through);
        Assert.True(view.Logbook.Select(r => r.Aircraft).Distinct().Count() >= 3);
        Assert.True(view.Airports.Airports.Count >= 6);
        Assert.True(view.Logbook.Select(r => r.Registration).Distinct().Count() >= 5);
        Assert.Contains(view.Logbook.GroupBy(r => r.Date), g => g.Count() == 2);
        Assert.Equal(1, view.You.ScenarioUnknown);
        Assert.Contains(view.Logbook, r => r.ToReason == "endedElsewhere");
        Assert.Contains(view.Logbook, r => r.Rate is null);
        Assert.All(view.Logbook, r => Assert.NotNull(r.BlockMinutes));
        Assert.NotNull(view.Evenings.Last);
        Assert.True(view.Evenings.Caught.Catches > 0);
        Assert.Equal(["plan"], view.Evenings.Last!.Pieces.Where(p => p.Kind == "waypoint").Select(p => p.Step));
        // The hero's run and the next full ten are one count.
        Assert.Equal(40, view.Home.Run!.Now);
        Assert.Equal(view.Home.Run.Now, view.You.Next!.Streak.Landings - view.You.Next.Streak.ToGo);
        Assert.NotEmpty(view.Coaching.Goals);
        var scenarios = store.LoadNewest("replay", 100).Select(f => f.Start?.Scenario).Distinct().ToList();
        Assert.Equal(6, scenarios.Count);
        // Nothing of the flown flights was taken for a gap or a jump.
        Assert.All(view.Logbook, r => Assert.DoesNotContain(session.Debrief(r.Id, now).Debrief!.Metrics.Values,
            m => m.Reason is "gap" or "positionJump"));
        Assert.Contains(view.Logbook, r => r.Stable1000 == true);
        Assert.Contains(view.Logbook, r => r.Stable1000 == false);
    }

    [Fact]
    public void A_missing_set_is_logged_and_nothing_is_written()
    {
        using var store = QuickStore.Open(_folder.Db);
        List<string> log = [];
        ExampleLogbook.Seed(store, Path.Combine(_folder.Path, "none.jsonl"), "full", Support.Declared, log.Add);
        Assert.Single(log);
        Assert.Empty(store.LoadNewest("replay", 10));
    }

    [Fact]
    public void The_logbook_is_for_the_fake_source_only_and_not_beside_history()
    {
        Assert.Equal("full", AppOptions.Parse(["--sim", "fake", "--fixture", "f", "--logbook", "full"]).Logbook);
        Assert.Null(AppOptions.Parse([]).Logbook);
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--logbook", "full"]));
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--sim", "fake", "--fixture", "f", "--logbook", "some"]));
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--sim", "fake", "--fixture", "f", "--logbook", "one", "--history", "3"]));
    }
}
