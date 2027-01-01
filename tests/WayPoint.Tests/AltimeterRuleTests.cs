using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.StageSnapshotTests;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>C2: what the altimeter is set to, and when that is wrong. The risks are those of the task.</summary>
public class AltimeterRuleTests
{
    /// <summary>High in the climb out of an airport with QNH 1002 and transition level 70.</summary>
    private static AltimeterFacts Facts(double? setting, FlightStage stage = FlightStage.Climb, double altitude = 12_000, double? height = 11_000) =>
        new(setting, stage, altitude, height) { QnhHpa = 1002, TransitionFt = 7000, AirportNm = 30 };

    /// <summary>A rule that has seen the setting move in this flight.</summary>
    private static AltimeterRule Moved()
    {
        var rule = new AltimeterRule();
        Assert.Null(Stand(rule, 990, 0, 30));
        Assert.NotNull(rule.Look(Facts(991), At(31)));
        return rule;
    }

    /// <summary>Looks every second from one to the other, with the same setting.</summary>
    private static AltimeterView? Stand(AltimeterRule rule, double? setting, int from, int to)
    {
        AltimeterView? view = null;
        for (var t = from; t <= to; t++) view = rule.Look(Facts(setting), At(t));
        return view;
    }

    [Fact]
    public void A_setting_that_never_moved_is_not_read_and_gives_no_warning()
    {
        // Risk 1.
        var rule = new AltimeterRule();
        Assert.Null(Stand(rule, 1020, 0, 60));
        Assert.Null(Stand(rule, 1020.1, 61, 70));
        Assert.Null(rule.Look(Facts(null), At(71)));
        Assert.False(rule.Followed);
        Assert.Equal(AltimeterWrong.SetStandard, rule.Look(Facts(1021), At(72))!.Wrong);
        // Read no more: nothing is said of the last one.
        Assert.Null(rule.Look(Facts(null), At(73)));
        rule.Forget();
        Assert.Null(rule.Look(Facts(1021), At(74)));
    }

    [Theory]
    [InlineData(1002)]
    [InlineData(1013.25)]
    public void A_setting_stuck_at_a_QNH_or_at_standard_proves_nothing(double setting)
    {
        // Risk 1: some aircraft are loaded with the pressure of the place, which is the airport's QNH.
        var rule = new AltimeterRule();
        Assert.Null(Stand(rule, setting, 0, 600));
        Assert.False(rule.Followed);
    }

