using WayPoint.Core.Closing;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>The rules of one exit of the sim, with no clock and no IO.</summary>
public sealed class ToolClosingTests
{
    private const string Sky = ProgramId.ActiveSky, Pilot = ProgramId.VPilot, Pega = ProgramId.Pegasus;

    /// <summary>What the Pegasus plugin says to this log; null while it was not asked.</summary>
    private static Dictionary<string, ClosingWait?> Guards(PegasusVerdict? verdict, bool proven = false) =>
        new() { [Pega] = verdict is { } read ? Said.GetOrAdd((read, proven), _ => PegasusOn.Wait(new SaidReport { Verdict = read }, proven) ?? ClosingRules.NoAnswer) : null };
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(PegasusVerdict, bool), ClosingWait> Said = [];

    /// <summary>One turn a second, with the facts as they are now.</summary>
    private sealed class World
    {
        public ToolClosing Closing { get; private set; } = new();

        /// <summary>wayPoint started again: it has what the flight's file kept of the round.</summary>
        public World Restarted()
        {
            var kept = Closing.Kept!;
            Closing = new();
            if (kept.Is == AppsAt.Open) Closing.GoOn(kept.Asked);
            return this;
        }
        public bool On = true;
        public bool Linked;
        public List<string> ToClose = [Sky, Pilot];
        public bool? Msfs = true, OffBlocks = false;
        public PegasusVerdict? Pegasus = PegasusVerdict.NoFlight;
        public bool Proven, EndWaits, AtGate, Disconnecting;
        public Dictionary<string, bool?> Running { get; } = new() { [Sky] = true, [Pilot] = true, [Pega] = true };
        public List<string> Asked { get; } = [];
        public double At { get; private set; }
        public Dictionary<string, bool?> Apps { get; } = [];
        public List<string> AskedApps { get; } = [];
        public List<string> Administrators { get; } = [];

        public IReadOnlyList<string> Turn(double after = 1)
        {
            At += after;
            // As the worker reads it: the setting, or an app to close.
            var ask = Closing.Step(new(On ? ToClose : [], On || Apps.Count > 0, Msfs, OffBlocks, Running, Guards(Pegasus, Proven))
            {
                SimLinked = Linked, EndWaits = EndWaits, AtGate = AtGate, Disconnecting = Disconnecting, AppsToClose = Apps.Keys.ToList(), AppsRunning = new Dictionary<string, bool?>(Apps),
                Administrators = [.. Administrators], AdministratorApps = [.. Administrators],
            }, TimeSpan.FromSeconds(At));
            Asked.AddRange(ask);
            AskedApps.AddRange(Closing.TakeApps());
            return ask;
        }

        public World Turns(int count)
        {
            for (var i = 0; i < count; i++) Turn();
            return this;
        }

        public World Exit()
        {
            Turn();
            Msfs = false;
            return Turns(1);
        }

        public ClosingView? View => Closing.View();
        public string? State => View?.State;
        public string Lines => string.Join(" ", View?.Tools.Select(t => $"{t.Id}:{t.State}:{t.Why}") ?? []);

        public void Answer(string tool, CloseResult result = CloseResult.Closed, LeftOpen? why = null)
        {
            Closing.Answered(View!.Round, tool, new(result, why));
            if (result != CloseResult.LeftOpen) Running[tool] = false;
        }
    }

    [Fact]
    public void The_countdown_names_what_the_last_look_saw_and_the_end_what_the_close_saw()
    {
        var w = new World { Apps = { ["app"] = true } };
        w.Exit();
        w.Turns(3);
        Assert.Null(w.View!.Administrator);
        w.Administrators.AddRange([Sky, "app", "notToClose"]);
        w.Turn();
        Assert.Equal([(Sky, false), ("app", true)], w.View!.Administrator!.Select(a => (a.Id, a.App)));
        // Started anew without rights, and another one with them.
        w.Administrators.Clear();
        w.Administrators.Add(Pilot);
        w.Turn();
        Assert.Equal([Pilot], w.View!.Administrator!.Select(a => a.Id));
        w.Turns(30);
        Assert.Null(w.View!.Administrator);
        var round = w.View.Round;
        w.Closing.Answered(round, Sky, new(CloseResult.LeftOpen, LeftOpen.Refused) { Administrator = true });
        w.Closing.Answered(round, Pilot, new(CloseResult.LeftOpen, LeftOpen.Refused));
        w.Closing.AnsweredApp(round, "app", new(CloseResult.LeftOpen, LeftOpen.Declined) { Administrator = true });
        Assert.Equal([(Sky, true), (Pilot, false), ("app", true)], w.View!.Tools.Select(t => (t.Id, t.Administrator)));
    }

