using WayPoint.Tests.Plugins;
using WayPoint.App;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;

namespace WayPoint.Tests;

public sealed class HistoryFlightsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static string FixturePath(string name = "example-flight-approach.jsonl") => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    [Fact]
    public void Earlier_completed_replay_flights_are_written_once_a_day_apart_without_plans()
    {
        using var store = FlightStore.Open(_folder.Db);
        HistoryFlights.Seed(store, FixturePath(), 3, Support.Declared);
        HistoryFlights.Seed(store, FixturePath(), 4, Support.Declared);

        var flights = store.LoadNewest("replay", 10, completedOnly: true);
        Assert.Equal(["example-history-1", "example-history-2", "example-history-3", "example-history-4"], flights.Select(f => f.Id));
        Assert.Equal(TimeSpan.FromDays(1), flights[0].StartedAt - flights[1].StartedAt);
        Assert.All(flights, f =>
        {
            Assert.Equal(("Example Twinjet", FlightStage.OnStand), (f.AircraftTitle, f.Stages.Last().Stage));
            Assert.Null(store.LoadPlan(f.Id));
            Assert.Contains(store.LoadEvents(f.Id), e => e.Kind == EventKind.PauseOn);
        });
        Assert.Empty(store.LoadNewest("real", 10));
    }

    [Fact]
    public void Three_give_tonights_approach_something_to_be_compared_with()
    {
        using var store = FlightStore.Open(_folder.Db);
        HistoryFlights.Seed(store, FixturePath(), 5, Support.Declared);
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), WayPoint.Core.Sim.SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet);
        // The earlier ones are worked out in the background; a debrief waits for none of them.
        session.WorkOutBook();

        var debrief = session.Debrief("example-history-1", DateTimeOffset.UnixEpoch).Debrief!;

        Assert.Equal(("scored", 5), (debrief.Landing!.State, debrief.Type!.Number));
        var note = debrief.Notes.Single(n => n.Kind == "try");
        Assert.Equal(("slowEarlier", "lastFive", (int?)4), (note.Topic, note.History, note.Count));
    }

    [Fact]
    public void A_fixture_that_cant_be_opened_is_logged_and_nothing_is_written()
    {
        using var store = FlightStore.Open(_folder.Db);
        List<string> log = [];
        HistoryFlights.Seed(store, Path.Combine(_folder.Path, "none.jsonl"), 3, Support.Declared, log.Add);
        Assert.Single(log);
        Assert.Empty(store.LoadNewest("replay", 10));
    }

    [Fact]
    public void History_is_for_the_fake_source_only()
    {
        Assert.Equal(3, AppOptions.Parse(["--sim", "fake", "--fixture", "f", "--history", "3"]).History);
        Assert.Equal(0, AppOptions.Parse([]).History);
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--history", "3"]));
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--sim", "fake", "--fixture", "f", "--history", "21"]));
    }
}