    [Fact]
    public void A_jump_while_the_aircraft_loads_proves_nothing()
    {
        // Risk 1.
        var rule = new AltimeterRule();
        Stand(rule, 1013.25, 0, 5);
        Stand(rule, 990, 6, 6);
        Assert.Null(Stand(rule, 1002, 7, 600));
        // The next one is the pilot's.
        Assert.Equal(AltimeterKind.Std, rule.Look(Facts(1013.25), At(601))!.Kind);
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    public void A_change_counts_once_the_first_setting_has_stood_for_30_seconds(int seconds, bool followed)
    {
        var rule = new AltimeterRule();
        Stand(rule, 1013.25, 0, seconds - 1);
        Assert.Equal(followed, rule.Look(Facts(1002), At(seconds)) is not null);
    }

    [Fact]
    public void After_a_gap_in_the_readings_the_setting_settles_anew()
    {
        var rule = new AltimeterRule();
        Stand(rule, 1013.25, 0, 60);
        Assert.Null(Stand(rule, 1002, 70, 90));
        Assert.Null(Stand(rule, 1002, 91, 120));
        Assert.NotNull(rule.Look(Facts(1003), At(121)));
    }

    [Theory]
    [InlineData(1013.25, AltimeterKind.Std)]
    [InlineData(1013, AltimeterKind.Std)]
    [InlineData(29.92 * AltimeterRule.HpaPerInHg, AltimeterKind.Std)]
    [InlineData(29.91 * AltimeterRule.HpaPerInHg, AltimeterKind.Other)]
    [InlineData(29.93 * AltimeterRule.HpaPerInHg, AltimeterKind.Other)]
    [InlineData(1014, AltimeterKind.Other)]
    [InlineData(1001, AltimeterKind.Qnh)]
    [InlineData(1003, AltimeterKind.Qnh)]
    [InlineData(1003.1, AltimeterKind.Other)]
    public void The_kind_is_told_from_the_setting(double setting, AltimeterKind kind) => Assert.Equal(kind, Moved().Look(Facts(setting), At(32))!.Kind);

    [Fact]
    public void A_QNH_in_inches_is_compared_as_closely_as_it_is_reported()
    {
        var facts = Facts(29.55 * AltimeterRule.HpaPerInHg) with { QnhHpa = 1001, QnhInHg = 29.55 };
        var view = Moved().Look(facts, At(32))!;
        Assert.Equal((AltimeterKind.Qnh, 1000.7, 29.55), (view.Kind, view.Hpa, view.QnhInHg));
    }

    [Fact]
    public void QFE_at_a_high_field_is_QFE_and_no_warning_on_the_ground()
    {
        // Risk 2: 2,000 ft lower the pressure by about 70 hPa.
        var qfe = AltimeterRule.QfeOf(1002, 2000);
        Assert.InRange(qfe, 930, 933);
        var ground = Facts(Math.Round(qfe), FlightStage.TaxiOut, 2000, 0) with { FieldElevationFt = 2000 };
        Assert.Equal((AltimeterKind.Qfe, null), Said(ground));
        Assert.Equal((AltimeterKind.Other, null), Said(ground with { FieldElevationFt = null }));
        Assert.Equal((AltimeterKind.Other, null), Said(ground with { QnhHpa = null }));
        // At a low field the two are too near each other to tell.
        var low = AltimeterRule.QfeOf(1002, 300);
        Assert.Equal((AltimeterKind.Other, null), Said(ground with { SettingHpa = low, FieldElevationFt = 300 }));
        Assert.Equal((AltimeterKind.Qfe, null), Said(ground with { SettingHpa = low, FieldElevationFt = 301 }));
    }

    private static (AltimeterKind, AltimeterWrong?) Said(AltimeterFacts facts) => Moved().Look(facts, At(32)) is { } v ? (v.Kind, v.Wrong) : default;

    public static TheoryData<string, AltimeterFacts, AltimeterWrong?> Warnings => new()
    {
        { "climb, over the margin, QNH", Facts(1002, altitude: 9001), AltimeterWrong.SetStandard },
        { "climb, over the margin, fits nothing", Facts(990, altitude: 9001), AltimeterWrong.SetStandard },
        { "level flight, QNH still set", Facts(1002, FlightStage.Cruise, 35_000), AltimeterWrong.SetStandard },
        { "climb, inside the margin", Facts(1002, altitude: 9000), null },
        { "climb, standard", Facts(1013.25, altitude: 20_000), null },
        { "climb, no transition value", Facts(1002, altitude: 20_000) with { TransitionFt = null }, null },
        { "climb, the airport is just near enough", Facts(1002, altitude: 20_000) with { AirportNm = 60 }, AltimeterWrong.SetStandard },
        { "climb, the airport is too far", Facts(1002, altitude: 20_000) with { AirportNm = 60.1 }, null },
        { "climb, the airport can't be placed", Facts(1002, altitude: 20_000) with { AirportNm = null }, null },
        { "descent, the airport is just near enough", Facts(1013.25, FlightStage.Descent, 3000, 2000) with { AirportNm = 60 }, AltimeterWrong.SetQnh },
        { "descent, the airport is too far", Facts(1013.25, FlightStage.Descent, 3000, 2000) with { AirportNm = 60.1 }, null },
        { "climb over high ground", Facts(1002, height: 999), null },
        { "climb, height can't be read", Facts(1002, height: null), null },
        { "climb, just high enough", Facts(1002, height: 1000), AltimeterWrong.SetStandard },
        { "climb, altitude can't be read", Facts(1002) with { PressureAltitudeFt = null }, null },
        { "descent, still high, QNH set early", Facts(1002, FlightStage.Descent, 20_000), null },
        { "descent, under the margin, standard", Facts(1013.25, FlightStage.Descent, 4999, 4000), AltimeterWrong.SetQnh },
        { "approach, under the margin, standard", Facts(1013.25, FlightStage.Approach, 3000, 2000), AltimeterWrong.SetQnh },
        { "descent, inside the margin", Facts(1013.25, FlightStage.Descent, 5000, 4000), null },
        { "descent, QNH", Facts(1002, FlightStage.Descent, 3000, 2000), null },
        { "descent, the QNH is standard", Facts(1013.25, FlightStage.Descent, 3000, 2000) with { QnhHpa = 1013 }, null },
        { "descent, no QNH reported", Facts(1013.25, FlightStage.Descent, 3000, 2000) with { QnhHpa = null }, null },
        { "descent, no transition value", Facts(1013.25, FlightStage.Descent, 3000, 2000) with { TransitionFt = null }, null },
        { "low over the ground, standard", Facts(1013.25, FlightStage.Approach, 1900, 900), null },
        { "on the ground with a QNH of 1013", Facts(1013, FlightStage.TaxiOut, 500, 0) with { QnhHpa = 1013 }, null },
        { "on the ground, standard", Facts(1013.25, FlightStage.TaxiIn, 500, 0), null },
        { "the stage can't be told", Facts(1002) with { Stage = null }, null },
    };

    [Theory, MemberData(nameof(Warnings))]
    public void It_is_wrong_only_as_listed(string name, AltimeterFacts facts, AltimeterWrong? wrong) =>
        Assert.True(wrong == Moved().Look(facts, At(32))!.Wrong, name);
}

/// <summary>The setting and the sim's time by the session, over the example flight.</summary>
public class AltimeterSessionTests
{
    private const string Atis = """[{"callsign":"XEXA_ATIS","frequency":"127.000","atis_code":"C","text_atis":["RUNWAY IN USE 16. TRANSITION LEVEL 70. WIND 250 DEGREES 8 KNOTS. QNH 1012."]},{"callsign":"XEXB_ATIS","frequency":"127.000","atis_code":"K","text_atis":["RUNWAY IN USE 34. TRANSITION LEVEL 60. WIND 220 DEGREES 12 KNOTS. QNH 1003."]}]""";

