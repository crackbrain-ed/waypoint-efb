using System.Text.Json;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.VPilot;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>An open flight can always be ended, and what wayPoint waits for or gives up on is said with what to do next.</summary>
public sealed class NoDeadEndsTests
{
    // End this flight

    [Fact]
    public void A_flight_in_the_air_is_ended_by_hand_and_kept_as_incomplete()
    {
        using var rig = new Rig(setup: Plans.Setup).Connect();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.SimBriefOffline), At(0)));
        rig.Parked().Taxi().Climb();
        var id = rig.Id;
        Assert.Equal((S.Climb, false), (rig.Now.Stage.Id, rig.Now.Flight!.CanCancel));
        Assert.True(rig.Session.OffBlocksUnfinished());

        Assert.Equal(CommandResult.Ok, rig.Session.End(id, At(rig.T)));

        Assert.Null(rig.Now.Flight);
        Assert.True(rig.Session.CanStart);
        Assert.False(rig.Session.OffBlocksUnfinished());
        var kept = rig.Store.Load(id)!;
        Assert.Equal((FlightStatus.Incomplete, (DateTimeOffset?)At(rig.T)), (kept.Status, kept.EndedAt));
        Assert.True(rig.Count($"track_samples WHERE flight_id = '{id}'") > 60);
        Assert.Null(rig.Store.LoadUnfinished());
        Assert.Equal(CommandResult.NotOpen, rig.Session.End(id, At(rig.T)));
    }

    [Fact]
    public void After_the_end_the_moving_aircraft_begins_nothing_until_the_next_Dispatch()
    {
        using var rig = new Rig(setup: Plans.Setup).Connect();
        rig.Parked().Taxi().Climb();
        var id = rig.Id;
        Assert.Equal(CommandResult.Ok, rig.Session.End(id, At(rig.T)));
        rig.Level(20);
        Assert.Null(rig.Now.Flight);
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.SimBriefOffline), At(rig.T)));
        Assert.NotEqual(id, rig.Id);
    }

    [Fact]
    public void Another_interrupted_or_completed_flight_is_not_ended()
    {
        using var rig = new Rig().Connect();
        rig.Parked().Taxi().Climb();
        Assert.Equal(CommandResult.NotOpen, rig.Session.End("other", At(rig.T)));
        rig.Close();
        Assert.Equal(FlightStatus.Interrupted, rig.Now.Flight!.Status);
        Assert.Equal(CommandResult.NotOpen, rig.Session.End(rig.Id, At(rig.T)));
        Assert.Equal(FlightStatus.Interrupted, rig.Now.Flight!.Status);
    }

    [Fact]
    public void An_end_that_can_not_be_saved_leaves_the_flight_open()
    {
        using var folder = new TempFolder();
        using var inner = FlightStore.Open(folder.Db);
        var store = new FailsOnce(inner);
        var session = new FlightSession(new FlightRecorder(store), new(), new());
        session.Handle(new SimConnected(At(0), "MSFS 2024"));
        session.Handle(new SimFlightLoaded(At(0), false, true));
        session.Handle(new SimRunning(At(0), true));
        for (var t = 0; t < 30; t++) session.Handle(new SimSampled(At(t), Ground(10, true, lon: -25 + t * 1e-5)));
        session.Tick(At(30));
        var id = session.FlightId!;
        store.Fail = true;
        Assert.Equal(CommandResult.StoreUnavailable, session.End(id, At(31)));
        var flight = session.Snapshot(At(31)).Flight!;
        Assert.Equal((id, FlightStatus.Open, (DateTimeOffset?)null), (flight.Id, flight.Status, flight.EndedAt));
        store.Fail = false;
        Assert.Equal(CommandResult.Ok, session.End(id, At(40)));
        Assert.Equal(FlightStatus.Incomplete, inner.Load(id)!.Status);
    }

    // vPilot

    private static readonly VPilotState Off = new VPilotState.Disconnected();

    private static VPilotFacts Ready => new(true, Off, true, "XAMPLE1", "XTWN", false, true, true, true, true, false, false, true, false);

    private TimeSpan _at;
    private readonly VPilotHandling _vpilot = new("f", false, false);

    /// <summary>Looks once a second; every command is answered, and the seconds of the commands come back.</summary>
    private List<int> Looks(VPilotFacts facts, int seconds, VPilotAnswer answer)
    {
        List<int> sent = [];
        for (var i = 0; i < seconds; i++)
        {
            _at += TimeSpan.FromSeconds(1);
            if (_vpilot.Step(facts, _at) is null) continue;
            sent.Add((int)_at.TotalSeconds);
            _vpilot.Answered(true, answer);
        }
        return sent;
    }

    [Fact]
    public void A_sim_that_is_not_ready_is_asked_four_times_half_a_minute_apart_and_then_the_pilot_may_press()
    {
        var sent = Looks(Ready, 12, VPilotAnswer.SimNotReady);
        Assert.Single(sent);
        Assert.Equal("vPilot says the sim isn't ready yet. wayPoint asks again in 30 s. Nothing to press.", _vpilot.Words.Connect);
        Assert.Equal(("wayPoint connects vPilot", true, false), (_vpilot.Words.ConnectTitle, _vpilot.Words.ConnectWorks, _vpilot.CanAgain));
        Assert.False(_vpilot.Again());

        sent.AddRange(Looks(Ready, 600, VPilotAnswer.SimNotReady));
        Assert.Equal(VPilotHandling.MaxAsks, sent.Count);
        Assert.All(sent.Zip(sent.Skip(1)), p => Assert.InRange(p.Second - p.First, 40, 43));
        Assert.Equal("vPilot says the sim still isn't ready. wayPoint asked 4 times and stops. Connect in vPilot, or press Try again.", _vpilot.Words.Connect);
        Assert.Equal((null, false, true), (_vpilot.Words.ConnectTitle, _vpilot.Words.ConnectWorks, _vpilot.CanAgain));

        Assert.True(_vpilot.Again());
        Assert.False(_vpilot.Again());
        Assert.Single(Looks(Ready, 120, VPilotAnswer.SimNotReady));
        Assert.True(_vpilot.CanAgain);
    }

    [Fact]
    public void A_connect_that_failed_is_tried_again_only_by_the_pilot()
    {
        Assert.Single(Looks(Ready, 300, VPilotAnswer.Failed));
        Assert.Equal("vPilot could not connect. Connect in vPilot, or press Try again.", _vpilot.Words.Connect);
        Assert.True(_vpilot.Again());
        Assert.Single(Looks(Ready, 30, VPilotAnswer.Taken));
    }

    [Theory]
    [InlineData(VPilotAnswer.NoAnswer)]
    [InlineData(VPilotAnswer.Taken)]
    [InlineData(VPilotAnswer.AlreadyConnected)]
    public void What_may_have_been_a_connect_is_never_asked_again(VPilotAnswer answer)
    {
        Assert.Single(Looks(Ready, 300, answer));
        Assert.False(_vpilot.Again());
        Assert.Single([1, .. Looks(Ready, 300, answer)]);
    }

    [Theory]
    [InlineData("own")]
    [InlineData("other")]
    [InlineData("feed")]
    [InlineData("offBlocks")]
    [InlineData("skipped")]
    public void Once_the_pilot_connected_left_or_answered_wayPoint_never_asks_again(string what)
    {
        Assert.Single(Looks(Ready, 12, VPilotAnswer.SimNotReady));
        Looks(what switch
        {
            "own" => Ready with { Link = new VPilotState.Connected("XAMPLE1", "XTWN") },
            "other" => Ready with { Link = new VPilotState.Connected("OTHER1", "XTWN") },
            "feed" => Ready with { OnlineInFeed = true },
            "offBlocks" => Ready with { BeforeOffBlocks = false },
            _ => Ready with { ConnectSkipped = true },
        }, 3, VPilotAnswer.Taken);
        // Back to how it was: the pilot disconnected by hand.
        Assert.Empty(Looks(Ready, 300, VPilotAnswer.Taken));
        Assert.False(_vpilot.CanAgain);
    }

    [Fact]
    public void Stop_in_a_later_countdown_is_final()
    {
        Looks(Ready, 12, VPilotAnswer.SimNotReady);
        Assert.Empty(Looks(Ready, 33, VPilotAnswer.SimNotReady));
        Assert.True(_vpilot.Stop(_vpilot.Counting!.Round));
        Assert.Empty(Looks(Ready, 300, VPilotAnswer.Taken));
        Assert.Equal((false, "Stopped. Connect in vPilot with this callsign and type."), (_vpilot.CanAgain, _vpilot.Words.Connect));
    }

    [Theory]
    [InlineData("paused", "Waiting for the sim to be unpaused. Then wayPoint connects vPilot.")]
    [InlineData("sim", "Waiting for MSFS. Then wayPoint connects vPilot. Nothing to press.")]
    [InlineData("airport", "Waiting for the aircraft to stand at its departure airport. Then wayPoint connects vPilot.")]
    [InlineData("filing", "VATSIM doesn't show a filing that matches your plan. wayPoint connects vPilot once it does.")]
    [InlineData("screen", "wayPoint waits for an open, unlocked screen before it connects.")]
    public void A_cut_countdown_says_on_what_it_waits_and_starts_again(string what, string said)
    {
        var cut = what switch
        {
            "paused" => Ready with { SimRunning = false, SimPaused = true },
            "sim" => Ready with { SimRunning = false, AtOrigin = false, OnGround = false },
            "airport" => Ready with { AtOrigin = false },
            "filing" => Ready with { FilingAgrees = false },
            _ => Ready with { ScreenSeen = false },
        };
        Looks(cut, 3, VPilotAnswer.Taken);
        Assert.False(_vpilot.Waits);
        Looks(Ready, 5, VPilotAnswer.Taken);
        Looks(cut, 5, VPilotAnswer.Taken);
        Assert.Equal((true, said, "wayPoint connects vPilot"), (_vpilot.Waits, _vpilot.Words.Connect, _vpilot.Words.ConnectTitle));
        // Only what ends without the pilot counts as wayPoint at work.
        Assert.Equal(what == "sim", _vpilot.Words.ConnectWorks);
        Assert.Single(Looks(Ready, 12, VPilotAnswer.Taken));
        Assert.False(_vpilot.Waits);
    }

    [Fact]
    public void The_page_is_told_that_a_line_is_wayPoints_own()
    {
        var ask = new AskView("connect", "current", "seen", "t", "l", At(0), null, null);
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Contains("\"said\":true", JsonSerializer.Serialize(ask with { Said = true }, web));
        Assert.DoesNotContain("said", JsonSerializer.Serialize(ask, web));
    }

    // Pegasus

    private static readonly PegasusNames Names = PegasusNames.Shipped with
    {
        Controls = [.. Enum.GetValues<PegasusControl>().Select(c => new PegasusName(c, c.ToString(), true))],
    };

    private static PegasusFacts Prepare => new(
        Submits: false, Booked: true, Running: true, SimRunning: true, SimGone: false, Unmoved: true, OnStand: false,
        AtOrigin: true, AtDestination: false, OnGround: true, StoodStill: true, EnginesOff: true, BrakeSet: true,
        new(true, false, 0, 0, 0), ScreenSeen: true, Look: null, LogAtLook: null) { RefreshAsk = true, StartAsk = true, Destination = "XEXB" };

    [Theory]
    [InlineData("simGone", "Waiting for MSFS to run. Then wayPoint presses refresh in Pegasus. Nothing to press.")]
    [InlineData("notRunning", "Waiting for Pegasus to run. Then wayPoint presses refresh in Pegasus.")]
    [InlineData("unseen", "wayPoint presses refresh in Pegasus for you.")]
    [InlineData("ready", "wayPoint presses refresh in Pegasus for you. Nothing to press.")]
    public void The_refresh_ask_says_that_wayPoint_presses_and_on_what_it_waits(string what, string said)
    {
        var handling = new PegasusHandling("f", Names, _ => false);
        var facts = what switch
        {
            "simGone" => Prepare with { SimGone = true, SimRunning = null },
            "notRunning" => Prepare with { Running = false },
            "unseen" => Prepare with { ScreenSeen = false },
            _ => Prepare,
        };
        for (var i = 1; i < 4; i++) handling.Step(facts with { Look = global::WayPoint.Tests.Looks.Empty, LogAtLook = facts.Log }, TimeSpan.FromSeconds(i));
        Assert.Equal(new PegasusOwnWords("wayPoint refreshes Pegasus", said,
            what == "unseen" ? "wayPoint waits for an open, unlocked screen before it presses." : null) { Works = what is "simGone" or "ready" }, handling.Words.Refresh);
        // A look that only asks whether it is due keeps what the last one saw.
        handling.Wants(facts with { Running = null, ScreenSeen = false }, TimeSpan.FromSeconds(60));
        Assert.Equal(said, handling.Words.Refresh!.Line);
    }

    [Theory]
    [InlineData("paused", "Waiting for the sim to be unpaused. Then wayPoint starts the flight in Pegasus.")]
    [InlineData("noData", "Waiting for data from MSFS. Then wayPoint starts the flight in Pegasus. Nothing to press.")]
    [InlineData("airport", "Waiting for the aircraft to stand at its departure airport. Then wayPoint starts the flight in Pegasus.")]
    [InlineData("ready", "wayPoint starts the flight in Pegasus once your booking shows there. Nothing to press.")]
    public void The_start_ask_says_on_what_it_waits(string what, string said)
    {
        var handling = new PegasusHandling("f", Names, _ => false);
        var facts = (what switch
        {
            "paused" => Prepare with { SimRunning = false },
            "noData" => Prepare with { SimRunning = null },
            "airport" => Prepare with { AtOrigin = null },
            _ => Prepare,
        });
        handling.Wants(facts, TimeSpan.FromSeconds(1));
        handling.Step(facts with { Look = null }, TimeSpan.FromSeconds(2));
        Assert.Equal(said, handling.Words.Start!.Line);
        Assert.Equal(said.EndsWith("Nothing to press."), handling.Words.Start.Works);
        // The refresh is the pilot's: nothing of wayPoint's shows the booking any more.
        handling.Wants(facts with { RefreshAsk = false }, TimeSpan.FromSeconds(3));
        Assert.Null(handling.Words.Start);
    }

    [Fact]
    public void A_step_held_for_the_screen_names_the_pause_once_the_screen_is_open()
    {
        var handling = new PegasusHandling("f", Names, _ => false);
        handling.Step(Prepare with { Look = global::WayPoint.Tests.Looks.Empty, ScreenSeen = false }, TimeSpan.FromSeconds(1));
        Assert.NotNull(handling.Words.Refresh!.Note);
        handling.Step(Prepare with { Look = global::WayPoint.Tests.Looks.Empty, SimGone = true }, TimeSpan.FromSeconds(2));
        Assert.Equal((null, "Waiting for MSFS to run. Then wayPoint presses refresh in Pegasus. Nothing to press."),
            (handling.Words.Refresh!.Note, handling.Words.Refresh.Line));
    }

    [Fact]
    public void Left_to_the_pilot_moved_or_not_booked_the_pilots_words_stay()
    {
        var handling = new PegasusHandling("f", Names, _ => false);
        for (var i = 1; i < 4; i++) handling.Step(Prepare with { Look = global::WayPoint.Tests.Looks.Empty }, TimeSpan.FromSeconds(i));
        Assert.True(handling.Leave(handling.View!.Round));
        Assert.Null(handling.Words.Refresh);
        var moved = new PegasusHandling("f", Names, _ => false);
        moved.Step(Prepare with { Unmoved = false }, TimeSpan.FromSeconds(1));
        Assert.Equal((null, null), (moved.Words.Refresh, moved.Words.Start));
        Assert.Equal("An engine ran or the aircraft moved, so wayPoint presses nothing more in Pegasus. Start the flight there yourself.", moved.Words.Note);
        var unbooked = new PegasusHandling("f", Names, _ => false);
        unbooked.Step(Prepare with { Booked = false }, TimeSpan.FromSeconds(1));
        Assert.Null(unbooked.Words.Refresh);
    }
}
