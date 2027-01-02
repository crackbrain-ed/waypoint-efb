using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Airports;
using WayPoint.Core.Network;
using WayPoint.Core.Places;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Report;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>The way that was flown at XEXA, through the session: what is told and kept of its places, and that nothing else is done by them.</summary>
public sealed class PlaceSessionTests : IDisposable
{
    /// <summary>In the roll, the second the aircraft lifts off when it flies, and how long it is up.</summary>
    private const int LiftOff = 430, Up = 60;
    private static readonly string[] New = ["ground", "rejected", "airportPlace", "keptPlaces"];
    private static readonly SimSampled[] Way = [.. GroundPartTests.Second()];

    private readonly TempFolder _folder = new();
    private Rig _rig;

    public PlaceSessionTests() => _rig = Open();

    public void Dispose()
    {
        _rig.Dispose();
        _folder.Dispose();
    }

    private static readonly SetupSettings Setup = Plans.Setup with
    {
        Tools = Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse(NetFacts.Cid), HandleTracker = true, ConnectForMe = true,
    };

    private Rig Open(TempFolder? folder = null) => new(folder ?? _folder, Setup, quick: true);

    /// <summary>Second by second. Flown, it lifts off in the roll and lands again; else the take-off is rejected. Both go on to Stand 4.</summary>
    private static SimSample At(int t, bool flown) => !flown || t < LiftOff ? Way[t].Sample
        : t < LiftOff + Up ? Way[LiftOff].Sample with { OnGround = false, GroundSpeedKt = 130, HeightAboveGroundFt = 500 } : Way[t - Up].Sample;

    private static void Maps(Rig rig, params AirportMap[] maps) => rig.Send(at => new SimAirports(at, maps));

    private static void Fly(Rig rig, int from, int to, bool flown, Action? each = null)
    {
        for (rig.T = from; rig.T <= to; rig.T++)
        {
            rig.Session.Handle(new SimSampled(Support.At(rig.T), At(rig.T, flown)));
            rig.Session.Tick(Support.At(rig.T));
            each?.Invoke();
        }
        rig.T--;
    }

    private void Restart(int at)
    {
        _rig.Session.Shutdown(Support.At(_rig.T));
        _rig.Dispose();
        _rig = Open();
        _rig.T = at;
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
    }

    private static IEnumerable<(S, string, string?, DateTimeOffset?)> Kept(Rig rig) => (rig.Now.Flight!.KeptPlaces ?? []).Select(p => (p.Stage, p.Name, p.Airport, p.RollBegan));