    [Fact]
    public void The_countdown_never_names_a_program_its_plugin_holds_back()
    {
        var w = new World { ToClose = [Sky, Pega], Pegasus = PegasusVerdict.NotReported };
        w.Administrators.AddRange([Sky, Pega]);
        IEnumerable<string> Named() => w.View!.Administrator!.Select(a => a.Id);
        w.Exit();
        Assert.Equal([Sky], Named());
        w.Pegasus = null;
        w.Turn();
        Assert.Equal([Sky], Named());
        w.Pegasus = PegasusVerdict.NoFlight;
        w.Turn();
        Assert.Equal([Sky, Pega], Named());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_question_after_Stop_for_tonight_names_them_as_the_countdown_does(bool simRuns)
    {
        var w = new World { ToClose = [Sky, Pega], Pegasus = PegasusVerdict.NotReported, Apps = { ["app"] = true } };
        w.Administrators.AddRange([Sky, Pega, "app", "notToClose"]);
        if (simRuns) w.Turn(); else w.Exit();
        w.Closing.Stopped();
        Assert.True(w.Closing.Names);
        Assert.Equal(ClosingNeeds.MsfsToolsAndGuards, w.Closing.Needs(true, TimeSpan.FromSeconds(w.At)));
        w.Turn();
        Assert.Equal(("asks", 2), (w.State, w.View!.Administrator!.Count));
        Assert.Equal([(Sky, false), ("app", true)], w.View.Administrator.Select(a => (a.Id, a.App)));
        w.Pegasus = PegasusVerdict.NoFlight;
        w.Turn();
        Assert.Equal([Sky, Pega, "app"], w.View!.Administrator!.Select(a => a.Id));
        w.Closing.CloseNow(w.View.Round);
        Assert.Equal(("closing", null), (w.State, w.View!.Administrator));
        Assert.False(w.Closing.Names);
    }

    [Theory]
    [InlineData(PegasusVerdict.SendUnproven, true, true)]
    [InlineData(PegasusVerdict.SendUnproven, false, false)]
    [InlineData(PegasusVerdict.NotReported, true, false)]
    [InlineData(PegasusVerdict.CantTell, true, false)]
    public void Only_a_proven_submit_clears_an_unproven_send(PegasusVerdict verdict, bool proven, bool asked)
    {
        var w = new World { ToClose = [Pega], Pegasus = verdict, Proven = proven }.Exit();
        w.Turns(30);
        Assert.Equal(asked, w.Asked.Contains(Pega));
    }

    private static World AppsOnly()
    {
        var w = new World { On = false };
        w.Apps["volanta"] = true;
        return w;
    }

    [Fact]
    public void Apps_alone_with_the_setting_off_get_a_countdown_and_tools_are_not_asked()
    {
        var w = AppsOnly().Exit();
        Assert.Equal("countdown", w.State);
        w.Turns(30);
        Assert.Equal(["volanta"], w.AskedApps);
        Assert.Empty(w.Asked);
        Assert.Equal(("closing", "volanta:closing:"), (w.State, w.Lines));
        Assert.True(w.View!.Tools.Single().App);
    }

    [Fact]
    public void Keep_them_open_keeps_the_apps_too_and_a_flight_under_way_blocks()
    {
        var w = AppsOnly().Exit();
        Assert.True(w.Closing.Keep(w.View!.Round));
        w.Turns(40);
        Assert.Empty(w.AskedApps);

        var blocked = AppsOnly();
        blocked.OffBlocks = true;
        blocked.Exit().Turns(40);
        Assert.Empty(blocked.AskedApps);
    }

    [Fact]
    public void An_app_left_open_is_named_until_it_ends_and_a_late_round_is_ignored()
    {
        var w = AppsOnly().Exit();
        w.Turns(30);
        var round = w.View!.Round;
        w.Closing.AnsweredApp(round - 1, "volanta", new(CloseResult.Closed));
        Assert.Equal("closing", w.State);
        w.Closing.AnsweredApp(round, "volanta", new(CloseResult.LeftOpen, LeftOpen.Asking));
        Assert.Equal(("left", "volanta:leftOpen:asking"), (w.State, w.Lines));
        w.Apps["volanta"] = false;
        w.Turn();
        Assert.Null(w.View);
    }

    [Fact]
    public void An_app_closes_while_Pegasus_still_waits()
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NotReported };
        w.Apps["volanta"] = true;
        w.Exit().Turns(30);
        Assert.Equal(["volanta"], w.AskedApps);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Apps_that_all_ended_by_themselves_start_no_countdown()
    {
        var w = AppsOnly();
        w.Turn();
        w.Apps["volanta"] = false;
        w.Msfs = false;
        w.Turns(40);
        Assert.Null(w.View);
    }

