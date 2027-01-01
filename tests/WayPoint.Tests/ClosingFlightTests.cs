using WayPoint.Tests.Plugins;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>"Is a flight under way" as the closing of tools asks it: true, false, or null for can't tell.</summary>
public sealed class ClosingFlightTests
{
    private static bool? Under(Rig rig) => rig.Session.OffBlocksUnfinished();

    private static Rig Started() => new Rig().Connect().Parked();

    private static Rig EnginesOnParked(Rig rig, int seconds = 5) => rig.Run(seconds, _ => Ground(0, true));

    /// <summary>Lands and shuts down where the climbing samples have got to: further off would be another aircraft.</summary>
    private static Rig Stand(Rig rig)
    {
        var lon = -25 + rig.T * 0.001;
        return rig.Land(lon).Run(40, _ => Ground(0, false, lon: lon));
    }

    private static void Answer(Rig rig, bool resume) => Assert.Equal(CommandResult.Ok, resume
        ? rig.Session.Resume(rig.Id, At(rig.T))
        : rig.Session.EndAsIncomplete(rig.Id, At(rig.T)));

    [Fact]
    public void No_flight_and_Prepare_with_engines_on_are_not_under_way()
    {
        using var rig = new Rig().Connect();
        Assert.False(Under(rig));
        EnginesOnParked(rig.Parked());
        Assert.Equal(FlightStage.Prepare, rig.Now.Stage.Id);
        Assert.False(Under(rig));
    }

    [Fact]
    public void Every_stage_from_Taxi_out_to_Taxi_in_is_under_way_and_no_other()
    {
        using var rig = new Rig();
        var seen = new Dictionary<FlightStage, HashSet<bool?>>();
        foreach (var signal in Example().Signals())
        {
            if (signal is SimClosed) break;
            rig.Session.Handle(signal);
            rig.Session.Tick(signal.At);
            if (signal is SimSampled && rig.Session.Snapshot(signal.At).Stage.Id is { } stage)
                (seen.TryGetValue(stage, out var values) ? values : seen[stage] = []).Add(rig.Session.OffBlocksUnfinished());
        }
        Assert.Equal(Enum.GetValues<FlightStage>().Order(), seen.Keys.Order());
        // In Prepare a sample may already move, before Taxi out is confirmed: that can't be told yet.
        Assert.DoesNotContain(true, seen[FlightStage.Prepare]);
        Assert.Contains(false, seen[FlightStage.Prepare]);
        foreach (var (stage, values) in seen.Where(s => s.Key != FlightStage.Prepare))
            Assert.Equal((stage, stage is not FlightStage.OnStand ? "True" : "False"), (stage, string.Join(",", values)));
    }

    [Fact]
    public void A_completed_flight_that_is_Done_is_not_under_way()
    {
        using var rig = Stand(Started().Taxi().Climb().Level(60));
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.False(Under(rig));
        Assert.Equal(CommandResult.Ok, rig.Session.Done(rig.Id, At(rig.T)));
        Assert.False(Under(rig));
    }

    [Fact]
    public void A_return_to_stand_is_not_under_way()
    {
        using var rig = Started().Taxi(20);
        Assert.True(Under(rig));
        rig.Run(90, _ => Ground(0, false, lon: -25 + 20e-5));
        Assert.Equal(FlightStage.Prepare, rig.Now.Stage.Id);
        Assert.False(Under(rig));
    }

    [Fact]
    public void A_sim_closed_in_cruise_stays_under_way_after_End_until_the_sim_reconnects()
    {
        using var rig = Started().Taxi().Climb().Level(30).Close();
        Assert.True(Under(rig));
        Answer(rig, resume: false);
        Assert.Null(rig.Now.Flight);
        Assert.True(Under(rig));
        rig.Connect();
        Assert.False(Under(rig));
    }

    [Fact]
    public void After_a_restart_of_wayPoint_the_flight_is_still_under_way_until_it_is_ended()
    {
        using var folder = new TempFolder();
        using (var first = new Rig(folder).Connect().Parked().Taxi().Climb()) first.Session.Shutdown(At(first.T));
        using var rig = new Rig(folder) { T = 1000 };
        Assert.True(Under(rig));
        rig.Connect();
        Assert.True(Under(rig));
        Answer(rig, resume: false);
        Assert.False(Under(rig));
    }

    [Fact]
    public void A_flight_resumed_to_On_stand_is_no_longer_under_way()
    {
        using var rig = Started().Taxi().Climb().Level(30).Close();
        rig.Connect().Level(5);
        Answer(rig, resume: true);
        Assert.True(Under(rig));
        Stand(rig);
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.False(Under(rig));
    }

    [Fact]
    public void A_flight_joined_level_and_low_with_no_named_stage_is_under_way()
    {
        using var rig = new Rig().Connect().Run(60, t => Air(3000, t, 2500));
        Assert.Null(rig.Now.Stage.Id);
        Assert.True(Under(rig));
        rig.Close();
        Assert.True(Under(rig));
        rig.Connect();
        Assert.True(Under(rig));
    }

    [Fact]
    public void A_flight_file_that_is_not_open_cant_tell()
    {
        var store = new ReopeningStore(() => throw new StoreException("store-unavailable", "no"));
        store.TryOpen(T0);
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        Assert.Null(session.OffBlocksUnfinished());
    }