    /// <summary>The example flight with other settings: as it was loaded, and from 80, 600 and 2,280 seconds on.</summary>
    private static FixtureFlight Set(double ground, double climb, double descent, double loaded = 1013.25) => Changed(t => t
        .Replace("\"t\":600,\"type\":\"state\",\"altimeterHpa\":1013.25", FormattableString.Invariant($"\"t\":600,\"type\":\"state\",\"altimeterHpa\":{climb}"))
        .Replace("\"altimeterHpa\":1013.25,\"pitchDeg\"", FormattableString.Invariant($"\"altimeterHpa\":{loaded},\"pitchDeg\""))
        .Replace("\"t\":80,\"type\":\"state\",\"altimeterHpa\":1012", FormattableString.Invariant($"\"t\":80,\"type\":\"state\",\"altimeterHpa\":{ground}"))
        .Replace("\"t\":2280,\"type\":\"state\",\"altimeterHpa\":1012", FormattableString.Invariant($"\"t\":2280,\"type\":\"state\",\"altimeterHpa\":{descent}")));

    private static FixtureFlight Changed(Func<string, string> change)
    {
        using var reader = new StringReader(change(File.ReadAllText(ExamplePath)));
        return FixtureFlight.Parse(reader, Declared);
    }

    /// <summary>One flight with a plan, played in one go as the sim sends it, with both reports read again every minute.</summary>
    private sealed class Flown : IDisposable
    {
        private readonly Drive _drive;
        private readonly IEnumerator<SimSignal> _signals;
        private readonly string _atis;
        private DateTimeOffset _now, _read;
        private bool _more;

        public Flown(FixtureFlight flight, string atis = Atis)
        {
            (_drive, _signals, _atis, _now) = (Vatsim().Using(flight).Read("matching.json"), flight.Signals().GetEnumerator(), atis, T0);
            _more = _signals.MoveNext();
        }

        /// <summary>The second after which no report is read any more.</summary>
        public int ReadUntil { get; init; } = int.MaxValue;

        public FlightSession Session => _drive.Session;
        public Snapshot Snapshot => Session.Snapshot(_now);

        /// <summary>The flight once it is over: its rows from the file, and one of its values.</summary>
        public (IReadOnlyList<TrackRow> Rows, Metric Value) Landed(string key)
        {
            var store = To(3000)._drive.Store;
            var flight = store.Load(Assert.Single(store.LoadCompleted("replay")).Id)!;
            var rows = store.LoadTrack(flight.Id);
            return (rows, FlightMetrics.From(flight, rows, store.LoadEvents(flight.Id), null).Single(m => m.Key == key));
        }

