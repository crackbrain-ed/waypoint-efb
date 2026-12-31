using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public abstract partial class PlanSessionSetUp
{
    protected static readonly VPilotState Connected = new VPilotState.Connected("XAMPLE1", "XTWN");
    protected static readonly VPilotState Off = new VPilotState.Disconnected();
    protected static readonly AtcSaid Hello = new(MessageKind.Private, "EDDF_APP", null, "WPT101, hello");

    protected void VPilot(VPilotState link) => _session.ClientTurn(At(_t), TimeSpan.FromSeconds(_t), true, link);

    /// <summary>A feed with ATC. SUEO_FSS is the outline over the invented airports.</summary>
    protected void Feed(NetworkPilot? pilot, params string[] online) => Feed(pilot, PlacesTold.Known, online);

    protected void Feed(NetworkPilot? pilot, PlacesTold places, params string[] online)
    {
        var ticket = _session.NetworkRequest()!;
        _session.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(
            Plugins.VatsimPlugged.Online(At(_t), Dated(pilot), online) with { Places = places }, At(_t))), At(_t));
    }
}

/// <summary>"ATC is calling you" and a connection to VATSIM that ended in flight, by the session.</summary>
public sealed partial class PlanSessionTests
{
    [Fact]
    public void ATC_where_the_aircraft_is_shows_while_the_feed_is_fresh()
    {
        Online();
        Assert.Null(Flight(_t).Atc);
        Taxi();
        Assert.Equal("No connection to VATSIM.", Flight(_t).Atc!.Why);
        Feed(Pilot(), "SUEO_FSS", "XEXB_TWR", "SU_OBS");
        Assert.Equal("SUEO_FSS", Assert.Single(Flight(_t).Atc!.Here).Callsign);
        // Who is online was read, and only where they are was not.
        Go(16, _ => Ground());
        Feed(Pilot(), PlacesTold.CantTell, "SUEO_FSS");
        Go(16, _ => Ground());
        Assert.Equal(("cantTell", "The sectors of VATSIM are not known."), (Flight(_t).Atc!.State, Flight(_t).Atc!.Why));
        Feed(Pilot(), "SUEO_FSS", "XEXB_TWR", "SU_OBS");
        Climb();
        Go(150, t => Air(8000, t));
        Assert.Equal(("cantTell", false), (Flight(_t).Atc!.State, Flight(_t).Atc!.HereKnown));
        Feed(Pilot(), "SUEO_FSS");
        Go(15, t => Air(8000, t));
        Feed(Pilot(), "SUEO_FSS", "XEXB_TWR");
        Assert.Equal("XEXB_TWR is online", Assert.Single(Flight(_t).Alerts!).Title);
        Assert.Equal(CommandResult.Ok, _session.ClearMessages(_session.FlightId!));
        Assert.Single(Flight(_t).Alerts!);
    }

    [Fact]
    public void The_spans_come_with_the_feed_s_round_and_are_worked_out_once_in_it()
    {
        Online();
        Taxi();
        Assert.Empty(Flight(_t).Atc!.Spans);
        Feed(Pilot(), "SUEO_FSS");
        Go(16, _ => Ground());
        var spans = Flight(_t).Atc!.Spans;
        Assert.Contains(spans, s => s is { Kind: "station", Callsign: "SUEO_FSS", FromNm: 0, Here: true });
        // Not again with every second, and by no request of their own.
        Go(5, _ => Ground());
        Assert.Same(spans, Flight(_t).Atc!.Spans);
        Feed(Pilot());
        Go(16, _ => Ground());
        Assert.DoesNotContain(Flight(_t).Atc!.Spans, s => s.Kind == "station");
        // An old feed says nothing any more.
        Go(150, _ => Ground());
        Assert.Equal(("cantTell", 0), (Flight(_t).Atc!.State, Flight(_t).Atc!.Spans.Count));
    }

