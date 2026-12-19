using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class ToolStartingTests
{
    private const ToolId Sky = ToolId.ActiveSky, Msfs = ToolId.Msfs2024, Pilot = ToolId.VPilot, Pega = ToolId.Pegasus;

    private static readonly IReadOnlyList<StartEntry> All =
        [new("activeSky", "Active Sky", Sky, false), new("msfs2024", "MSFS 2024", Msfs, false), new("vpilot", "vPilot", Pilot, true), new("pegasus", "Pegasus", Pega, true)];

    private static readonly IReadOnlySet<string> NoneBusy = new HashSet<string>();

    private static Func<string, string?> By(Func<ToolId, string?> refusal) => id => Tools.Parse(id) is { } tool ? refusal(tool) : null;

    /// <summary>One run and a world that answers its looks.</summary>
    private sealed class World
    {
        public Dictionary<ToolId, bool?> Running { get; } = new() { [Sky] = false, [Msfs] = false, [Pilot] = false, [Pega] = false };
        public Dictionary<ToolId, string> Refused { get; } = [];
        public HashSet<string> Busy { get; } = [];
        /// <summary>SimConnect takes wayPoint as soon as MSFS runs.</summary>
        public bool Linked { get; set; } = true;
        public List<(ToolId Tool, int At)> Started { get; } = [];
        public ToolStarting Run { get; }
        public int At { get; private set; }

        public World(params ToolId[] unticked)
        {
            foreach (var tool in unticked) Refused[tool] = "unticked";
            Run = new ToolStarting("flight", All, By(Refusal), TimeSpan.Zero, Support.T0);
        }

        private string? Refusal(ToolId tool) => Refused.GetValueOrDefault(tool);

        public ToolId? Turn(int after = 1)
        {
            At += after;
            var start = Run.Step(Running, By(Refusal), Busy, Linked, TimeSpan.FromSeconds(At), Support.T0.AddSeconds(At))?.Tool;
            if (start is { } tool) Started.Add((tool, At));
            return start;
        }

        public World Until(int second)
        {
            while (At < second) Turn();
            return this;
        }

        public string State(ToolId tool) => Run.StateOf(tool)!;
        public string? Why(ToolId tool) => Run.View(null).Tools.Single(t => t.Id == Tools.Id(tool)).Why;
        public StartAsk? Ask(ToolId tool) => Run.Asks().SingleOrDefault(a => a.Tool == tool);
        public string Order => string.Join(" ", Started.Select(s => Tools.Id(s.Tool)));
    }

    /// <summary>Each started program is seen running at the next look.</summary>
    private static World Cooperative(World w, int seconds)
    {
        while (w.At < seconds)
            if (w.Turn() is { } tool) w.Running[tool] = true;
        return w;
    }

    [Fact]
    public void A_held_run_looks_for_nothing_and_asks_nothing_until_released_by_the_settings_of_then()
    {
        var refused = new Dictionary<ToolId, string>();
        var run = new ToolStarting("flight", All, By(t => refused.GetValueOrDefault(t)), TimeSpan.Zero, Support.T0, held: true);
        var down = Tools.Startable.ToDictionary(t => t, _ => (bool?)false);
        Assert.True(run.Held);
        Assert.Empty(run.Look(TimeSpan.FromSeconds(5)));
        Assert.Null(run.Step(down, _ => null, NoneBusy, true, TimeSpan.FromSeconds(100), Support.T0.AddSeconds(100)));
        Assert.Empty(run.Asks());
        // Switched off between Start and the release.
        refused[Sky] = "unticked";
        run.Release(By(t => refused.GetValueOrDefault(t)), TimeSpan.FromSeconds(100), Support.T0.AddSeconds(100));
        Assert.Equal(("left", false), (run.StateOf(Sky), run.Held));
        var first = Enumerable.Range(101, 40)
            .Select(t => run.Step(down, By(x => refused.GetValueOrDefault(x)), NoneBusy, true, TimeSpan.FromSeconds(t), Support.T0.AddSeconds(t))?.Tool)
            .OfType<ToolId>().First();
        Assert.Equal(Msfs, first);
    }

    [Fact]
    public void A_run_held_over_a_restart_stays_held_and_starts_nothing_once_released()
    {
        var run = new ToolStarting("flight", All, _ => null, TimeSpan.Zero, Support.T0, held: true);
        var restored = ToolStarting.Restore("flight", run.Save(), Support.T0.AddSeconds(60));
        Assert.True(restored.Held);
        restored.Release(_ => null, TimeSpan.Zero, Support.T0.AddSeconds(61));
        Assert.False(restored.Live);
        var down = Tools.Startable.ToDictionary(t => t, _ => (bool?)false);
        Assert.Null(restored.Step(down, _ => null, NoneBusy, true, TimeSpan.FromSeconds(200), Support.T0.AddSeconds(200)));
    }

    [Fact]
    public void Programs_start_one_at_a_time_in_order()
    {
        var w = Cooperative(new World(), 20);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.All(Tools.Startable, t => Assert.Equal("running", w.State(t)));
        Assert.False(w.Run.Live);
        Assert.Empty(w.Run.Asks());
    }

    [Fact]
    public void MSFS_waits_for_Active_Skys_process_and_for_30_s_without_it()
    {
        // Active Sky's turn is at Start itself; MSFS goes 30 s after that.
        var w = new World().Until(29);
        Assert.Equal("activeSky", w.Order);
        Assert.Equal("waiting", w.State(Msfs));
        w.Until(30);
        Assert.Equal("activeSky msfs2024", w.Order);
        w.Until(31);
        Assert.Equal(("didntStart", "notSeen"), (w.State(Sky), w.Why(Sky)));
        Assert.Contains("within 30 s", w.Ask(Sky)!.Line);
    }

    [Fact]
    public void What_is_after_MSFS_waits_until_the_sim_is_ready()
    {
        var w = new World { Linked = false };
        w.Turn();
        w.Running[Sky] = true;
        w.Turn();
        Assert.Equal([(Sky, 1), (Msfs, 2)], w.Started);
        w.Running[Msfs] = true;
        // The process runs, but SimConnect does not take wayPoint yet.
        w.Until(700);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.Equal(("waiting", "vPilot"), (w.Run.View(true).Sim!, w.Run.View(true).Next!));
        w.Linked = true;
        Cooperative(w, 705);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.Null(w.Run.View(true).Sim);
        Assert.False(w.Run.Live);
    }

    [Fact]
    public void MSFS_not_ready_in_15_minutes_stops_the_rest_and_Try_again_waits_without_starting_it_again()
    {
        var w = new World { Linked = false };
        w.Turn();
        w.Running[Sky] = true;
        w.Turn();
        w.Running[Msfs] = true;
        w.Until(2 + 899);
        Assert.Equal("waiting", w.Run.View(true).Sim);
        w.Until(2 + 900);
        Assert.Equal(("notReady", "vPilot"), (w.Run.View(true).Sim!, w.Run.View(true).Next!));
        Assert.False(w.Run.Live);
        // Ready after all, but its time is over: only the pilot's word goes on.
        w.Linked = true;
        w.Until(1000);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.True(w.Run.Retry(TimeSpan.FromSeconds(1000)));
        Assert.False(w.Run.Retry(TimeSpan.FromSeconds(1000)));
        Cooperative(w, 1006);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
    }

    [Fact]
    public void MSFS_closed_while_waiting_stops_the_rest_and_Try_again_starts_it_again()
    {
        var w = new World { Linked = false };
        w.Turn();
        w.Running[Sky] = true;
        w.Turn();
        w.Running[Msfs] = true;
        w.Until(60);
        w.Running[Msfs] = false;
        // One look that misses it is not enough.
        w.Until(61);
        Assert.Equal("waiting", w.Run.View(false).Sim);
        w.Until(62);
        Assert.Equal("closed", w.Run.View(false).Sim);
        w.Until(1200);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.True(w.Run.Retry(TimeSpan.FromSeconds(1200)));
        Assert.Equal(Msfs, w.Turn());
        w.Running[Msfs] = true;
        w.Linked = true;
        Cooperative(w, 1210);
        Assert.Equal("activeSky msfs2024 msfs2024 vpilot pegasus", w.Order);
    }

    [Fact]
    public void MSFS_closed_between_two_programs_after_it_stops_the_second()
    {
        var w = new World();
        w.Running[Sky] = w.Running[Msfs] = true;
        Assert.Equal(Pilot, w.Turn());
        (w.Running[Msfs], w.Linked) = (false, false);
        w.Until(400);
        Assert.Equal("vpilot", w.Order);
        Assert.Equal(("closed", "Pegasus"), (w.Run.View(false).Sim!, w.Run.View(false).Next!));
    }

    [Fact]
    public void While_the_pilot_is_to_start_MSFS_there_is_no_limit()
    {
        var w = new World(Msfs);
        w.Until(4000);
        Assert.Equal(("activeSky", "waiting"), (w.Order, w.Run.View(false).Sim!));
        w.Running[Msfs] = true;
        Cooperative(w, 4010);
        Assert.Equal("activeSky vpilot pegasus", w.Order);
    }

    [Fact]
    public void The_pilots_apps_start_in_their_place_in_the_one_order()
    {
        var entries = new StartEntry[] { new("one", "One", null, false), All[1], new("two", "Two", null, true), new("three", "Three", null, true) };
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var running = new Dictionary<ToolId, bool?> { [Msfs] = false };
        string? Turn(int at) => run.Step(running, _ => null, NoneBusy, true, TimeSpan.FromSeconds(at), T0)?.Id;
        Assert.Equal("one", Turn(1));
        // Not answered yet: MSFS waits for it.
        Assert.Null(Turn(2));
        run.Answered("one", WayPoint.Core.Apps.AppStartResult.AlreadyRunning, T0);
        Assert.Equal("msfs2024", Turn(3));
        Assert.Null(Turn(4));
        running[Msfs] = true;
        Assert.Equal("two", Turn(5));
        run.Answered("two", WayPoint.Core.Apps.AppStartResult.Missing, T0);
        Assert.Equal("three", Turn(6));
        run.Answered("three", WayPoint.Core.Apps.AppStartResult.Started, T0);
        Assert.Equal("wasRunning running didntStart running", string.Join(" ", run.View(true).Tools.Select(t => t.State)));
        // What became of an app is told by a notice, never by an ask.
        Assert.Empty(run.Asks());
        Assert.False(run.Live);
    }

    [Fact]
    public void Apps_read_back_from_the_file_are_never_started()
    {
        var entries = new StartEntry[] { new("one", "One", null, false), new("two", "Two", null, false) };
        foreach (var held in new[] { true, false })
        {
            var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0, held);
            var restored = ToolStarting.Restore("flight", run.Save(), T0);
            restored.Release(_ => null, TimeSpan.Zero, T0);
            Assert.Equal(["One", "Two"], restored.View(null).Tools.Select(t => t.Name));
            Assert.All(restored.View(null).Tools, t => Assert.Equal(("left", "stopped"), (t.State, t.Why)));
            Assert.Null(restored.Step(new Dictionary<ToolId, bool?>(), _ => null, NoneBusy, true, TimeSpan.FromHours(1), T0));
        }
    }

    [Theory]
    [InlineData(StartResult.NeedsAdmin, "didntStart", "needsAdmin")]
    [InlineData(StartResult.NoFile, "didntStart", "noFile")]
    [InlineData(StartResult.Refused, "didntStart", "refused")]
    [InlineData(StartResult.CantTell, "cantTell", null)]
    public void A_failure_at_any_place_lets_the_rest_go_on(StartResult result, string state, string? why)
    {
        foreach (var failing in Tools.Startable)
        {
            var w = new World();
            while (w.At < 400)
                if (w.Turn() is { } tool)
                {
                    if (tool == failing) w.Run.Answered(tool, result, T0);
                    else w.Running[tool] = true;
                }
            Assert.Equal((state, why), (w.State(failing), w.Why(failing)));
            // Without MSFS what comes after it waits: the pilot starts the sim.
            Assert.Equal(failing == Msfs ? "activeSky msfs2024" : "activeSky msfs2024 vpilot pegasus", w.Order);
            Assert.All(Tools.Startable.Where(t => t != failing), t => Assert.Equal(failing == Msfs && t != Sky ? "waiting" : "running", w.State(t)));
            Assert.Null(w.Ask(failing)!.Closed);
        }
    }

    [Fact]
    public void An_unticked_program_is_never_started_and_holds_the_next_no_longer_than_its_wait()
    {
        var w = Cooperative(new World(Sky), 29);
        Assert.Equal(("left", "unticked", ""), (w.State(Sky), w.Why(Sky)!, w.Order));
        Cooperative(w, 40);
        Assert.Equal("msfs2024 vpilot pegasus", w.Order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Skip_or_Done_releases_the_next(bool done)
    {
        var w = new World(Sky);
        w.Turn();
        Assert.Equal(CommandResult.Ok, done ? w.Run.Done(Sky, T0) : w.Run.Skip(Sky, T0));
        Assert.Equal(Msfs, w.Turn());
        Assert.Equal(done ? "done" : "skipped", w.Ask(Sky)!.Closed);
        Assert.Equal(CommandResult.AskClosed, w.Run.Skip(Sky, T0));
        Assert.Equal(CommandResult.NoAsk, w.Run.Skip(Msfs, T0));
    }

    [Fact]
    public void A_program_that_runs_already_or_is_started_by_hand_is_not_started()
    {
        var w = new World();
        w.Running[Sky] = true;
        Assert.Equal(Msfs, w.Turn());
        Assert.Equal("wasRunning", w.State(Sky));
        w.Running[Msfs] = true;
        // Seen before its turn: the pilot started it while it waited.
        w.Running[Pilot] = true;
        w.Turn();
        Cooperative(w, 30);
        Assert.Equal("msfs2024 pegasus", w.Order);
        Assert.Equal("wasRunning", w.State(Pilot));
    }

    [Fact]
    public void Cant_tell_starts_nothing_and_a_later_not_running_still_starts_nothing()
    {
        var w = new World();
        w.Running[Sky] = null;
        w.Turn();
        Assert.Equal("cantTell", w.State(Sky));
        Assert.Contains("can't tell if it is running", w.Ask(Sky)!.Line);
        w.Running[Sky] = false;
        w.Until(100);
        Assert.DoesNotContain(w.Started, s => s.Tool == Sky);
    }

    [Fact]
    public void A_busy_program_is_neither_started_nor_taken_for_running()
    {
        var w = new World();
        w.Running[Sky] = true;
        w.Busy.Add("activeSky");
        w.Turn();
        Assert.Equal("waiting", w.State(Sky));
        w.Busy.Clear();
        w.Running[Sky] = false;
        Assert.Equal(Sky, w.Turn());
    }

    [Fact]
    public void A_switch_turned_off_mid_run_stops_what_has_not_started()
    {
        var w = new World();
        w.Turn();
        foreach (var tool in Tools.Startable) w.Refused[tool] = "off";
        w.Until(400);
        Assert.Equal("activeSky", w.Order);
        Assert.Equal(("left", "off"), (w.State(Msfs), w.Why(Msfs)));
        Assert.Equal(("left", "off"), (w.State(Pega), w.Why(Pega)));
    }

    [Fact]
    public void With_everything_off_all_asks_come_together_and_the_run_is_never_live()
    {
        var w = new World(Sky, Msfs, Pilot, Pega);
        Assert.False(w.Run.Live);
        // Not before the programs have been looked for, so none flashes up for one that runs.
        Assert.Empty(w.Run.Asks());
        Assert.Equal(Tools.Startable, w.Run.Look(TimeSpan.Zero));
        w.Turn();
        Assert.Equal(4, w.Run.Asks().Count);
    }

    [Fact]
    public void An_ask_clears_by_itself_with_its_fact_when_the_program_appears()
    {
        var w = new World().Until(31);
        Assert.Null(w.Ask(Sky)!.Closed);
        w.Running[Sky] = true;
        w.Turn();
        Assert.Equal(("seen", "Active Sky is running", "running"), (w.Ask(Sky)!.Closed!, w.Ask(Sky)!.Fact!, w.State(Sky)));
    }

    [Fact]
    public void Looks_are_each_second_while_it_works_and_each_5_s_while_only_asks_are_open()
    {
        var w = new World(Msfs, Pilot, Pega);
        Assert.NotEmpty(w.Run.Look(TimeSpan.FromSeconds(1)));
        Assert.NotEmpty(w.Run.Look(TimeSpan.FromSeconds(2)));
        w.Running[Sky] = true;
        w.Turn(2);
        Assert.False(w.Run.Live);
        Assert.Empty(w.Run.Look(TimeSpan.FromSeconds(4)));
        Assert.Equal([Msfs, Pilot, Pega], w.Run.Look(TimeSpan.FromSeconds(7)));
        foreach (var tool in new[] { Msfs, Pilot, Pega }) w.Run.Skip(tool, T0);
        Assert.Empty(w.Run.Look(TimeSpan.FromSeconds(60)));
    }

    [Fact]
    public void Stopped_or_restored_it_starts_nothing_more()
    {
        var w = new World();
        w.Turn();
        var restored = ToolStarting.Restore("flight", w.Run.Save(), T0);
        Assert.False(restored.Live);
        Assert.Equal(("didntStart", "left"), (restored.StateOf(Sky)!, restored.StateOf(Msfs)!));
        Assert.Null(restored.Step(new Dictionary<ToolId, bool?> { [Msfs] = false }, _ => null, NoneBusy, true, TimeSpan.FromHours(1), T0));
        Assert.All(restored.Asks(), a => Assert.Equal(Msfs, a.Tool));
        w.Run.Stop(T0);
        w.Until(400);
        Assert.Equal("activeSky", w.Order);
        Assert.Contains("interrupted first", w.Ask(Msfs)!.Line);
    }

    [Fact]
    public void An_unknown_stored_state_reads_as_left_stopped()
    {
        var restored = ToolStarting.Restore("flight",
            new([new("activeSky", "levitating", null, null, T0, null, null, null), new("gsx", "waiting", null, null, T0, null, null, null)]), T0);
        var tool = Assert.Single(restored.View(null).Tools);
        Assert.Equal(("activeSky", "left", "stopped"), (tool.Id, tool.State, tool.Why));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void The_run_speaks_for_the_sim_until_one_it_saw_run_is_known_to_be_gone(bool? now, bool covers)
    {
        var w = Cooperative(new World(), 10);
        Assert.Equal(covers, w.Run.View(now).CoversSim);
    }

    [Fact]
    public void Waiting_starting_and_asked_about_all_cover_the_sim()
    {
        var w = new World();
        Assert.True(w.Run.View(false).CoversSim);
        w.Until(400);
        Assert.True(w.Run.View(false).CoversSim);
    }
}