        /// <summary>To that second of the flight; the fixture's pause of a minute comes on top.</summary>
        public Flown To(int t)
        {
            var end = At(t > 1500 ? t + 60 : t);
            for (; _more && _signals.Current.At <= end; _more = _signals.MoveNext())
            {
                var signal = _signals.Current;
                _now = signal.At;
                Session.Handle(signal);
                if (_now - _read >= TimeSpan.FromMinutes(1) && (_now - T0).TotalSeconds < ReadUntil && Session.NetworkRequest() is { } ticket)
                {
                    Session.ApplyNetwork(ticket, new NetworkAnswer { Atis = new NetworkRead<AtisList>.Got(Plugins.VatsimPlugged.Atis(_atis), _now) }, _now);
                    _read = _now;
                }
                Session.Tick(_now);
            }
            return this;
        }

        public void Dispose()
        {
            _signals.Dispose();
            _drive.Dispose();
        }
    }

    private static FlightAlert? Told(Snapshot s) => s.Flight!.Alerts?.SingleOrDefault(a => a.Kind == ToastKind.WrongAltimeter);

    [Fact]
    public void QNH_on_the_ground_standard_above_and_the_arrivals_QNH_below_are_all_right()
    {
        using var drive = new Flown(Set(1012, 1013.25, 1003));
        foreach (var (t, kind, qnh) in new[] { (300, AltimeterKind.Qnh, 1012), (900, AltimeterKind.Std, 1012), (2000, AltimeterKind.Std, 1003), (2400, AltimeterKind.Qnh, 1003), (2700, AltimeterKind.Qnh, 1003) })
        {
            var flight = drive.To(t).Snapshot.Flight!;
            Assert.Equal((kind, null, qnh), (flight.Altimeter!.Kind, flight.Altimeter.Wrong, flight.Altimeter.QnhHpa));
            Assert.Null(Told(drive.Snapshot));
        }
    }

    [Fact]
    public void QNH_kept_in_the_climb_is_told_and_goes_when_standard_is_set()
    {
        using var drive = new Flown(Changed(t => t.Replace("\"t\":600,", "\"t\":750,"))).To(700);
        // About 8,200 ft: inside the margin.
        Assert.Null(drive.Snapshot.Flight!.Altimeter!.Wrong);
        var wrong = drive.To(735).Snapshot;
        Assert.Equal(AltimeterWrong.SetStandard, wrong.Flight!.Altimeter!.Wrong);
        var alert = Told(wrong)!;
        Assert.Equal(("Wrong altimeter setting", "Set standard. You are above the transition level.", true), (alert.Title, alert.Body, alert.Loud));
        Assert.Null(Told(drive.To(760).Snapshot));
    }

    [Fact]
    public void Standard_kept_in_the_descent_is_told_with_the_QNH_of_the_arrival()
    {
        using var drive = new Flown(Set(1012, 1013.25, 1013.25)).To(2360);
        Assert.Null(Told(drive.Snapshot));
        Assert.Equal("Set QNH 1003. You are below the transition level.", Told(drive.To(2410).Snapshot)!.Body);
    }

    [Fact]
    public void An_old_report_tells_no_wrong_setting_and_gives_the_brief_no_wind()
    {
        using var drive = new Flown(Set(1012, 1013.25, 1013.25)) { ReadUntil = 1200 }.To(2410);
        var flight = drive.Snapshot.Flight!;
        Assert.Equal((1003, true), (flight.Weather!.Arrival!.Report!.QnhHpa, flight.Weather.Arrival.Old));
        Assert.Null(Told(drive.Snapshot));
        Assert.Null(flight.Altimeter!.QnhHpa);
        Assert.DoesNotContain(flight.Brief!.Lines, l => l.Id == "runway");
    }

    [Fact]
    public void Far_from_both_airports_no_transition_level_counts()
    {
        using var drive = new Flown(Set(1012, 1012, 1012)).To(1000);
        Assert.NotNull(Told(drive.Snapshot));
        // About 90 nm out, still on QNH.
        Assert.Null(Told(drive.To(1450).Snapshot));
        Assert.NotNull(drive.Snapshot.Flight!.Altimeter);
    }