    [Fact]
    public void A_place_the_sim_gives_between_two_flights_is_nobodys()
    {
        Online();
        Taxi();
        Feed(Pilot(), "SUEO_FSS");
        Go(16, _ => Ground());
        Feed(Pilot(), "SUEO_FSS");
        Assert.Equal("SUEO_FSS", Assert.Single(Flight(_t).Atc!.Here).Callsign);
        _session.Handle(new SimRunning(At(_t), false));
        Go(2, _ => Ground());
        Feed(Pilot(), "SUEO_FSS");
        Assert.False(Flight(_t).Atc!.HereKnown);
    }

    [Fact]
    public void A_flight_without_VATSIM_has_no_ATC_rows()
    {
        Connect(0);
        Picked();
        Run(2, 5, _ => Ground());
        Assert.Null(Flight(10).Atc);
    }
}

public abstract partial class PlanSessionSetUp
{
    protected FlightAlert? OffAlert => Flight(_t).Alerts?.SingleOrDefault(a => a.Kind == ToastKind.OffNetwork);

    protected void Enroute()
    {
        Taxi();
        Climb();
        Go(150, t => Air(8000, t));
        Assert.False(Flight(_t).Quiet);
    }
}

public sealed partial class PlanSessionTests
{
    [Fact]
    public void The_plugin_says_the_connection_ended_in_flight_and_that_it_is_back()
    {
        Online();
        VPilot(Connected);
        Enroute();
        VPilot(Connected);
        Assert.Null(Flight(_t).OffSince);
        var at = At(_t);
        VPilot(Off);
        Assert.Equal(at, Flight(_t).OffSince);
        Assert.Equal(("You are off VATSIM", $"The connection ended at {at.UtcDateTime:HH:mm}Z. Not known why. Reconnect or stay off on the flight page."),
            (OffAlert!.Title, OffAlert.Body));
        Assert.False(OffAlert.Connected);
        // The feed still shows the pilot for a while: the plugin's word counts.
        Feed(Pilot());
        Assert.NotNull(Flight(_t).OffSince);
        Go(5, t => Air(8000, t));
        VPilot(Connected);
        Assert.Null(Flight(_t).OffSince);
        Assert.Null(OffAlert);
        // Lost a second time, it is told a second time.
        VPilot(Off);
        Assert.NotNull(OffAlert);
    }

    /// <summary>A later logon ends it with the next feed; any other entry may still be the connection before.</summary>
    [Theory]
    [InlineData(null, null, false)]
    [InlineData(0, 0, false)]
    [InlineData(5, 0, false)]
    [InlineData(null, 400, false)]
    [InlineData(0, null, false)]
    [InlineData(0, 400, true)]
    public void Without_the_plugin_two_fresh_feeds_in_a_row_show_it(int? before, int? after, bool proven)
    {
        _since = before is { } b ? At(b) : null;
        Online();
        Feed(Pilot());
        Enroute();
        Feed(Pilot());
        Go(15, t => Air(8000, t));
        var at = At(_t);
        Feed(null);
        // The same feed once more is not a second one.
        Feed(null);
        Assert.Null(Flight(_t).OffSince);
        Go(15, t => Air(8000, t));
        Feed(null);
        Assert.Equal(at, Flight(_t).OffSince);
        _since = after is { } a ? At(a) : null;
        Go(15, t => Air(8000, t));
        Feed(Pilot());
        Assert.Equal(proven, Flight(_t).OffSince is null);
        Go(45, t => Air(8000, t));
        Feed(Pilot());
        Assert.Null(Flight(_t).OffSince);
        Assert.Null(OffAlert);
    }

    [Fact]
    public void A_feed_with_the_pilot_between_two_without_starts_the_count_again()
    {
        Online();
        Feed(Pilot());
        Enroute();
        foreach (var pilot in new[] { null, Pilot(), null })
        {
            Go(15, t => Air(8000, t));
            Feed(pilot);
        }
        Assert.Null(Flight(_t).OffSince);
    }

    [Fact]
    public void Vpilot_closed_is_seen_by_the_feed()
    {
        Online();
        VPilot(Connected);
        Enroute();
        VPilot(Connected);
        VPilot(new VPilotState.None());
        for (var i = 0; i < 2; i++)
        {
            Go(15, t => Air(8000, t));
            Feed(null);
        }
        Assert.NotNull(Flight(_t).OffSince);
    }

