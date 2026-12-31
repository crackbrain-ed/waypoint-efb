using WayPoint.Tests.Plugins;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public abstract partial class PlanSessionSetUp
{
    protected static readonly StartRequest OnVatsim = Plans.Start(Tools.SimBriefVatsim);
    protected const string Cid = NetFacts.Cid;
    protected static readonly Filing Filed = NetFacts.Filed;
    protected int _t;

    protected void WithVatsim() => _setup = Plans.Setup with
    {
        Tools = new Dictionary<string, bool>(Plans.Setup.Tools) { ["vpilot"] = true }, Member = MemberId.Parse(Cid),
    };

    /// <summary>What another plan than the usual one differs in.</summary>
    protected Func<PlanSummary, PlanSummary> _change = p => p;
    /// <summary>The destination is moved so far on that a way down before the top of descent can be a change of level.</summary>
    protected static PlanSummary Far(PlanSummary plan) => plan with { Destination = plan.Destination with { Lon = -12 } };
    /// <summary>The destination is where <see cref="Land"/> comes down after a taxi and a climb.</summary>
    protected static PlanSummary Near(PlanSummary plan) => plan with { Destination = plan.Destination with { Lon = -24.92 } };

    protected string Online()
    {
        WithVatsim();
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        _session.PlanArrived(ticket, read with { Plan = _change(read.Plan) }, At(1));
        _t = 2;
        Go(5, _ => Ground());
        return ticket.FlightId;
    }

    protected void Go(int seconds, Func<int, SimSample> sample)
    {
        Run(_t, seconds, sample);
        _t += seconds;
    }

    protected void Taxi() => Go(10, t => Ground(10, true, lon: -25 + t * 1e-5));
    protected void Climb()
    {
        var from = _t;
        Go(60, t => Air(500 + (t - from) * 35, t));
    }

    /// <summary>Lands where the climb ended, and shuts down.</summary>
    protected void Land()
    {
        var lon = -25 + _t * 0.001;
        Go(10, _ => Ground(30, true, lon: lon));
        Go(10, _ => Ground(0, false, lon: lon));
    }

    protected void Feed(NetworkPilot? pilot, double? at = null)
    {
        var time = At(at ?? _t);
        var ticket = _session.NetworkRequest()!;
        _session.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(new(time, Dated(pilot) is { } on ? [on] : [], [], []), time)), time);
    }

    protected void Filings(params Filing[] filings) => _session.ApplyNetwork(_session.NetworkRequest()!,
        new(Filings: new NetworkRead<FilingList>.Got(new(filings), At(_t))), At(_t));

    protected static NetworkPilot Pilot(Filing? plan = null) => NetFacts.Pilot(plan);

    protected string? AskState(string id) => Flight(_t).Asks.SingleOrDefault(a => a.Id == id)?.State;
    protected (string State, string Note)? Check(string id) =>
        Flight(_t).Checks!.SingleOrDefault(c => c.Id == id) is { } c ? (c.State, c.Note) : null;
}

public sealed partial class PlanSessionTests
{
    [Fact]
    public void A_pilot_who_dropped_off_before_pushback_stays_waiting_through_the_engine_start_and_into_the_record()
    {
        var id = Online();
        Feed(Pilot(Filed with { FiledAt = null }));
        Assert.Equal("matches", Check("callsign")!.Value.State);
        Go(1, _ => Ground());
        Feed(null);
        Taxi();
        Assert.Equal(("waiting", "once connected"), Check("callsign"));
        Assert.Contains(_store.LoadNetwork(id).Checks, c => c.Id == "callsign" && c.State == "waiting");
    }