    [Theory]
    [InlineData(1013.25)]
    [InlineData(1012)]
    public void An_aircraft_that_passes_nothing_on_is_never_warned(double stuck)
    {
        // Risk 1: it stands at standard, or at the pressure it was loaded with, whatever the pilot sets.
        using var drive = new Flown(Set(stuck, stuck, stuck, stuck));
        foreach (var t in new[] { 300, 900, 1450, 2410, 2700 })
        {
            Assert.Null(drive.To(t).Snapshot.Flight!.Altimeter);
            Assert.Null(Told(drive.Snapshot));
        }
    }

    [Fact]
    public void Without_a_report_nothing_is_wrong()
    {
        // Risk 1: no transition value, and the QNH is kept all the way up.
        using var drive = new Flown(Set(1012, 1000, 1000), "[]").To(1450);
        Assert.Equal((AltimeterKind.Other, null, null), drive.Snapshot.Flight!.Altimeter is var a ? (a!.Kind, a.Wrong, a.QnhHpa) : default);
    }

    [Fact]
    public void Another_flight_in_the_sim_starts_the_proof_anew()
    {
        using var drive = new Flown(Set(1012, 1013.25, 1012)).To(900);
        Assert.NotNull(drive.Snapshot.Flight!.Altimeter);
        drive.Session.Handle(new SimFlightLoaded(At(900), false, Initial: false));
        Assert.Null(drive.Snapshot.Flight!.Altimeter);
    }

    [Theory]
    [InlineData(1013.25, null)]
    [InlineData(1012, 1012d)]
    public void B4_risk_2_the_file_keeps_a_setting_only_from_when_it_was_seen_to_move(double set, double? atGate)
    {
        using var drive = new Flown(Set(set, 1013.25, set));
        var (rows, value) = drive.Landed(MetricKeys.GateAltimeter);
        Assert.All(rows.Where(r => r.At < At(80)), r => Assert.Null(r.Sample.AltimeterHpa));
        Assert.Equal(atGate is null ? [] : [1012d, 1013.25], rows.Select(r => r.Sample.AltimeterHpa).OfType<double>().Distinct());
        Assert.Equal((atGate, atGate is null ? Reasons.NotRecorded : null), (value.Value, value.Reason));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-9, true)]
    [InlineData(null, null)]
    public void B4_risk_1_night_at_the_landing_is_the_sims_own_and_without_its_time_not_told(int? hoursOff, bool? night)
    {
        // Every flight here lands at the same time of the PC.
        using var drive = new Flown(Changed(t => hoursOff is { } off ? t.Replace("2026-01-10T10:00:05Z", FormattableString.Invariant($"2026-01-10T{10 + off:00}:00:05Z"))
            : System.Text.RegularExpressions.Regex.Replace(t, @",""simTimeUtc"":""[^""]+""", "")));
        var sun = drive.Landed(MetricKeys.LandingSunHeight).Value;
        Assert.Equal((night, night is null ? Reasons.NotRecorded : null), (sun.Value is { } height ? height < -InsightsRules.NightSunUnder : null, sun.Reason));
    }

    [Fact]
    public void The_replay_gives_the_pitch_and_the_sims_time()
    {
        // Risk 6: nose up in the climb, down in the descent.
        double Pitch(int t) { using var drive = Started().Play(t); return (double)drive.Snapshot.Values["pitchDeg"].Value!; }
        Assert.InRange(Pitch(900), 3, 8);
        Assert.InRange(Pitch(2000), -2, -0.5);
        using var there = Started().Play(900);
        Assert.Equal(new ValueView(At(900), ValueState.Ok, At(900), null), there.Snapshot.Values["simTime"]);
    }

