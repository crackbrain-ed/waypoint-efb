using WayPoint.Core.Apps;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class ToolStartingTests
{
    private const string Sky = ProgramId.ActiveSky, Msfs = ProgramId.Msfs2024, Pilot = ProgramId.VPilot, Pega = ProgramId.Pegasus;

    private static readonly IReadOnlyList<StartEntry> All =
        [new("activeSky", "Active Sky", Sky, false), new("msfs2024", "MSFS 2024", Msfs, false), new("vpilot", "vPilot", Pilot, true), new("pegasus", "Pegasus", Pega, true)];

    private static readonly IReadOnlySet<string> NoneBusy = new HashSet<string>();

    private static Func<string, string?> By(Func<string, string?> refusal) => id => Support.Programs.Has(id) ? refusal(id) : null;

    /// <summary>The programs while the plugin of vPilot is missing.</summary>
    private static readonly ProgramList Less =
        new(Support.Programs.All.Where(id => id is not (Msfs or Pilot)).Select(id => Support.Programs.Find(id)!));

    [Fact]
    public void A_stored_run_keeps_the_mark_of_a_program_whose_plugin_is_missing()
    {
        var w = new World();
        w.Until(5);
        var stored = w.Run.Save();
        Assert.Equal([Sky, Msfs, Pilot, Pega], stored.Tools.Select(t => t.Tool));

        var less = ToolStarting.Restore(Less, "flight", stored, T0.AddSeconds(10));
        Assert.Null(less.StateOf(Pilot));
        Assert.DoesNotContain(less.View().Tools, t => t.Id == Pilot);
        var kept = less.Save();
        Assert.Equal([Sky, Msfs, Pilot, Pega], kept.Tools.Select(t => t.Tool));
        Assert.Equal(stored.Tools[2], kept.Tools[2]);
        // What it had started is looked for first; it does not run.
        less.Step(new Dictionary<string, bool?> { [Sky] = false, [Msfs] = false, [Pega] = false }, _ => null, NoneBusy, false, TimeSpan.FromSeconds(12), T0.AddSeconds(12));
        // "Start the rest" makes a run of its own: the mark goes along.
        var rest = less.Rest(All.Where(e => e.Id != Pilot).ToList(), _ => null, TimeSpan.FromSeconds(20), T0.AddSeconds(20));
        Assert.Equal(stored.Tools[2], rest!.Save().Tools[2]);

        var back = ToolStarting.Restore(Support.Programs, "flight", kept, T0.AddSeconds(30));
        Assert.Equal("left", back.StateOf(Pilot));
    }

    /// <summary>What was tried counts, also while its plugin is missing: the run does not begin again by itself.</summary>
    [Fact]
    public void A_run_that_had_started_only_the_missing_program_stays_stopped()
    {
        WayPoint.Core.Recording.StartMark Mark(string id, string state, DateTimeOffset? tried) => new(id, state, null, tried, T0, null, null, null, AfterSim: true);
        var run = new WayPoint.Core.Recording.StartRun([Mark(Pilot, "running", T0), Mark(Pega, "waiting", null)]);
        Assert.False(ToolStarting.Restore(Less, "flight", run, T0).Held);
        Assert.True(ToolStarting.Restore(Less, "flight", run with { Tools = [Mark(Pilot, "waiting", null), Mark(Pega, "waiting", null)] }, T0).Held);
    }

    /// <summary>One run and a world that answers its looks.</summary>
    private sealed class World
    {
        public Dictionary<string, bool?> Running { get; } = new() { [Sky] = false, [Msfs] = false, [Pilot] = false, [Pega] = false };
        public Dictionary<string, string> Refused { get; } = [];
        public HashSet<string> Busy { get; } = [];
        /// <summary>SimConnect takes wayPoint as soon as MSFS runs.</summary>
        public bool Linked { get; set; } = true;
        public List<(string Tool, int At)> Started { get; } = [];
        /// <summary>Those of them the pilot's press brought.</summary>
        public List<string> Pressed { get; } = [];
        public ToolStarting Run { get; set; }
        public int At { get; private set; }

        public World(params string[] unticked)
        {
            foreach (var tool in unticked) Refused[tool] = "unticked";
            Run = new ToolStarting("flight", All, By(Refusal), TimeSpan.Zero, Support.T0);
        }

        public string? Refusal(string tool) => Refused.GetValueOrDefault(tool);

        public string? Turn(int after = 1)
        {
            At += after;
            var start = Run.Step(Running, By(Refusal), Busy, Linked, TimeSpan.FromSeconds(At), Support.T0.AddSeconds(At));
            if (start is { Tool: { } tool }) Started.Add((tool, At));
            if (start is { Tool: { } its, Pressed: true }) Pressed.Add(its);
            return start?.Tool;
        }

        /// <summary>wayPoint closed and opened; the programs are as they were.</summary>
        public World Restart(bool carryOn = true)
        {
            At++;
            Run = ToolStarting.Restore(Support.Programs, "flight", Run.Save(), Support.T0.AddSeconds(At), carryOn);
            Busy.Clear();
            return this;
        }

        public bool Rest(IReadOnlyList<StartEntry>? now = null)
        {
            if (Run.Rest(now ?? All, By(Refusal), TimeSpan.FromSeconds(At), Support.T0.AddSeconds(At)) is not { } next) return false;
            Run = next;
            return true;
        }

        /// <summary>The view by the settings of now: running of how many, what is missing, and whether it can be started.</summary>
        public string Count => Run.View(By(Refusal)) is var v ? $"{v.Up}/{v.Of} [{string.Join(" ", v.Missing)}] {(v.CanRest ? "rest" : "-")}" : "";

        public World Until(int second)
        {
            while (At < second) Turn();
            return this;
        }

        public string State(string tool) => Run.StateOf(tool)!;
        public string? Why(string tool) => Run.View().Tools.Single(t => t.Id == tool).Why;
        public StartAsk? Ask(string tool) => Run.Asks().SingleOrDefault(a => a.Tool == tool);
        public string Order => string.Join(" ", Started.Select(s => s.Tool));
    }

    /// <summary>Each started program is seen running at the next look.</summary>
    private static World Cooperative(World w, int seconds)
    {
        while (w.At < seconds)
            if (w.Turn() is { } tool) w.Running[tool] = true;
        return w;
    }

    [Theory]
    [InlineData(false, new[] { Sky, Msfs, Pilot, Pega }, new[] { Sky })]
    [InlineData(true, new[] { Sky, Pilot, Pega }, new[] { Sky, Pilot, Pega })]
    public void A_press_counts_for_what_starts_at_once_and_not_for_what_has_to_wait_for_MSFS(bool simReady, string[] started, string[] pressed)
    {
        var w = new World { Linked = simReady };
        w.Running[Msfs] = simReady;
        w.Until(1).Restart().Turn();
        w.Started.Clear();
        Assert.True(w.Rest());
        Cooperative(w, w.At + 20);
        w.Linked = true;
        Cooperative(w, w.At + 20);
        Assert.Equal(started, w.Started.Select(s => s.Tool));
        Assert.Equal(pressed, w.Pressed);
        // Used up: nothing that starts later has it.
        Assert.False(w.Run.Pressed);
    }

    [Fact]
    public void A_held_run_looks_for_nothing_and_asks_nothing_until_released_by_the_settings_of_then()
    {
        var refused = new Dictionary<string, string>();
        var run = new ToolStarting("flight", All, By(t => refused.GetValueOrDefault(t)), TimeSpan.Zero, Support.T0, held: true);
        var down = Support.Programs.Startable.ToDictionary(t => t, _ => (bool?)false);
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
            .OfType<string>().First();
        Assert.Equal(Msfs, first);
    }

    [Fact]
    public void A_run_held_over_a_restart_takes_the_settings_of_now_and_starts_all_in_order_once_released()
    {
        var w = new World { Run = new ToolStarting("flight", All.Take(2).ToList(), _ => null, TimeSpan.Zero, T0, held: true) };
        w.Restart();
        Assert.True(w.Run.Held);
        Assert.Null(w.Turn());
        Assert.True(w.Run.Relist(All, T0));
        w.Run.Release(_ => null, TimeSpan.FromSeconds(w.At), T0);
        Cooperative(w, 30);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.Empty(w.Run.Asks());
    }

    [Fact]
    public void A_run_let_go_with_no_attempt_written_is_held_again_after_a_restart()
    {
        // One switched off and one not found were judged already: nothing was started all the same.
        var w = new World(Pilot);
        w.Refused[Pega] = "noFile";
        w.Run = new("flight", All, By(w.Refusal), TimeSpan.Zero, T0);
        w.Restart();
        Assert.True(w.Run.Held);
        Assert.All(w.Run.Save().Tools, t => Assert.Equal("waiting", t.State));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_interrupted_flights_run_is_stopped_at_the_restart(bool held)
    {
        var w = new World { Run = new ToolStarting("flight", All, _ => null, TimeSpan.Zero, T0, held) };
        w.Restart(carryOn: false);
        Assert.Equal((false, false), (w.Run.Held, w.Run.Live));
        w.Run.Release(_ => null, TimeSpan.Zero, T0);
        w.Until(400);
        Assert.Empty(w.Started);
    }

    [Fact]
    public void Stopped_while_starting_one_press_starts_the_rest_in_order()
    {
        var w = new World();
        w.Turn();
        w.Running[Sky] = true;
        Assert.Equal(Msfs, w.Turn());
        w.Restart();
        // What ran is looked for before it counts, and until then nothing is said to be missing.
        Assert.Equal("0/4 [] -", w.Count);
        w.Until(60);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.Equal("1/4 [msfs2024 vpilot pegasus] rest", w.Count);
        Assert.Equal("Still to start: MSFS 2024, vPilot and Pegasus. wayPoint closed before it was done.", w.Run.RestAsk(_ => null)!.Value.Line);
        Assert.True(w.Rest());
        Assert.False(w.Rest());
        Assert.Null(w.Run.RestAsk(_ => null));
        Cooperative(w, 80);
        Assert.Equal("activeSky msfs2024 msfs2024 vpilot pegasus", w.Order);
        Assert.Equal(("4/4 [] -", false), (w.Count, w.Rest()));
    }

    [Fact]
    public void What_ran_before_the_PC_restarted_is_missing_after_one_look()
    {
        var w = Cooperative(new World(), 20);
        foreach (var tool in Support.Programs.Startable) w.Running[tool] = false;
        w.Running[Pega] = null;
        w.Restart();
        Assert.Equal(Support.Programs.Startable, w.Run.Look(TimeSpan.FromSeconds(w.At)));
        w.Turn();
        Assert.Equal("0/4 [activeSky msfs2024 vpilot pegasus] rest", w.Count);
        Assert.Equal(("left", "gone", "cantTell"), (w.State(Sky), w.Why(Sky)!, w.State(Pega)));
        // The word "gone" is read back as it is, and nothing of it starts by itself.
        w.Restart().Until(100);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.True(w.Rest());
        Cooperative(w, 200);
        // It still can't be told whether Pegasus runs: looked at again, and never started on a guess.
        Assert.Equal("activeSky msfs2024 vpilot pegasus activeSky msfs2024 vpilot", w.Order);
        Assert.Equal("3/4 [pegasus] rest", w.Count);
    }

    [Fact]
    public void The_pilots_apps_are_looked_for_by_their_path_after_a_restart()
    {
        var entries = new StartEntry[] { new("one", "One", null, false), new("two", "Two", null, false), new("three", "Three", null, false) };
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var none = new Dictionary<string, bool?>();
        foreach (var e in entries)
        {
            run.Step(none, _ => null, NoneBusy, true, TimeSpan.FromSeconds(1), T0);
            // Found running by its path, the second can be told to be gone.
            run.Answered(e.Id, e.Id == "two" ? WayPoint.Core.Apps.AppStartResult.AlreadyRunning : WayPoint.Core.Apps.AppStartResult.Started, T0);
        }
        var back = ToolStarting.Restore(Support.Programs, "flight", run.Save(), T0);
        Assert.Equal(["one", "two", "three"], back.LookApps(TimeSpan.Zero));
        back.Step(none, _ => null, NoneBusy, true, TimeSpan.FromSeconds(1), T0, new Dictionary<string, bool?> { ["one"] = true, ["two"] = false, ["three"] = null });
        // What is missing is looked for again, at a slower pace, and one opened by hand counts.
        Assert.Empty(back.LookApps(TimeSpan.FromSeconds(3)));
        Assert.Equal(["two", "three"], back.LookApps(TimeSpan.FromSeconds(5)));
        Assert.Equal(["running", "left", "cantTell"], back.View().Tools.Select(t => t.State));
        Assert.Equal((1, 3), (back.View().Up, back.View().Of));
        var rest = back.Rest(entries, _ => null, TimeSpan.FromSeconds(2), T0)!;
        Assert.Equal("two", rest.Step(none, _ => null, NoneBusy, true, TimeSpan.FromSeconds(3), T0)!.Id);
    }

    [Fact]
    public void Start_the_rest_leaves_what_runs_what_the_pilot_closed_and_what_is_switched_off()
    {
        var w = new World();
        w.Run = new("flight", All, By(w.Refusal), TimeSpan.Zero, T0);
        w.Turn();
        w.Restart().Turn();
        Assert.Equal(CommandResult.Ok, w.Run.Skip(Sky, T0));
        w.Refused[Pilot] = "unticked";
        Assert.Equal("0/2 [msfs2024 pegasus] rest", w.Count);
        Assert.DoesNotContain(w.Run.Asks(By(w.Refusal)), a => a.Tool == Pilot);
        w.Running[Msfs] = true;
        Assert.True(w.Rest());
        Cooperative(w, 100);
        Assert.Equal("activeSky pegasus", w.Order);
        Assert.Equal(("wasRunning", "2/2 [] -"), (w.State(Msfs), w.Count));
        Assert.Equal((1, 1), (w.Run.View(By(w.Refusal)).Closed, w.Run.View(By(w.Refusal)).LeftOut));
    }

    [Theory]
    [InlineData(StartResult.Refused, true)]
    [InlineData(StartResult.CantTell, true)]
    [InlineData(StartResult.NeedsAdmin, false)]
    public void A_failed_program_is_tried_again_only_where_that_may_help(StartResult result, bool again)
    {
        var w = new World();
        w.Turn();
        w.Run.Answered(Sky, result, T0);
        // Not while the run is at work.
        Assert.False(w.Rest());
        Cooperative(w, 60);
        Assert.Equal($"3/4 [activeSky] {(again ? "rest" : "-")}", w.Count);
        var (_, line, can, _) = w.Run.RestAsk(_ => null)!.Value;
        Assert.Equal(again, can);
        if (!again) Assert.Equal("It asks for administrator rights, which wayPoint never gives. Start it yourself.", line);
        Assert.Equal(again, w.Rest());
        Cooperative(w, 100);
        Assert.Equal(again ? 2 : 1, w.Started.Count(s => s.Tool == Sky));
    }

    [Fact]
    public void One_that_needs_administrator_rights_keeps_its_words_beside_the_rest()
    {
        var w = new World();
        w.Turn();
        w.Run.Answered(Sky, StartResult.NeedsAdmin, T0);
        Cooperative(w, 50);
        w.Restart();
        w.Running[Pega] = false;
        w.Turn();
        Assert.Equal("Still to start: Pegasus. It ran before and is not running now. Active Sky: It asks for administrator rights, which wayPoint never gives.",
            w.Run.RestAsk(_ => null)!.Value.Line);
        Assert.True(w.Rest());
        Cooperative(w, 60);
        Assert.Equal("activeSky msfs2024 vpilot pegasus pegasus", w.Order);
    }

    [Fact]
    public void Not_found_holds_the_press_back_until_it_is_found()
    {
        var w = new World(Pilot);
        w.Refused[Pilot] = "noFile";
        w.Run = new("flight", All, By(w.Refusal), TimeSpan.Zero, T0);
        Cooperative(w, 100);
        Assert.Equal("3/4 [vpilot] -", w.Count);
        w.Refused.Clear();
        Assert.Equal("Still to start: vPilot.", w.Run.RestAsk(_ => null)!.Value.Line);
        Assert.True(w.Rest());
        Cooperative(w, 110);
        Assert.EndsWith("vpilot", w.Order);
    }

    [Theory]
    [InlineData("done")]
    [InlineData("skipped")]
    public void One_answer_closes_all_that_is_missing(string how)
    {
        var w = new World { Linked = false };
        Cooperative(w, 5);
        w.Running[Msfs] = false;
        w.Until(10);
        Assert.Equal("1/4 [msfs2024 vpilot pegasus] rest", w.Count);
        Assert.Equal(CommandResult.Ok, w.Run.CloseRest(how, _ => null, T0));
        Assert.Equal(CommandResult.NoAsk, w.Run.CloseRest(how, _ => null, T0));
        Assert.Equal(("1/1 [] -", null, 3), (w.Count, w.Run.View().Sim, w.Run.View().Closed));
        w.Until(300);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.Null(w.Run.RestAsk(_ => null));
    }

    [Fact]
    public void MSFS_closed_after_the_run_is_missing_after_two_polls()
    {
        var w = Cooperative(new World(), 20);
        Assert.False(w.Run.SimPolled(false, T0));
        Assert.Equal("4/4 [] -", w.Count);
        Assert.True(w.Run.SimPolled(false, T0));
        Assert.Equal("3/4 [msfs2024] rest", w.Count);
    }

    [Fact]
    public void Start_the_rest_takes_the_flow_of_now()
    {
        var w = new World { Run = new("flight", All.Take(3).ToList(), _ => null, TimeSpan.Zero, T0) };
        w.Turn();
        w.Restart().Turn();
        Assert.True(w.Rest([All[0], All[1], All[3]]));
        Cooperative(w, 20);
        Assert.Equal("activeSky activeSky msfs2024 pegasus", w.Order);
    }

    [Fact]
    public void Programs_start_one_at_a_time_in_order()
    {
        var w = Cooperative(new World(), 20);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.All(Support.Programs.Startable, t => Assert.Equal("running", w.State(t)));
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
        Assert.Equal("wayPoint started it but can't see it. Start it if it has no window.", w.Ask(Sky)!.Line);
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
        Assert.Equal(("waiting", "vPilot"), (w.Run.View().Sim!, w.Run.View().Next!));
        w.Linked = true;
        Cooperative(w, 705);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
        Assert.Null(w.Run.View().Sim);
        Assert.False(w.Run.Live);
    }

    [Fact]
    public void MSFS_not_ready_in_15_minutes_stops_the_rest_and_Start_the_rest_waits_without_starting_it_again()
    {
        var w = new World { Linked = false };
        w.Turn();
        w.Running[Sky] = true;
        w.Turn();
        w.Running[Msfs] = true;
        w.Until(2 + 899);
        Assert.Equal("waiting", w.Run.View().Sim);
        w.Until(2 + 900);
        Assert.Equal(("notReady", "vPilot"), (w.Run.View().Sim!, w.Run.View().Next!));
        Assert.False(w.Run.Live);
        // Ready after all, but its time is over: only the pilot's word goes on.
        w.Linked = true;
        w.Until(1000);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.True(w.Rest());
        Assert.False(w.Rest());
        Cooperative(w, 1006);
        Assert.Equal("activeSky msfs2024 vpilot pegasus", w.Order);
    }

    [Fact]
    public void MSFS_closed_while_waiting_stops_the_rest_and_Start_the_rest_starts_it_again()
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
        Assert.Equal("waiting", w.Run.View().Sim);
        w.Until(62);
        Assert.Equal("closed", w.Run.View().Sim);
        w.Until(1200);
        Assert.Equal("activeSky msfs2024", w.Order);
        Assert.True(w.Rest());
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
        Assert.Equal(("closed", "Pegasus"), (w.Run.View().Sim!, w.Run.View().Next!));
    }

    [Fact]
    public void While_the_pilot_is_to_start_MSFS_there_is_no_limit()
    {
        var w = new World(Msfs);
        w.Until(4000);
        Assert.Equal(("activeSky", "waiting"), (w.Order, w.Run.View().Sim!));
        w.Running[Msfs] = true;
        Cooperative(w, 4010);
        Assert.Equal("activeSky vpilot pegasus", w.Order);
    }

    [Fact]
    public void The_pilots_apps_start_in_their_place_in_the_one_order()
    {
        var entries = new StartEntry[] { new("one", "One", null, false), All[1], new("two", "Two", null, true), new("three", "Three", null, true) };
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var running = new Dictionary<string, bool?> { [Msfs] = false };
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
        Assert.Equal("wasRunning running didntStart running", string.Join(" ", run.View().Tools.Select(t => t.State)));
        // What became of an app is told by a notice, never by an ask.
        Assert.Empty(run.Asks());
        Assert.False(run.Live);
    }

    [Fact]
    public void Apps_read_back_from_a_run_at_work_are_not_started_by_themselves()
    {
        var entries = new StartEntry[] { new("one", "One", null, false), new("two", "Two", null, false) };
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        Assert.Equal("one", run.Step(new Dictionary<string, bool?>(), _ => null, NoneBusy, true, TimeSpan.Zero, T0)!.Id);
        var restored = ToolStarting.Restore(Support.Programs, "flight", run.Save(), T0);
        restored.Release(_ => null, TimeSpan.Zero, T0);
        Assert.Equal(["One", "Two"], restored.View().Tools.Select(t => t.Name));
        Assert.Equal([("didntStart", "stopped"), ("left", "stopped")], restored.View().Tools.Select(t => (t.State, t.Why!)));
        Assert.Null(restored.Step(new Dictionary<string, bool?>(), _ => null, NoneBusy, true, TimeSpan.FromHours(1), T0));
    }

    [Theory]
    [InlineData(StartResult.NeedsAdmin, "didntStart", "needsAdmin")]
    [InlineData(StartResult.NoFile, "didntStart", "noFile")]
    [InlineData(StartResult.Refused, "didntStart", "refused")]
    [InlineData(StartResult.CantTell, "cantTell", null)]
    public void A_failure_at_any_place_lets_the_rest_go_on(StartResult result, string state, string? why)
    {
        foreach (var failing in Support.Programs.Startable)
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
            Assert.All(Support.Programs.Startable.Where(t => t != failing), t => Assert.Equal(failing == Msfs && t != Sky ? "waiting" : "running", w.State(t)));
            Assert.Null(w.Ask(failing)!.Closed);
        }
    }

    [Fact]
    public void A_program_switched_off_is_not_started_not_asked_for_and_holds_nothing_up()
    {
        var w = Cooperative(new World(Sky), 10);
        Assert.Equal(("left", "unticked", "msfs2024 vpilot pegasus"), (w.State(Sky), w.Why(Sky)!, w.Order));
        Assert.Empty(w.Run.Asks(By(w.Refusal)));
        Assert.Null(w.Run.RestAsk(By(w.Refusal)));
        Assert.Equal(("3/3 [] -", 1), (w.Count, w.Run.View(By(w.Refusal)).LeftOut));
        // Switched on since: now it is missing.
        w.Refused.Clear();
        Assert.Equal("3/4 [activeSky] rest", w.Count);
        Assert.Equal("Still to start: Active Sky.", w.Run.RestAsk(_ => null)!.Value.Line);
    }

    [Fact]
    public void With_MSFS_switched_off_the_run_leaves_the_sim_to_the_page()
    {
        var w = new World(Msfs);
        w.Turn();
        Assert.False(w.Run.View(By(w.Refusal)).CoversSim);
        w.Running[Msfs] = true;
        w.Turn();
        Assert.True(w.Run.View(By(w.Refusal)).CoversSim);
    }

    [Fact]
    public void What_closed_with_MSFS_no_longer_counts()
    {
        var w = Cooperative(new World(), 20);
        for (var i = 0; i < 2; i++) w.Run.SimPolled(false, T0);
        w.Running[Msfs] = false;
        Assert.Equal(Support.Programs.Startable, w.Run.Look(TimeSpan.FromSeconds(w.At)));
        w.Turn();
        Assert.Equal("3/4 [msfs2024] rest", w.Count);
        // "Close my tools" has closed them since.
        w.Running[Pilot] = w.Running[Pega] = false;
        w.Turn();
        Assert.Equal("1/4 [msfs2024 vpilot pegasus] rest", w.Count);
        Assert.True(w.Rest());
        Cooperative(w, 60);
        Assert.Equal(("activeSky msfs2024 vpilot pegasus msfs2024 vpilot pegasus", "4/4 [] -"), (w.Order, w.Count));
    }

    [Fact]
    public void Start_the_rest_looks_again_for_what_ran_and_starts_what_is_gone()
    {
        var w = Failed(Pega, StartResult.Refused);
        // MSFS crashed and vPilot closed, and nothing has noticed yet.
        w.Running[Msfs] = w.Running[Pilot] = false;
        Assert.Equal("3/4 [pegasus] rest", w.Count);
        Assert.True(w.Rest());
        Assert.Equal("0/4 [] -", w.Count);
        Cooperative(w, 100);
        // The others wait for MSFS, so it is started too; vPilot was not named in the ask, and is now.
        Assert.Equal(("activeSky msfs2024 vpilot pegasus msfs2024 pegasus", "3/4 [vpilot] rest"), (w.Order, w.Count));
        Assert.Equal("Still to start: vPilot. It ran before and is not running now.", w.Run.RestAsk(_ => null)!.Value.Line);
        Assert.True(w.Rest());
        Cooperative(w, 120);
        Assert.EndsWith("pegasus vpilot", w.Order);
    }

    [Fact]
    public void A_launcher_that_ended_is_not_told_to_be_gone()
    {
        StartEntry[] entries = [One, Two, All[1]];
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var sim = new Dictionary<string, bool?> { [Msfs] = true };
        string? Turn(int at, params (string Id, bool? Runs)[] seen) =>
            run.Step(sim, _ => null, NoneBusy, true, TimeSpan.FromSeconds(at), T0, seen.ToDictionary(s => s.Id, s => s.Runs))?.Id;
        foreach (var app in new[] { "one", "two" })
        {
            Assert.Equal(app, Turn(1));
            run.Answered(app, WayPoint.Core.Apps.AppStartResult.Started, T0);
        }
        // One is never seen under its path, Two is; it is looked for a few times only.
        Turn(2, ("one", false), ("two", true));
        var looks = 1;
        for (var at = 10; at < 100; at += 5)
            if (run.LookApps(TimeSpan.FromSeconds(at)) is { Count: > 0 } watched)
            {
                Assert.Equal(["one"], watched);
                Turn(at, ("one", false));
                looks++;
            }
        Assert.Equal(StartingRules.PathLooks, looks);
        Assert.Equal(3, run.View().Up);
        // MSFS is gone, and both are closed as far as their path tells.
        sim[Msfs] = false;
        for (var i = 0; i < 2; i++) run.SimPolled(false, T0);
        Assert.Equal(["two"], run.LookApps(TimeSpan.FromSeconds(200)));
        Turn(200, ("one", false), ("two", false));
        Assert.Equal(["two", "msfs2024"], run.View().Missing);
        // The press starts no second launcher.
        run = run.Rest(entries, _ => null, TimeSpan.FromSeconds(201), T0)!;
        Assert.Equal("two", Turn(202, ("one", false)));
        Assert.Equal("running", run.StateOf("one"));
    }

    [Fact]
    public void After_a_restart_only_an_app_seen_by_its_path_is_told_to_be_gone()
    {
        var run = Apps(WayPoint.Core.Apps.AppStartResult.Started, WayPoint.Core.Apps.AppStartResult.Started);
        AppTurn(run, 1, ("one", false), ("two", true));
        run = ToolStarting.Restore(Support.Programs, "flight", run.Save(), T0);
        AppTurn(run, 1, ("one", false), ("two", false));
        Assert.Equal([("cantTell", null), ("left", "gone")], run.View().Tools.Select(t => (t.State, t.Why)));
    }

    private static readonly StartEntry Injector = new("inject", "Injector", null, false, HasOptions: true);

    /// <summary>The run of an injector, MSFS and one more app, all started. MSFS runs; the injector was seen only if said.</summary>
    private static (ToolStarting Run, Dictionary<string, bool?> Sim, StartEntry[] Entries) Injected(bool seen, StartEntry? injector = null, AppStartResult last = AppStartResult.Started)
    {
        StartEntry[] entries = injector is { AfterSim: true } ? [All[1], injector, Two] : [injector ?? Injector, All[1], Two];
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var sim = new Dictionary<string, bool?> { [Msfs] = false };
        for (var at = 1; at < 8; at++)
        {
            var start = run.Step(sim, _ => null, NoneBusy, true, TimeSpan.FromSeconds(at), T0, new Dictionary<string, bool?> { ["inject"] = seen ? true : false });
            if (start?.Tool == Msfs) sim[Msfs] = true;
            else if (start is not null) run.Answered(start.Id, start.Id == "two" ? last : AppStartResult.Started, T0);
        }
        Assert.False(run.Live);
        return (run, sim, entries);
    }

    private static StartEntry? SimTurn(ToolStarting run, Dictionary<string, bool?> sim, int at, params (string Id, bool? Runs)[] seen) =>
        run.Step(sim, _ => null, NoneBusy, sim[Msfs] == true, TimeSpan.FromSeconds(at), T0, seen.ToDictionary(s => s.Id, s => s.Runs));

    /// <summary>The run as a restarted wayPoint reads it from the flight's file.</summary>
    private static ToolStarting Reread(ToolStarting run)
    {
        var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        return ToolStarting.Restore(Support.Programs, "flight", System.Text.Json.JsonSerializer.Deserialize<WayPoint.Core.Recording.StartRun>(
            System.Text.Json.JsonSerializer.Serialize(run.Save(), json), json)!, T0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_injector_gone_while_MSFS_runs_stays_started_over_a_restart(bool seen)
    {
        var (run, sim, _) = Injected(seen);
        run = Reread(run);
        // MSFS is looked for with it, as it decides.
        Assert.Contains(Msfs, run.Look(TimeSpan.Zero));
        Assert.Contains("inject", run.LookApps(TimeSpan.Zero));
        SimTurn(run, sim, 1, ("inject", false), ("two", true));
        Assert.Equal(("running", null, 3, 3), (run.StateOf("inject"), run.RestAsk(_ => null)?.Line, run.View().Up, run.View().Of));
        Assert.True(run.View().Tools[0].HasOptions);
        // And over the next one.
        run = Reread(run);
        SimTurn(run, sim, 1, ("inject", false), ("two", true));
        Assert.Empty(run.View().Missing);
    }

    [Fact]
    public void An_MSFS_that_never_came_waits_for_the_injector_again_on_Start_the_rest()
    {
        StartEntry[] entries = [Injector, All[1]];
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var sim = new Dictionary<string, bool?> { [Msfs] = false };
        for (var at = 1; at < 200; at++)
            if (SimTurn(run, sim, at, ("inject", false)) is { Tool: null } start) run.Answered(start.Id, AppStartResult.Started, T0);
        Assert.Equal(("running", "didntStart"), (run.StateOf("inject"), run.StateOf(Msfs)));
        run = run.Rest(entries, _ => null, TimeSpan.FromSeconds(200), T0)!;
        Assert.Equal("inject", SimTurn(run, sim, 201, ("inject", false))?.Id);
        // Windows' prompt is open: MSFS waits.
        for (var at = 202; at < 212; at++) Assert.Null(SimTurn(run, sim, at, ("inject", false)));
        run.Answered("inject", AppStartResult.Started, T0);
        Assert.Equal(Msfs, SimTurn(run, sim, 212)?.Tool);
    }

    [Fact]
    public void An_injector_that_cannot_be_told_beside_a_running_MSFS_stays_started()
    {
        var (run, sim, entries) = Injected(seen: true);
        run = Reread(run);
        SimTurn(run, sim, 1, ("inject", null), ("two", true));
        SimTurn(run, sim, 7, ("inject", false), ("two", true));
        Assert.Equal(("wasRunning", 0), (run.View().Tools[0].State, run.View().Missing.Count));
        Assert.Null(run.Rest(entries, _ => null, TimeSpan.FromSeconds(8), T0));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void An_app_that_loses_its_options_or_moves_after_MSFS_is_still_told_to_be_gone(bool options, bool after)
    {
        StartEntry[] entries = [Injector, All[1], Two];
        var run = new ToolStarting("flight", entries, _ => null, TimeSpan.Zero, T0);
        var sim = new Dictionary<string, bool?> { [Msfs] = true };
        while (run.Live)
            if (SimTurn(run, sim, 1) is { } start) run.Answered(start.Id, start.Id == "two" ? AppStartResult.Refused : AppStartResult.Started, T0);
        // It is looked for after its start, and seen.
        Assert.Contains("inject", run.LookApps(TimeSpan.FromSeconds(10)));
        SimTurn(run, sim, 10, ("inject", true));
        var moved = Injector with { HasOptions = options, AfterSim = after };
        run = run.Rest(after ? [All[1], moved, Two] : [moved, All[1], Two], _ => null, TimeSpan.FromSeconds(11), T0)!;
        SimTurn(run, sim, 12, ("inject", true));
        run.Answered("two", AppStartResult.Started, T0);
        run = Reread(run);
        SimTurn(run, sim, 13, ("inject", false), ("two", true));
        Assert.Equal(["inject"], run.View().Missing);
        Assert.Equal("gone", run.View().Tools.Single(t => t.Id == "inject").Why);
    }

    [Fact]
    public void An_injector_waits_for_the_look_at_MSFS_before_it_is_judged()
    {
        var (run, sim, _) = Injected(seen: true);
        run = Reread(run);
        sim[Msfs] = null;
        SimTurn(run, sim, 1, ("inject", false), ("two", true));
        Assert.Equal("cantTell", run.View().Tools[0].State);
        Assert.DoesNotContain("inject", run.View().Missing);
        sim[Msfs] = true;
        SimTurn(run, sim, 7, ("inject", false));
        Assert.Equal("running", run.View().Tools[0].State);
    }

    [Fact]
    public void Start_the_rest_for_another_program_does_not_start_the_injector_again()
    {
        var (run, sim, entries) = Injected(seen: true, last: AppStartResult.Refused);
        Assert.Equal(["two"], run.View().Missing);
        run = run.Rest(entries, _ => null, TimeSpan.FromSeconds(10), T0)!;
        var started = new List<string>();
        for (var at = 11; at < 20; at++)
            if (SimTurn(run, sim, at, ("inject", false)) is { } start)
            {
                started.Add(start.Id);
                run.Answered(start.Id, AppStartResult.Started, T0);
            }
        Assert.Equal(["two"], started);
        Assert.Equal(("running", 0), (run.StateOf("inject"), run.View().Missing.Count));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void With_MSFS_closed_too_the_injector_starts_again_before_it(bool restart, bool seen, bool noticed)
    {
        var (run, sim, entries) = Injected(seen, last: noticed ? AppStartResult.Started : AppStartResult.Refused);
        sim[Msfs] = false;
        if (restart) run = Reread(run);
        else if (noticed) for (var i = 0; i < 2; i++) run.SimPolled(false, T0);
        if (noticed)
        {
            SimTurn(run, sim, 8, ("inject", false), ("two", true));
            Assert.Equal(["inject", "msfs2024"], run.View().Missing);
        }
        run = run.Rest(entries, _ => null, TimeSpan.FromSeconds(10), T0)!;
        var started = new List<string>();
        for (var at = 11; at < 30; at++)
            if (SimTurn(run, sim, at, ("inject", false), ("two", noticed)) is { } start)
            {
                started.Add(start.Id);
                if (start.Tool == Msfs) sim[Msfs] = true;
                else run.Answered(start.Id, AppStartResult.Started, T0);
            }
        Assert.Equal(noticed ? ["inject", "msfs2024"] : ["inject", "msfs2024", "two"], started);
        Assert.Empty(run.View().Missing);
    }

    [Fact]
    public void An_MSFS_opened_again_by_hand_leaves_the_injector_neither_asked_for_nor_started()
    {
        var (run, sim, entries) = Injected(seen: true);
        sim[Msfs] = false;
        for (var i = 0; i < 2; i++) run.SimPolled(false, T0);
        SimTurn(run, sim, 8, ("inject", false), ("two", true));
        Assert.Contains("inject", run.View().Missing);
        sim[Msfs] = true;
        SimTurn(run, sim, 14, ("inject", false), ("two", true));
        Assert.Empty(run.View().Missing);
        Assert.Null(run.Rest(entries, _ => null, TimeSpan.FromSeconds(15), T0));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Without_options_or_after_MSFS_todays_rule_stays(bool options, bool after)
    {
        var (run, sim, _) = Injected(seen: true, Injector with { HasOptions = options, AfterSim = after });
        run = Reread(run);
        SimTurn(run, sim, 1, ("inject", false), ("two", true));
        Assert.Equal(["inject"], run.View().Missing);
        Assert.Equal("Still to start: Injector. It ran before and is not running now.", run.RestAsk(_ => null)!.Value.Line);
    }

    [Fact]
    public void Refused_options_are_said_by_their_rule()
    {
        var run = Apps(AppStartResult.BadOptions);
        Assert.Equal(("didntStart", "badOptions"), (run.View().Tools[0].State, run.View().Tools[0].Why));
        Assert.Equal("Still to start: One. Start options can have up to 200 characters, on one line.", run.RestAsk(_ => null)!.Value.Line);
    }

    [Fact]
    public void An_app_that_ends_at_once_holds_nothing_up()
    {
        var (run, _, _) = Injected(seen: false);
        Assert.Equal(["running", "running", "running"], run.View().Tools.Select(t => t.State));
    }

    [Fact]
    public void A_mark_of_an_older_file_has_no_options()
    {
        const string old = """{"tools":[{"tool":"one","state":"running","raisedAt":"2026-01-01T00:00:00+00:00","name":"One"}]}""";
        var run = System.Text.Json.JsonSerializer.Deserialize<WayPoint.Core.Recording.StartRun>(old, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.False(run.Tools[0].HasOptions);
        Assert.False(ToolStarting.Restore(Support.Programs, "flight", run, T0).Save().Tools[0].HasOptions);
    }

    /// <summary>MSFS asks for administrator rights; vPilot and Pegasus wait for it.</summary>
    private static World SimIsThePilots()
    {
        var w = new World { Linked = false };
        while (w.At < 10)
            if (w.Turn() is { } tool)
            {
                if (tool == Msfs) w.Run.Answered(Msfs, StartResult.NeedsAdmin, T0);
                else w.Running[tool] = true;
            }
        Assert.Equal("1/4 [msfs2024] -", w.Count);
        return w;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_runs_already_is_said_of_MSFS_alone_and_what_follows_still_starts(bool single)
    {
        var w = SimIsThePilots();
        Assert.Equal(CommandResult.Ok, single ? w.Run.Done(Msfs, T0) : w.Run.CloseRest("done", _ => null, T0));
        Assert.Equal((true, "waiting", "1/3 [] -"), (w.Run.Live, w.Run.View().Sim!, w.Count));
        w.Until(60);
        (w.Running[Msfs], w.Linked) = (true, true);
        Cooperative(w, 70);
        Assert.Equal(("activeSky msfs2024 vpilot pegasus", "4/4 [] -"), (w.Order, w.Count));
        // Not there after all: its time ends, with the press.
        w = SimIsThePilots();
        w.Run.Done(Msfs, T0);
        w.Until(1000);
        Assert.Equal((false, "notReady"), (w.Run.Live, w.Run.View().Sim!));
        Assert.True(w.Run.RestAsk(_ => null)!.Value.CanStart);
        Assert.Contains("MSFS was not ready in time.", w.Run.RestAsk(_ => null)!.Value.Line);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Not_this_time_for_MSFS_leaves_out_what_follows_it(bool single)
    {
        var w = SimIsThePilots();
        Assert.Equal(CommandResult.Ok, single ? w.Run.Skip(Msfs, T0) : w.Run.CloseRest("skipped", _ => null, T0));
        Assert.Equal((false, null, "1/1 [] -", 3), (w.Run.Live, w.Run.View().Sim, w.Count, w.Run.View().Closed));
        Assert.Null(w.Run.RestAsk(_ => null));
        (w.Running[Msfs], w.Linked) = (true, true);
        w.Until(100);
        Assert.Equal("activeSky msfs2024", w.Order);
    }

    [Fact]
    public void MSFS_not_seen_in_its_time_is_asked_for_at_once_and_never_started_twice()
    {
        var w = new World { Linked = false };
        w.Running[Sky] = true;
        w.Until(190);
        Assert.Equal((false, "1/4 [msfs2024 vpilot pegasus] rest"), (w.Run.Live, w.Count));
        Assert.Equal("Still to start: MSFS 2024, vPilot and Pegasus. MSFS 2024: wayPoint started it but can't see it.",
            w.Run.RestAsk(_ => null)!.Value.Line);
        // It came up just before the press: looked for first.
        w.Running[Msfs] = true;
        Assert.True(w.Rest());
        w.Until(200);
        Assert.Equal("msfs2024", w.Order);
        // Or with no press at all.
        w = new World { Linked = false };
        w.Running[Sky] = true;
        w.Until(190);
        (w.Running[Msfs], w.Linked) = (true, true);
        Cooperative(w, 210);
        Assert.Equal(("msfs2024 vpilot pegasus", "4/4 [] -"), (w.Order, w.Count));
    }

    /// <summary>A run through, but for one that failed.</summary>
    private static World Failed(string failed, StartResult how)
    {
        var w = new World();
        while (w.At < 40)
            if (w.Turn() is { } tool)
            {
                if (tool == failed) w.Run.Answered(tool, how, T0);
                else w.Running[tool] = true;
            }
        return w;
    }

    [Fact]
    public void Start_the_rest_without_an_MSFS_to_start_does_not_wait_for_ever()
    {
        // The pilot closed the ask for MSFS, and wants vPilot all the same.
        var w = new World { Linked = false };
        w.Until(400);
        w.Restart().Turn();
        Assert.Equal(CommandResult.Ok, w.Run.Done(Msfs, T0));
        Assert.True(w.Rest());
        w.Until(w.At + 890);
        Assert.True(w.Run.Live);
        w.Until(w.At + 60);
        Assert.Equal((false, "notReady"), (w.Run.Live, w.Run.View().Sim));
        Assert.True(w.Run.RestAsk(_ => null)!.Value.CanStart);
        Assert.DoesNotContain(w.Started, s => s.Tool is Pilot or Pega);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_MSFS_only_the_pilot_can_start_is_asked_for_at_once_and_the_run_goes_on_once_it_is_there(bool missing)
    {
        var w = new World { Linked = false };
        if (missing)
        {
            w.Refused[Msfs] = "noFile";
            w.Run = new("flight", All, By(w.Refusal), TimeSpan.Zero, T0);
        }
        while (w.At < 60)
            if (w.Turn() is { } tool)
            {
                if (tool == Msfs) w.Run.Answered(Msfs, StartResult.NeedsAdmin, T0);
                else w.Running[tool] = true;
            }
        // The run stopped in the middle, and the press comes after the restart.
        void Asked()
        {
            Assert.False(w.Run.Live);
            var (title, line, can, _) = w.Run.RestAsk(By(w.Refusal))!.Value;
            Assert.Equal(("Start MSFS 2024", false), (title, can));
            Assert.Equal((missing ? "wayPoint doesn't know where it is installed." : "It asks for administrator rights, which wayPoint never gives.")
                + " Start it yourself. vPilot and Pegasus start by themselves once MSFS is ready.", line);
        }
        Asked();
        w.Restart().Turn();
        Assert.True(w.Rest());
        w.Until(w.At + 5);
        Asked();
        w.Running[Msfs] = true;
        w.Turn();
        Assert.Equal((true, "waiting"), (w.Run.Live, w.Run.View().Sim));
        w.Linked = true;
        Cooperative(w, w.At + 20);
        Assert.Equal("4/4 [] -", w.Count);
        Assert.Single(w.Started, s => s.Tool == Pilot);
        Assert.Equal(missing ? 0 : 1, w.Started.Count(s => s.Tool == Msfs));
    }

    [Fact]
    public void MSFS_opened_again_by_hand_lifts_the_halt_and_the_run_goes_on()
    {
        var w = new World { Linked = false };
        Cooperative(w, 10);
        w.Running[Msfs] = false;
        w.Until(20);
        Assert.Equal("closed", w.Run.View().Sim);
        w.Running[Msfs] = true;
        w.Turn();
        Assert.Equal(("waiting", true), (w.Run.View().Sim, w.Run.Live));
        Assert.Null(w.Run.RestAsk(_ => null));
        w.Linked = true;
        Cooperative(w, 40);
        Assert.Equal(("activeSky msfs2024 vpilot pegasus", "4/4 [] -"), (w.Order, w.Count));
    }

    private static readonly StartEntry One = new("one", "One", null, false), Two = new("two", "Two", null, false);

    /// <summary>A run of apps alone, each attempted once with this answer.</summary>
    private static ToolStarting Apps(params WayPoint.Core.Apps.AppStartResult[] answers)
    {
        StartEntry[] entries = [One, Two];
        var run = new ToolStarting("flight", entries.Take(answers.Length).ToList(), _ => null, TimeSpan.Zero, T0);
        foreach (var (entry, answer) in entries.Zip(answers))
        {
            AppTurn(run, 0);
            run.Answered(entry.Id, answer, T0);
        }
        return run;
    }

    private static string? AppTurn(ToolStarting run, int at, params (string Id, bool? Runs)[] seen) =>
        run.Step(new Dictionary<string, bool?>(), _ => null, NoneBusy, true, TimeSpan.FromSeconds(at), T0, seen.ToDictionary(s => s.Id, s => s.Runs))?.Id;

    [Fact]
    public void A_failed_app_started_by_hand_is_seen()
    {
        var run = Apps(WayPoint.Core.Apps.AppStartResult.Refused);
        Assert.Equal(["one"], run.View().Missing);
        Assert.Equal(["one"], run.LookApps(TimeSpan.FromSeconds(1)));
        AppTurn(run, 1, ("one", false));
        Assert.Equal(["one"], run.View().Missing);
        AppTurn(run, 6, ("one", true));
        Assert.Equal((1, 0), (run.View().Up, run.View().Missing.Count));
        Assert.Empty(run.LookApps(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void An_app_whose_attempt_had_no_answer_before_the_close_is_looked_for()
    {
        var run = new ToolStarting("flight", [One], _ => null, TimeSpan.Zero, T0);
        Assert.Equal("one", AppTurn(run, 1));
        run = ToolStarting.Restore(Support.Programs, "flight", run.Save(), T0);
        // Not said to be missing before it was looked for.
        Assert.Empty(run.View().Missing);
        Assert.Equal(["one"], run.LookApps(TimeSpan.Zero));
        AppTurn(run, 1, ("one", true));
        Assert.Equal((1, 1), (run.View().Up, run.View().Of));
    }

    [Fact]
    public void A_changed_app_has_its_notice_alone_and_is_tried_again_once_the_notice_is_gone()
    {
        var run = Apps(WayPoint.Core.Apps.AppStartResult.Changed);
        Assert.Null(run.RestAsk(_ => null));
        Assert.Equal(("one", false), (Assert.Single(run.View().Missing), run.View().CanRest));
        Assert.Equal(CommandResult.NoAsk, run.CloseRest("done", _ => null, T0));
        run.NoticesAre(new HashSet<string> { "one" });
        Assert.False(run.View().CanRest);
        run.NoticesAre(new HashSet<string>());
        Assert.Equal("one", AppTurn(run.Rest([One], _ => null, TimeSpan.FromSeconds(2), T0)!, 3));
        // Beside another one it is told of, and the press leaves it alone.
        var both = Apps(WayPoint.Core.Apps.AppStartResult.Changed, WayPoint.Core.Apps.AppStartResult.Refused);
        Assert.Equal("Still to start: Two. Windows didn't start it. One changed. Answer its notice.", both.RestAsk(_ => null)!.Value.Line);
    }

    [Fact]
    public void An_app_that_was_not_found_can_be_started_once_its_file_is_there()
    {
        var run = Apps(WayPoint.Core.Apps.AppStartResult.Missing);
        Assert.Equal(("Start One", false), (run.RestAsk(_ => null)!.Value.Title, run.View().CanRest));
        run.FilesThere(new HashSet<string> { "one" });
        Assert.Equal("Still to start: One.", run.RestAsk(_ => null)!.Value.Line);
        Assert.Equal("one", AppTurn(run.Rest([One], _ => null, TimeSpan.FromSeconds(2), T0)!, 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Skip_or_Done_releases_the_next(bool done)
    {
        var w = new World();
        w.Turn();
        w.Run.Answered(Sky, StartResult.Refused, T0);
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
        Assert.Equal("wayPoint doesn't know if it is running, so it started nothing. Start it if it isn't.", w.Ask(Sky)!.Line);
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
        foreach (var tool in Support.Programs.Startable) w.Refused[tool] = "off";
        w.Until(400);
        Assert.Equal("activeSky", w.Order);
        Assert.Equal(("left", "off"), (w.State(Msfs), w.Why(Msfs)));
        Assert.Equal(("left", "off"), (w.State(Pega), w.Why(Pega)));
    }

    [Fact]
    public void With_everything_off_nothing_is_asked_and_the_run_is_never_live()
    {
        var w = new World(Sky, Msfs, Pilot, Pega);
        Assert.False(w.Run.Live);
        Assert.Equal(Support.Programs.Startable, w.Run.Look(TimeSpan.Zero));
        w.Turn();
        Assert.Empty(w.Run.Asks(By(w.Refusal)));
        Assert.Equal("0/0 [] -", w.Count);
        // Nor while the settings are not read yet.
        Assert.Empty(w.Run.Asks());
    }

    /// <summary>Longer than the body of a notification, the line would lose its last sentence.</summary>
    [Theory]
    [InlineData("vAMSYS Pegasus")]
    [InlineData("REX Atmos Core")]
    public void The_ask_for_one_that_was_not_seen_fits_a_notification_whole(string name)
    {
        var line = new World().Until(31).Ask(Sky)!.Line;
        Core.Plans.AskView ask = new("startPegasus", "current", "done", $"Start {name}", line, T0, null, null);
        Assert.Equal(line, WayPoint.Core.Notifications.ToastRules.NeedsBody(ask));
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
        var restored = ToolStarting.Restore(Support.Programs, "flight", w.Run.Save(), T0);
        Assert.False(restored.Live);
        Assert.Equal(("didntStart", "left"), (restored.StateOf(Sky)!, restored.StateOf(Msfs)!));
        Assert.Null(restored.Step(new Dictionary<string, bool?> { [Msfs] = false }, _ => null, NoneBusy, true, TimeSpan.FromHours(1), T0));
        Assert.All(restored.Asks(), a => Assert.Equal(Msfs, a.Tool));
        w.Run.Stop(T0);
        w.Until(400);
        Assert.Equal("activeSky", w.Order);
        Assert.Contains("wayPoint closed before it started this.", w.Ask(Msfs)!.Line);
    }

    [Fact]
    public void An_unknown_stored_state_reads_as_left_stopped()
    {
        var restored = ToolStarting.Restore(Support.Programs, "flight",
            new([new("activeSky", "levitating", null, null, T0, null, null, null), new("gsx", "waiting", null, null, T0, null, null, null)]), T0);
        var tool = Assert.Single(restored.View().Tools);
        Assert.Equal(("activeSky", "left", "stopped"), (tool.Id, tool.State, tool.Why));
    }

    [Fact]
    public void The_run_speaks_for_the_sim_also_once_it_is_gone()
    {
        var w = Cooperative(new World(), 10);
        Assert.True(w.Run.View().CoversSim);
        for (var i = 0; i < 2; i++) w.Run.SimPolled(false, T0);
        Assert.True(w.Run.View().CoversSim);
    }

    [Fact]
    public void Waiting_starting_and_asked_about_all_cover_the_sim()
    {
        var w = new World();
        Assert.True(w.Run.View().CoversSim);
        w.Until(400);
        Assert.True(w.Run.View().CoversSim);
    }
}
