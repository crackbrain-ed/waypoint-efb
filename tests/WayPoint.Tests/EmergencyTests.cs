using System.Text.Json;
using WayPoint.Core.Airports;
using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class EmergencyTests : PlanSessionSetUp
{
    private const string OwnReport = "EXAMPLE INFORMATION B 1620Z 25008KT 9999 SCT030 15/08 Q1015";

    private CommandResult Says(bool on) => _session.Emergency(_session.FlightId!, on, At(_t));
    private EmergencyView? On => Flight(_t).Emergency;
    private string? _id;
    private IReadOnlyList<Emergency> Kept => _store.Load(_id ?? _session.FlightId!)!.State.Emergencies ?? [];
    private static NetworkPilot Sends(string? code, string callsign = "XAMPLE1") => Pilot() with { Transponder = code, Callsign = callsign };
    private static SimSample Stands(double lon, bool? brake = true) => Ground(0, true, lon: lon) with { ParkingBrakeSet = brake };

    private void InTheAir()
    {
        Online();
        Feed(Pilot());
        Taxi();
        Climb();
        _id = _session.FlightId;
    }

    [Fact]
    public void Every_kind_waits_for_its_end_and_is_told_once_after_it()
    {
        Cruise();
        var (rules, told) = (new ToastRules(), new List<ToastKind>());
        // The flight has two of its own by then.
        IEnumerable<ToastKind> Raised() => told.Where(k => k is not (ToastKind.NeedsYou or ToastKind.TopOfDescent)).Order();
        void Look() => told.AddRange(rules.Look(At_(_t), new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast.Kind));
        Look();
        Assert.Equal(CommandResult.Ok, Says(true));
        ToastKind[] loud = [ToastKind.AtcMessage, ToastKind.WrongAltimeter, ToastKind.Away], other = [ToastKind.AtcAhead, ToastKind.OffNetwork, ToastKind.ArrivalChanged, ToastKind.StandReady];
        foreach (var kind in loud.Concat(other)) _session.Alerts.Raise(new($"{kind}", kind, "Title", "Body", At(_t), Loud: loud.Contains(kind)));
        Go(400, t => Air(25000, t));
        Look();
        Assert.Equal((true, null), (Flight(_t).Quiet, Flight(_t).Alerts));
        Assert.Empty(told);
        Assert.Equal(CommandResult.Ok, Says(false));
        Look();
        Assert.Equal(loud.Order(), Raised());
        Go(299, t => Air(25000, t));
        Look();
        Assert.Equal(loud.Order(), Raised());
        Assert.Equal((true, true), (Flight(_t).Quiet, Flight(_t).AfterEmergency));
        Go(2, t => Air(25000, t));
        Look();
        Look();
        Assert.Equal(loud.Concat(other).Order(), Raised());
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_private_message_is_told_at_once_in_it_and_never_again(bool locked)
    {
        InTheAir();
        var (rules, shown) = (new ToastRules(), new List<string>());
        List<ToastChange> Look(bool shut)
        {
            var changes = rules.Look(At_(_t), new(), inFront: false, shut).ToList();
            shown.AddRange(changes.OfType<ToastChange.Show>().Where(c => c.Toast.Kind == ToastKind.AtcMessage).Select(c => c.Toast.Title));
            return changes;
        }
        Look(locked);
        Says(true);
        _session.MessageArrived(new(MessageKind.Radio, "XEXA_TWR", 20805, "XAMPLE1 on frequency"), At(_t));
        _session.MessageArrived(new(MessageKind.Selcal, "XEXA_CTR", 26130), At(_t));
        Assert.Empty(Look(locked));
        Assert.True(_session.MessageArrived(new(MessageKind.Private, "XEXA_APP", null, "hello"), At(_t)));
        Assert.IsType<ToastChange.Show>(Assert.Single(Look(locked)));
        Assert.Equal([locked ? "1 message is waiting" : "XEXA_APP is calling you"], shown);
        Assert.Empty(Look(locked));
        Says(false);
        shown.Clear();
        Look(false);
        Look(false);
        // Behind the lock its words were not told, but that it came was.
        Assert.Equal(["SELCAL from XEXA_CTR", "XEXA_TWR on 120.805"], shown.Order());
    }

    [Fact]
    public void No_ask_countdown_or_word_on_the_end_becomes_a_notification_and_what_shows_goes()
    {
        Cruise();
        var now = At_(_t);
        AskView ask = new("connect", "current", "seen", "Example ask", "Example line.", At(_t), null, null);
        var asks = now with { Flight = now.Flight! with { Quiet = false, StaysOpen = "It stands at XEXC.", Asks = [ask, ask with { Id = "makePlan", Countdown = new(1, 9) { Names = Client } }] } };
        var rules = new ToastRules();
        rules.Look(now, new(), false);
        Assert.True(rules.Look(asks, new(), false).OfType<ToastChange.Show>().Count() >= 2);
        var held = asks with { Flight = asks.Flight with { Emergency = new(At(_t), EmergencyBy.Pilot, [], null) } };
        var gone = rules.Look(held, new(), false).ToList();
        Assert.True(gone.Count >= 2 && gone.All(c => c is ToastChange.Hide));
        Assert.Empty(rules.Look(held, new(), false));
    }

    [Theory, InlineData("brake"), InlineData("engines"), InlineData("silent")]
    public void Two_minutes_after_the_aircraft_stands_or_is_gone_it_ends_by_itself(string how)
    {
        InTheAir();
        Assert.Equal(CommandResult.Ok, Says(true));
        Go(300, t => Air(2600, t));
        var lon = -25 + _t * 0.001;
        Go(130, _ => Ground(20, true, lon: lon));
        Go(130, _ => Stands(lon, false));
        Assert.NotNull(On);
        var from = _t;
        void Second()
        {
            if (how == "silent") _session.Tick(At(++_t));
            else Go(1, _ => how == "brake" ? Stands(lon) : Stands(lon, false) with { EnginesRunning = [false, false, null, null] });
        }
        while (how != "engines" && _t - from < 118) Second();
        // With its engines off the flight itself may end before.
        if (how != "engines") Assert.NotNull(On);
        while (_t - from < 135) Second();
        Assert.False(_session.EmergencyOn);
        if (how == "silent") Assert.Equal(CommandResult.NoEmergency, Says(true));
        // What nobody read is not told as an emergency.
        var kept = Assert.Single(Kept);
        Assert.InRange((kept.To!.Value - At(from)).TotalSeconds, how == "silent" ? -2 : how == "brake" ? 118 : 0, how == "silent" ? 1 : 125);
    }

    [Fact]
    public void It_is_on_only_under_way_and_goes_with_the_flight()
    {
        Online();
        Assert.Equal(CommandResult.NoEmergency, Says(true));
        Taxi();
        Climb();
        Assert.Equal((CommandResult.NoFlight, CommandResult.Ok, CommandResult.Ok), (_session.Emergency("another", true, At(_t)), Says(true), Says(true)));
        Assert.Equal(EmergencyBy.Pilot, Assert.Single(Kept).By);
        var id = _session.FlightId!;
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_t + 5)));
        Assert.False(_session.EmergencyOn);
        Assert.Equal(At(_t + 5), Assert.Single(_store.Load(id)!.State.Emergencies!).To);
    }

    [Fact]
    public void In_the_air_only_a_closed_sim_ends_it()
    {
        OnTheProgramsFile();
        InTheAir();
        Says(true);
        for (var i = 0; i < 300; i++) _session.Tick(At(++_t));
        Assert.True(_session.EmergencyOn);
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Second(300);
        Assert.Equal((FlightStatus.Interrupted, true), (Flight(_t).Status, _session.EmergencyOn));
        _session.Resume(_session.FlightId!, At(_t));
        Second(3);
        Assert.Equal((FlightStatus.Open, true), (Flight(_t).Status, _session.EmergencyOn));
        _session.Handle(new SimClosed(At(_t)));
        for (var i = 0; i < 125; i++) _session.Tick(At(++_t));
        Assert.False(_session.EmergencyOn);
    }

    [Fact]
    public void After_the_pilot_s_end_the_same_code_is_nothing_new_and_after_its_own_end_it_is()
    {
        InTheAir();
        Says(true);
        Go(5, t => Air(2600, t));
        var before = At(_t);
        Go(5, t => Air(2600, t));
        Says(false);
        // This list was made before the end.
        var ticket = _session.NetworkRequest()!;
        _session.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(new(before, [Sends("2000")], [], []), before)), At(_t));
        Go(20, t => Air(2600, t));
        Feed(Sends("7700"));
        Assert.Null(On);
        Says(true);
        Go(300, t => Air(2600, t));
        var lon = -25 + _t * 0.001;
        Go(60, _ => Ground(20, true, lon: lon));
        Go(140, _ => Stands(lon));
        Assert.Null(On);
        Feed(Sends("7700"));
        Assert.Null(On);
        Go(30, t => Ground(20, true, lon: lon + t * 1e-5));
        Feed(Sends("7700"));
        Assert.Equal(EmergencyBy.Network, On?.By);
    }

    [Fact]
    public void Without_the_hand_it_is_not_shown_and_no_code_switches_it_on()
    {
        InTheAir();
        _session.HandSeen(FlightSession.OtherHand);
        Feed(Sends("7700"));
        Assert.False(_session.EmergencyOn);
        _session.HandSeen(null);
        Says(true);
        _session.HandSeen(FlightSession.OtherHand);
        Assert.Null(On);
        _session.HandSeen(null);
        Assert.NotNull(On);
    }

    [Fact]
    public void A_restart_in_it_keeps_it_on_and_no_flight_is_held_for_ever()
    {
        OnTheProgramsFile();
        InTheAir();
        Says(true);
        _session.Shutdown(At(_t));
        Reopen();
        Assert.True(_session.EmergencyOn);
        Connect(_t);
        Second(3);
        _session.Resume(_session.FlightId!, At(_t));
        Second(200);
        Assert.Equal((FlightStatus.Open, true), (Flight(_t).Status, _session.EmergencyOn));
        _session.Shutdown(At(_t));
        Reopen();
        _t += 3 * 24 * 3600;
        for (var i = 0; i < 125; i++) _session.Tick(At(_t++));
        Assert.False(_session.EmergencyOn);
        Assert.True(Assert.Single(Kept).To < At(1000));
    }

    [Theory, InlineData(AwayPress.Leave), InlineData(AwayPress.Back)]
    public void What_a_press_had_begun_with_the_client_does_not_go_out(AwayPress press)
    {
        _since = At(0);
        Cruise();
        if (press == AwayPress.Back) Leave();
        Assert.Equal(CommandResult.Ok, Press(press));
        Says(true);
        Feed(press == AwayPress.Back ? null : Pilot());
        Second(120);
        Says(false);
        Second(120);
        Assert.Empty(_asked);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Nothing_is_filed_in_it_also_not_by_a_yes_given_before(bool begun)
    {
        _since = At(0);
        Cruise();
        Leave();
        Second(150);
        Return();
        if (!begun) Says(true);
        Feeds(NoPlan);
        Assert.Equal(begun ? 1 : 0, _jobs.Count);
        if (!begun) return;
        var (id, plan) = (_session.FlightId!, _jobs[0].PlanId);
        Assert.True(_session.MayFile(id, plan, At(_t)));
        Assert.True(_session.StillFiles(id, plan, "vatsim", At(_t)));
        Says(true);
        Assert.False(_session.StillFiles(id, plan, "vatsim", At(_t)));
        Assert.False(_session.MayFile(id, plan, At(_t)));
    }

    [Fact]
    public void The_code_counts_once_from_this_flight_s_own_callsign_in_a_fresh_list()
    {
        Online();
        Feed(Sends("7700"));
        Assert.Null(On);
        Taxi();
        Climb();
        Feed(Sends("7700", "XOTHER9"));
        Feed(Sends("2000"));
        Feed(Sends(null));
        var ticket = _session.NetworkRequest()!;
        _session.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(new(At(_t - 900), [Sends("7700")], [], []), At(_t - 900))), At(_t));
        Assert.Null(On);
        Feed(Sends("7700"));
        Assert.Equal(EmergencyBy.Network, On!.By);
        void Later(string? code, bool on)
        {
            Go(20, t => Air(2600, t));
            Feed(code is null ? null : Sends(code));
            Assert.Equal(on, On is not null);
        }
        // Gone again it ends nothing.
        Later("2000", true);
        Later(null, true);
        Later("7700", true);
        Says(false);
        Later("7700", false);
        Later("2000", false);
        Later("7700", true);
        Assert.Equal(2, Kept.Count);
    }

    private static readonly string Fields = string.Join('\n', AirportDirectoryTests.Sample.Split('\n').Take(5).Select(l => l.Trim()));

    [Fact]
    public void The_nearest_come_first_with_what_is_known_of_each_and_nothing_else()
    {
        string Field(string code, double lat, string size) => FormattableString.Invariant($"{code}\t\t{code} Field\t\tXA\t{lat}\t-25\t{size}");
        _directory = AirportDirectoryTests.Read(string.Join('\n', [Fields, Field("XEXA", -35.1, "S"), Field("XEXB", -35.2, "M"), Field("XEXC", -35.05, "W"), Field("XEXD", -34, "L"), Field("XEXE", 20, "L"), ""]));
        _runways = RunwayDirectoryTests.Read(
            "XEXB\t5000\t150\tASP\t09\t-35.2\t-25.01\t90\t\t27\t-35.2\t-24.99\t270\t", "XEXB\t10500\t150\tASP\t16\t-35.19\t-25\t160\t\t34\t-35.21\t-25\t340\t",
            "XEXA\t\t60\tGrass\t09\t-35.1\t-25.01\t90\t\t27\t-35.1\t-24.99\t270\t");
        _session = New(_store);
        InTheAir();
        Says(true);
        Go(6, t => Air(2600, t) with { Longitude = -25 + t * 1e-5 });
        Assert.Equal(["XEXA", "XEXB", "XEXD"], On!.Nearest.Select(a => a.Icao));
        Assert.Equal([true, false, false], On.Nearest.Select(a => a.Small));
        Assert.Equal([(null, null), ("16/34", 10500d), (null, null)], On.Nearest.Select(a => (a.Runway, a.LengthFt)));
        Assert.InRange(On.Nearest[1].Nm, 11.5, 12.5);
        Assert.All(On.Nearest, a => Assert.Null(a.Wind));
        NetworkAtis Atis(string text) => new("XEXB_ATIS", "XEXB", AtisFor.Both, "B", text);
        void Give(string text) => _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(new(At(_t), [Pilot()], [], []), At(_t)), Atis: new NetworkRead<AtisList>.Got(new([Atis(text)]), At(_t))), At(_t));
        Give(OwnReport);
        Go(6, t => Air(2600, t) with { Longitude = -25 + t * 1e-5 });
        var wind = On.Nearest[1].Wind!;
        Assert.Equal((250, 8, 16, 20), (wind.FromDeg, wind.Kt, wind.At.UtcDateTime.Hour, wind.At.UtcDateTime.Minute));
        Give(OwnReport.Replace(" 1620Z", ""));
        Go(6, t => Air(2600, t) with { Longitude = -25 + t * 1e-5 });
        Assert.Null(On.Nearest[1].Wind);
    }

    [Theory, InlineData("noList"), InlineData("noneNear"), InlineData("noPlace")]
    public void Where_nothing_can_be_told_it_says_which(string why)
    {
        if (why != "noList") _directory = AirportDirectoryTests.Read(Fields + "\nXEXE\t\tExample Field\t\tXA\t20\t20\tL\n");
        _session = New(_store);
        InTheAir();
        Says(true);
        if (why == "noPlace") _session.Handle(new SimClosed(At(_t)));
        Assert.Equal((why, 0), (On!.None, On.Nearest.Count));
    }

    [Fact]
    public void An_older_flight_opens_and_without_one_nothing_is_written()
    {
        var json = JsonSerializer.Serialize(new SavedState(), JsonSerializerOptions.Web);
        Assert.DoesNotContain("emergenc", json, StringComparison.OrdinalIgnoreCase);
        Assert.Null(JsonSerializer.Deserialize<SavedState>(json, JsonSerializerOptions.Web)!.Emergencies);
    }
}