    [Fact]
    public void The_sims_time_goes_on_from_the_last_reading_while_its_clock_stands_and_after_the_sim_closed()
    {
        // The sim is ten hours ahead of the PC.
        using var drive = new Flown(Changed(t => t.Replace("2026-01-10T10:00:05Z", "2026-01-10T20:00:05Z"))).To(900);
        var ahead = TimeSpan.FromHours(10);
        var last = drive.Snapshot.Now;
        ValueView Said(int seconds) => drive.Session.Snapshot(last.AddSeconds(seconds)).Values["simTime"];
        Assert.Equal(new ValueView(last + ahead, ValueState.Ok, last, null), Said(0));

        // Its clock stands: the same time is read again and again.
        void Read(int seconds, DateTimeOffset? time) =>
            drive.Session.Handle(new SimSampled(last.AddSeconds(seconds), Example().Signals().OfType<SimSampled>().First(x => x.Sample.OnGround == false).Sample with { SimTimeUtc = time }));
        foreach (var s in new[] { 1, 60, 1200 }) Read(s, last + ahead);
        Assert.Equal((last.AddSeconds(1200) + ahead, ValueState.Stale), ((DateTimeOffset)Said(1200).Value!, Said(1200).State));
        // A reading that fails for once changes nothing.
        Read(1201, null);
        Assert.Equal((last.AddSeconds(1201) + ahead, ValueState.Stale), ((DateTimeOffset)Said(1201).Value!, Said(1201).State));

        // The pilot sets another time on purpose: it is followed, back and ahead, also where the clock then stands.
        foreach (var hours in new[] { -3, 14 })
        {
            Read(1202, last.AddHours(hours));
            Assert.Equal(last.AddHours(hours), Said(1202).Value);
            Read(1300, last.AddHours(hours));
            Assert.Equal(last.AddHours(hours).AddSeconds(98), Said(1300).Value);
        }

        // The sim closed: the flight goes on having its light, and the value says it is an old one.
        drive.Session.Handle(new SimClosed(last.AddSeconds(1301)));
        Assert.Equal(SimState.Off, drive.Session.Snapshot(last.AddSeconds(1301)).Sim.State);
        Assert.Equal(new ValueView(last.AddHours(14).AddSeconds(5000 - 1202), ValueState.Stale, last.AddSeconds(1300), null), Said(5000));

        // It comes back at the time it closed at.
        drive.Session.Handle(new SimConnected(last.AddSeconds(5001), "MSFS 2024"));
        Read(5002, last.AddHours(14));
        Assert.Equal(new ValueView(last.AddHours(14), ValueState.Ok, last.AddSeconds(5002), null), Said(5002));
    }

    [Fact]
    public void A_sims_time_never_read_stays_unsaid_and_one_from_a_flight_that_is_over_is_not_kept()
    {
        using var never = Started().Using(Changed(t => System.Text.RegularExpressions.Regex.Replace(t, @",""simTimeUtc"":""[^""]+""", ""))).Play(900);
        never.Session.Handle(new SimClosed(At(901)));
        Assert.Equal((null, ValueState.Unavailable, "simOff"), (never.Session.Snapshot(At(902)).Values["simTime"].Value, never.Session.Snapshot(At(902)).Values["simTime"].State, never.Session.Snapshot(At(902)).Values["simTime"].Reason));

        using var over = new Flown(Example()).To(3000);
        var (flight, at) = (over.Snapshot.Flight!, over.Snapshot.Now.AddMinutes(1));
        over.Session.Handle(new SimClosed(at));
        Assert.Equal(ValueState.Stale, over.Session.Snapshot(at).Values["simTime"].State);
        Assert.Equal(CommandResult.Ok, over.Session.Done(flight.Id, at, without: true));
        Assert.Equal("simOff", over.Session.Snapshot(at).Values["simTime"].Reason);
    }

    [Fact]
    public void What_a_flight_does_not_give_is_said_to_be_not_read()
    {
        // Risk 7: as from a sim that gives none of the three, or with the gates closed.
        using var drive = Started().Using(Changed(t => System.Text.RegularExpressions.Regex.Replace(t, @",""(altimeterHpa|pitchDeg|simTimeUtc)"":[^,}]+", ""))).Play(900);
        Assert.Null(drive.Snapshot.Flight!.Altimeter);
        foreach (var name in new[] { "pitchDeg", "simTime" })
            Assert.Equal((null, ValueState.Unavailable, "notReported"), (drive.Snapshot.Values[name].Value, drive.Snapshot.Values[name].State, drive.Snapshot.Values[name].Reason));
    }

