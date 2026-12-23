using WayPoint.Tests.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>An airline flight across a restart of wayPoint, on a real store.</summary>
public sealed class AirlineRestartTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FlightSession _session;
    private readonly SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Vatsim = MemberId.Parse("9000001"),
    };

    public AirlineRestartTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = New(_store);
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private FlightSession New(IFlightStore store) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: SimBriefPlugged.Quiet);

    private void Reopen()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = New(_store);
    }

    private void Connect(int t)
    {
        _session.Handle(new SimConnected(At(t), "MSFS 2024"));
        _session.Handle(new SimRunning(At(t), true));
    }

    private void Run(int from, int seconds, Func<int, SimSample> sample)
    {
        for (var t = from; t < from + seconds; t++)
        {
            _session.Handle(new SimSampled(At(t), sample(t)));
            _session.Tick(At(t));
        }
    }

    private FlightView Flight(int t = 500) => _session.Snapshot(At(t)).Flight!;
    private AskView Jumpseat(int t = 500) => Flight(t).Asks.Single(a => a.Id == "jumpseat");

    private void Logbook(bool atOrigin = false)
    {
        var plan = Plans.Read("matching.json").Plan;
        var at = atOrigin ? plan.Origin : plan.Destination;
        var stored = System.Text.Json.Nodes.JsonNode.Parse(Plans.Text("matching.json", "vamsys-900001"))!.AsObject();
        // The flight before arrived where this one's plan departs: its own plan goes the other way.
        if (atOrigin)
        {
            var (origin, destination) = (stored["origin"]!.DeepClone(), stored["destination"]!.DeepClone());
            (stored["origin"], stored["destination"]) = (destination, origin);
        }
        var flight = new StoredFlight
        {
            Id = "last", Status = FlightStatus.Completed, Source = "real", StartedAt = At(-700), EndedAt = At(-100), LastSavedAt = At(-100),
            State = new SavedState { Detector = new DetectorState { Latitude = at.Lat, Longitude = at.Lon, LastAt = At(-100), Stage = FlightStage.OnStand } },
            Start = new StartInfo(Tools.SimBriefOffline, "XEXC", "XEXB", At(-700)),
        };
        _store.Save(new FlightBatch(flight, [], [], []));
        _store.SavePlan("last", new PlanRecord("900000009", "wp-x", At(-800), At(-750), stored.ToJsonString()));
    }

    private const string Names = "wayPoint last saw you arrive at XEXB. This flight starts at XEXA.";

    [Theory]
    [InlineData(false, false, "resume")]
    [InlineData(true, false, "resume")]
    [InlineData(false, true, "resume")]
    [InlineData(true, true, "resume")]
    [InlineData(false, false, "load")]
    [InlineData(true, true, "load")]
    public void The_jumpseat_names_both_places_after_a_restart(bool held, bool closed, string how)
    {
        Logbook();
        Connect(0);
        // A parked aircraft that was on the screen before Start.
        if (held) Run(1, 5, _ => Ground());
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(10)));
        var id = Flight().Id;
        Assert.Equal(Names, Jumpseat().Line);
        if (closed) Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.Jumpseat, At(11)));
        if (how == "load")
        {
            _session.Handle(new SimFlightLoaded(At(20), false, false));
            Assert.Equal(Names, Jumpseat().Line);
        }
        Run(21, 5, _ => Ground());
        Run(26, 5, _ => Ground(engines: true));
        _session.Shutdown(At(40));
        Reopen();
        Assert.Equal(closed ? "done" : "current", Jumpseat().State);
        Assert.Equal(Names, Jumpseat().Line);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(50)));
        Connect(51);
        Run(52, 10, _ => Ground(engines: true));
        Assert.Equal(Names, Jumpseat().Line);
        _session.Shutdown(At(70));
        Reopen();
        Assert.Equal(Names, Jumpseat().Line);
    }

    /// <summary>
    /// The typed departure is corrected to the plan's after Start. The last arrival is the typed one, so no jumpseat was
    /// asked, or the plan's, so one was: a restart holds the same asks either way.
    /// </summary>
    [Theory]
    [InlineData(false, "XEXB")]
    [InlineData(true, "XEXC")]
    public void The_asks_stay_the_same_when_the_plans_airports_are_used(bool atOrigin, string from)
    {
        Logbook(atOrigin);
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline, from: from, to: "XEXD"), At(10)));
        var id = Flight().Id;
        var raw = Plans.Text("matching.json", "vamsys-900001");
        Read(id, new(SimBriefPlugged.Plan(raw), raw), 40);
        var plan = Flight().Plan!;
        Assert.Equal(CommandResult.Ok, _session.UsePlanAirports(id, new(plan.RequestId, from, "XEXD"), At(41)));
        Run(42, 5, _ => Ground(engines: true));
        var before = Asked();
        Assert.Equal(atOrigin, before.Any(a => a.Item1 == "jumpseat"));
        _session.Shutdown(At(48));
        Reopen();
        Assert.Equal(before, Asked());
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(50)));
        Connect(51);
        Run(52, 10, _ => Ground(engines: true));
        Assert.Equal(before, Asked());
        _session.Shutdown(At(70));
        Reopen();
        Assert.Equal(before, Asked());
    }

    /// <summary>A flight of one of the five ids is saved with nothing of its plugins, also once its airports came from the plan: what the id means says it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Airports_that_come_from_the_plan_leave_no_plugins_in_the_file(bool booked)
    {
        Connect(0);
        // Booked at the airline: Start has no airports, and the booking's plan names them.
        Assert.Equal(CommandResult.Ok, _session.Start(booked ? Plans.Start(Tools.VamsysOffline, from: "", to: "") : Plans.Start(Tools.VamsysOffline, from: "XEXA", to: "XEXD"), At(10)));
        var id = Flight().Id;
        Assert.Null(_store.Load(id)!.Start!.Plugins);
        var raw = Plans.Text("matching.json", "vamsys-900001");
        Read(id, new(SimBriefPlugged.Plan(raw), raw), 40);
        if (!booked) Assert.Equal(CommandResult.Ok, _session.UsePlanAirports(id, new(Flight().Plan!.RequestId, "XEXA", "XEXD"), At(41)));
        _session.Shutdown(At(48));
        var kept = _store.Load(id)!;
        Assert.Equal(("XEXA", "XEXB"), (kept.Start!.From, kept.Start.To));
        Assert.Null(kept.Start.Plugins);
        Assert.Null(kept.State.Plugins);
        // And it is still an airline's flight.
        Assert.True(Registries.Ways.Of(kept.Start).Booked);
    }

    [Fact]
    public void An_old_file_without_the_last_arrival_names_only_this_flight()
    {
        Logbook();
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(10)));
        var id = Flight().Id;
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.Jumpseat, At(11)));
        Run(21, 5, _ => Ground(engines: true));
        _session.Shutdown(At(40));
        _store.Dispose();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE flights SET detector_state = json_remove(detector_state, '$.LastArrival') WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        _store = FlightStore.Open(_folder.Db);
        _session = New(_store);
        Assert.Equal("This flight starts at XEXA.", Jumpseat().Line);
    }

    [Fact]
    public void A_vamsys_flight_asks_without_an_id_after_a_restart()
    {
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(10)));
        var id = Flight().Id;
        Run(21, 5, _ => Ground(engines: true));
        _session.Shutdown(At(40));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(50)));
        Connect(51);
        Run(52, 10, _ => Ground(engines: true));
        var (result, ticket) = _session.PlanRead(id, ReadReason.MadeThePlan);
        Assert.Equal(CommandResult.Ok, result);
        Assert.Null(ticket!.StaticId);
    }

    private void Read(string id, PlanAnswer.Got read, int t)
    {
        var (result, ticket) = _session.PlanRead(id, ReadReason.MadeThePlan);
        Assert.Equal(CommandResult.Ok, result);
        _session.PlanArrived(ticket!, read, At(t));
    }

    private List<(string, string, string?)> Asked() => Flight().Asks.Select(a => (a.Id, a.State, a.Fact)).ToList();

    private void Same(List<(string, string, string?)> before)
    {
        Assert.Equal("tonights", Flight().PlanRead!.Latest!.Verdict);
        Assert.Equal(before, Asked());
    }

    /// <summary>A flight started at 11:00 that took an 08:00 plan by hand, with its asks closed by every means.</summary>
    private string Chosen()
    {
        Logbook();
        Connect(3600);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(3610)));
        var id = Flight().Id;
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.Jumpseat, At(3611)));
        var older = AirlinePlanTests.Older(real: true);
        Read(id, older, 3612);
        Assert.Equal(CommandResult.Ok, _session.UseOffered(id, older.Plan.RequestId, At(3612)));
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.RefreshPegasus, At(3613)));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.LoadAtOrigin, At(3614)));
        Assert.Equal("tonights", Flight().PlanRead!.Latest!.Verdict);
        Assert.Contains(Asked(), a => a is ("makePlan", "seen", not null));
        return id;
    }

    private void RestartResumeAndRestart(string id, int t)
    {
        Run(t, 5, _ => Ground(engines: true));
        var before = Asked();
        _session.Shutdown(At(t + 10));
        Reopen();
        Same(before);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(t + 20)));
        Connect(t + 21);
        Run(t + 22, 10, _ => Ground(engines: true));
        Same(before);
        _session.Shutdown(At(t + 40));
        Reopen();
        Same(before);
    }

    [Fact]
    public void A_chosen_plan_and_its_asks_survive_a_restart_and_Resume()
    {
        var id = Chosen();
        RestartResumeAndRestart(id, 3620);
    }

    [Fact]
    public void They_also_survive_a_flight_load_before_moving()
    {
        var id = Chosen();
        var before = Asked();
        _session.Handle(new SimFlightLoaded(At(3615), false, false));
        Same(before);
        RestartResumeAndRestart(id, 3620);
    }
}