    [Fact]
    public void A_second_flight_under_the_question_that_left_the_blocks_is_under_way_until_it_completes()
    {
        using var rig = Started().Close();
        Assert.False(Under(rig));
        // The first was never held: a flight that only ran its engines, then another one that taxis and flies.
        using var two = EnginesOnParked(Started()).Close().Connect();
        two.Parked().Taxi();
        Assert.Equal(FlightStatus.Interrupted, two.Now.Flight!.Status);
        Assert.True(Under(two));
        two.Climb().Level(30);
        Stand(two);
        Assert.Equal(FlightStatus.Interrupted, two.Now.Flight!.Status);
        Assert.False(Under(two));
    }

    [Fact]
    public void A_link_lost_in_Prepare_with_engines_on_cant_tell_the_taxi_that_follows()
    {
        using var rig = EnginesOnParked(Started());
        rig.Close();
        Assert.False(Under(rig));
        rig.Connect();
        EnginesOnParked(rig);
        rig.Taxi();
        Assert.Null(rig.Now.Stage.Id);
        Assert.Null(Under(rig));
    }

    [Fact]
    public void Prepare_with_a_moving_last_sample_cant_tell_yet()
    {
        using var rig = Started();
        rig.Run(1, _ => Ground(3, true));
        Assert.Equal(FlightStage.Prepare, rig.Now.Stage.Id);
        Assert.Null(Under(rig));
    }

    [Fact]
    public void A_cant_tell_at_the_sim_close_stays_after_End_until_the_sim_reconnects()
    {
        using var rig = new Rig().Connect().Run(10, _ => Ground(0, true));
        Assert.Null(rig.Now.Stage.Id);
        Assert.Null(Under(rig));
        rig.Close();
        Answer(rig, resume: false);
        Assert.Null(Under(rig));
        rig.Connect();
        Assert.False(Under(rig));
    }

    [Fact]
    public void An_interrupted_flight_whose_later_segment_reached_On_stand_blocks_until_it_is_answered()
    {
        using var folder = new TempFolder();
        using (var first = new Rig(folder).Connect().Parked().Taxi().Climb()) first.Session.Shutdown(At(first.T));
        using var rig = new Rig(folder) { T = 200 };
        rig.Connect().Climb(20, 3000);
        Stand(rig);
        Assert.Equal(FlightStatus.Interrupted, rig.Now.Flight!.Status);
        Assert.True(Under(rig));
        Answer(rig, resume: true);
        Assert.False(Under(rig));
    }

    [Fact]
    public void A_dispatched_flight_is_kept_at_the_gate_over_the_sims_end_and_a_restart()
    {
        using var folder = new TempFolder();
        string id;
        using (var first = new Rig(folder))
        {
            Assert.False(first.Connect().Parked().Session.KeptAtGate);
            Dispatch(first);
            id = first.Id;
            EnginesOnParked(first);
            Assert.Equal("stands", first.Now.Flight!.AtGate);
            first.Close();
            first.T += 3600;
            Assert.Equal((id, true, "simGone"), (first.Id, first.Session.KeptAtGate, first.Now.Flight!.AtGate));
            first.Session.Shutdown(At(first.T));
        }
        using var rig = new Rig(folder) { T = 4000 };
        Assert.Equal((id, true), (rig.Id, rig.Session.KeptAtGate));
        Assert.Equal(CommandResult.Ok, rig.Session.StopForTonight(id, At(rig.T)));
        Assert.Null(rig.Now.Flight);
        Assert.Equal(0, rig.Count("flights"));
    }

    private static void Dispatch(Rig rig) => Assert.Equal(CommandResult.Ok, rig.Session.Start(new StartRequest("justFly", "XEXA", "XEXB"), At(rig.T)));

    [Fact]
    public void Once_it_left_the_blocks_it_is_not_at_the_gate_and_cannot_be_stopped_for_tonight()
    {
        using var rig = Started();
        Dispatch(rig);
        rig.Parked().Taxi(20);
        foreach (var closed in new[] { false, true })
        {
            if (closed) rig.Close();
            Assert.Equal((false, (string?)null), (rig.Session.KeptAtGate, rig.Now.Flight!.AtGate));
            Assert.Equal(CommandResult.NotCancellable, rig.Session.StopForTonight(rig.Id, At(rig.T)));
        }
    }

    [Fact]
    public void A_flown_flight_that_is_over_is_not_at_the_gate()
    {
        using var rig = Started();
        Dispatch(rig);
        EnginesOnParked(rig).Close().Connect();
        rig.Parked().Taxi().Climb().Level(30);
        Stand(rig);
        Assert.Equal((FlightStatus.Interrupted, (bool?)false), (rig.Now.Flight!.Status, Under(rig)));
        Assert.False(rig.Session.KeptAtGate);
        Assert.Equal(CommandResult.NotCancellable, rig.Session.StopForTonight(rig.Id, At(rig.T)));
    }

    [Fact]
    public void A_flight_that_may_have_left_the_blocks_is_not_at_the_gate()
    {
        using var rig = Started();
        Dispatch(rig);
        rig.Run(1, _ => Ground(3, true));
        Assert.Equal((FlightStage.Prepare, (bool?)null), (rig.Now.Stage.Id, Under(rig)));
        Assert.False(rig.Session.KeptAtGate);
    }

    [Fact]
    public void Asking_changes_nothing_stored()
    {
        using var rig = Started().Taxi().Climb().Close();
        var before = System.Text.Json.JsonSerializer.Serialize((rig.Now.Flight, rig.Count("stage_changes"), rig.Count("events")),
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        Under(rig);
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize((rig.Now.Flight, rig.Count("stage_changes"), rig.Count("events")),
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true }));
    }
}