    [Fact]
    public void A_sim_nine_hours_off_changes_nothing_but_its_own_time()
    {
        // Risk 5.
        using var usual = new Flown(Example());
        using var other = new Flown(Changed(t => t.Replace("2026-01-10T10:00:05Z", "2025-07-02T19:00:05Z")));
        foreach (var t in new[] { 60, 300, 900, 1450, 2000, 2560, 2860 })
        {
            var (here, there) = (Sent(usual, t), Sent(other, t));
            Assert.NotEqual(here["values"]!["simTime"]!.ToJsonString(), there["values"]!["simTime"]!.ToJsonString());
            here["values"]!.AsObject().Remove("simTime");
            there["values"]!.AsObject().Remove("simTime");
            Assert.Equal(here.ToJsonString(), there.ToJsonString());
        }

        static JsonNode Sent(Flown flown, int t)
        {
            var node = JsonSerializer.SerializeToNode(flown.To(t).Snapshot, Snapshot.Json)!;
            node["flight"]!["id"] = "example";
            node["flight"]!["staticId"] = "example";
            foreach (var entry in node["recent"]?.AsArray() ?? []) entry!["id"] = "example";
            return node;
        }
    }

    [Fact]
    public void Nothing_but_the_value_for_the_page_and_the_night_at_a_landing_reads_the_sims_time()
    {
        // Risk 5: a new reader has to be named here, with its reason. The file keeps it, and the metrics take the height of the sun from it.
        var src = Path.Combine(Root(), "src");
        var readers = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj") && File.ReadAllText(f).Contains("SimTimeUtc")).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal);
        Assert.Equal(["FixtureFlight.cs", "FlightMetrics.cs", "FlightSession.cs", "FlightStore.cs", "SampleAssembler.cs", "SimSample.cs"], readers);
        Assert.Equal(1, File.ReadAllText(Path.Combine(src, "WayPoint.Core", "Session", "FlightSession.cs")).Split("SimTimeUtc").Length - 1);
    }
}

/// <summary>The new reads as they come from the sim.</summary>
public class AltimeterReadsTests
{
    private static readonly OpenReads Open = new(true, true, true);
    private static readonly SimField[] New = [SimField.Altimeter, SimField.Pitch, SimField.TimeOfDay, SimField.DayOfMonth, SimField.MonthOfYear, SimField.Year, SimField.AbsoluteTime];

