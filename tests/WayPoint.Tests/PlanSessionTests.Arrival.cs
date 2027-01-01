using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A new ATIS of the destination, told by the session. The flight goes to XEXB.</summary>
public sealed partial class PlanSessionTests
{
    private const string AtisOld = "LANDING RUNWAY 06R. QNH 1013.", AtisNew = "LANDING RUNWAY 24L. QNH 1009.";

    private FlightAlert? ArrivalAlert => (Flight(_t).Alerts ?? []).SingleOrDefault(a => a.Kind == ToastKind.ArrivalChanged);

    private void AtisList(params NetworkAtis[] stations)
    {
        _session.ApplyNetwork(_session.NetworkRequest()!, new(Atis: new NetworkRead<AtisList>.Got(new(stations), At(_t))), At(_t));
        Second();
    }

    private static NetworkAtis Atis(string letter, string text, string airport = "XEXB", AtisFor who = AtisFor.Both) =>
        new(who == AtisFor.Arrival ? $"{airport}_A_ATIS" : $"{airport}_ATIS", airport, who, letter, text);

    [Fact]
    public void A_new_ATIS_at_the_destination_is_told_with_its_switch_on_and_goes_at_the_landing()
    {
        Cruise();
        var (rules, without) = (new ToastRules(), new ToastRules());
        List<Toast> on = [], off = [];
        void Look()
        {
            var now = At_(_t);
            on.AddRange(rules.Look(now, new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
            off.AddRange(without.Look(now, new() { ArrivalChanged = false }, inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
        }
        // The departure's own says nothing here.
        AtisList(Atis("B", AtisOld), Atis("B", AtisOld, "XEXA"));
        Look();
        AtisList(Atis("B", AtisOld), Atis("C", AtisNew, "XEXA"));
        Look();
        Assert.Null(ArrivalAlert);
        AtisList(Atis("C", AtisNew));
        Look();
        AtisList(Atis("C", AtisNew));
        Look();
        var toast = Assert.Single(on);
        Assert.Equal((ToastKind.ArrivalChanged, "Arrival changed · XEXB", "Information C: runway 24L, was 06R. QNH 1009, was 1013."), (toast.Kind, toast.Title, toast.Body));
        Assert.Empty(off);
        var from = _t;
        Go(120, t => Air(Math.Max(600, 25000 - (t - from) * 200), t, 100));
        Assert.NotNull(ArrivalAlert);
        var lon = -25 + _t * 0.001;
        Go(10, _ => Ground(30, true, lon: lon));
        Assert.Equal(FlightStage.TaxiIn, At_(_t).Stage.Id);
        Assert.Null(ArrivalAlert);
    }

    private LandingForecast ForLanding => Flight(_t).Weather!.Arrival!.AtLanding!;

    private void Forecasts(int read)
    {
        var times = 0;
        while (_session.RealWeatherRequest(At(_t)) is { } due && times++ < 5)
            _session.ApplyRealWeather(due, new([new("XEXB", null, [new("main", At(0), At(0).AddHours(12), [], null)])], [], true, At(_t)), At(_t));
        Assert.Equal(read, times);
    }

    /// <summary>The plan leaves at 10:03 and lands at 10:43. This one leaves 40 minutes late and taxis longer than planned.</summary>
    [Fact]
    public void Late_on_the_ground_the_landing_moves_in_steps_and_nothing_more_is_asked_or_told()
    {
        OnTheProgramsFile();
        Connect(0);
        var id = Picked();
        _t = 2;
        Go(10, _ => Ground());
        Forecasts(1);
        List<DateTimeOffset> asked = [ForLanding.For];
        void Look(TimeSpan ahead)
        {
            Assert.InRange(ForLanding.For, At(_t).Add(ahead - LandingForecast.Same), At(_t).Add(ahead + LandingForecast.Same));
            if (asked[^1] != ForLanding.For) asked.Add(ForLanding.For);
            Forecasts(0);
            Assert.DoesNotContain(Flight(_t).Alerts ?? [], a => a.Kind is ToastKind.Landing or ToastKind.TopOfDescent or ToastKind.ArrivalChanged);
        }
        string Landing() => Flight(_t).Brief!.Lines.Single(l => l.Id == "arrival").Text;
        Assert.EndsWith(" Landing 10:43Z.", Landing());
        while (_t < 180 + 40 * 60)
        {
            Go(60, _ => Ground());
            if (_t <= 180) continue;
            Look(TimeSpan.FromMinutes(40));
            Assert.Equal("flight", Flight(_t).Brief!.Kind);
            Assert.EndsWith($" Landing about {ForLanding.For:HH:mm}Z.", Landing());
        }
        Go(720, t => Ground(10, true, lon: -25 + t * 1e-6));
        Assert.Equal(FlightStage.TaxiOut, At_(_t).Stage.Id);
        Look(TimeSpan.FromMinutes(35));
        // The roll is as fast as what is placed on the route in the air.
        Go(5, _ => Ground(60, true));
        Look(TimeSpan.FromMinutes(35));
        Assert.InRange(asked.Count, 8, 11);
        Assert.All(asked.Zip(asked.Skip(1)), p => Assert.True(p.Second - p.First >= TimeSpan.FromMinutes(4.5)));

        _session.Shutdown(At(_t));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Connect(_t);
        Go(5, _ => Ground(10, true));
        Forecasts(1);
        Look(TimeSpan.FromMinutes(35));

        var from = _t;
        Go(120, t => Air(500 + (t - from) * 34, t - from, 2000));
        var place = Assert.IsType<RoutePlace>(PlanRoute.Place(Plans.Read("matching.json").Plan, -35, -25 + 119 * 0.001, 300, At(_t - 1)));
        Assert.True((ForLanding.For - place.LandingAbout!.Value).Duration() <= LandingForecast.Same, $"{ForLanding.For:HH:mm}, {place.LandingAbout:HH:mm}");
    }

    /// <summary>The plan takes off at 10:08, reaches its top of climb at 10:20 and lands at 10:43.</summary>
    [Fact]
    public void Risk_8_off_the_route_the_landing_asked_for_is_as_late_as_the_last_gate_seen()
    {
        const int takeOff = 480 + 20 * 60;
        Connect(0);
        Picked();
        _t = 2;
        Go(takeOff - 300 - _t, _ => Ground());
        Go(300, t => Ground(10, true, lon: -25 + t * 1e-6));
        Forecasts(1);
        Go(300, t => North(500 + (t - takeOff) * 18, t - takeOff));
        Assert.Equal(FlightStage.Climb, At_(_t).Stage.Id);
        Assert.IsType<CantTellPlace>(Flight(_t).Place);
        AsksFor(2580 + 20 * 60);

        // The climb takes ten minutes longer than planned.
        Go(1020, t => North(500 + (t - takeOff) * 18, t - takeOff));
        Go(600, t => North(24260, t - takeOff));
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        AsksFor(2580 + 30 * 60);
    }

    [Fact]
    public void Risk_8_off_the_route_in_the_descent_the_landing_asked_for_is_as_late_as_the_top_of_descent()
    {
        const int takeOff = 480 + 20 * 60, descends = 1710 + 45 * 60;
        OffTheRoute(takeOff, descends - takeOff);
        Go(400, t => North(Level - (t - descends) * 20, t - takeOff));
        Assert.Contains(Flight(_t).Stages, s => s.Id == FlightStage.Descent);
        AsksFor(2580 + 45 * 60);
    }

    [Fact]
    public void Risk_8_off_the_route_a_step_climb_does_not_move_the_landing_asked_for()
    {
        const int takeOff = 480 + 40 * 60, steps = takeOff + 1320;
        OffTheRoute(takeOff, steps - takeOff);
        AsksFor(2580 + 40 * 60);
        Go(300, t => North(Level + (t - steps) * 20, t - takeOff));
        Go(300, t => North(Level + 6000, t - takeOff));
        Assert.Contains(Flight(_t).Stages, s => s is { Id: FlightStage.Cruise, Repeat: true });
        AsksFor(2580 + 40 * 60);
    }

    private const int Level = 24260;

    /// <summary>Climbs in the plan's twelve minutes and holds its level, so many seconds after the take-off in all.</summary>
    private void OffTheRoute(int takeOff, int seconds)
    {
        Connect(0);
        Picked();
        _t = 2;
        Go(takeOff - 300 - _t, _ => Ground());
        Go(300, t => Ground(10, true, lon: -25 + t * 1e-6));
        Forecasts(1);
        Go(seconds, t => North(Math.Min(Level, 500 + (t - takeOff) * 33), t - takeOff));
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        Assert.IsType<CantTellPlace>(Flight(_t).Place);
    }

    [Fact]
    public void Off_the_route_without_a_take_off_seen_the_landing_asked_for_is_the_plan_s()
    {
        Connect(0);
        Picked();
        _t = 1680;
        Go(300, t => North(20000 + (t - 1680) * 10, 100 + t - 1680));
        Assert.Null(Flight(_t).Figures.TakeOffAt);
        Assert.IsType<CantTellPlace>(Flight(_t).Place);
        Forecasts(1);
        AsksFor(2580);
    }

    /// <summary>Away to 60 miles north of the route.</summary>
    private static SimSample North(double altitude, double flown) => Air(altitude, flown, 2000) with { Latitude = -35 + Math.Min(flown * 0.01, 1) };

    private void AsksFor(double landing)
    {
        var apart = (ForLanding.For - At(landing)).Duration();
        Assert.True(apart <= LandingForecast.Same, $"Asked for {ForLanding.For:HH:mm}, lands about {At(landing):HH:mm}");
    }

    /// <summary>A notification is shown once for each id: a letter that comes back has another.</summary>
    [Fact]
    public void Each_change_is_shown_also_when_a_letter_comes_back()
    {
        Cruise();
        var rules = new ToastRules();
        List<string> shown = [];
        void Read(string letter, string text)
        {
            AtisList(Atis(letter, text));
            var changes = rules.Look(At_(_t), new(), inFront: false);
            shown.AddRange(changes.OfType<ToastChange.Show>().Where(c => c.Toast.Kind == ToastKind.ArrivalChanged).Select(c => c.Toast.Body[..13]));
        }
        Read("B", AtisOld);
        Read("C", AtisNew);
        Read("B", AtisOld);
        Read("C", AtisNew);
        Assert.Equal(["Information C", "Information B", "Information C"], shown);
        // Once round the alphabet, from Z to A and on to the same letter.
        shown.Clear();
        var letters = Enumerable.Range(1, 26).Select(i => ((char)('A' + (2 + i) % 26)).ToString()).ToList();
        foreach (var (i, letter) in letters.Index()) Read(letter, i % 2 == 0 ? AtisOld : AtisNew);
        Assert.Equal(letters.Select(l => $"Information {l}"), shown);
        Assert.Equal("C", letters[^1]);
        Assert.Single(Flight(_t).Alerts!, a => a.Kind == ToastKind.ArrivalChanged);
    }

    [Fact]
    public void On_the_ground_before_the_take_off_no_new_ATIS_is_told()
    {
        Online();
        Taxi();
        foreach (var atis in new[] { Atis("B", AtisOld), Atis("C", AtisNew) })
        {
            _session.ApplyNetwork(_session.NetworkRequest()!, new(Atis: new NetworkRead<AtisList>.Got(new([atis]), At(_t))), At(_t));
            Go(2, _ => Ground(10, true));
        }
        Assert.Equal(FlightStage.TaxiOut, At_(_t).Stage.Id);
        Assert.Null(ArrivalAlert);
    }

    [Fact]
    public void Risk_2_a_QNH_of_the_weather_program_is_not_compared_with_an_ATIS()
    {
        Cruise();
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)true));
        _session.SkyRead(new(At(_t), new Dictionary<string, string> { ["XEXB"] = "XEXB 100950Z 22012KT 9999 07/04 Q1001" }), At(_t));
        AtisList(Atis("B", AtisOld));
        // This one gives no weather, so the page shows the program's.
        AtisList(Atis("C", "LANDING RUNWAY 06R."));
        Assert.Equal(1001, Flight(_t).Weather!.Arrival!.Report!.QnhHpa);
        Assert.Null(ArrivalAlert);
        AtisList(Atis("D", "LANDING RUNWAY 06R. QNH 1013."));
        Assert.Null(ArrivalAlert);
    }

    /// <summary>The ATIS is of 09:50, the program's reports of 09:20 and then of 10:05.</summary>
    [Fact]
    public void Of_two_sources_in_turns_the_older_report_never_takes_the_place_of_the_newer()
    {
        Cruise();
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)true));
        void Program(string time, int qnh) => _session.SkyRead(new(At(_t), new Dictionary<string, string> { ["XEXB"] = $"XEXB 10{time}Z 22012KT 9999 07/04 Q{qnh}" }), At(_t));
        (string?, int?, bool) Shown() => Flight(_t).Weather!.Arrival is { } w ? (w.Source, w.Report?.QnhHpa, w.Old) : default;
        var told = Atis("K", "INFORMATION K TIME 0950Z. WIND 220 DEGREES 12 KNOTS. QNH 1013.");
        _session.SkyRead(null, At(_t));
        AtisList(told);
        Assert.Equal(("atis", 1013, false), Shown());
        Program("0920", 1009);
        AtisList();
        Assert.Equal(("atis", 1013, true), Shown());
        Program("1005", 1005);
        Assert.Equal(("activeSky", 1005, false), Shown());
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false));
        Assert.Equal(("activeSky", 1005, true), Shown());
        // Online again with its older report: what is online is of now.
        AtisList(told);
        Assert.Equal(("atis", 1013, false), Shown());
        // A letter that comes back with another time is the newer word of the same source.
        AtisList(Atis("L", "INFORMATION L TIME 1015Z. WIND 220 DEGREES 12 KNOTS. QNH 1003."));
        AtisList(Atis("M", "INFORMATION M TIME 1010Z. WIND 220 DEGREES 12 KNOTS. QNH 1002."));
        Assert.Equal(("atis", 1002, false), Shown());
    }

    [Fact]
    public void An_ATIS_without_weather_is_shown_and_not_the_report_before_it()
    {
        Cruise();
        AtisList(Atis("K", "INFORMATION K TIME 0950Z. WIND 220 DEGREES 12 KNOTS. QNH 1013."));
        AtisList(Atis("L", "INFORMATION L. LANDING RUNWAY 06R."));
        var now = Flight(_t).Weather!.Arrival!;
        Assert.Equal(("L", "INFORMATION L. LANDING RUNWAY 06R.", false), (now.Letter, now.Text, now.Old));
        Assert.Null(now.Report);
        // Gone from the list: the last weather comes back, marked.
        AtisList();
        now = Flight(_t).Weather!.Arrival!;
        Assert.Equal((1013, true), (now.Report?.QnhHpa, now.Old));
    }

    [Fact]
    public void Risk_3_an_arrival_s_ATIS_and_one_for_both_in_turns_tell_nothing()
    {
        Cruise();
        for (var i = 0; i < 4; i++)
        {
            AtisList(Atis("B", AtisOld, who: AtisFor.Arrival), Atis("C", AtisNew));
            AtisList(Atis("C", AtisNew));
        }
        Assert.Null(ArrivalAlert);
        // The one for both is compared with itself.
        AtisList(Atis("D", AtisOld));
        Assert.StartsWith("Information D: ", ArrivalAlert?.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void After_a_restart_the_ATIS_of_now_is_not_told()
    {
        OnTheProgramsFile();
        Cruise();
        AtisList(Atis("B", AtisOld));
        AtisList(Atis("C", AtisNew));
        Assert.NotNull(ArrivalAlert);
        var id = _session.FlightId!;
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Go(3, t => Air(25000, t));
        if (Flight(_t).Status == WayPoint.Core.Recording.FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        AtisList(Atis("C", AtisNew));
        AtisList(Atis("C", AtisNew));
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        Assert.Null(ArrivalAlert);
    }
}