    private StoredFlight Stored(string id)
    {
        _rig.Recorder.Flush(Support.At(_rig.T));
        return _rig.Store.Load(id)!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_flown_way_keeps_its_stands_and_its_runway_with_the_times_of_their_stages(bool restarted)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, LiftOff + 20, flown: true);
        var id = _rig.Id;
        (S, string, string?, DateTimeOffset?)[] left = [(S.TaxiOut, "Parking 25", "XEXA", null), (S.Climb, "Runway 09", "XEXA", Support.At(392))];
        Assert.Equal(left, Kept(_rig));
        if (restarted) Restart(LiftOff + 21);
        Fly(_rig, LiftOff + 21, 635 + Up, flown: true);
        if (restarted)
        {
            // Whose stand it is, the pilot has not said yet.
            Assert.Equal(left, Kept(_rig));
            Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
        }
        Assert.Equal([.. left, (S.OnStand, "Stand 4", "XEXA", null)], Kept(_rig));
        var kept = Stored(id);
        Assert.Equal(["Parking 25", "Runway 09", "Stand 4"], kept.PlacesKept().Select(p => p.Place.Name));
        Assert.All(kept.PlacesKept(), p => Assert.Equal((p.Place.Seq, 0), (p.Row.Seq, p.Row.Segment)));
        Assert.DoesNotContain(_rig.Store.LoadEvents(id), e => e.Kind == EventKind.TakeOffRejected);
        Assert.Equal(_rig.Now.Flight!.KeptPlaces, _rig.Session.Debrief(id, Support.At(_rig.T)).Debrief!.KeptPlaces);
    }

    [Fact]
    public void A_stand_of_the_flight_loaded_after_it_goes_with_that_flight()
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, LiftOff + 20, flown: true);
        var id = _rig.Id;
        _rig.Load();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 640 + Up, 640 + Up, flown: true);
        var next = _rig.T;
        foreach (var sample in Way[..131]) _rig.Run(1, _ => sample.Sample);
        Assert.Equal(["Parking 25", "Runway 09"], Kept(_rig).Select(p => p.Item2));
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(id, Support.At(_rig.T)));
        Assert.Equal(["Parking 25", "Runway 09"], Stored(id).State.Places!.Select(p => p.Name));
        Assert.NotEqual(id, _rig.Id);
        var (row, place) = Assert.Single(Stored(_rig.Id).PlacesKept());
        Assert.Equal((S.TaxiOut, "Parking 25", true), (row.Stage, place.Name, row.At > Support.At(next)));
    }

    [Fact]
    public void A_rejected_take_off_is_one_event_and_the_stand_returned_to_is_kept()
    {
        var shown = new List<string>();
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 460, false, () => { if (_rig.Now.Flight?.AirportPlace?.Name is { } name && shown.LastOrDefault() != name) shown.Add(name); });
        Assert.Equal((Support.At(392), Support.At(447)), (_rig.Now.Flight!.Rejected!.Began, _rig.Now.Flight.Rejected.Ended));
        Assert.Equal([Support.At(447)], _rig.Now.Flight.Rejections!);
        Fly(_rig, 461, 640, false);
        Assert.Equal([Support.At(447)], _rig.Now.Flight!.Rejections!);

        Assert.Equal(["Parking 25", "Taxiway J", "Taxiway B", "Runway 09", "Taxiway E"], shown);
        Assert.Equal((PlaceKind.Stand, "Stand 4", "XEXA"), (_rig.Now.Flight!.AirportPlace!.Kind, _rig.Now.Flight.AirportPlace.Name, _rig.Now.Flight.AirportPlace.Airport));
        Assert.Equal([(S.TaxiOut, "Parking 25", "XEXA", null), (S.Prepare, "Stand 4", "XEXA", null)], Kept(_rig));
        Stored(_rig.Id);
        var told = Assert.Single(_rig.Store.LoadEvents(_rig.Id), e => e.Kind == EventKind.TakeOffRejected);
        var top = Way[392..448].Max(s => s.Sample.GroundSpeedKt!.Value);
        Assert.Equal((Support.At(447), new RejectedRoll(Support.At(392), Math.Round(top, 1), "Runway 09", "XEXA")), (told.At, RejectedRoll.Of(told)));
        Assert.Null(RejectedRoll.Of(told with { Detail = "{" }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_the_landing_it_is_quiet_until_the_runway_is_left_and_the_landing_is_told_then(bool read)
    {
        _rig.Connect();
        if (read) Maps(_rig, PlaceTests.Flown.Map);
        List<(int T, bool Quiet, bool Told)> seen = [];
        for (_rig.T = 0; _rig.T <= 600; _rig.T++)
        {
            var sample = At(_rig.T, true);
            _rig.Session.Handle(new SimSampled(Support.At(_rig.T), sample with { TouchdownVelocityFps = sample.OnGround == true ? 3 : 0, TouchdownPitchDeg = 0, TouchdownBankDeg = 0, OnRunway = read ? sample.OnRunway : null }));
            if (_rig.Now is { Stage.Id: S.TaxiIn, Flight: { } f }) seen.Add((_rig.T, f.Quiet, f.Alerts?.Any(a => a.Kind == WayPoint.Core.Notifications.ToastKind.Landing) == true));
        }
        var left = seen.First(s => !s.Quiet).T;
        Assert.All(seen, s => Assert.Equal((s.T < left, s.T >= left), (s.Quiet, s.Told)));
        bool On(int t) => PlaceFinder.Find([PlaceTests.Flown.Map], At(t, true)) is { Kind: PlaceKind.Runway };
        // Without a place 5 s at the speed of a taxi count, and they begin on the runway.
        Assert.Equal(!read, On(left - 5));
        Assert.True(seen.Where(s => s.T <= left && At(s.T, true).GroundSpeedKt < 40).Count() is var slow && read ? slow > 6 : slow == 6);
    }

    private static FlightAlert Alert(string id, bool loud = false) => new(id, WayPoint.Core.Notifications.ToastKind.AtcAhead, id, id, Support.At(0), loud);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void For_five_minutes_after_a_rejected_take_off_only_what_a_critical_phase_holds_waits(bool read, bool restarted)
    {
        string[]? Told() => _rig.Now.Flight!.Alerts?.Select(a => a.Id).ToArray();
        _rig.Connect();
        if (read) Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 460, false);
        var id = _rig.Id;
        Assert.Equal((Support.At(447), S.TaxiOut, null), (_rig.Now.Flight!.Rejected!.Ended, _rig.Now.Stage.Id, _rig.Now.Flight.Figures.TakeOffAt));
        if (restarted)
        {
            _rig.Session.Shutdown(Support.At(_rig.T));
            _rig.Dispose();
            _rig = Open();
            _rig.T = 462;
            _rig.Connect();
            Fly(_rig, 462, 464, false);
            Assert.NotNull(_rig.Now.Flight!.Interruption!.HeldUntil);
            Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
        }
        _rig.Session.Alerts.Raise(Alert("waits"));
        _rig.Session.Alerts.Raise(Alert("needed", loud: true));
        // Back on a stand with the engines off too.
        Fly(_rig, 465, 640, false);
        _rig.T = 641;
        _rig.Run(447 + 300 - 641, _ => Way[640].Sample with { EnginesRunning = [true, false, null, null] });
        _rig.T--;
        Assert.Equal((id, true, true), (_rig.Id, _rig.Now.Flight!.Quiet, _rig.Now.Flight.AfterRejected));
        Assert.Equal([Support.At(447)], _rig.Now.Flight.Rejections!);
        Assert.Equal(["needed"], Told());
        _rig.T++;
        _rig.Run(1, _ => Way[640].Sample with { EnginesRunning = [true, false, null, null] });
        Assert.Equal((false, false), (_rig.Now.Flight!.Quiet, _rig.Now.Flight.AfterRejected));
        Assert.Equal(["needed", "waits"], Told()!.Order());
        _rig.Run(1, _ => Way[640].Sample with { GroundSpeedKt = 60 });
        Assert.Equal((true, false), (_rig.Now.Flight!.Quiet, _rig.Now.Flight.AfterRejected));
        Stored(id);
        var told = RejectedRoll.Of(Assert.Single(_rig.Store.LoadEvents(id), e => e.Kind == EventKind.TakeOffRejected))!;
        Assert.Equal((read ? "Runway 09" : null, true), (told.Runway, told is { Began: not null, TopKt: > 100 }));
    }

    [Theory]
    [InlineData(true, "Runway 27")]
    // In the air a second after it was read slow: nobody read which runway that was.
    [InlineData(false, null)]
    public void A_take_off_after_a_rejected_one_has_a_runway_of_its_own_or_none(bool read, string? runway)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 470, false);
        Assert.Equal("Runway 09", RejectedRoll.Of(Assert.Single(_rig.Store.LoadEvents(_rig.Id), e => e.Kind == EventKind.TakeOffRejected))!.Runway);
        _rig.T++;
        if (read) foreach (var roll in Way[392..LiftOff]) _rig.Run(1, _ => roll.Sample with { HeadingTrueDeg = (roll.Sample.HeadingTrueDeg + 180) % 360 });
        _rig.Run(20, _ => At(LiftOff, flown: true));
        Assert.Equal(S.Climb, _rig.Now.Stage.Id);
        // In the air the last rejection of the taxi is told no more, and the flight keeps it.
        Assert.Null(_rig.Now.Flight!.Rejected);
        Assert.Equal([Support.At(447)], _rig.Now.Flight.Rejections!);
        Assert.Equal(runway, Kept(_rig).SingleOrDefault(p => p.Item1 == S.Climb).Item2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_take_off_after_a_landing_without_parking_keeps_its_runway_and_its_roll_and_a_touch_and_go_neither(bool slows)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, LiftOff + Up - 1, true);
        Assert.Equal(S.Climb, _rig.Now.Stage.Id);
        _rig.T++;
        if (slows) _rig.Run(10, _ => Way[391].Sample with { GroundSpeedKt = 20 });
        var rolls = _rig.T;
        foreach (var roll in Way[392..LiftOff]) _rig.Run(1, _ => roll.Sample);
        _rig.Run(20, _ => At(LiftOff, flown: true));
        Assert.Equal(S.Climb, _rig.Now.Stage.Id);
        var climbs = Kept(_rig).Where(p => p.Item1 == S.Climb).ToList();
        Assert.Equal(slows ? 2 : 1, climbs.Count);
        if (slows) Assert.Equal((S.Climb, "Runway 09", "XEXA", Support.At(rolls)), climbs[1]);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(-90, false)]
    public void Without_a_place_a_roll_after_a_landing_follows_a_runway_of_the_app_s_own_list(double off, bool told)
    {
        var runways = ListedAt(Way[395].Sample, off);
        Assert.Equal(1, runways.Count);
        using var rig = new Rig(runways: runways);
        rig.Connect();
        Fly(rig, 0, LiftOff + Up - 1, true);
        rig.T++;
        rig.Run(10, _ => Way[391].Sample with { GroundSpeedKt = 20, OnRunway = true });
        Assert.Equal((S.TaxiIn, GroundPart.TaxiIn), (rig.Now.Stage.Id, rig.Now.Flight!.Ground?.Part));
        foreach (var roll in Way[392..LiftOff]) rig.Run(1, _ => roll.Sample with { OnRunway = true });
        Assert.Equal((S.TaxiIn, told ? GroundPart.TakeOffRoll : GroundPart.TaxiIn), (rig.Now.Stage.Id, rig.Now.Flight!.Ground?.Part));
    }

    [Theory]
    [InlineData(false, "Runway 09")]
    [InlineData(true, null)]
    public void Where_the_map_has_the_aircraft_beside_every_runway_the_app_s_own_list_names_none(bool map, string? runway)
    {
        using var rig = new Rig(runways: ListedAt(Way[395].Sample, 0));
        rig.Connect();
        if (map) Maps(rig, PlaceTests.Flown.Map);
        for (var i = 0; i < LiftOff; i++) rig.Run(1, _ => Way[i].Sample with { OnRunway = false });
        rig.Run(20, _ => At(LiftOff, flown: true));
        Assert.Equal(S.Climb, rig.Now.Stage.Id);
        Assert.Equal(runway, Kept(rig).SingleOrDefault(p => p.Item1 == S.Climb).Item2);
    }

    /// <summary>A list with one runway, that begins at the sample and is turned so much from its heading.</summary>
    private static RunwayDirectory ListedAt(SimSample at, double off)
    {
        var (heading, along) = (at.HeadingTrueDeg!.Value + off, 1.4812 / 60);
        string N(double v) => v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
        var (lat, lon, turn) = (at.Latitude!.Value, at.Longitude!.Value, heading * Math.PI / 180);
        return RunwayDirectoryTests.Read(string.Join('\t', "XEXA", "9000", "150", "ASP", "09", N(lat), N(lon), N(heading), "", "27",
            N(lat + along * Math.Cos(turn)), N(lon + along * Math.Sin(turn) / Math.Cos(lat * Math.PI / 180)), N(heading + 180), ""));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(40, false)]
    public void Without_a_place_a_roll_follows_a_runway_of_the_app_s_own_list(double off, bool told)
    {
        var runways = ListedAt(Way[395].Sample, off);
        Assert.Equal(1, runways.Count);
        using var rig = new Rig(runways: runways);
        rig.Connect();
        Fly(rig, 0, 460, false);
        Assert.Equal(told, rig.Now.Flight!.Rejected is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_gap_in_the_roll_the_top_speed_is_what_was_read_of_it_and_after_a_restart_not_known(bool restarted)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 419, false);
        var id = _rig.Id;
        if (restarted)
        {
            Restart(421);
            Fly(_rig, 421, 422, false);
            Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
        }
        Fly(_rig, restarted ? 423 : 430, 460, false);
        Stored(id);
        double? top = restarted ? null : Math.Round(Way[392..420].Max(s => s.Sample.GroundSpeedKt!.Value), 1);
        Assert.Equal(new RejectedRoll(null, top, "Runway 09", "XEXA"), RejectedRoll.Of(Assert.Single(_rig.Store.LoadEvents(id), e => e.Kind == EventKind.TakeOffRejected)));
    }

    [Fact]
    public void A_sim_closed_right_after_the_engines_keeps_the_stand()
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 602 + Up, flown: true);
        Assert.Equal(S.TaxiIn, _rig.Now.Stage.Id);
        var id = _rig.Id;
        _rig.Close();
        var (row, place) = Stored(id).PlacesKept().Last();
        Assert.Equal((S.OnStand, "Stand 4", "XEXA"), (row.Stage, place.Name, place.Airport));
    }

    [Fact]
    public void A_flight_recorded_while_the_file_was_locked_keeps_its_stand_beside_that_of_the_one_in_the_file()
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 130, false);
        var id = _rig.Id;
        _rig.Session.Shutdown(Support.At(_rig.T));
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        var session = new FlightSession(new FlightRecorder(late), new(), new(), plugins: BuiltIns());
        session.Handle(new SimConnected(Support.At(1000), "MSFS 2024"));
        session.Handle(new SimAirports(Support.At(1000), [PlaceTests.Flown.Map]));
        for (var i = 0; i <= 200; i++)
        {
            locked = i <= 130;
            session.Handle(new SimSampled(Support.At(1000 + i), Way[i].Sample));
            session.Tick(Support.At(1000 + i));
        }
        session.Shutdown(Support.At(1200));
        Assert.Equal(id, session.FlightId);
        Assert.Equal([(S.TaxiOut, false), (S.TaxiOut, true)], late.Load(id)!.PlacesKept().Select(p => (p.Row.Stage!.Value, p.Row.Segment > 0)));
        Assert.Single(session.Snapshot(Support.At(1200)).Flight!.KeptPlaces!);
        Assert.Equal(CommandResult.Ok, session.EndAsIncomplete(id, Support.At(1201)));
        Assert.Single(late.Load(id)!.PlacesKept());
        Assert.Single(session.Snapshot(Support.At(1201)).Flight!.KeptPlaces!);
    }

    [Fact]
    public void Another_aircraft_on_a_stand_is_no_place_of_the_flight_that_stays_open()
    {
        Assert.Equal(CommandResult.Ok, _rig.Session.Start(Plans.Start(Tools.VamsysOffline), Support.At(0)));
        var id = _rig.Session.FlightId!;
        _rig.Session.PlanArrived(_rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)), Support.At(0));
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 640 + Up, flown: true);
        var parked = At(640 + Up, true) with { AircraftTitle = "Example Twin" };
        _rig.Run(5, _ => parked);
        Assert.Equal((FlightStatus.Open, "Stand 4"), (_rig.Now.Flight!.Status, _rig.Now.Flight.AirportPlace!.Name));
        _rig.Close().Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        _rig.Run(10, _ => Way[0].Sample with { AircraftTitle = "Another Twin" });
        Assert.Equal((id, FlightStatus.Open, null), (_rig.Id, _rig.Now.Flight!.Status, _rig.Now.Flight.AirportPlace));
        _rig.Run(10, _ => parked);
        Assert.Equal((id, "Stand 4"), (_rig.Id, _rig.Now.Flight!.AirportPlace!.Name));
    }

    /// <summary>The same strip under the numbers of the plan's runway, so that the way to it is known.</summary>
    private static readonly AirportMap Planned = PlaceTests.Flown.Map with { Runways = [PlaceTests.Flown.Map.Runways[0] with { First = new(34, 0), Second = new(16, 0) }] };

    private void Dispatched()
    {
        Assert.Equal(CommandResult.Ok, _rig.Session.Start(Plans.Start(Tools.VamsysVatsim), Support.At(-20)));
        var id = _rig.Session.FlightId!;
        _rig.Session.PlanArrived(_rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)), Support.At(-19));
        _rig.T = -10;
        _rig.Connect();
    }

    [Theory]
    [InlineData("the map")]
    [InlineData("the app's list")]
    [InlineData("a restart")]
    public void The_way_to_the_runway_only_grows_goes_out_in_few_steps_and_ends_with_the_take_off_rejected(string by)
    {
        var listed = by == "the app's list";
        if (listed)
        {
            var strip = Planned.Runways[0];
            string N(double v) => v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
            var (sin, cos) = Math.SinCos(strip.HeadingDeg * Math.PI / 180);
            var (up, right) = (strip.LengthM / 2 / 111_319.5 * cos, strip.LengthM / 2 / 111_319.5 * sin / Math.Cos(strip.Latitude * Math.PI / 180));
            _rig.Dispose();
            _rig = new(_folder, Setup, quick: true, runways: RunwayDirectoryTests.Read(string.Join('\t', "XEXA", "9000", "150", "ASP",
                "16", N(strip.Latitude + up), N(strip.Longitude + right), "95", "", "34", N(strip.Latitude - up), N(strip.Longitude - right), "275", "")));
        }
        Dispatched();
        if (!listed) Maps(_rig, Planned);
        var told = new List<(int At, GroundPart Part, double? Way)>();
        void See() { if (_rig.Now.Flight?.Ground is { } g) told.Add((_rig.T, g.Part, g.Way)); }
        Fly(_rig, 0, 320, false, See);
        if (by == "a restart")
        {
            var id = _rig.Id;
            Restart(322);
            Fly(_rig, 322, 323, false);
            Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
            Maps(_rig, Planned);
        }
        Fly(_rig, by == "a restart" ? 324 : 321, 391, false, See);

        var ways = told.Where(t => t.Part == GroundPart.TaxiOut).Select(t => t.Way!.Value).ToList();
        Assert.All(told.Where(t => t.Part != GroundPart.TaxiOut), t => Assert.Null(t.Way));
        Assert.Equal(ways.Order(), ways);
        Assert.Equal(0, ways[0]);
        Assert.Equal(0.96, ways[^1]);
        Assert.All(ways, w => Assert.InRange(JsonSerializer.Serialize(w).Length, 1, 4));
        Assert.InRange(ways.Distinct().Count(), 5, 51);

        Fly(_rig, 392, 640, false, See);
        Assert.NotEmpty(told.Where(t => t is { At: > 447, Part: GroundPart.TaxiOut }));
        Assert.All(told.Where(t => t.At > 447), t => Assert.Null(t.Way));
        Assert.Null(Stored(_rig.Id).State.Way);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Under_a_pause_and_an_open_question_the_way_stays_as_it_was(bool asked)
    {
        Dispatched();
        Maps(_rig, Planned);
        Fly(_rig, 0, 300, false);
        var id = _rig.Id;
        if (asked)
        {
            Restart(302);
            Maps(_rig, Planned);
            Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        }
        else _rig.Send(at => new SimPaused(at, 1));
        var before = Stored(id).State.Way;
        Assert.NotNull(before);
        Fly(_rig, 303, 350, false);
        Assert.Equal(before, Stored(id).State.Way);
    }

    /// <summary>The plan has 34 and the map 09: what stands there is the map's.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_runway_read_ahead_is_told_from_near_it_until_the_aircraft_flies_or_leaves_it_and_never_again(bool flown)
    {
        Dispatched();
        Maps(_rig, PlaceTests.Flown.Map);
        var told = new List<(int At, string? Runway)>();
        Fly(_rig, 0, flown ? 640 + Up : 640, flown, () => told.Add((_rig.T, _rig.Now.Flight?.Ground?.Runway)));
        var named = told.Where(t => t.Runway is not null).ToList();
        Assert.Equal(["Runway 09"], named.Select(t => t.Runway).Distinct());
        // The heading leads in from 180 m on, at second 342; rejected, it leaves the runway at 438.
        Assert.Equal((345, flown ? LiftOff + 2 : 437), (named[0].At, named[^1].At));
        Assert.Equal(named[^1].At - named[0].At + 1, named.Count);
    }

    [Fact]
    public void Without_a_map_the_plan_s_runway_is_not_told_as_read()
    {
        Dispatched();
        Fly(_rig, 0, LiftOff, false, () => Assert.Null(_rig.Now.Flight?.Ground?.Runway));
        Assert.NotNull(_rig.Now.Flight!.Plan!.OriginRunway);
    }

    [Theory]
    [InlineData("no plan")]
    [InlineData("another runway")]
    [InlineData("another airport")]
    public void Without_its_runway_there_is_no_way(string what)
    {
        if (what == "no plan") _rig.Connect();
        else Dispatched();
        Maps(_rig, what switch { "another runway" => PlaceTests.Flown.Map, "another airport" => Planned with { Ident = "XEXC" }, _ => Planned });
        Fly(_rig, 0, 390, false, () => Assert.Null(_rig.Now.Flight?.Ground?.Way));
        Assert.Equal(GroundPart.TaxiOut, _rig.Now.Flight!.Ground!.Part);
    }

    /// <summary>Pegasus and vPilot are beside it, so what is asked, alerted, commanded and shown of the altimeter is all compared. A place only adds to the critical phase.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Risks_3_and_4_with_its_places_every_second_says_asks_and_commands_the_same(bool flown)
    {
        var (without, with) = (Evening(null), Evening(Planned));
        Assert.Equal(without.Commands, with.Commands);
        Assert.NotEmpty(with.Commands);
        for (var i = 0; i < without.Told.Count; i++) Assert.Equal(without.Told[i], with.Told[i]);
        Assert.All(without.Quiet.Zip(with.Quiet), q => Assert.True(!q.First || q.Second));

        (List<string> Told, List<string> Commands, List<bool> Quiet) Evening(AirportMap? map)
        {
            using var folder = new TempFolder();
            using var rig = Open(folder);
            rig.Session.TrackerPresses = PegasusNames.Shipped.Steps();
            Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.VamsysVatsim), Support.At(-200)));
            var id = rig.Session.FlightId!;
            rig.Session.PlanArrived(rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)), Support.At(-199));
            var programs = new MsfsLoadingTests.Programs(rig);
            rig.T = -198;
            rig.Connect();
            if (map is not null) Maps(rig, map);
            var (told, quiet) = (new List<string>(), new List<bool>());
            var (way, runway) = (0d, false);
            for (; rig.T < 0; rig.T++) Second(Way[0].Sample);
            for (; rig.T <= 640 + Up; rig.T++) Second(At(Math.Min(rig.T, flown ? 640 + Up : 640), flown));
            Assert.Equal((map is not null, map is not null, map is not null), (rig.Now.Flight!.KeptPlaces is not null, way > 0.5, runway));
            return (told, [.. programs.Presses.Select(p => p.ToString()), .. programs.Commands.Select(c => c.ToString())], quiet);

            void Second(SimSample sample)
            {
                rig.Session.Handle(new SimSampled(Support.At(rig.T), sample));
                rig.Session.Tick(Support.At(rig.T));
                programs.Turn();
                way = Math.Max(way, rig.Now.Flight?.Ground?.Way ?? 0);
                runway |= rig.Now.Flight?.Ground?.Runway is not null;
                var node = JsonSerializer.SerializeToNode(rig.Now, Snapshot.Json)!;
                quiet.Add(rig.Now.Flight!.Quiet);
                foreach (var name in (string[])[.. New, "quiet"]) node["flight"]!.AsObject().Remove(name);
                // A rejected take-off is written at once.
                node["recorder"]!.AsObject().Remove("lastSavedAt");
                told.Add($"{rig.Session.OffBlocksUnfinished()} {node.ToJsonString()}".Replace(id, "id").Replace(SimBriefAddress.StaticId(id), "static"));
            }
        }
    }

    /// <summary>Second 0 is on Parking 25, second 300 on a taxiway.</summary>
    [Theory]
    [InlineData(0, S.Prepare)]
    [InlineData(300, S.TaxiOut)]
    public void Joined_with_its_engines_running_the_place_tells_the_stage_and_nothing_leaves_by_it(int second, S told)
    {
        var sample = Way[second].Sample with { EnginesRunning = [true, true, null, null] };
        var (without, with) = (Joined(null), Joined(Planned));
        Assert.Equal((null, told), (without.Stage, with.Stage));
        Assert.Subset(without.Left.ToHashSet(), with.Left.ToHashSet());
        Assert.NotEmpty(without.Left);
        Assert.True(with.Left.Count <= without.Left.Count);

        (S? Stage, List<string> Left) Joined(AirportMap? map)
        {
            using var folder = new TempFolder();
            using var rig = Open(folder);
            rig.Session.TrackerPresses = PegasusNames.Shipped.Steps();
            Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.VamsysVatsim), Support.At(-2)));
            var id = rig.Session.FlightId!;
            rig.Session.PlanArrived(rig.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)), Support.At(-1));
            var programs = new MsfsLoadingTests.Programs(rig);
            rig.Connect();
            if (map is not null) Maps(rig, map);
            for (; rig.T < 300; rig.T++)
            {
                rig.Session.Handle(new SimSampled(Support.At(rig.T), sample));
                rig.Session.Tick(Support.At(rig.T));
                programs.Turn();
            }
            var now = rig.Now;
            // Whether it came in or goes out is not known, so the sim's end closes no app.
            Assert.Equal(map is null || told == S.Prepare ? null : true, rig.Session.OffBlocksUnfinished());
            Assert.Equal(FlightStatus.Open, now.Flight!.Status);
            Assert.Null(rig.Store.Load(id)!.State.Filing?.PressedAt);
            Assert.DoesNotContain(programs.Commands, c => !c.Connect);
            if (now.Stage.Id == S.Prepare)
            {
                rig.Run(2, _ => sample with { EnginesRunning = [false, false, null, null] });
                Assert.False(rig.Session.OffBlocksUnfinished());
            }
            return (now.Stage.Id, [.. programs.Presses.Select(p => p.ToString()), .. programs.Commands.Select(c => c.ToString())]);
        }
    }

    [Theory]
    [InlineData(false, S.TaxiOut)]
    [InlineData(true, S.TaxiIn)]
    public void A_flight_taken_up_on_a_stand_with_its_engines_running_keeps_its_own_stage(bool flown, S own)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, flown ? 590 + Up : 300, flown);
        var id = _rig.Id;
        Assert.Equal(own, _rig.Now.Stage.Id);
        Restart(_rig.T + 2);
        _rig.Run(20, _ => Way[640].Sample with { EnginesRunning = [true, true, null, null] });
        Assert.Equal((own, FlightStatus.Interrupted), (_rig.Now.Stage.Id, _rig.Now.Flight!.Status));
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
        _rig.Run(20, _ => Way[640].Sample with { EnginesRunning = [true, true, null, null] });
        Assert.Equal((id, own, FlightStatus.Open), (_rig.Id, _rig.Now.Stage.Id, _rig.Now.Flight!.Status));
    }

    [Fact]
    public void A_taxi_out_taken_up_after_MSFS_closed_is_not_back_at_the_gate_by_a_stand_with_its_engines_running()
    {
        SimSample Runs(int second, bool engines = true) => Way[second].Sample with { EnginesRunning = [engines, engines, null, null] };
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 300, false);
        var id = _rig.Id;
        _rig.Close();
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(id, Support.At(_rig.T)));
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        _rig.Run(20, _ => Runs(640));
        Assert.Equal((id, FlightStatus.Open, "Stand 4"), (_rig.Id, _rig.Now.Flight!.Status, _rig.Now.Flight.AirportPlace!.Name));
        Assert.Equal((null, true), (_rig.Now.Stage.Id, _rig.Session.OffBlocksUnfinished()));
        _rig.Run(20, _ => Runs(300));
        Assert.Equal((S.TaxiOut, true), (_rig.Now.Stage.Id, _rig.Session.OffBlocksUnfinished()));
    }

    [Theory]
    [InlineData("another flight is loaded")]
    [InlineData("the sim is started again")]
    [InlineData("slew")]
    [InlineData("no airport is near")]
    public void A_place_is_not_read_when(string what)
    {
        _rig.Connect();
        Maps(_rig, PlaceTests.Flown.Map);
        Fly(_rig, 0, 10, false);
        Assert.Equal("Parking 25", _rig.Now.Flight!.AirportPlace!.Name);
        if (what.StartsWith("another", StringComparison.Ordinal)) _rig.Load();
        else if (what.StartsWith("the sim", StringComparison.Ordinal)) _rig.Close().Connect();
        else if (what == "slew") _rig.Run(1, _ => Way[0].Sample with { Slew = true });
        else Maps(_rig);
        if (what != "slew") _rig.Run(10, _ => Way[0].Sample);
        Assert.Null(_rig.Now.Flight!.AirportPlace);
    }

    [Fact]
    public void Maps_that_come_late_name_nothing_that_was_told_before_and_move_no_time()
    {
        _rig.Connect();
        Fly(_rig, 0, 130, false);
        var before = _rig.Now.Flight!.Stages;
        Maps(_rig, PlaceTests.Flown.Map);
        Assert.Null(_rig.Now.Flight!.AirportPlace);
        Fly(_rig, 131, 300, false);
        Assert.NotNull(_rig.Now.Flight!.AirportPlace);
        Assert.Null(_rig.Now.Flight.KeptPlaces);
        Assert.Equal(before, _rig.Now.Flight.Stages);
        // An older version reads the state too: a field with nothing in it is not written.
        Stored(_rig.Id);
        Assert.Equal(0L, _rig.Query("SELECT count(*) FROM flights WHERE json_extract(detector_state, '$.Places') IS NOT NULL OR detector_state LIKE '%\"Places\"%'")[0][0]);
    }

    [Fact]
    public void Risk_11_a_stand_is_in_no_log_no_problem_report_and_no_event()
    {
        using var folder = new TempFolder();
        using var store = QuickStore.Open(folder.Db);
        var log = new List<string>();
        var session = new FlightSession(new FlightRecorder(store), new(), new(), log: log.Add, plugins: BuiltIns(log: log.Add));
        session.Handle(new SimConnected(Support.At(0), "MSFS 2024"));
        session.Handle(new SimAirports(Support.At(0), [PlaceTests.Flown.Map]));
        foreach (var sample in Way)
        {
            session.Handle(sample);
            session.Tick(sample.At);
        }
        var now = session.Snapshot(Way[^1].At);
        session.Shutdown(Way[^1].At);
        Assert.Equal(["Parking 25", "Stand 4"], store.Load(session.FlightId!)!.PlacesKept().Select(p => p.Place.Name));

        var facts = ReportFacts.From(now, "1", true, new(10, 0), true, [new("10:00:00", [.. log, "Parking 25", "Stand 4"])], Support.Programs, Services.ReportWords);
        var sent = string.Join('\n', [.. log, .. facts.Select(f => f.Text), .. store.LoadEvents(session.FlightId!).Select(e => e.Detail)]);
        Assert.DoesNotContain("Parking 25", sent);
        Assert.DoesNotContain("Stand 4", sent);
    }
}