    [Fact]
    public void A_corrected_id_leaves_nothing_of_the_other_member_in_the_file_after_a_restart()
    {
        OnTheProgramsFile();
        var id = Online();
        var other = MemberId.Parse("9000002")!;
        _setup = _setup with { Member = other };
        Filings(Filed with { Callsign = "XOTHER9" });
        Feed(new(other.Value, "XOTHER9", "2000", "4021", Filed with { Callsign = "XOTHER9", FiledAt = null }));
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimConnected");

        _setup = _setup with { Member = MemberId.Parse(Cid) };
        Go(1, _ => Ground());
        Feed(null);
        var rows = _store.LoadNetwork(id);
        Assert.DoesNotContain(rows.External, r => r.Kind is "vatsimFiling" or "vatsimConnected");
        Assert.DoesNotContain(rows.Asks, a => a.Id == "connect");
        Taxi();
        _session.Shutdown(At(_t));
        Reopen();
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));
        Assert.NotEqual("seen", AskState("submitFiling"));
        Assert.NotEqual("seen", AskState("connect"));
    }

    [Fact]
    public void An_online_start_needs_both_identifiers_and_stores_nothing_without()
    {
        Connect(0);
        WithVatsim();
        _setup = _setup with { Member = null };
        Assert.Equal(CommandResult.SetupNeeded, _session.Start(OnVatsim, At(0)));
        _setup = _setup with { Member = MemberId.Parse(Cid), Planner = null };
        Assert.Equal(CommandResult.SetupNeeded, _session.Start(OnVatsim, At(0)));
        Assert.Null(At_(0).Flight);
        Assert.Null(_session.NetworkRequest());
    }

    [Fact]
    public void Only_an_online_flight_reads_and_filings_only_while_awaited()
    {
        OnTheProgramsFile();
        _session.Start(Offline, At(0));
        Assert.Null(_session.NetworkRequest());
        Assert.Null(Flight(0).Network);
        _session.Shutdown(At(1));
        Reopen();
        Assert.Null(_session.NetworkRequest());
        Assert.Equal(CommandResult.Ok, _session.Cancel(Flight(1).Id, At(1)));

        var id = Online();
        Assert.True(_session.NetworkRequest()!.WantsFilings);
        Filings(Filed);
        Assert.Equal("seen", AskState("submitFiling"));
        Assert.False(_session.NetworkRequest()!.WantsFilings);
        Assert.Equal(CommandResult.Ok, _session.CheckFiling(id));
        Assert.True(_session.NetworkRequest()!.WantsFilings);
        Filings(Filed);
        Assert.False(_session.NetworkRequest()!.WantsFilings);

        Taxi();
        Assert.Equal(CommandResult.NotOnlineFlight, _session.CheckFiling(id));
        Assert.Equal(CommandResult.NoFlight, _session.CheckFiling("other"));
    }

    [Fact]
    public void The_filing_page_opens_only_while_the_ask_is_open()
    {
        var id = Online();
        var (result, address) = _session.OpenFiling(id);
        Assert.Equal((CommandResult.Ok, "my.vatsim.net"), (result, address!.Host));
        Assert.Equal(CommandResult.NoFlight, _session.OpenFiling("other").Result);
        Filings(Filed);
        Assert.Equal(CommandResult.AskClosed, _session.OpenFiling(id).Result);
    }

    [Fact]
    public void The_checks_are_stored_once_at_off_blocks_and_outlast_a_restart()
    {
        OnTheProgramsFile();
        var id = Online();
        Filings(Filed);
        Feed(Pilot());
        Assert.Equal(("matches", "filed 10:00Z"), Check("filing"));
        Assert.Equal(("matches", "XAMPLE1"), Check("callsign"));
        Taxi();

        // What comes later changes nothing.
        Filings(Filed with { Arrival = "XEXD", FiledAt = At(_t) });
        Feed(Pilot() with { Callsign = "XAMPLE2" });
        Assert.Equal(("matches", "XAMPLE1"), Check("callsign"));
        Assert.Equal("matches", Check("filing")!.Value.State);

        _session.Shutdown(At(_t));
        Reopen();
        Assert.Equal(("matches", "XAMPLE1"), Check("callsign"));
        var rows = _store.LoadNetwork(id);
        Assert.Contains(rows.Checks, r => r.Id == "filing" && r.Compared!.Contains("SimBrief"));
        Assert.All(rows.External, r => Assert.DoesNotContain(Cid, r.Detail));
        Assert.All(rows.Checks, r => Assert.DoesNotContain(Cid, r.Compared ?? ""));
        Assert.Contains(rows.Asks, a => a.Id == "submitFiling" && a.ClosedHow == "seen");
        foreach (var file in Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Assert.DoesNotContain(Cid, new StreamReader(stream, System.Text.Encoding.Latin1).ReadToEnd());
        }
        // Nothing is read while the question is open.
        Assert.Null(_session.NetworkRequest());
        Assert.Equal("unknown", Flight(_t).Network!.State);
        Assert.Equal("XAMPLE1", Flight(_t).Network!.Filing.Callsign);
    }

    [Fact]
    public void A_flight_load_before_moving_keeps_the_filing_and_drops_what_was_read_of_the_feed()
    {
        OnTheProgramsFile();
        var id = Online();
        Filings(Filed);
        Feed(Pilot());
        var stale = _session.NetworkRequest()!;
        _session.Handle(new SimFlightLoaded(At(_t), false, false));
        Assert.Equal("seen", AskState("submitFiling"));
        Assert.Equal("XAMPLE1", Flight(_t).Network!.Filing.Callsign);
        _session.ApplyNetwork(stale, new(Filings: new NetworkRead<FilingList>.Got(new([]), At(_t))), At(_t));

        _session.Shutdown(At(_t));
        ReopenFile();
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimFiling");
        Assert.Contains(_store.LoadNetwork(id).Asks, a => a.Id == "submitFiling");
    }

    [Fact]
    public void A_failed_save_keeps_the_network_rows_for_the_next_one()
    {
        var store = new FailsOnce(_store);
        _session = New(store);
        var id = Online();
        store.Fail = true;
        Filings(Filed);
        _session.Tick(At(_t + 20));
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimFiling");
    }

    [Fact]
    public void A_flight_on_stand_asks_to_disconnect_after_ten_minutes_and_reads_until_Done()
    {
        _change = Near;
        var id = Online();
        Filings(Filed);
        Feed(Pilot());
        Taxi();
        Climb();
        Land();
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        var parked = _t - 10;

        // The sim is closed on stand: the time still runs out.
        _session.Handle(new SimClosed(At(_t)));
        Feed(Pilot(), parked + 590);
        _session.Tick(At(parked + 590));
        Assert.Null(AskState("disconnect"));
        Feed(Pilot(), parked + 611);
        Assert.Equal("current", AskState("disconnect"));

        _t = parked + 620;
        Feed(null);
        Assert.Equal("seen", AskState("disconnect"));
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimDisconnected");

        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_t)));
        Assert.Null(_session.NetworkRequest());
    }

    [Fact]
    public void A_pilot_who_is_seen_again_leaves_no_disconnect_time_in_the_file()
    {
        var id = Online();
        Feed(Pilot());
        Go(3, _ => Ground());
        Feed(null);
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimDisconnected");
        Go(3, _ => Ground());
        Feed(Pilot());
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Kind == "vatsimDisconnected");
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Kind == "vatsimConnected");
    }

    [Fact]
    public void A_restart_raises_no_connect_ask_for_a_pilot_who_connected_before_it_was_due()
    {
        OnTheProgramsFile();
        WithVatsim();
        _setup = _setup with { Tools = new Dictionary<string, bool>(_setup.Tools) { ["gsx"] = false, ["any2gsx"] = false } };
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(0)));
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)), At(1));
        _t = 2;
        Feed(Pilot());
        Filings(Filed);
        Go(5, _ => Ground());
        Assert.Null(AskState("connect"));
        Taxi();

        _session.Shutdown(At(_t));
        Reopen();
        Assert.Null(AskState("connect"));
    }

    [Fact]
    public void A_plan_without_a_filing_link_has_no_page_to_open()
    {
        WithVatsim();
        Connect(0);
        _session.Start(OnVatsim, At(0));
        var ticket = _session.PressedTicket();
        var json = System.Text.Json.Nodes.JsonNode.Parse(Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)).Raw)!;
        json.AsObject().Remove("prefile");
        var raw = json.ToJsonString();
        _session.PlanArrived(ticket, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), At(1));
        Assert.Equal(CommandResult.NoFilingLink, _session.OpenFiling(ticket.FlightId).Result);
    }

    [Fact]
    public void A_return_to_the_stand_keeps_the_checks_of_off_blocks()
    {
        Online();
        Filings(Filed);
        Feed(Pilot());
        Taxi();
        Go(10, _ => Ground());
        Filings(Filed with { Arrival = "XEXD", FiledAt = At(_t) });
        Feed(Pilot() with { Callsign = "XAMPLE2" });
        Assert.Equal(("matches", "XAMPLE1"), Check("callsign"));
        Assert.Equal("matches", Check("filing")!.Value.State);
    }

    [Fact]
    public void Disconnect_can_be_passed_over_and_a_running_engine_restarts_the_ten_minutes()
    {
        _change = Near;
        var id = Online();
        Feed(Pilot());
        Taxi();
        Climb();
        Land();
        var parked = _t - 10;
        _session.Handle(new SimSampled(At(parked + 300), Ground(0, true, lon: -25 + 71 * 0.001)));
        Feed(Pilot(), parked + 700);
        _session.Tick(At(parked + 700));
        // An engine running began the next flight, and the finished one's asks went with it.
        Assert.Null(AskState("disconnect"));
    }

    [Fact]
    public void Disconnect_on_a_completed_flight_takes_not_this_time()
    {
        _change = Near;
        var id = Online();
        Feed(Pilot());
        Taxi();
        Climb();
        Land();
        Feed(Pilot(), _t + 700);
        _session.Tick(At(_t + 701));
        Assert.Equal("current", AskState("disconnect"));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.Disconnect, At(_t + 702)));
        Assert.Equal("skipped", AskState("disconnect"));
    }

    [Fact]
    public void An_answer_that_lands_after_Done_the_next_Start_or_another_ID_is_dropped()
    {
        _change = Near;
        var id = Online();
        var late = _session.NetworkRequest()!;
        _setup = _setup with { Member = MemberId.Parse("9000002") };
        _session.ApplyNetwork(late, new(Filings: new NetworkRead<FilingList>.Got(new([Filed]), At(_t))), At(_t));
        Assert.Equal("current", AskState("submitFiling"));
        _setup = _setup with { Member = MemberId.Parse(Cid) };

        Feed(Pilot());
        Taxi();
        Climb();
        Land();
        late = _session.NetworkRequest()!;
        _session.Done(id, At(_t));
        Assert.Null(_session.NetworkRequest());
        _session.ApplyNetwork(late, new(Filings: new NetworkRead<FilingList>.Got(new([Filed]), At(_t))), At(_t));
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Kind == "vatsimFiling");

        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(_t)));
        var next = _session.FlightId!;
        Assert.NotEqual(id, next);
        _session.ApplyNetwork(late, new(Filings: new NetworkRead<FilingList>.Got(new([Filed]), At(_t))), At(_t));
        Assert.Null(Flight(_t).Network!.Filing.Callsign);
    }

    [Fact]
    public void Nothing_is_read_while_a_flight_is_interrupted_and_reading_resumes_with_it()
    {
        var id = Online();
        Filings(Filed);
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        Assert.Equal(FlightStatus.Interrupted, Flight(_t).Status);
        Assert.Null(_session.NetworkRequest());
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        Connect(_t + 2);
        _t += 3;
        Taxi();
        Assert.Equal(FlightStatus.Open, Flight(_t).Status);
        Assert.NotNull(_session.NetworkRequest());
        Assert.Equal("XAMPLE1", Flight(_t).Network!.Filing.Callsign);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_read_back_that_failed_once_deletes_nothing_from_the_file(bool network)
    {
        var id = Online();
        Feed(Pilot());
        Filings(Filed);
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        _session.Shutdown(At(_t));
        var before = _store.LoadNetwork(id);
        Assert.Contains(before.External, r => r.Kind == "vatsimFiling");
        Assert.Contains(before.External, r => r.Kind == "vatsimConnected");

        _session = New(new FailsOnce(_store) { FailNetwork = network, FailPlan = !network });
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        Connect(_t + 2);
        _t += 3;
        Taxi();

        var after = _store.LoadNetwork(id);
        Assert.Contains(after.External, r => r.Kind == "vatsimFiling");
        Assert.Contains(after.External, r => r.Kind == "vatsimConnected");
        Assert.Equal(before.Asks.Select(a => a.Id).Order(), after.Asks.Select(a => a.Id).Order());
    }

    [Fact]
    public void An_id_corrected_after_a_restart_drops_the_other_members_filing_at_the_first_answer()
    {
        OnTheProgramsFile();
        var id = Online();
        var other = MemberId.Parse("9000002")!;
        _setup = _setup with { Member = other };
        Filings(Filed with { Callsign = "XOTHER9" });
        Feed(new(other.Value, "XOTHER9", "2000", "4021", Filed with { Callsign = "XOTHER9", FiledAt = null }));
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        _session.Shutdown(At(_t));

        Reopen();
        _setup = _setup with { Member = MemberId.Parse(Cid) };
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        Connect(_t + 2);
        _t += 3;
        Taxi();
        Feed(null);
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Kind == "vatsimConnected");
    }

    [Fact]
    public void An_id_corrected_while_interrupted_leaves_nothing_of_the_other_member_in_the_file_at_once()
    {
        OnTheProgramsFile();
        var id = Online();
        var other = MemberId.Parse("9000002")!;
        _setup = _setup with { Member = other };
        Filings(Filed with { Callsign = "XOTHER9" });
        Feed(new(other.Value, "XOTHER9", "2000", "4021", Filed with { Callsign = "XOTHER9", FiledAt = null }));
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));

        _setup = _setup with { Member = MemberId.Parse(Cid) };
        _session.BindNetwork(At(_t + 1));
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));

        _session.Shutdown(At(_t + 2));
        Reopen();
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));
    }
}