    [Fact]
    public void Normal_close()
    {
        var w = new World().Exit();
        Assert.Equal(("countdown", 30), (w.State, w.View!.SecondsLeft));
        w.Turns(29);
        Assert.Equal(1, w.View!.SecondsLeft);
        Assert.Empty(w.Asked);
        Assert.Equal([Sky, Pilot], w.Turn());
        Assert.Equal(("closing", "activeSky:closing: vpilot:closing:"), (w.State, w.Lines));
        w.Answer(Sky);
        Assert.Equal("closing", w.State);
        w.Answer(Pilot);
        Assert.Null(w.View);
        w.Turns(60);
        Assert.Equal([Sky, Pilot], w.Asked);
    }

    [Fact]
    public void A_round_cut_by_a_restart_counts_in_full_and_asks_nobody_twice()
    {
        var w = new World { ToClose = [Sky, Pilot, Pega], Pegasus = PegasusVerdict.NotReported }.Exit();
        w.Turns(20);
        w.Restarted().Turns(29);
        Assert.Empty(w.Asked);
        w.Turns(3);
        Assert.Equal([Sky, Pilot], w.Asked);
        // The report is neither proven nor answered: its tracker is not asked, before the restart or after it.
        w.Restarted().Turns(40);
        Assert.Equal([Sky, Pilot], w.Asked);
        Assert.Equal(AppsAt.Open, w.Closing.Kept!.Is);
        w.Pegasus = PegasusVerdict.NoFlight;
        w.Turns(3);
        Assert.Equal([Sky, Pilot, Pega], w.Asked);
        w.Answer(Pega);
        Assert.Equal(AppsAt.Closed, w.Closing.Kept!.Is);
        w.Restarted().Turns(60);
        Assert.Equal(3, w.Asked.Count);
    }

    [Fact]
    public void After_a_restart_a_sim_that_runs_again_and_a_question_that_stands_come_first()
    {
        var w = new World().Exit().Restarted();
        w.EndWaits = true;
        w.Turns(60);
        Assert.Equal((AppsAt.Open, null), (w.Closing.Kept!.Is, w.State));
        w.Msfs = true;
        w.Restarted().Turns(60);
        Assert.Empty(w.Asked);
        Assert.Null(w.Closing.Kept!.Is);
    }