    [Fact]
    public void Never_connected_or_not_filed_before_off_blocks_it_says_nothing_then_or_later()
    {
        Online();
        VPilot(Off);
        VPilot(Connected);
        VPilot(Off);
        Assert.Null(Flight(_t).OffSince);
        Enroute();
        VPilot(Off);
        Feed(null);
        Go(15, t => Air(8000, t));
        Feed(null);
        Assert.Null(Flight(_t).OffSince);
        Assert.Null(OffAlert);
    }

    [Fact]
    public void A_finished_flight_says_nothing_of_it()
    {
        Online();
        VPilot(Connected);
        Enroute();
        VPilot(Off);
        Assert.NotNull(Flight(_t).OffSince);
        Land();
        VPilot(Off);
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        Assert.Null(Flight(_t).OffSince);
        Assert.Null(OffAlert);
    }

    [Theory]
    [InlineData(5_000, true)]
    [InlineData(0, false)]
    public void The_way_down_is_quiet_by_the_height_over_the_destination(int elevation, bool quiet)
    {
        _change = p => p with { Origin = p.Origin with { ElevationFt = 0 }, Destination = Near(p).Destination with { ElevationFt = elevation } };
        Online();
        Taxi();
        Climb();
        Go(300, t => Air(16_000, t));
        Assert.False(Flight(_t).Quiet);
        var from = _t;
        Go(100, t => Air(16_000 - (t - from) * 30, t));
        Assert.Equal((FlightStage.Descent, quiet), (_session.Snapshot(At(_t)).Stage.Id, Flight(_t).Quiet));
    }

    [Fact]
    public void In_a_critical_phase_the_end_waits_and_shows_afterwards_only_if_still_true_and_a_message_passes()
    {
        Online();
        VPilot(Connected);
        Taxi();
        Climb();
        Assert.True(Flight(_t).Quiet);
        VPilot(Off);
        Assert.True(_session.MessageArrived(Hello, At(_t)));
        Assert.Null(Flight(_t).OffSince);
        Assert.Single(Flight(_t).Messages!);
        Assert.Equal(ToastKind.AtcMessage, Assert.Single(Flight(_t).Alerts!).Kind);
        VPilot(Connected);
        Go(150, t => Air(8000, t));
        Assert.False(Flight(_t).Quiet);
        Assert.Null(Flight(_t).OffSince);
        Assert.Equal("WPT101, hello", Assert.Single(Flight(_t).Messages!).Text);
        Assert.Equal(ToastKind.AtcMessage, Assert.Single(Flight(_t).Alerts!).Kind);
    }