    private static SimSample Round(SampleAssembler a, DateTimeOffset at)
    {
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) done = a.Set(v.Field, v.Min <= 1 ? 1 : v.Min, at) ?? done;
        return done!;
    }

    private static SampleAssembler Read(OpenReads? open = null, params (SimField Field, double Value)[] instead)
    {
        var a = new SampleAssembler(null, open);
        var usual = new Dictionary<SimField, double>
        {
            [SimField.Altimeter] = 1002, [SimField.Pitch] = -2.5, [SimField.TimeOfDay] = 3723.8, [SimField.DayOfMonth] = 2, [SimField.MonthOfYear] = 7, [SimField.Year] = 2025,
        };
        foreach (var (field, value) in instead) usual[field] = value;
        foreach (var (field, value) in usual) Assert.Null(a.Set(field, value, T0));
        return a;
    }

    [Fact]
    public void Every_read_is_on_and_one_that_is_turned_off_gives_nothing()
    {
        // Risk 7. The program reads all three; a gate that is closed again keeps its own read out and no other.
        Assert.Equal((1002, 2.5, new DateTimeOffset(2025, 7, 2, 1, 2, 3, TimeSpan.Zero)), Of(Round(Read(), T0)));
        Assert.Equal((null, null, null), Of(Round(Read(new(false, false, false)), T0)));
        // Each gate opens its own read only.
        Assert.Equal((1002, null, null), Of(Round(Read(new(true, false, false)), T0)));
        Assert.Equal((null, 2.5, null), Of(Round(Read(new(false, true, false)), T0)));
        Assert.Equal((null, null, new DateTimeOffset(2025, 7, 2, 1, 2, 3, TimeSpan.Zero)), Of(Round(Read(new(false, false, true)), T0)));
    }

    private static (double?, double?, DateTimeOffset?) Of(SimSample s) => (s.AltimeterHpa, s.PitchDeg, s.SimTimeUtc);

    [Fact]
    public void Nose_up_is_positive_and_the_touchdown_pitch_stays_as_read()
    {
        // Risk 6.
        var a = Read(Open, (SimField.Pitch, -7));
        a.Set(SimField.TouchdownPitch, -3.2, T0);
        Assert.Equal((7, -3.2), Round(a, T0) is var s ? (s.PitchDeg, s.TouchdownPitchDeg) : default);
        Assert.Equal(-1, Round(Read(Open, (SimField.Pitch, 1)), T0).PitchDeg);
        Assert.Equal("0", JsonSerializer.Serialize(Round(Read(Open, (SimField.Pitch, 0)), T0).PitchDeg));
        Assert.Null(Round(Read(Open, (SimField.Pitch, 91)), T0).PitchDeg);
    }

    [Theory]
    [InlineData(869.9, false)]
    [InlineData(870, true)]
    [InlineData(1085, true)]
    [InlineData(1085.1, false)]
    [InlineData(29.92, false)]
    [InlineData(0, false)]
    [InlineData(double.NaN, false)]
    public void A_setting_no_altimeter_has_is_not_read(double value, bool read) =>
        Assert.Equal(read ? value : null, Round(Read(Open, (SimField.Altimeter, value)), T0).AltimeterHpa);

    [Theory]
    [InlineData(SimField.DayOfMonth, 32)]
    [InlineData(SimField.DayOfMonth, 0)]
    [InlineData(SimField.DayOfMonth, 1.5)]
    [InlineData(SimField.MonthOfYear, 13)]
    [InlineData(SimField.Year, 0)]
    [InlineData(SimField.TimeOfDay, 86400)]
    [InlineData(SimField.TimeOfDay, 90000)]
    [InlineData(SimField.TimeOfDay, -1)]
    [InlineData(SimField.TimeOfDay, double.NaN)]
    public void What_cant_be_a_time_is_no_time_and_the_absolute_time_stands_in(SimField field, double value)
    {
        Assert.Null(Round(Read(Open, (field, value)), T0).SimTimeUtc);
        var at = new DateTimeOffset(1999, 12, 31, 23, 59, 58, TimeSpan.Zero);
        Assert.Equal(at, Round(Read(Open, (field, value), (SimField.AbsoluteTime, (at - DateTimeOffset.MinValue).TotalSeconds)), T0).SimTimeUtc);
    }

    [Fact]
    public void Any_date_that_there_is_counts()
    {
        Assert.Null(Round(Read(Open, (SimField.DayOfMonth, 29), (SimField.MonthOfYear, 2)), T0).SimTimeUtc);
        Assert.Equal(new DateTimeOffset(2028, 2, 29, 0, 0, 0, TimeSpan.Zero),
            Round(Read(Open, (SimField.DayOfMonth, 29), (SimField.MonthOfYear, 2), (SimField.Year, 2028), (SimField.TimeOfDay, 0)), T0).SimTimeUtc);
    }

    [Fact]
    public void A_refused_or_missing_one_leaves_every_other_value_as_it_was()
    {
        // Risk 3.
        Assert.All(New, f => Assert.True(SimVariables.Get(f).Optional));
        var without = JsonSerializer.Serialize(Round(new SampleAssembler(null, Open), T0));
        Assert.Contains("\"Latitude\":1", without);
        var refused = Read(Open, (SimField.AbsoluteTime, 5));
        foreach (var field in New) refused.Reject(field);
        foreach (var field in New) Assert.Null(refused.Set(field, SimVariables.Get(field).Min, T0));
        Assert.Equal(without, JsonSerializer.Serialize(Round(refused, T0)));
        foreach (var field in New)
        {
            var one = Read(Open);
            one.Reject(field);
            var sample = Round(one, T0);
            Assert.Equal(without, JsonSerializer.Serialize(sample with { AltimeterHpa = null, PitchDeg = null, SimTimeUtc = null }));
            Assert.Equal((field != SimField.Altimeter, field != SimField.Pitch, field is SimField.Altimeter or SimField.Pitch or SimField.AbsoluteTime),
                (sample.AltimeterHpa is not null, sample.PitchDeg is not null, sample.SimTimeUtc is not null));
        }
    }

    [Fact]
    public void One_the_sim_stopped_sending_and_one_of_the_flight_before_are_gone()
    {
        var a = Read(Open);
        Round(a, T0);
        Assert.NotNull(Round(a, T0.AddSeconds(5)).AltimeterHpa);
        Assert.Equal((null, null, null), Of(Round(a, T0.AddSeconds(6))));
        var loaded = Read(Open);
        loaded.ClearBrake();
        Assert.Equal((null, null, null), Of(Round(loaded, T0)));
    }
}
