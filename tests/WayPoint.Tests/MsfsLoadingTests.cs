using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Dispatch pressed before MSFS runs: what the sim sends while it loads is not the aircraft moving.</summary>
public sealed class MsfsLoadingTests : IDisposable
{
    private static readonly SetupSettings Setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"),
        Member = MemberId.Parse(NetFacts.Cid), HandleTracker = true, ConnectForMe = true,
    };
    private readonly Rig _rig = new(setup: Setup);

    public void Dispose() => _rig.Dispose();

    private SavedState Saved()
    {
        _rig.Recorder.Flush(At(_rig.T));
        return _rig.Store.Load(_rig.Id)!.State;
    }

    private void Dispatch(string scenario, string? plan = null)
    {
        Assert.Equal(CommandResult.Ok, _rig.Session.Start(Plans.Start(scenario), At(0)));
        if (plan is null) return;
        var id = _rig.Session.FlightId!;
        var ticket = _rig.Session.TakeWantedRead() ?? _rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
        _rig.Session.PlanArrived(ticket, Plans.Read(plan, SimBriefAddress.StaticId(id)), At(1));
        _rig.T = 2;
    }

    [Theory]
    // Not on ground is believed, but for an aircraft read to stand still with no engine read running.
    [InlineData(false, 0.0, false, null, false)]
    [InlineData(false, 0.0, null, null, false)]
    [InlineData(false, 0.0, true, false, true)]
    [InlineData(false, 2.0, false, false, true)]
    [InlineData(false, null, false, false, true)]
    [InlineData(true, 0.0, false, true, false)]
    [InlineData(true, 2.0, false, true, true)]
    [InlineData(null, 0.0, true, null, false)]
    public void What_counts_as_in_the_air_and_as_moving(bool? onGround, double? speed, bool? engine, bool? grounded, bool moves)
    {
        var sample = Ground() with { OnGround = onGround, GroundSpeedKt = speed, EnginesRunning = [engine, engine, null, null] };
        Assert.Equal((grounded, moves), (FlightPresence.Grounded(sample), FlightPresence.Moves(sample)));
        Assert.Equal(grounded == false, FlightPresence.InAir(sample));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(null, false)]
    [InlineData(null, true)]
    public void Dispatch_survives_the_way_MSFS_loads(bool? running, bool menuFirst)
    {
        Dispatch(Tools.SimBriefOffline);
        var id = _rig.Id;
        foreach (var signal in MsfsLoads(At(_rig.T), Ground(), running, menuFirst))
        {
            _rig.Session.Handle(signal);
            _rig.Session.Tick(signal.At);
            Assert.Equal((FlightStatus.Open, true, signal.At), (_rig.Now.Flight!.Status, _rig.Now.Flight!.CanCancel, signal.At));
        }
        _rig.T += MsfsLoadSeconds;
        _rig.Parked(5);

        var state = Saved();
        Assert.Equal((false, false, 0, 0), (state.MovedUnseen, state.Detector.AirborneSeen, state.Flown.Count, state.Segment));
        Assert.False(_rig.Store.Load(id)!.Active);
        Assert.Equal((id, S.Prepare), (_rig.Id, _rig.Now.Stage.Id));
    }

    [Fact]
    public void Pegasus_begins_after_the_load()
    {
        _rig.Session.TrackerPresses = PegasusNames.Shipped.Steps();
        Dispatch(Tools.VamsysOffline, "vamsys.json");
        _rig.Loads().Parked(5);

        for (var i = 0; i < 2; i++)
            _rig.Session.TrackerTurn(At(_rig.T + i), TimeSpan.FromSeconds(i), true, true, Looks.Empty.Told(), _rig.Session.TrackerLogNow());

        Assert.Equal("refresh", _rig.Now.Tracker?.Step);
    }

    [Fact]
    public void The_vPilot_countdown_begins_after_the_load()
    {
        Dispatch(Tools.SimBriefVatsim, "matching.json");
        _rig.Loads().Parked(5);
        _rig.Session.ApplyNetwork(_rig.Session.NetworkRequest()!,
            new(new NetworkRead<NetworkFeed>.Got(new(At(_rig.T), [], [], []), At(_rig.T)),
                Filings: new NetworkRead<FilingList>.Got(new([NetFacts.Filed]), At(_rig.T))), At(_rig.T));

        _rig.Session.ClientTurn(At(_rig.T), TimeSpan.Zero, true, new VPilotState.Disconnected());

        Assert.Equal("connect", _rig.Now.Flight!.Asks.Single(a => a.Countdown is not null).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_flight_ended_around_the_connect_sends_nothing_more_and_a_late_connection_is_told(bool sent)
    {
        Dispatch(Tools.SimBriefVatsim, "matching.json");
        _rig.Loads().Parked(5);
        _rig.Session.ApplyNetwork(_rig.Session.NetworkRequest()!,
            new(new NetworkRead<NetworkFeed>.Got(new(At(_rig.T), [], [], []), At(_rig.T)),
                Filings: new NetworkRead<FilingList>.Got(new([NetFacts.Filed]), At(_rig.T))), At(_rig.T));
        var commands = 0;
        void Turn(int second, VPilotState link)
        {
            if (_rig.Session.ClientTurn(At(_rig.T), TimeSpan.FromSeconds(second), true, link) is { } given)
            {
                commands++;
                _rig.Session.ClientAnswered(given.FlightId, true, VPilotAnswer.Taken);
            }
        }
        for (var i = 0; i < (sent ? 12 : 5); i++) Turn(i, new VPilotState.Disconnected());
        Assert.Equal(sent ? 1 : 0, commands);
        var callsign = _rig.Now.Flight!.Plan!.Callsign!;
        Assert.Equal(CommandResult.Ok, _rig.Session.End(_rig.Id, At(_rig.T)));
        for (var i = 20; i < 40; i++) Turn(i, new VPilotState.Disconnected());
        Assert.Equal((sent ? 1 : 0, (string?)null), (commands, _rig.Now.StillConnected));
        Turn(41, new VPilotState.Connected(callsign, "XTWN"));
        Assert.Equal(sent ? callsign.ToUpperInvariant() : null, _rig.Now.StillConnected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stop_for_tonight_disconnects_only_on_the_second_press_and_names_only_what_is_known(bool filed)
    {
        Dispatch(Tools.SimBriefVatsim, "matching.json");
        _rig.Loads().Parked(5);
        _rig.Session.ApplyNetwork(_rig.Session.NetworkRequest()!,
            new(new NetworkRead<NetworkFeed>.Got(new(At(_rig.T), [], [], []), At(_rig.T)),
                Filings: new NetworkRead<FilingList>.Got(new(filed ? [NetFacts.Filed] : []), At(_rig.T))), At(_rig.T));
        var (id, callsign) = (_rig.Id, _rig.Now.Flight!.Plan!.Callsign!);
        VPilotState link = new VPilotState.Connected(callsign, "XTWN");
        Assert.Null(_rig.Session.ClientTurn(At(_rig.T), TimeSpan.Zero, true, link));
        Assert.Null(_rig.Session.DisconnectTonight());

        Assert.Equal(CommandResult.Ok, _rig.Session.StopForTonight(id, At(_rig.T)));
        for (var i = 1; i < 30; i++) Assert.Null(_rig.Session.ClientTurn(At(_rig.T), TimeSpan.FromSeconds(i), true, link));
        _rig.Session.ClosingSeen(new("asks", 1, null, []), closes: []);
        // No airline: a booking is never named.
        Assert.Equal(new ClosingStays(false, filed, true), _rig.Now.Closing!.Stays);

        // Another flight that left the blocks keeps its connection, until it is back on the stand.
        _rig.Parked(5).Taxi(20);
        Assert.True(_rig.Session.OffBlocksUnfinished());
        Assert.Null(_rig.Session.DisconnectTonight());
        _rig.Run(90, _ => Ground(0, false, lon: -25 + 20e-5));
        Assert.False(_rig.Session.OffBlocksUnfinished());
        var (of, command) = _rig.Session.DisconnectTonight()!.Value;
        Assert.Equal((id, false, true), (of, command.Connect, _rig.Session.Disconnecting));
        Assert.Null(_rig.Session.DisconnectTonight());
        _rig.Session.ClientAnswered(of, false, VPilotAnswer.Taken);
        Assert.Equal((false, (string?)null), (_rig.Session.Disconnecting, _rig.Now.StillConnected));
    }

    /// <summary>Pegasus and vPilot beside a sim that loads: a turn for each every second, as the program takes them.</summary>
    internal sealed class Programs(Rig rig)
    {
        /// <summary>Each page and the button on it, in the order a press leads through them.</summary>
        private static readonly (PegasusLook Look, TrackerStep Press)[] Pages =
            [(Looks.Notice, TrackerStep.Continue), (Looks.Empty, TrackerStep.Refresh), (Looks.Pilot(), TrackerStep.Next), (Looks.Booking, TrackerStep.Start)];

        public int Page;
        public readonly List<TrackerStep> Presses = [];
        public readonly List<VPilotCommand> Commands = [];
        /// <summary>The countdowns the page showed, by what they count to.</summary>
        public readonly List<string> Counted = [];
        private VPilotState _link = new VPilotState.Disconnected();

        public void Turn()
        {
            var (now, at) = (At(rig.T), TimeSpan.FromSeconds(rig.T));
            if (rig.T % 15 == 0 && rig.Session.NetworkRequest() is { } request)
                rig.Session.ApplyNetwork(request, new(new NetworkRead<NetworkFeed>.Got(new(now, [], [], []), now),
                    Filings: new NetworkRead<FilingList>.Got(new([NetFacts.Filed]), now)), now);
            if (rig.Session.TrackerWants(now, at)
                && rig.Session.TrackerTurn(now, at, true, true, Pages[Math.Min(Page, 3)].Look.Told(), rig.Session.TrackerLogNow()) is { } press)
            {
                Presses.Add(press.Step);
                Assert.Equal(Pages[Page].Press, press.Step);
                Assert.True(rig.Session.StillHandling(press.FlightId, press.Step, now));
                rig.Session.TrackerAnswered(press.FlightId, press.Step, new(PressResult.Pressed), at);
                Page++;
            }
            if (rig.Session.ClientTurn(now, at, true, _link) is { } given)
            {
                Commands.Add(given.Command);
                rig.Session.ClientAnswered(given.FlightId, given.Command.Connect, VPilotAnswer.Taken);
                _link = new VPilotState.Connected(given.Command.Callsign!, given.Command.Type);
            }
            if (rig.Now.Tracker is { SecondsLeft: 10 } counting) Counted.Add(counting.Step);
        }
    }

    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    [InlineData(null, false, 0)]
    // Pegasus stands on the booking page already: only Start Flight is left.
    [InlineData(true, false, 3)]
    [InlineData(null, false, 3)]
    public void Pegasus_and_vPilot_come_through_a_load_with_each_press_made_once(bool? running, bool menuFirst, int page)
    {
        _rig.Session.TrackerPresses = PegasusNames.Shipped.Steps();
        Dispatch(Tools.VamsysVatsim, "vamsys.json");
        var programs = new Programs(_rig) { Page = page };
        _rig.Loads(running: running, menuFirst: menuFirst, each: programs.Turn);
        for (var i = 0; i < 90; i++)
        {
            _rig.Parked(1);
            programs.Turn();
        }

        TrackerStep[] all = [TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start];
        Assert.Equal(all[page..], programs.Presses);
        Assert.Equal([true], programs.Commands.Select(c => c.Connect));
        // Start Flight was counted on the stand, cut by "not on ground", and counted again in full.
        if (page == 3) Assert.Equal(["start", "start"], programs.Counted);
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
    }

    /// <summary>Continue is counting down when the flight in the sim is replaced.</summary>
    private Programs CountingContinue()
    {
        _rig.Session.TrackerPresses = PegasusNames.Shipped.Steps();
        Dispatch(Tools.VamsysOffline, "vamsys.json");
        var programs = new Programs(_rig);
        _rig.Connect();
        for (var i = 0; i < 4; i++) { _rig.Parked(1); programs.Turn(); }
        Assert.Equal("continue", _rig.Now.Tracker!.Step);
        return programs;
    }

    [Fact]
    public void The_pilots_own_stop_stays_through_a_load()
    {
        var programs = CountingContinue();
        Assert.Equal(CommandResult.Ok, _rig.Session.LeaveTracker(_rig.Id, _rig.Now.Tracker!.Round));
        _rig.Load();
        for (var i = 0; i < 40; i++) { _rig.Parked(1); programs.Turn(); }
        Assert.Empty(programs.Presses);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_countdown_cut_by_a_load_or_by_MSFS_closing_starts_again_in_full(bool closes)
    {
        var programs = CountingContinue();
        if (closes) _rig.Close().Connect();
        else _rig.Load();
        for (var i = 0; i < 10; i++) { _rig.Parked(1); programs.Turn(); }
        Assert.Empty(programs.Presses);
        for (var i = 0; i < 8; i++) { _rig.Parked(1); programs.Turn(); }
        Assert.Equal([TrackerStep.Continue], programs.Presses);
    }

    [Fact]
    public void One_Resume_is_enough_when_MSFS_closed_and_loads_again()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Taxi(15).Close();
        var id = _rig.Id;
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, At(_rig.T)));
        _rig.Loads().Parked(3);
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
    }

    /// <summary>Seconds in which the sim is looked at and nothing is read.</summary>
    private void Unread(int seconds, Action? each = null)
    {
        for (var i = 0; i < seconds; i++)
        {
            _rig.T++;
            _rig.Session.Tick(At(_rig.T));
            each?.Invoke();
        }
    }

    private void NotAsked() => Assert.Equal((FlightStatus.Open, null), (_rig.Now.Flight!.Status, _rig.Now.Flight!.HungAsk));

    [Theory]
    [InlineData("load")]
    [InlineData("pause")]
    [InlineData("menu")]
    [InlineData("asleep")]
    [InlineData("the same reading")]
    public void Twelve_minutes_of_a_load_a_pause_the_menu_or_a_sleeping_PC_are_no_silence(string what)
    {
        const int Long = 12 * 60;
        Dispatch(Tools.SimBriefOffline);
        if (what == "load")
        {
            // The aircraft is held at 0N 90E, and the flight comes after the wait.
            var start = At(_rig.T);
            var signals = MsfsLoads(start, Ground()).ToList();
            foreach (var signal in signals.Where(s => s.At <= start.AddSeconds(6))) _rig.Session.Handle(signal);
            _rig.T += 6;
            Unread(Long, NotAsked);
            foreach (var signal in signals.Where(s => s.At > start.AddSeconds(6))) _rig.Session.Handle(signal with { At = signal.At.AddSeconds(Long) });
            _rig.T += MsfsLoadSeconds;
            _rig.Taxi(15);
        }
        else _rig.Loads().Taxi(15);
        Assert.True(_rig.Now.Flight!.Active);

        if (what == "pause") _rig.Pause(8);
        if (what == "menu") _rig.Send(at => new SimRunning(at, false));
        if (what == "asleep")
        {
            _rig.T += 8 * 3600;
            Unread(100, NotAsked);
        }
        else if (what == "the same reading") for (var i = 0; i < Long; i++) { _rig.Run(1, _ => Ground(0, true)); NotAsked(); }
        else if (what != "load") Unread(Long, NotAsked);
        if (what == "pause") _rig.Pause(0);
        if (what == "menu") _rig.Send(at => new SimRunning(at, true));

        _rig.Run(5, _ => Ground(0, true));
        var last = At(_rig.T - 1);
        Unread(118, NotAsked);
        Unread(1);
        Assert.Equal(last, _rig.Now.Flight!.HungAsk?.Since);
        _rig.T++;
        _rig.Run(1, _ => Ground(0, true));
        NotAsked();
    }

    [Fact]
    public void An_hour_of_silence_changes_no_status_and_asks_once_until_the_sim_is_read_again()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Taxi().Climb();
        var id = _rig.Id;
        var last = At(_rig.T - 1);
        Unread(130);
        // It waits for the pilot and makes no notification: there is no sound, whatever the phase.
        var (asked, others) = (_rig.Now, _rig.Now with { Flight = _rig.Now.Flight! with { HungAsk = null } });
        Assert.Equal((last, OpenAsks.Count(others) + 1), (asked.Flight!.HungAsk!.Since, OpenAsks.Count(asked)));
        Assert.Equal(ToastRules.Wanted(others).Select(x => x.Tag), ToastRules.Wanted(asked).Select(x => x.Tag));
        Unread(3600, () => Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status));
        Assert.Equal(last, _rig.Now.Flight!.HungAsk!.Since);

        Assert.Equal(CommandResult.NotInterrupted, _rig.Session.PressHung(id, HungPress.Crashed, last.AddSeconds(-1), At(_rig.T)));
        Assert.Equal(CommandResult.NotInterrupted, _rig.Session.PressHung(id, HungPress.Crashed, null, At(_rig.T)));
        for (var i = 0; i < 2; i++) Assert.Equal(CommandResult.Ok, _rig.Session.PressHung(id, HungPress.Wait, last, At(_rig.T)));
        Unread(3600, NotAsked);
        Assert.Equal((id, OpenAsks.Count(others)), (_rig.Id, OpenAsks.Count(_rig.Now)));

        // The next silence is another question, and the old one's answer is over.
        _rig.T++;
        _rig.Run(5, _ => Air(2600, 80));
        Assert.Equal(CommandResult.NotInterrupted, _rig.Session.PressHung(_rig.Id, HungPress.Crashed, last, At(_rig.T)));
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        Unread(130);
        Assert.True(_rig.Now.Flight!.HungAsk!.Since > last);
    }

    [Fact]
    public void While_an_emergency_is_on_nothing_is_asked_and_no_answer_is_taken()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Taxi().Climb();
        var last = At(_rig.T - 1);
        Assert.Equal(CommandResult.Ok, _rig.Session.Emergency(_rig.Id, true, At(_rig.T)));
        Unread(130, NotAsked);
        foreach (var press in Enum.GetValues<HungPress>()) Assert.Equal(CommandResult.NotInterrupted, _rig.Session.PressHung(_rig.Id, press, last, At(_rig.T)));
        NotAsked();
        Assert.Equal(CommandResult.Ok, _rig.Session.Emergency(_rig.Id, false, At(_rig.T)));
        Assert.Equal(last, _rig.Now.Flight!.HungAsk?.Since);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_crashed_does_what_the_closing_of_MSFS_does(bool lands)
    {
        using var closed = new Rig(setup: Setup);
        string Told(Rig rig)
        {
            var now = rig.Now;
            return System.Text.Json.JsonSerializer.Serialize(new { now.Sim, now.Stage, now.Flight, now.Recorder }).Replace(rig.Id, "id").Replace(now.Flight!.StaticId ?? "no plan", "plan");
        }
        foreach (var rig in new[] { _rig, closed })
        {
            rig.T = 2;
            Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.SimBriefOffline), At(0)));
            rig.Loads().Taxi().Climb();
            if (lands) rig.Run(10, t => Air(2600, t)).Run(10, t => Ground(30, true, lon: Air(0, t).Longitude!.Value));
            for (var i = 0; i < 130; i++) rig.Session.Tick(At(++rig.T));
        }
        Assert.Equal(CommandResult.Ok, _rig.Session.PressHung(_rig.Id, HungPress.Crashed, _rig.Now.Flight!.HungAsk!.Since, At(_rig.T)));
        closed.Close();
        if (!lands) Assert.Equal((FlightStatus.Interrupted, InterruptionCause.SimClosed), (_rig.Now.Flight!.Status, _rig.Now.Flight!.Interruption!.Cause));
        Assert.Equal(Told(closed), Told(_rig));

        // The program ends after it, and the sim that comes then is as any other.
        _rig.Close();
        Assert.Equal(Told(closed), Told(_rig));
        foreach (var rig in new[] { _rig, closed }) rig.Connect().Run(3, t => Air(2600, t));
        Assert.Equal(Told(closed), Told(_rig));
    }

    [Fact]
    public void A_sim_that_was_called_crashed_and_goes_on_is_read_again_under_the_question()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Taxi().Climb();
        Unread(130);
        _rig.Session.PressHung(_rig.Id, HungPress.Crashed, _rig.Now.Flight!.HungAsk!.Since, At(_rig.T));
        Assert.Equal(SimState.Off, _rig.Now.Sim.State);
        _rig.T++;
        _rig.Run(5, _ => Air(2600, 80));
        Assert.Equal((SimState.Running, FlightStatus.Interrupted), (_rig.Now.Sim.State, _rig.Now.Flight!.Status));
        Unread(200);
        Assert.Null(_rig.Now.Flight!.HungAsk);
        _rig.T++;
        _rig.Run(1, _ => Air(2600, 80));
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        _rig.Run(3, _ => Air(2600, 80));
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
    }

    [Fact]
    public void A_real_take_off_after_the_load_counts()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Parked().Taxi();
        Assert.Equal(S.TaxiOut, _rig.Now.Stage.Id);
        _rig.Climb();
        Assert.Equal(S.Climb, _rig.Now.Stage.Id);
        Assert.True(Saved().Detector.AirborneSeen);
        Assert.True(_rig.Store.Load(_rig.Id)!.Active);
    }

    [Fact]
    public void Another_flight_loaded_after_taxi_still_interrupts()
    {
        Dispatch(Tools.SimBriefOffline);
        _rig.Loads().Taxi(15).Load();
        Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        Assert.True(Saved().MovedUnseen);
    }
}