    [Fact]
    public void Messages_go_with_Clear_with_the_flight_and_with_a_restart()
    {
        var id = Online();
        Assert.True(_session.MessageArrived(Hello, At(_t)));
        Assert.Equal("EDDF_APP is calling you", Assert.Single(Flight(_t).Alerts!).Title);
        Assert.Equal(CommandResult.NoFlight, _session.ClearMessages("another"));
        Assert.Equal(CommandResult.Ok, _session.ClearMessages(id));
        Assert.Equal((null, null), (Flight(_t).Messages, Flight(_t).Alerts));
        _session.MessageArrived(Hello, At(_t));
        VPilot(new VPilotState.None());
        Assert.NotNull(Flight(_t).Messages);
        _t += 600;
        VPilot(new VPilotState.None());
        Assert.Equal((null, null), (Flight(_t).Messages, Flight(_t).Alerts));
        _session.MessageArrived(Hello, At(_t));
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(_t)));
        Assert.False(_session.MessageArrived(Hello, At(_t)));
        _session.Start(OnVatsim, At(_t));
        Assert.Null(Flight(_t).Messages);
    }

    [Fact]
    public void A_restart_in_flight_knows_no_message_and_tells_nothing_old()
    {
        OnTheProgramsFile();
        Online();
        VPilot(Connected);
        Enroute();
        VPilot(Off);
        _session.MessageArrived(Hello, At(_t));
        _session.Shutdown(At(_t));
        Reopen();
        VPilot(Off);
        Assert.Equal((null, null, null), (Flight(_t).OffSince, Flight(_t).Messages, Flight(_t).Alerts));
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
        VPilot(Off);
        Assert.Equal((null, null, null), (Flight(_t).OffSince, Flight(_t).Messages, Flight(_t).Alerts));
    }

    [Fact]
    public void A_flight_not_on_VATSIM_shows_no_message()
    {
        _session.Start(Offline, At(0));
        Assert.False(_session.MessageArrived(Hello, At(1)));
        Assert.Null(Flight(1).Messages);
    }

    /// <summary>The client says that it is not connected, and the network still lists the pilot.</summary>
    [Theory]
    [InlineData("the flight before", 0, true)]
    [InlineData("the flight before, under another callsign", 0, true)]
    [InlineData("the flight before, listed for longer than an ended connection is", 0, false)]
    [InlineData("a later logon", 9, false)]
    [InlineData("no logon", null, false)]
    [InlineData("Risk 2: another pilot, whose logon is not the one kept", 0, false)]
    public void Risk_1_the_connection_of_the_flight_before_is_not_this_flights(string listed, int? logon, bool connects)
    {
        _since = At(0);
        Online();
        VPilot(listed.EndsWith("callsign", StringComparison.Ordinal) ? new VPilotState.Connected("XAMPLE9", "XTWN") : Connected);
        var pilot = listed.EndsWith("callsign", StringComparison.Ordinal) ? Pilot() with { Callsign = "XAMPLE9" } : Pilot();
        // By then the entry is certain to be this connection's.
        Go(121, _ => Ground());
        Feed(pilot);
        VPilot(Off);
        if (listed.Contains("longer", StringComparison.Ordinal)) Go(121, _ => Ground());
        Assert.Equal(CommandResult.Ok, _session.End(_session.FlightId!, At(_t)));
        _setup = _setup with { ConnectForMe = true };
        if (listed.StartsWith("Risk 2", StringComparison.Ordinal)) (_setup, pilot) = (_setup with { Member = MemberId.Parse("9000002") }, NetFacts.Pilot(cid: "9000002"));
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(_t)));
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)), At(_t));
        Go(5, _ => Ground());
        Filings(Filed);
        _since = logon is { } at ? At(at) : null;
        VPilotCommand? command = null;
        for (var i = 0; i < 40 && command is null; i++)
        {
            if (i % 15 == 0) Feed(pilot);
            Go(1, _ => Ground());
            command = _session.ClientTurn(At(_t), TimeSpan.FromSeconds(_t), true, Off)?.Command;
        }
        Assert.Equal(connects, command is { Connect: true });
        // Connected, the entry of before is still not this connection's; the later one is.
        if (!connects) return;
        VPilot(Connected);
        Feed(pilot);
        Assert.NotEqual("seen", AskState("connect"));
        _since = At(_t);
        Go(15, _ => Ground());
        Feed(Pilot());
        Assert.Equal("seen", AskState("connect"));
    }

    [Theory]
    [InlineData(false, "ABCD", null)]
    [InlineData(true, "ABCD", "ABCD")]
    [InlineData(true, null, null)]
    public void The_connection_carries_the_SELCAL_of_the_plan_only_where_the_option_is_on(bool option, string? filed, string? sent)
    {
        WithVatsim();
        _setup = _setup with { ConnectForMe = true };
        _session.PassSelcal = option;
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        if (filed is not null) read = read with { Plan = read.Plan with { FilingLinks = read.Plan.FilingLinks.SetItem("vatsim", read.Plan.FilingLink!.Replace("RMK%2F", $"SEL%2F{filed}+RMK%2F")) } };
        _session.PlanArrived(ticket, read, At(1));
        _t = 2;
        Go(5, _ => Ground());
        Filings(Filed);
        Feed(null);
        VPilotCommand? command = null;
        for (var i = 0; i < 30 && command is null; i++)
        {
            Go(1, _ => Ground());
            command = _session.ClientTurn(At(_t), TimeSpan.FromSeconds(_t), true, Off)?.Command;
        }
        Assert.Equal((true, "XAMPLE1", sent), (command!.Connect, command.Callsign, command.Selcal));
    }
}