    [Fact]
    public void Closed_before_wayPoint_started()
    {
        var w = new World { Msfs = false };
        w.Turns(60);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Back_within_30_s()
    {
        var w = new World().Exit();
        w.Turns(20);
        w.Msfs = true;
        w.Turns(1);
        Assert.Null(w.View);
        var round = w.Closing.Keep(1);
        Assert.False(round);
        w.Msfs = false;
        w.Turns(1);
        Assert.Equal((30, 2), (w.View!.SecondsLeft, w.View.Round));
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Keep_them_open()
    {
        var w = new World().Exit();
        Assert.False(w.Closing.Keep(w.View!.Round + 1));
        Assert.True(w.Closing.Keep(w.View!.Round));
        Assert.Null(w.View);
        Assert.Equal(StepCase.LeftOut, w.Closing.Over);
        w.Turns(60);
        Assert.Empty(w.Asked);
        w.Msfs = true;
        w.Turns(1);
        w.Msfs = false;
        w.Turns(31);
        Assert.Equal([Sky, Pilot], w.Asked);
    }

    [Fact]
    public void Keep_is_refused_once_the_countdown_is_over()
    {
        var w = new World().Exit();
        var round = w.View!.Round;
        w.Turns(30);
        Assert.False(w.Closing.Keep(round));
        Assert.Equal("closing", w.State);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(null, "flightCantTell")]
    public void Ends_during_a_flight(bool? offBlocks, string? state)
    {
        var w = new World { OffBlocks = offBlocks }.Exit();
        w.Turns(60);
        Assert.Equal(state, w.State);
        Assert.Equal(offBlocks == true ? StepCase.FlightNotFinished : null, w.Closing.Over);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void A_crash_stays_blocked_after_End_and_after_Resume()
    {
        var w = new World { OffBlocks = true }.Exit();
        w.OffBlocks = false;
        w.Turns(60);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void A_later_exit_with_the_flight_unanswered()
    {
        var w = new World { OffBlocks = true }.Exit();
        w.Msfs = true;
        w.Turns(3);
        w.Msfs = false;
        w.Turns(40);
        Assert.Empty(w.Asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void A_flight_seen_during_the_countdown_blocks_the_exit(bool? offBlocks)
    {
        var w = new World().Exit();
        w.Turns(10);
        w.OffBlocks = offBlocks;
        w.Turns(1);
        w.OffBlocks = false;
        w.Turns(40);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Changed_at_the_last_moment()
    {
        var flight = new World().Exit().Turns(29);
        flight.OffBlocks = true;
        Assert.Empty(flight.Turn());

        var off = new World().Exit().Turns(29);
        off.On = false;
        Assert.Empty(off.Turn());
        Assert.Null(off.View);

        var tick = new World().Exit().Turns(29);
        tick.ToClose = [Pilot];
        Assert.Equal([Pilot], tick.Turn());

        var back = new World().Exit().Turns(29);
        back.Msfs = true;
        Assert.Empty(back.Turn());

        var unread = new World().Exit().Turns(29);
        unread.Msfs = null;
        Assert.Empty(unread.Turn());

        var gone = new World().Exit().Turns(29);
        gone.Running[Sky] = false;
        Assert.Equal([Pilot], gone.Turn());
        Assert.Equal("vpilot:closing:", gone.Lines);

        var report = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NoFlight }.Exit().Turns(29);
        report.Pegasus = PegasusVerdict.NotReported;
        Assert.Empty(report.Turn());
        Assert.Equal("pegasus:waiting:notReported", report.Lines);
    }

    [Fact]
    public void An_unreadable_list_stops_the_count()
    {
        var w = new World().Exit();
        w.Turns(10);
        w.Msfs = null;
        w.Turns(100);
        Assert.Equal(("held", 20), (w.State, w.View!.SecondsLeft));
        Assert.Empty(w.Asked);
        w.Msfs = false;
        w.Turns(1);
        Assert.Equal(("countdown", 20), (w.State, w.View!.SecondsLeft));
        w.Turns(19);
        Assert.Empty(w.Asked);
        w.Turns(1);
        Assert.Equal([Sky, Pilot], w.Asked);
    }

    [Fact]
    public void A_cant_tell_reading_first_after_running_does_not_start_the_count()
    {
        var w = new World();
        w.Turn();
        w.Msfs = null;
        w.Turns(50);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void A_long_gap_adds_at_most_2_s()
    {
        var w = new World().Exit();
        w.Turn(3600);
        Assert.Equal(("countdown", 28), (w.State, w.View!.SecondsLeft));
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Off_in_the_countdown_and_on_again_does_not_restart_it()
    {
        var w = new World().Exit();
        w.On = false;
        w.Turns(1);
        Assert.Null(w.View);
        w.On = true;
        w.Turns(60);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void Not_running()
    {
        var w = new World();
        w.Running[Sky] = false;
        w.Exit().Turns(30);
        Assert.Equal([Pilot], w.Asked);
        Assert.Equal("vpilot:closing:", w.Lines);

        var none = new World();
        none.Running[Sky] = none.Running[Pilot] = false;
        none.Exit().Turns(60);
        Assert.Null(none.View);
        Assert.Empty(none.Asked);
    }

    [Fact]
    public void No_ticked_tool_uses_the_exit_up_with_no_message()
    {
        var w = new World { ToClose = [] }.Exit();
        w.ToClose = [Sky];
        w.Turns(60);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void A_tool_that_cant_be_told_running_is_left_open()
    {
        var w = new World();
        w.Running[Sky] = null;
        w.Exit().Turns(30);
        Assert.Equal([Pilot], w.Asked);
        w.Answer(Pilot);
        Assert.Equal(("left", "activeSky:leftOpen:cantTell"), (w.State, w.Lines));
        // Unread is not gone.
        w.Running.Remove(Sky);
        w.Turns(1);
        Assert.Equal("left", w.State);
    }

    [Fact]
    public void An_unticked_tool_is_not_asked()
    {
        var w = new World { ToClose = [Pilot] }.Exit();
        w.Turns(30);
        Assert.Equal([Pilot], w.Asked);
    }

    [Fact]
    public void One_round_per_exit()
    {
        var w = new World().Exit();
        w.Turns(30);
        w.Answer(Sky, CloseResult.LeftOpen, LeftOpen.StillOpen);
        w.Answer(Pilot);
        w.Turns(120);
        Assert.Equal([Sky, Pilot], w.Asked);
        Assert.Equal(("left", "activeSky:leftOpen:stillOpen"), (w.State, w.Lines));
    }

    [Fact]
    public void A_left_open_tool_that_ends_by_itself_leaves_the_page_and_the_sim_back_clears_it()
    {
        var w = new World().Exit();
        w.Turns(30);
        w.Answer(Sky, CloseResult.LeftOpen, LeftOpen.Asking);
        w.Answer(Pilot, CloseResult.LeftOpen, LeftOpen.NoWindow);
        w.Running[Sky] = false;
        w.Turns(1);
        Assert.Equal("vpilot:leftOpen:noWindow", w.Lines);
        w.Msfs = true;
        w.Turns(1);
        Assert.Null(w.View);
    }

    [Fact]
    public void A_late_answer_from_an_earlier_round_is_ignored()
    {
        var w = new World().Exit();
        w.Turns(30);
        var first = w.View!.Round;
        w.Msfs = true;
        w.Turns(1);
        w.Msfs = false;
        w.Turns(31);
        w.Closing.Answered(first, Sky, new(CloseResult.LeftOpen, LeftOpen.StillOpen));
        Assert.Equal("activeSky:closing: vpilot:closing:", w.Lines);
    }

    [Theory]
    [InlineData(PegasusVerdict.NotReported, "notReported")]
    [InlineData(PegasusVerdict.CantTell, "pegasusCantTell")]
    public void Pegasus_waits_for_its_report(PegasusVerdict verdict, string why)
    {
        var w = new World { ToClose = [Pilot, Pega], Pegasus = verdict }.Exit();
        w.Turns(30);
        Assert.Equal([Pilot], w.Asked);
        w.Answer(Pilot);
        Assert.Equal(("left", $"pegasus:waiting:{why}"), (w.State, w.Lines));
        w.Turns(299);
        Assert.Equal($"pegasus:waiting:{why}", w.Lines);
        w.Turns(1);
        Assert.Equal(("left", $"pegasus:leftOpen:{why}", StepCase.Made), (w.State, w.Lines, w.Closing.Over));
        Assert.Equal([Pilot], w.Asked);
    }

    [Theory]
    [InlineData("from the start")]
    [InlineData("in the countdown")]
    public void Nothing_counts_down_or_closes_before_the_pilot_answered(string asked)
    {
        var w = new World { EndWaits = asked == "from the start", ToClose = [Sky, Pilot, Pega] }.Exit();
        w.Turns(10);
        w.EndWaits = true;
        w.Turns(3600);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
        w.EndWaits = false;
        w.Turns(1);
        Assert.Equal(("countdown", 30), (w.State, w.View!.SecondsLeft));
        w.Turns(30);
        Assert.Equal([Sky, Pilot, Pega], w.Asked);
    }

    [Fact]
    public void The_sim_gone_at_the_gate_for_an_hour_closes_nothing()
    {
        var w = new World { AtGate = true, ToClose = [Sky, Pilot, Pega] }.Exit();
        for (var i = 0; i < 3600; i++)
        {
            w.Turn();
            Assert.Null(w.View);
        }
        Assert.True(w.Closing.Holds);
        // The flight goes without a word about the apps: that exit is over too.
        w.AtGate = false;
        w.Turns(60);
        Assert.Null(w.View);
        Assert.Empty(w.Asked);
        w.Msfs = true;
        w.Exit().Turns(30);
        Assert.Equal([Sky, Pilot, Pega], w.Asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_Stop_for_tonight_only_the_press_closes_and_keeping_them_holds_over_the_exit(bool simRuns)
    {
        World Stopped()
        {
            var w = new World { AtGate = true };
            if (simRuns) w.Turn(); else w.Exit();
            w.AtGate = false;
            w.Closing.Stopped();
            return w.Turns(600);
        }
        var kept = Stopped();
        Assert.Equal("asks", kept.State);
        Assert.False(kept.Closing.CloseNow(kept.View!.Round + 1));
        // The pilot closes MSFS before the answer.
        kept.Msfs = false;
        kept.Turns(60);
        Assert.Equal(("asks", 0), (kept.State, kept.Asked.Count));
        Assert.True(kept.Closing.Keep(kept.View!.Round));
        kept.Turns(60);
        Assert.Empty(kept.Asked);

        var early = Stopped();
        Assert.True(early.Closing.Keep(early.View!.Round));
        early.Turns(10);
        early.Msfs = false;
        early.Turns(60);
        Assert.Empty(early.Asked);

        var closed = Stopped();
        closed.Disconnecting = true;
        Assert.True(closed.Closing.CloseNow(closed.View!.Round));
        closed.Turns(2);
        Assert.Empty(closed.Asked);
        closed.Disconnecting = false;
        closed.Turns(3);
        Assert.Equal([Sky, Pilot], closed.Asked);
        Assert.Equal("closing", closed.State);
    }

    [Fact]
    public void The_press_leaves_a_tracker_with_an_open_report_running_also_beside_a_sim_that_runs()
    {
        var w = new World { ToClose = [Pilot, Pega], Pegasus = PegasusVerdict.NotReported };
        w.Turn();
        w.Closing.Stopped();
        w.Turns(1);
        w.Closing.CloseNow(w.View!.Round);
        w.Turns(2);
        w.Answer(Pilot);
        w.Turns(400);
        Assert.Equal([Pilot], w.Asked);
        Assert.Equal(("left", "pegasus:leftOpen:notReported"), (w.State, w.Lines));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_flight_off_blocks_ends_the_question_and_closes_nothing(bool simRuns)
    {
        var w = new World();
        if (simRuns) w.Turn(); else w.Exit();
        w.Closing.Stopped();
        w.Turns(5);
        var round = w.View!.Round;
        // Not known for a moment: the question stays, and a press closes nothing yet.
        w.OffBlocks = null;
        w.Turns(5);
        Assert.Equal("asks", w.State);
        Assert.True(w.Closing.CloseNow(round));
        w.Turns(5);
        Assert.Empty(w.Asked);
        w.OffBlocks = true;
        w.Turns(5);
        Assert.Equal((false, (string?)null, 0), (w.Closing.CloseNow(round), w.State, w.Asked.Count));
    }

    [Fact]
    public void A_tracker_that_waits_after_the_press_is_not_closed_under_another_flight()
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NotReported };
        w.Turn();
        w.Closing.Stopped();
        w.Turns(1);
        w.Closing.CloseNow(w.View!.Round);
        w.Turns(5);
        Assert.Equal("pegasus:waiting:notReported", w.Lines);
        (w.OffBlocks, w.Pegasus) = (null, PegasusVerdict.NoFlight);
        w.Turns(20);
        Assert.Empty(w.Asked);
        w.OffBlocks = true;
        w.Turns(20);
        w.OffBlocks = false;
        w.Turns(20);
        Assert.Empty(w.Asked);
    }

    [Fact]
    public void A_new_Dispatch_ends_the_question_and_its_normal_end_closes_as_ever()
    {
        var w = new World();
        w.Turn();
        w.Closing.Stopped();
        w.Turns(5);
        w.Closing.FlightStarted(simLinked: true);
        Assert.Null(w.View);
        w.Turns(5);
        w.Msfs = false;
        w.Turns(1);
        Assert.Equal("countdown", w.State);
        w.Turns(30);
        Assert.Equal([Sky, Pilot], w.Asked);
    }

    [Theory]
    [InlineData("a new Dispatch")]
    [InlineData("a flight under way")]
    [InlineData("MSFS back")]
    public void What_comes_before_the_answer_ends_that_wait(string what)
    {
        var w = new World { EndWaits = true }.Exit();
        w.Turns(10);
        if (what == "a new Dispatch") w.Closing.FlightStarted(simLinked: false);
        if (what == "a flight under way") w.OffBlocks = true;
        if (what == "MSFS back") w.Msfs = true;
        w.EndWaits = false;
        w.Turns(60);
        Assert.Empty(w.Asked);
        Assert.Null(w.View);
    }

    [Theory]
    [InlineData("notReported", ReportIs.None, SaidBy.Pilot, true)]
    [InlineData("reportUnproven", ReportIs.Sent, SaidBy.Pilot, true)]
    [InlineData("reportUnproven", ReportIs.Sent, SaidBy.TrackerLog, true)]
    [InlineData("notReported", ReportIs.Sent, SaidBy.TrackerLog, false)]
    [InlineData("", ReportIs.Sent, SaidBy.Pilot, false)]
    public void A_settled_report_lets_its_tracker_go(string because, ReportIs what, SaidBy by, bool goes) =>
        Assert.Equal(goes, ClosingRules.WithReportSettled(new(because), new(what, by, default))!.Because is null);

    /// <summary>The flight is found in doubt only while Pegasus waits: the five minutes begin once the pilot answered.</summary>
    [Fact]
    public void The_five_minutes_do_not_run_while_the_pilot_is_asked()
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NotReported }.Exit();
        w.Turns(40);
        w.EndWaits = true;
        w.Turns(3600);
        w.EndWaits = false;
        w.Turns(299);
        Assert.Equal("pegasus:waiting:notReported", w.Lines);
        w.Turns(2);
        Assert.Equal("pegasus:leftOpen:notReported", w.Lines);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_report_being_sent_keeps_Pegasus_open_and_is_waited_for_five_minutes(bool sentBeforeTheExit, bool restarted)
    {
        var w = new World { ToClose = [Pega], Pegasus = sentBeforeTheExit ? PegasusVerdict.SendUnproven : PegasusVerdict.NotReported }.Exit();
        w.Turns(40);
        w.Pegasus = PegasusVerdict.SendUnproven;
        w.Turns(200);
        Assert.Empty(w.Asked);
        Assert.Equal("pegasus:waiting:reportUnproven", w.Lines);
        if (restarted)
        {
            // A restarted Pegasus holds no flight.
            w.Pegasus = PegasusVerdict.NoFlight;
            w.Turns(1);
            Assert.Equal([Pega], w.Asked);
            Assert.Equal("closing", w.State);
            return;
        }
        w.Turns(3600);
        Assert.Empty(w.Asked);
        Assert.Equal("pegasus:leftOpen:reportUnproven", w.Lines);
        w.Running[Pega] = false;
        w.Turns(1);
        Assert.Null(w.View);
    }

    [Fact]
    public void A_Start_during_the_countdown_keeps_the_tools_open()
    {
        var w = new World().Exit();
        w.Turns(5);
        w.Closing.FlightStarted(simLinked: false);
        w.Turns(60);
        Assert.Empty(w.Asked);
        Assert.Null(w.View);
    }

    [Fact]
    public void A_Start_while_tools_close_keeps_their_answers()
    {
        var w = new World { ToClose = [Sky, Pega], Pegasus = PegasusVerdict.NotReported }.Exit();
        w.Turns(30);
        Assert.Equal([Sky], w.Asked);
        w.Closing.FlightStarted(simLinked: false);
        Assert.Equal("activeSky:closing:", w.Lines);
        w.Answer(Sky, CloseResult.LeftOpen, LeftOpen.StillOpen);
        Assert.Equal("activeSky:leftOpen:stillOpen", w.Lines);
        // The round is not the new flight's.
        Assert.Null(w.Closing.Over);
    }

    [Fact]
    public void A_Start_while_MSFS_exits_spends_that_exit_but_not_the_next()
    {
        var w = new World();
        w.Turn();
        w.Closing.FlightStarted(simLinked: false);
        w.Msfs = false;
        w.Turns(60);
        Assert.Empty(w.Asked);
        w.Msfs = true;
        w.Linked = true;
        w.Turns(10);
        w.Msfs = false;
        w.Linked = false;
        w.Turns(40);
        Assert.Equal([Sky, Pilot], w.Asked);
    }

    [Fact]
    public void Pegasus_without_a_flight_closes()
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NoFlight }.Exit();
        w.Turns(30);
        Assert.Equal([Pega], w.Asked);
    }

    [Fact]
    public void Pegasus_stays_when_its_log_cant_tell_and_a_later_clear_answer_closes_it()
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.CantTell }.Exit();
        w.Turns(90);
        Assert.Empty(w.Asked);
        w.Pegasus = null;
        w.Turns(5);
        Assert.Equal("pegasus:waiting:pegasusCantTell", w.Lines);
        w.Pegasus = PegasusVerdict.NoFlight;
        w.Turns(1);
        Assert.Equal([Pega], w.Asked);
    }

    [Theory]
    [InlineData("back")]
    [InlineData("tick")]
    [InlineData("gone")]
    [InlineData("off")]
    public void The_wait_for_Pegasus_ends(string how)
    {
        var w = new World { ToClose = [Pega], Pegasus = PegasusVerdict.NotReported }.Exit();
        w.Turns(31);
        if (how == "back") w.Msfs = true;
        if (how == "tick") w.ToClose = [];
        if (how == "gone") w.Running[Pega] = false;
        if (how == "off") w.On = false;
        w.Turns(1);
        Assert.Null(w.View);
        w.Msfs = false;
        w.Pegasus = PegasusVerdict.NoFlight;
        w.ToClose = [Pega];
        w.On = true;
        w.Running[Pega] = true;
        w.Turns(1);
        if (how == "back") Assert.Equal("countdown", w.State);
        else Assert.Empty(w.Asked);
    }

    [Fact]
    public void What_must_be_read_next_and_how_often()
    {
        var c = new ToolClosing();
        ClosingNeeds Needs(double at, bool on = true) => c.Needs(on, TimeSpan.FromSeconds(at));
        var running = new Dictionary<string, bool?> { [Pega] = true };
        void Step(double at, bool msfs, PegasusVerdict? verdict = null) =>
            c.Step(new([Pega], true, msfs, false, running, Guards(verdict)), TimeSpan.FromSeconds(at));

        Assert.Equal(ClosingNeeds.Nothing, Needs(0, on: false));
        Assert.Equal(ClosingNeeds.Msfs, Needs(1));
        Step(1, true);
        Assert.Equal(ClosingNeeds.Nothing, Needs(2));
        Assert.Equal(ClosingNeeds.MsfsAndTools, Needs(6));
        Step(6, false);
        Assert.Equal(ClosingNeeds.MsfsToolsAndGuards, Needs(7));
        Assert.Equal(ClosingNeeds.MsfsToolsAndGuards, Needs(8));
        for (var at = 8; at <= 36; at++) Step(at, false, PegasusVerdict.NotReported);
        Needs(36);
        Assert.Equal(ClosingNeeds.MsfsAndTools, Needs(37));
        Assert.Equal(ClosingNeeds.MsfsToolsAndGuards, Needs(42));
    }
}
